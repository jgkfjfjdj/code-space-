// Redux addition: weather and a day/night cycle over the base.
//
// The same for everyone with no networking at all: both come from the clock (UTC), so every player
// in every room has the same sky at the same moment. A whole day (dawn, noon, dusk, night) takes
// dayMinutes; every weatherMinutes the weather changes, picked from the clock's slot by a fixed
// hash (CLEAR most often, then CLOUDY, FOG, RAIN and STORM), easing over blendSeconds.
//
// What it does, outside (nothing solid over your head; under a roof the rain stops and the sky's
// changes fade): the air (GillaAtmosphere, through Over: fog thickens and greys, ambient light dims
// at night and under cloud, lightning lights it up), the sky's exposure and the sun's light (put
// back when it's switched off), rain that falls round you and stops on what it hits, the rain's
// hiss (made here, Ambience volume) and thunder after a storm's lightning.
//
// Only in the lobbies played in the base (NetworkBootstrap.InBase) and offline; the other lobbies'
// maps keep their own sky. GillaWeather.Enabled turns it off. Sets itself up on its own object.
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-50)]
public class GillaWeather : MonoBehaviour
{
    public enum Kind { Clear = 0, Cloudy = 1, Fog = 2, Rain = 3, Storm = 4 }

    public static bool Enabled = true;

    [Tooltip("Real minutes a whole day and night take.")]
    public float dayMinutes = 24f;
    [Tooltip("Real minutes each weather lasts.")]
    public float weatherMinutes = 6f;
    [Tooltip("Seconds one weather eases into the next.")]
    public float blendSeconds = 30f;
    [Tooltip("How much ambient light is left at midnight, outside (0-1).")]
    public float nightAmbient = 0.3f;
    [Tooltip("Most rain drops a second, in a storm.")]
    public float mostDrops = 900f;
    [Tooltip("How far up (m) something counts as a roof over you.")]
    public float roofCheck = 60f;

    // How strong each part of each weather is: cloud (dims), fog, rain, lightning.
    private static readonly float[] CloudOf = { 0f, 0.55f, 0.35f, 0.7f, 0.9f };
    private static readonly float[] FogOf = { 0f, 0.15f, 1f, 0.35f, 0.5f };
    private static readonly float[] RainOf = { 0f, 0f, 0f, 0.55f, 1f };
    private static readonly float[] BoltsOf = { 0f, 0f, 0f, 0f, 1f };
    public static readonly string[] Names = { "CLEAR", "CLOUDY", "FOG", "RAIN", "STORM" };

    private static readonly Color NightFog = new Color(0.03f, 0.04f, 0.08f, 1f);
    private static readonly Color StormFog = new Color(0.32f, 0.34f, 0.38f, 1f);
    private static readonly Color DawnFog = new Color(0.85f, 0.55f, 0.4f, 1f);
    private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
    private static readonly int TintId = Shader.PropertyToID("_Tint");

    private static GillaWeather here;
    private static bool on;              // applying this frame
    private static float daylight = 1f; // 0 midnight, 1 day
    private static float dawn;           // 0-1 round sunrise and sunset
    private static float cloud, fog, rain, bolts;
    private static float outside = 1f;   // eased: 1 under the open sky, 0 under a roof
    private static float flash;

    private Light sun;
    private float sunBase = -1f;
    private Material skyOwn;
    private Material skyWas;
    private float skyExposure = 1f;
    private ParticleSystem drops;
    private Material dropMat;
    private AudioSource hiss;
    private AudioSource thunder;
    private float nextBolt;
    private float thunderAt = -1f;
    private float nextRoof;
    private bool roofed;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
        on = false;
        Enabled = true;
        daylight = 1f;
        cloud = fog = rain = bolts = flash = dawn = 0f;
        outside = 1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null)
        {
            return;
        }
        GameObject go = new GameObject("GillaWeather");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaWeather>();
        SceneManager.sceneLoaded += (s, m) => { if (here != null) here.ForgetScene(); };
    }

    private void OnDestroy()
    {
        Restore();
        if (dropMat != null) Destroy(dropMat);
        if (here == this) here = null;
    }

    // ---- The clock (the same on every device) ----

    // 0 midnight, 0.25 sunrise, 0.5 noon, 0.75 sunset.
    public static float TimeOfDay(double utcSeconds, float dayMinutes)
    {
        double day = Mathf.Max(dayMinutes, 0.1f) * 60.0;
        double t = (utcSeconds % day) / day;
        return (float)(t < 0 ? t + 1 : t);
    }

    // How light it is: 1 by day, 0 at night, easing through dawn and dusk.
    public static float Daylight(float timeOfDay)
    {
        float sunUp = Mathf.Sin((timeOfDay - 0.25f) * 2f * Mathf.PI);   // 1 noon, -1 midnight
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.2f, 0.25f, sunUp));
    }

    // Which weather a slot of the clock has: a fixed hash, so every device picks the same.
    public static Kind WeatherOf(long slot)
    {
        uint h = (uint)(slot * 2654435761L) ^ 0x9E3779B9u;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        int roll = (int)(h % 100u);
        if (roll < 45) return Kind.Clear;
        if (roll < 65) return Kind.Cloudy;
        if (roll < 80) return Kind.Fog;
        if (roll < 92) return Kind.Rain;
        return Kind.Storm;
    }

    // The weather now, and how far it is into easing from the one before (0 just changed, 1 settled).
    public static void WeatherAt(double utcSeconds, float weatherMinutes, float blendSeconds, out Kind now, out Kind before, out float blend)
    {
        double len = Mathf.Max(weatherMinutes, 0.1f) * 60.0;
        long slot = (long)System.Math.Floor(utcSeconds / len);
        now = WeatherOf(slot);
        before = WeatherOf(slot - 1);
        float into = (float)(utcSeconds - slot * len);
        blend = blendSeconds <= 0f ? 1f : Mathf.Clamp01(into / blendSeconds);
    }

    public static Kind Current
    {
        get
        {
            Kind now, before;
            float blend;
            float wm = here != null ? here.weatherMinutes : 6f;
            WeatherAt(Utc, wm, 0f, out now, out before, out blend);
            return now;
        }
    }

    private static double Utc
    {
        get { return (System.DateTime.UtcNow - new System.DateTime(1970, 1, 1, 0, 0, 0, System.DateTimeKind.Utc)).TotalSeconds; }
    }

    // ---- The air (GillaAtmosphere.Apply asks, every frame) ----

    public static GillaAtmosphere.Air Over(GillaAtmosphere.Air a)
    {
        if (!on)
        {
            return a;
        }
        float o = outside;
        float night = 1f - daylight;
        // Fog: thicker in fog and storms, greyer under cloud, dark blue at night, warm at dawn.
        Color c = a.fog;
        c = Color.Lerp(c, StormFog, Mathf.Max(cloud, fog) * 0.6f * o);
        c = Color.Lerp(c, DawnFog, dawn * 0.35f * (1f - cloud) * o);
        c = Color.Lerp(c, NightFog, night * 0.85f * o);
        a.fog = c;
        a.density = Mathf.Lerp(a.density, Mathf.Max(a.density, 0.045f), fog * o) + rain * 0.006f * o;
        // Ambient light: dimmer at night and under cloud; a lightning flash lights it all.
        float least = here != null ? here.nightAmbient : 0.3f;
        float dim = Mathf.Lerp(1f, least, night * o) * Mathf.Lerp(1f, 0.65f, cloud * o);
        a.sky = Bright(a.sky, dim, flash * o);
        a.equator = Bright(a.equator, dim, flash * o);
        a.ground = Bright(a.ground, dim, flash * o * 0.5f);
        return a;
    }

    private static Color Bright(Color c, float dim, float flashNow)
    {
        Color d = c * dim;
        d.a = c.a;
        return Color.Lerp(d, new Color(0.85f, 0.9f, 1f, c.a) * 2.2f, flashNow);
    }

    // ---- Every frame ----

    private void Update()
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        bool wanted = Enabled && (boot == null || boot.Runner == null || !boot.Runner.IsRunning || NetworkBootstrap.InBase(boot.Kind));
        Camera cam = Camera.main;
        if (!wanted || cam == null)
        {
            if (on)
            {
                on = false;
                Restore();
            }
            Quiet();
            return;
        }
        on = true;
        double utc = Utc;
        float tod = TimeOfDay(utc, dayMinutes);
        daylight = Daylight(tod);
        dawn = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sin((tod - 0.25f) * 2f * Mathf.PI)) * 4f);
        Kind now, before;
        float blend;
        WeatherAt(utc, weatherMinutes, blendSeconds, out now, out before, out blend);
        cloud = Mathf.Lerp(CloudOf[(int)before], CloudOf[(int)now], blend);
        fog = Mathf.Lerp(FogOf[(int)before], FogOf[(int)now], blend);
        rain = Mathf.Lerp(RainOf[(int)before], RainOf[(int)now], blend);
        bolts = Mathf.Lerp(BoltsOf[(int)before], BoltsOf[(int)now], blend);

        Vector3 head = cam.transform.position;
        Roof(head);
        outside = Mathf.MoveTowards(outside, roofed ? 0f : 1f, Time.deltaTime * 1.5f);
        Sky();
        Rain(head);
        Lightning(head);
    }

    // Is there something solid over your head? Looked at a few times a second.
    private void Roof(Vector3 head)
    {
        if (Time.time < nextRoof)
        {
            return;
        }
        nextRoof = Time.time + 0.25f;
        roofed = Physics.Raycast(head + Vector3.up * 0.3f, Vector3.up, roofCheck, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private void Sky()
    {
        float o = outside;
        float light = Mathf.Lerp(1f, Mathf.Lerp(0.12f, 1f, daylight) * Mathf.Lerp(1f, 0.55f, cloud), o);
        // The sun's light (only the one that was the sun when we first saw it; the owner menu's lamp is its own).
        if (sun == null && RenderSettings.sun != null)
        {
            sun = RenderSettings.sun;
            sunBase = sun.intensity;
        }
        if (sun != null && RenderSettings.sun == sun)
        {
            sun.intensity = sunBase * Mathf.Max(light, 0.05f) + flash * 2f;
        }
        // The sky's exposure, on a copy of its material.
        Material sky = RenderSettings.skybox;
        if (sky != null && sky != skyOwn && sky.HasProperty(ExposureId))
        {
            skyWas = sky;
            skyExposure = sky.GetFloat(ExposureId);
            if (skyOwn != null) Destroy(skyOwn);
            skyOwn = new Material(sky);
            skyOwn.name = sky.name + " (weather)";
            RenderSettings.skybox = skyOwn;
        }
        if (skyOwn != null && RenderSettings.skybox == skyOwn)
        {
            float exposure = skyExposure * Mathf.Lerp(0.08f, 1f, daylight) * Mathf.Lerp(1f, 0.6f, cloud) + flash * 1.5f;
            skyOwn.SetFloat(ExposureId, exposure);
            if (skyOwn.HasProperty(TintId))
            {
                Color tint = Color.Lerp(new Color(0.5f, 0.5f, 0.5f, 1f), new Color(0.62f, 0.45f, 0.38f, 1f), dawn * 0.6f);
                skyOwn.SetColor(TintId, tint);
            }
        }
    }

    // Puts the sky and the sun back as they were.
    private void Restore()
    {
        if (sun != null && sunBase >= 0f)
        {
            sun.intensity = sunBase;
        }
        sun = null;
        sunBase = -1f;
        if (skyOwn != null)
        {
            if (RenderSettings.skybox == skyOwn && skyWas != null)
            {
                RenderSettings.skybox = skyWas;
            }
            Destroy(skyOwn);
            skyOwn = null;
        }
        skyWas = null;
        flash = 0f;
    }

    // A new scene: its own sun and sky.
    private void ForgetScene()
    {
        sun = null;
        sunBase = -1f;
        if (skyOwn != null) Destroy(skyOwn);
        skyOwn = null;
        skyWas = null;
        drops = null;
        hiss = null;
        thunder = null;
    }

    // ---- Rain ----

    private void Rain(Vector3 head)
    {
        float amount = rain * outside;
        if (amount > 0.01f && drops == null)
        {
            MakeRain();
        }
        if (drops != null)
        {
            drops.transform.position = head + Vector3.up * 8f;
            ParticleSystem.EmissionModule e = drops.emission;
            e.rateOverTime = rain * mostDrops * (roofed ? 0f : 1f);
            if (!drops.isPlaying) drops.Play();
        }
        float loud = rain * Mathf.Lerp(0.25f, 1f, outside);
        if (loud > 0.01f && hiss == null)
        {
            hiss = MakeSource("Rain", Noise.Rain(), true);
            hiss.Play();
        }
        if (hiss != null)
        {
            hiss.volume = Mathf.MoveTowards(hiss.volume, loud * 0.5f, Time.deltaTime * 0.5f);
        }
    }

    private void MakeRain()
    {
        GameObject go = new GameObject("Weather Rain");
        go.transform.SetParent(transform, false);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);       // emits downwards
        drops = go.AddComponent<ParticleSystem>();
        drops.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = drops.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 1.2f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(11f, 14f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.02f);
        main.startColor = new Color(0.75f, 0.8f, 0.9f, 0.45f);
        main.maxParticles = 2000;
        ParticleSystem.ShapeModule shape = drops.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(14f, 14f, 0.1f);
        ParticleSystem.CollisionModule hit = drops.collision;
        hit.enabled = true;
        hit.type = ParticleSystemCollisionType.World;
        hit.quality = ParticleSystemCollisionQuality.Low;
        hit.lifetimeLoss = 1f;                                           // a drop that hits something is gone
        hit.collidesWith = Physics.DefaultRaycastLayers;
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.lengthScale = 1f;
        r.velocityScale = 0.04f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        Material baseMat = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultParticleMaterial : null;
        if (baseMat != null)
        {
            dropMat = new Material(baseMat);
            dropMat.name = "Weather Rain";
            r.sharedMaterial = dropMat;
        }
    }

    // ---- Lightning and thunder (storms) ----

    private void Lightning(Vector3 head)
    {
        flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 4f);
        if (bolts > 0.5f && outside > 0.05f && Time.time >= nextBolt)
        {
            nextBolt = Time.time + Random.Range(7f, 22f);
            flash = Random.Range(0.6f, 1f);
            thunderAt = Time.time + Random.Range(0.4f, 2.5f);
        }
        else if (bolts <= 0.5f && nextBolt < Time.time)
        {
            nextBolt = Time.time + Random.Range(3f, 8f);
        }
        if (thunderAt > 0f && Time.time >= thunderAt)
        {
            thunderAt = -1f;
            if (thunder == null)
            {
                thunder = MakeSource("Thunder", Noise.Thunder(), false);
            }
            thunder.pitch = Random.Range(0.8f, 1.1f);
            thunder.PlayOneShot(thunder.clip, Mathf.Lerp(0.35f, 0.8f, outside));
        }
    }

    private AudioSource MakeSource(string name, AudioClip clip, bool loop)
    {
        GameObject go = new GameObject("Weather " + name);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = loop;
        s.spatialBlend = 0f;
        s.playOnAwake = false;
        s.volume = 0f;
        GillaAudioVolume.Route(s, GillaAudioVolume.Kind.Ambience);
        if (!loop) s.volume = 1f;
        return s;
    }

    private void Quiet()
    {
        if (drops != null)
        {
            ParticleSystem.EmissionModule e = drops.emission;
            e.rateOverTime = 0f;
        }
        if (hiss != null)
        {
            hiss.volume = Mathf.MoveTowards(hiss.volume, 0f, Time.deltaTime);
        }
    }

    // ---- Sounds made here (the project has none for weather) ----

    private static class Noise
    {
        private const int Rate = 22050;
        private static AudioClip rainClip;
        private static AudioClip thunderClip;

        // Two seconds of soft noise that loops without a seam (its ends crossfaded).
        public static AudioClip Rain()
        {
            if (rainClip != null) return rainClip;
            int n = Rate * 2;
            int fade = Rate / 4;
            float[] raw = new float[n + fade];
            System.Random rng = new System.Random(7);
            float lp = 0f, hp = 0f, prev = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.35f;              // takes the harshest top off
                hp = 0.97f * (hp + lp - prev);           // and the rumble out
                prev = lp;
                float patter = rng.NextDouble() < 0.0015 ? (float)(rng.NextDouble() * 0.6) : 0f;
                raw[i] = hp * 0.5f + patter * white;
            }
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                data[i] = raw[i];
                if (i < fade)
                {
                    float k = i / (float)fade;
                    data[i] = raw[i] * k + raw[n + i] * (1f - k);
                }
            }
            rainClip = AudioClip.Create("Weather Rain", n, 1, Rate, false);
            rainClip.SetData(data, 0);
            return rainClip;
        }

        // A low roll that cracks, rumbles and dies away over about four seconds.
        public static AudioClip Thunder()
        {
            if (thunderClip != null) return thunderClip;
            int n = Rate * 4;
            float[] data = new float[n];
            System.Random rng = new System.Random(11);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.02f;
                lp2 += (lp - lp2) * 0.05f;
                float crack = t < 0.15f ? white * (1f - t / 0.15f) * 0.5f : 0f;
                float env = Mathf.Min(1f, t / 0.05f) * Mathf.Exp(-t * 0.9f) * (0.7f + 0.3f * Mathf.Sin(t * 9f));
                data[i] = Mathf.Clamp(crack + lp2 * 9f * env, -1f, 1f);
            }
            thunderClip = AudioClip.Create("Weather Thunder", n, 1, Rate, false);
            thunderClip.SetData(data, 0);
            return thunderClip;
        }
    }
}

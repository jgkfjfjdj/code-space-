// Redux addition: proximity voice effects on every remote voice (GillaVoiceClient puts one on each
// Speaker it links, after its VoiceBoost / VoicePitch, so it works on what they give out).
//  - Under water: if the one talking, or you, are under water (a cave's water or a splash pool), their
//    voice is muffled: a steep low-pass and a little quieter.
//  - Through walls: if there's solid ground between your head and theirs, it's muffled a little less
//    and a little quieter, so a voice round a corner sounds round a corner.
//  - Caves: if the one talking is somewhere closed in (rock over them and on most sides), their voice
//    echoes, with a delay from how far the walls are (a small tunnel slaps back fast, a big cave slower).
// How strong all this is: GillaVoiceFx.Percent (0 off - 100), kept on the device and set on the
// computer's AUDIO page (VOICE FX). Your own voice isn't changed: it's what others hear that is.
//
// The main thread looks at the world five times a second (Look) and sets targets; the audio thread
// (OnAudioFilterRead) eases towards them sample by sample, so nothing clicks.
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class GillaVoiceFx : MonoBehaviour
{
    private const string Key = "Gilla.VoiceFx";
    private const int Solid = -5893;              // ReverbProbe's: what counts as rock and walls
    private const float LookEvery = 0.2f;
    private const float CaveReach = 14f;          // walls further than this don't make an echo
    private const float MaxDelay = 0.5f;          // s, the echo's longest

    public const float OpenCutoff = 22000f;
    public const float WallCutoff = 1600f;
    public const float WaterCutoff = 450f;

    // What the main thread wants; the audio thread reads them (single floats: safe to share).
    private volatile float wantCutoff = OpenCutoff;
    private volatile float wantGain = 1f;
    private volatile float wantWet;
    private volatile float wantDelay = 0.12f;
    private volatile float wantFeedback = 0.3f;
    private volatile int rate = 48000;

    // The audio thread's own.
    private float cutoff = OpenCutoff;
    private float gain = 1f;
    private float wet;
    private float[] lp1 = new float[8];
    private float[] lp2 = new float[8];
    private float[] echo;
    private int echoAt;
    private int echoChannels;

    private float nextLook;
    private static bool loaded;
    private static int percent = 100;

    private static readonly Vector3[] Sides =
    {
        Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
        new Vector3(0.7071f, 0f, 0.7071f), new Vector3(-0.7071f, 0f, 0.7071f),
        new Vector3(0.7071f, 0f, -0.7071f), new Vector3(-0.7071f, 0f, -0.7071f)
    };

    public static int Percent
    {
        get
        {
            if (!loaded)
            {
                loaded = true;
                percent = Mathf.Clamp(PlayerPrefs.GetInt(Key, 100), 0, 100);
            }
            return percent;
        }
        set
        {
            int p = Mathf.Clamp(value, 0, 100);
            if (loaded && p == percent) return;
            loaded = true;
            percent = p;
            PlayerPrefs.SetInt(Key, p);
            PlayerPrefs.Save();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        loaded = false;
        percent = 100;
    }

    // On a speaker GillaVoiceClient has just linked (once).
    public static void On(GameObject speaker)
    {
        if (speaker != null && speaker.GetComponent<GillaVoiceFx>() == null && speaker.GetComponent<AudioSource>() != null)
        {
            speaker.AddComponent<GillaVoiceFx>();
        }
    }

    private void OnEnable()
    {
        rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        AudioSettings.OnAudioConfigurationChanged += RateChanged;
        nextLook = 0f;
    }

    private void OnDisable()
    {
        AudioSettings.OnAudioConfigurationChanged -= RateChanged;
    }

    private void RateChanged(bool deviceWasChanged)
    {
        rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
    }

    // ---- The main thread: what's around ----

    private void Update()
    {
        if (Time.unscaledTime < nextLook)
        {
            return;
        }
        nextLook = Time.unscaledTime + LookEvery;
        Look();
    }

    private void Look()
    {
        float strength = Percent / 100f;
        Camera cam = Camera.main;
        if (strength <= 0f || cam == null)
        {
            Set(Mix(false, false, false, 0f, 0f, 0f));
            return;
        }
        Vector3 them = transform.position;
        Vector3 me = cam.transform.position;
        bool youUnder = GillaAtmosphere.Underwater.HasValue;
        bool theyUnder = GillaSplatter.InWater(them);
        bool wall = false;
        Vector3 gap = them - me;
        float far = gap.magnitude;
        if (far > 0.5f && far < 60f)
        {
            // From just off each head, so neither head's own collider counts.
            Vector3 dir = gap / far;
            wall = Physics.Raycast(me + dir * 0.3f, dir, far - 0.6f, Solid, QueryTriggerInteraction.Ignore);
        }
        float closed, size;
        Enclosure(them, out closed, out size);
        Set(Mix(youUnder, theyUnder, wall, closed, size, strength));
    }

    // How closed in a place is (0 open air - 1 rock all round and over) and how far its walls are on average.
    private static void Enclosure(Vector3 at, out float closed, out float size)
    {
        RaycastHit hit;
        int hits = 0;
        float total = 0f;
        bool roof = Physics.Raycast(at, Vector3.up, out hit, CaveReach, Solid, QueryTriggerInteraction.Ignore);
        if (roof) total += hit.distance;
        for (int i = 0; i < Sides.Length; i++)
        {
            if (Physics.Raycast(at, Sides[i], out hit, CaveReach, Solid, QueryTriggerInteraction.Ignore))
            {
                hits++;
                total += hit.distance;
            }
        }
        closed = Closed(roof, hits, Sides.Length);
        size = hits + (roof ? 1 : 0) > 0 ? total / (hits + (roof ? 1 : 0)) : CaveReach;
    }

    private void Set(Targets t)
    {
        wantCutoff = t.cutoff;
        wantGain = t.gain;
        wantWet = t.wet;
        wantDelay = t.delay;
        wantFeedback = t.feedback;
    }

    // ---- The rules, kept apart so they can be tested on their own ----

    public struct Targets
    {
        public float cutoff;    // Hz
        public float gain;      // 0-1
        public float wet;       // the echo's share
        public float delay;     // s
        public float feedback;  // how much of the echo echoes again
    }

    // Closed in: there's a roof and most sides are walls (0 without a roof).
    public static float Closed(bool roof, int sideHits, int sides)
    {
        if (!roof || sides <= 0) return 0f;
        float f = Mathf.Clamp01((sideHits / (float)sides - 0.4f) / 0.5f);
        return f;
    }

    public static Targets Mix(bool youUnder, bool theyUnder, bool wall, float closed, float wallsAway, float strength)
    {
        Targets t = new Targets { cutoff = OpenCutoff, gain = 1f, wet = 0f, delay = 0.12f, feedback = 0.3f };
        strength = Mathf.Clamp01(strength);
        if (strength <= 0f) return t;
        float cut = OpenCutoff;
        float gain = 1f;
        if (youUnder || theyUnder)
        {
            cut = WaterCutoff;
            gain = 0.7f;
        }
        else if (wall)
        {
            cut = WallCutoff;
            gain = 0.75f;
        }
        // Strength blends from no effect (log-wise for the cutoff, as ears hear it).
        t.cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(OpenCutoff), Mathf.Log(cut), strength));
        t.gain = Mathf.Lerp(1f, gain, strength);
        if (!youUnder && !theyUnder && closed > 0f)
        {
            // Sound goes to the wall and back: 2 x distance / 343 m/s, kept between a slap and half a second.
            t.delay = Mathf.Clamp(2f * wallsAway / 343f + 0.04f, 0.06f, MaxDelay);
            t.feedback = Mathf.Lerp(0.2f, 0.45f, Mathf.Clamp01(wallsAway / CaveReach));
            t.wet = 0.35f * closed * strength;
        }
        return t;
    }

    // The one-pole low-pass coefficient for a cutoff at a sample rate.
    public static float Coefficient(float cutoff, int sampleRate)
    {
        if (sampleRate <= 0) sampleRate = 48000;
        float c = Mathf.Clamp(cutoff, 20f, sampleRate * 0.45f);
        return 1f - Mathf.Exp(-2f * Mathf.PI * c / sampleRate);
    }

    // ---- The audio thread ----

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (channels < 1 || channels > lp1.Length) return;
        int sr = rate;
        float tCut = wantCutoff, tGain = wantGain, tWet = wantWet, tDelay = wantDelay, fb = wantFeedback;
        if (float.IsNaN(tCut) || float.IsNaN(tGain) || float.IsNaN(tWet)) return;
        // Nothing to do and nothing still fading out: leave the sound alone.
        bool idle = tCut >= OpenCutoff * 0.99f && cutoff >= OpenCutoff * 0.99f
                    && Mathf.Abs(tGain - 1f) < 1e-3f && Mathf.Abs(gain - 1f) < 1e-3f
                    && tWet <= 0f && wet <= 1e-4f;
        if (idle)
        {
            for (int c = 0; c < channels; c++)
            {
                lp1[c] = 0f;
                lp2[c] = 0f;
            }
            return;
        }
        if (echo == null || echoChannels != channels)
        {
            echo = new float[Mathf.CeilToInt(sr * MaxDelay + 2) * channels];
            echoChannels = channels;
            echoAt = 0;
        }
        int frames = data.Length / channels;
        int len = echo.Length / channels;
        int delayFrames = Mathf.Clamp(Mathf.RoundToInt(tDelay * sr), 1, len - 1);
        // Ease over ~30 ms per block, one step per frame.
        float ease = 1f - Mathf.Exp(-1f / (0.03f * sr));
        for (int f = 0; f < frames; f++)
        {
            cutoff += (tCut - cutoff) * ease;
            gain += (tGain - gain) * ease;
            wet += (tWet - wet) * ease;
            float a = Coefficient(cutoff, sr);
            int read = echoAt - delayFrames;
            if (read < 0) read += len;
            for (int c = 0; c < channels; c++)
            {
                int i = f * channels + c;
                float x = data[i];
                lp1[c] += a * (x - lp1[c]);
                lp2[c] += a * (lp1[c] - lp2[c]);
                float dry = lp2[c] * gain;
                float back = echo[read * channels + c];
                echo[echoAt * channels + c] = dry + back * fb;
                data[i] = dry + back * wet;
            }
            echoAt++;
            if (echoAt >= len) echoAt = 0;
        }
    }
}

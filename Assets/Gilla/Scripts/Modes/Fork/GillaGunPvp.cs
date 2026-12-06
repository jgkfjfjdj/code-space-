// Redux addition: GUN PVP, a lobby of its own (room "PVP", NetworkBootstrap.Lobby.Pvp), played in the base.
// Ported from Keo's "GunPVP Minimal" (v1.3) package, which was written for Photon PUN and easyInputs, to this
// game's Fusion apes. What it keeps from that package:
//   - a gun in your right hand: pull the trigger to fire a hitscan shot from its tip, with a cooldown, a
//     range, a muzzle flash and a shot sound everyone hears (KeosPVPFreeGun);
//   - walls stop shots: a player behind one can't be hit (its WallLayer check);
//   - 100 health; a hit takes 25 (a head shot 40 here); at none you go back to the spawn and are healed
//     (KeosPVPFreePlayer, KeosPVPFreeManager.RespawnPlayer -> KillCam.SendHome here);
//   - a health bar over everyone else's head, and your own on your hand (HealthBar / HandHealthBar);
//   - a safe zone you can't be shot in (KeosPVPFreeSafeZone): here, round the lobby's spawn.
// What it adds: kills and deaths for each player, a kill feed, health coming back after 5 s out of a fight,
// and 3 s of protection after you respawn. Damage is checked by the player who was hit, not trusted to the
// shooter's say alone (NetworkApe.RPC_GunHit). Everything is built in code: no prefabs or scene changes.
// Controls: right trigger fires (V on PC, aiming where you look).
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;

public class GillaGunPvp : MonoBehaviour
{
    // ---- Tuning (KeosPVPFreeGun's fields, with this game's numbers) ----

    public const float CoolDownTime = 0.5f;
    public const float Range = 50f;
    public const int BodyDamage = 25;
    public const int HeadDamage = 40;
    public const float SafeRadius = 3f;
    public const float RespawnProtection = 3f;
    public const float HealAfter = 5f;
    public const float HealPerSecond = 10f;
    private const float FastestRefire = 0.3f;     // a shooter's hits closer together than this are dropped
    private static readonly Quaternion AimFromGrip = Quaternion.Euler(60f, 0f, 0f);   // as ModMenu's pointer

    // ---- Where a shot goes (static and pure, so they can be tested) ----

    // How far along a ray (dir normalised) it meets a sphere, or -1 if it misses (or it's behind).
    public static float RaySphere(Vector3 from, Vector3 dir, Vector3 centre, float radius)
    {
        Vector3 to = centre - from;
        float along = Vector3.Dot(to, dir);
        float off2 = to.sqrMagnitude - along * along;
        float r2 = radius * radius;
        if (off2 > r2)
        {
            return -1f;
        }
        float half = Mathf.Sqrt(r2 - off2);
        float t = along - half;
        if (t < 0f) t = along + half;     // starting inside it
        return t < 0f ? -1f : t;
    }

    // A player's head (round its head point) and body (a ball under it), for an ape of this size.
    public static void Targets(Vector3 head, float size, out Vector3 bodyAt, out float headR, out float bodyR)
    {
        headR = 0.17f * size;
        bodyR = 0.3f * size;
        bodyAt = head + Vector3.down * (0.45f * size);
    }

    // Where a shot meets one player (nearest of head and body): its distance, or -1, and whether it's the head.
    public static float Meets(Vector3 from, Vector3 dir, Vector3 head, float size, out bool headShot)
    {
        Vector3 body;
        float hr, br;
        Targets(head, size, out body, out hr, out br);
        float h = RaySphere(from, dir, head, hr);
        float b = RaySphere(from, dir, body, br);
        headShot = h >= 0f && (b < 0f || h <= b);
        return headShot ? h : b;
    }

    public static int DamageFor(bool headShot)
    {
        return headShot ? HeadDamage : BodyDamage;
    }

    // Health back after a while out of the fight: hurt left after dt, given seconds since the last hit.
    public static float Healed(float hurt, float sinceHit, float dt)
    {
        if (hurt <= 0f || sinceHit < HealAfter)
        {
            return Mathf.Max(hurt, 0f);
        }
        return Mathf.Max(hurt - HealPerSecond * dt, 0f);
    }

    // Whether a spot is in the safe zone round the spawn.
    public static bool Safe(Vector3 at, Vector3 spawn, float size)
    {
        Vector3 d = at - spawn;
        d.y *= 0.5f;    // taller than it is wide: standing on something by the spawn still counts
        return d.sqrMagnitude <= SafeRadius * SafeRadius * Mathf.Max(size, 0.1f) * Mathf.Max(size, 0.1f);
    }

    // Whether a hit should count, on the shot player's own game.
    public static bool Counts(int damage, bool inPvp, bool protectedNow, bool safe, float sinceThatShootersLastHit)
    {
        return inPvp && !protectedNow && !safe && damage > 0 && damage <= HeadDamage && sinceThatShootersLastHit >= FastestRefire;
    }

    // ---- State ----

    private static GillaGunPvp here;
    private float canShootAt;
    private bool trigWas;
    private float hurt;          // our own health lost (mirrors NetworkApe.GunHurt, with fractions while healing)
    private float lastHitAt = -99f;
    private float protectedUntil;
    private readonly Dictionary<PlayerRef, float> lastHitBy = new Dictionary<PlayerRef, float>();
    private readonly List<NetworkApe> players = new List<NetworkApe>();

    private class Look
    {
        public GameObject root;
        public Transform gun;
        public Transform barBack;
        public Transform barFill;
        public Renderer barFillLook;
        public Transform flash;
        public float flashUntil;
    }

    private readonly Dictionary<NetworkApe, Look> looks = new Dictionary<NetworkApe, Look>();
    private readonly List<NetworkApe> gone = new List<NetworkApe>();
    private readonly List<(LineRenderer line, float until)> tracers = new List<(LineRenderer, float)>();
    private static AudioClip bang;
    private static Material lineMat;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
        bang = null;
        lineMat = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null)
        {
            return;
        }
        GameObject go = new GameObject("GillaGunPvp");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaGunPvp>();
    }

    // Whether you're in a GUN PVP room now.
    public static bool InPvp
    {
        get { return GillaForkModes.Runner(NetworkBootstrap.Lobby.Pvp) != null; }
    }

    private static float Size
    {
        get { return Mathf.Max(MonsterPlayer.ApeSize, 0.1f); }
    }

    private static Vector3 Spawn
    {
        get
        {
            KillCam cam = KillCam.Local;
            return cam != null ? cam.HomeSpot : new Vector3(0f, -9999f, 0f);
        }
    }

    // ---- Every frame ----

    private void Update()
    {
        bool on = InPvp;
        NetworkApe me = NetworkApe.Local;
        if (on && me != null && me.head != null && me.rightHand != null && !MonsterPlayer.IsMonster)
        {
            Aim(me);
            Heal(me);
        }
        else
        {
            hurt = 0f;
            lastHitBy.Clear();
        }
        DrawLooks(on);
        FadeTracers();
    }

    // Where your gun points and fires from: your right hand's pointer on a headset, where you look on PC.
    private static void Muzzle(NetworkApe me, out Vector3 from, out Vector3 dir)
    {
        GorillaLocomotion.Player gt = GorillaLocomotion.Player.Instance;
        if (XRSettings.isDeviceActive && gt != null && gt.rightHandTransform != null)
        {
            dir = (gt.rightHandTransform.rotation * AimFromGrip) * Vector3.forward;
            from = me.rightHand.position + dir * (0.2f * Size);
            return;
        }
        Camera cam = Camera.main;
        dir = cam != null ? cam.transform.forward : me.head.forward;
        from = (cam != null ? cam.transform.position : me.head.position) + dir * (0.3f * Size);
    }

    private void Aim(NetworkApe me)
    {
        Vector3 from, dir;
        Muzzle(me, out from, out dir);
        me.SetGunAim(dir);
        bool fire;
        if (XRSettings.isDeviceActive)
        {
            bool trig = GillaSticks.Trigger(XRNode.RightHand) > 0.6f;
            fire = trig && !trigWas;
            trigWas = trig;
        }
        else
        {
            Keyboard k = Keyboard.current;
            fire = k != null && k.vKey.wasPressedThisFrame;
        }
        if (fire && Time.time >= canShootAt)
        {
            canShootAt = Time.time + CoolDownTime;
            Shoot(me, from, dir);
        }
    }

    private void Shoot(NetworkApe me, Vector3 from, Vector3 dir)
    {
        if (Safe(me.head.position, Spawn, Size))
        {
            GillaToast.Show(1, "SAFE ZONE", "NO SHOOTING BY THE SPAWN", true);
            return;
        }
        // the nearest player along the shot
        NetworkApe target = null;
        float best = Range;
        bool headShot = false;
        GillaForkModes.Players(players);
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe a = players[i];
            if (a == me || a.head == null)
            {
                continue;
            }
            bool head;
            float t = Meets(from, dir, a.head.position, Mathf.Max(a.SizeNow, 0.1f), out head);
            if (t >= 0f && t < best)
            {
                best = t;
                target = a;
                headShot = head;
            }
        }
        // a wall before it (KeosPVPFreeGun's WallLayer check): anything solid that isn't an ape
        float wall = Wall(from, dir, best);
        byte hit = 0;
        float stop = Range;
        if (wall >= 0f)
        {
            stop = wall;
            hit = 1;
            target = null;
        }
        else if (target != null)
        {
            stop = best;
            hit = 2;
        }
        Vector3 to = from + dir * stop;
        if (me.Object != null && me.Object.IsValid) me.RPC_GunShot(from, to, hit);
        Buzz(XRNode.RightHand, 0.6f, 0.06f);
        if (target != null && target.Object != null && target.Object.IsValid)
        {
            target.RPC_GunHit(me.ownerRef, (byte)DamageFor(headShot));
            GillaToast.Show(1, headShot ? "HEAD SHOT!" : "HIT", GillaForkModes.Name(target), false);
        }
    }

    // How far along the shot the first solid thing that isn't an ape is, or -1 if there's none within reach.
    private static float Wall(Vector3 from, Vector3 dir, float reach)
    {
        RaycastHit[] hits = Physics.RaycastAll(from, dir, reach, ~0, QueryTriggerInteraction.Ignore);
        float nearest = -1f;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.GetComponentInParent<NetworkApe>() != null || c.GetComponentInParent<GorillaLocomotion.Player>() != null)
            {
                continue;
            }
            if (nearest < 0f || hits[i].distance < nearest) nearest = hits[i].distance;
        }
        return nearest;
    }

    private void Heal(NetworkApe me)
    {
        float was = hurt;
        hurt = Healed(hurt, Time.time - lastHitAt, Time.deltaTime);
        if (Mathf.CeilToInt(hurt) != Mathf.CeilToInt(was) || me.GunHealth != NetworkApe.GunFullHealth - Mathf.CeilToInt(hurt))
        {
            me.SetGunHurt(Mathf.CeilToInt(hurt));
        }
    }

    // ---- From the RPCs ----

    // On the shot player's own game (its state authority): take the hit, or not.
    public static void WasHit(NetworkApe ape, PlayerRef by, byte damage)
    {
        if (here == null || ape == null || !ape.IsLocal)
        {
            return;
        }
        float last;
        float since = here.lastHitBy.TryGetValue(by, out last) ? Time.time - last : 999f;
        bool safe = ape.head != null && Safe(ape.head.position, Spawn, Size);
        if (!Counts(damage, InPvp, Time.time < here.protectedUntil, safe, since))
        {
            return;
        }
        here.lastHitBy[by] = Time.time;
        here.lastHitAt = Time.time;
        here.hurt += damage;
        GillaForkModes.Buzz(0.9f, 0.12f);
        if (here.hurt < NetworkApe.GunFullHealth)
        {
            ape.SetGunHurt(Mathf.CeilToInt(here.hurt));
            return;
        }
        // dead: healed, back at the spawn, protected for a moment (KeosPVPFreeManager.RespawnPlayer)
        here.hurt = 0f;
        here.protectedUntil = Time.time + RespawnProtection;
        ape.SetGunHurt(0);
        ape.AddGunDeath();
        if (ape.Object != null && ape.Object.IsValid) ape.RPC_GunDied(by);
        KillCam cam = KillCam.Local;
        if (cam != null)
        {
            cam.SendHome();
            cam.FadeIn();
        }
    }

    // On everyone's game: a kill for the feed, and for the killer's own game, a kill to count.
    public static void Died(NetworkApe victim, PlayerRef by)
    {
        NetworkApe killer = null;
        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null && all[i].ownerRef == by) killer = all[i];
        }
        string v = GillaForkModes.Name(victim);
        string k = GillaForkModes.Name(killer);
        if (killer != null && killer.IsLocal)
        {
            killer.AddGunKill();
            GillaAchievements.Report(GillaAchievements.Stat.PvpKills);   // Redux: achievements
            GillaForkModes.Say("YOU SHOT " + v, "KILLS: " + killer.GunKills);
            Buzz(XRNode.RightHand, 1f, 0.2f);
        }
        else if (victim != null && victim.IsLocal)
        {
            GillaForkModes.Say(k + " SHOT YOU", "BACK AT THE SPAWN");
        }
        else
        {
            GillaForkModes.Say(k + " SHOT " + v, "");
        }
        if (victim != null && victim.head != null)
        {
            ModMenu.Burst(victim.head.position, 14, 1.5f, 0.04f, 0.6f, 0.5f);
        }
    }

    // On everyone's game: a shot's flash, line and bang.
    public static void Fired(NetworkApe shooter, Vector3 from, Vector3 to, byte hit)
    {
        if (here == null)
        {
            return;
        }
        if (shooter != null)
        {
            Look l;
            if (here.looks.TryGetValue(shooter, out l)) l.flashUntil = Time.time + 0.05f;
        }
        here.Tracer(from, to);
        if (hit != 0) ModMenu.Burst(to, hit == 2 ? 8 : 5, 0.8f, 0.025f, 0.3f, 0.6f);
        if (bang == null) bang = MakeBang();
        AudioSource.PlayClipAtPoint(bang, from, 0.7f);
    }

    private static void Buzz(XRNode hand, float amp, float secs)
    {
        UnityEngine.XR.InputDevice d = InputDevices.GetDeviceAtXRNode(hand);
        if (d.isValid) d.SendHapticImpulse(0, amp, secs);
    }

    // A sharp crack that drops away (the package's ShootSounds came without any clips).
    private static AudioClip MakeBang()
    {
        const int rate = 22050;
        int n = rate / 5;
        float[] data = new float[n];
        System.Random rng = new System.Random(7);
        float lp = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.35f;
            phase += Mathf.Lerp(1400f, 180f, Mathf.Min(t / 0.08f, 1f)) / rate * Mathf.PI * 2f;
            data[i] = Mathf.Clamp((lp * 1.2f + Mathf.Sin(phase) * 0.5f) * Mathf.Exp(-t * 26f), -1f, 1f);
        }
        AudioClip c = AudioClip.Create("Gun Bang", n, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    // ---- Drawing: guns, health bars, tracers ----

    private void Tracer(Vector3 from, Vector3 to)
    {
        GameObject go = new GameObject("Gun Tracer");
        go.transform.SetParent(transform, false);
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.startWidth = 0.012f;
        line.endWidth = 0.006f;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (lineMat == null)
        {
            GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lineMat = probe.GetComponent<Renderer>().sharedMaterial;
            Destroy(probe);
        }
        line.sharedMaterial = lineMat;
        GillaFishing.Tint(line, new Color(1f, 0.85f, 0.3f));
        tracers.Add((line, Time.time + 0.07f));
    }

    private void FadeTracers()
    {
        for (int i = tracers.Count - 1; i >= 0; i--)
        {
            if (tracers[i].line == null || Time.time >= tracers[i].until)
            {
                if (tracers[i].line != null) Destroy(tracers[i].line.gameObject);
                tracers.RemoveAt(i);
            }
        }
    }

    private Look LookOf(NetworkApe ape)
    {
        Look l;
        if (looks.TryGetValue(ape, out l) && l.root != null)
        {
            return l;
        }
        l = new Look();
        l.root = new GameObject("Gun PvP Look");
        l.root.transform.SetParent(transform, false);
        GameObject gun = new GameObject("Gun");
        gun.transform.SetParent(l.root.transform, false);
        l.gun = gun.transform;
        Part(PrimitiveType.Cube, l.gun, new Color(0.15f, 0.15f, 0.17f), new Vector3(0f, 0f, 0.02f), new Vector3(0.04f, 0.06f, 0.16f));
        Part(PrimitiveType.Cube, l.gun, new Color(0.15f, 0.15f, 0.17f), new Vector3(0f, -0.06f, -0.03f), new Vector3(0.035f, 0.08f, 0.04f));
        Part(PrimitiveType.Cube, l.gun, new Color(1f, 0.45f, 0.05f), new Vector3(0f, 0.032f, 0.02f), new Vector3(0.042f, 0.008f, 0.14f));
        Part(PrimitiveType.Cylinder, l.gun, new Color(0.25f, 0.25f, 0.28f), new Vector3(0f, 0.01f, 0.13f), new Vector3(0.022f, 0.04f, 0.022f)).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        l.flash = Part(PrimitiveType.Sphere, l.gun, new Color(1f, 0.9f, 0.4f), new Vector3(0f, 0.01f, 0.2f), Vector3.one * 0.06f).transform;
        l.barBack = Part(PrimitiveType.Cube, l.root.transform, new Color(0.1f, 0.1f, 0.1f), Vector3.zero, Vector3.one).transform;
        GameObject fill = Part(PrimitiveType.Cube, l.root.transform, Color.green, Vector3.zero, Vector3.one);
        l.barFill = fill.transform;
        l.barFillLook = fill.GetComponent<Renderer>();
        looks[ape] = l;
        return l;
    }

    private static GameObject Part(PrimitiveType type, Transform under, Color c, Vector3 at, Vector3 scale)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(under, false);
        go.transform.localPosition = at;
        go.transform.localScale = scale;
        Renderer r = go.GetComponent<Renderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        GillaFishing.Tint(r, c);
        return go;
    }

    private void DrawLooks(bool on)
    {
        gone.Clear();
        foreach (KeyValuePair<NetworkApe, Look> kv in looks)
        {
            if (!on || kv.Key == null || kv.Key.head == null || kv.Key.rightHand == null) gone.Add(kv.Key);
        }
        for (int i = 0; i < gone.Count; i++)
        {
            Look l = looks[gone[i]];
            if (l.root != null) Destroy(l.root);
            looks.Remove(gone[i]);
        }
        if (!on)
        {
            return;
        }
        Camera cam = Camera.main;
        GillaForkModes.Players(players);
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe ape = players[i];
            if (ape.head == null || ape.rightHand == null)
            {
                continue;
            }
            Look l = LookOf(ape);
            bool mine = ape.IsLocal;
            float size = mine ? Size : Mathf.Max(ape.SizeNow, 0.1f);
            // the gun, in the right hand, along its aim
            Vector3 aim;
            if (mine)
            {
                Vector3 from;
                Muzzle(ape, out from, out aim);
                if (!XRSettings.isDeviceActive) aim = (from + aim * 20f - ape.rightHand.position).normalized;
            }
            else
            {
                aim = ape.GunAim;
            }
            if (aim.sqrMagnitude < 1e-4f) aim = ape.head.forward;
            l.gun.position = ape.rightHand.position;
            l.gun.rotation = Quaternion.LookRotation(aim.normalized, Vector3.up);
            l.gun.localScale = Vector3.one * size;
            l.flash.gameObject.SetActive(Time.time < l.flashUntil);
            // health: over others' heads, facing you; your own on your left hand
            float health = mine ? NetworkApe.GunFullHealth - here.hurt : ape.GunHealth;
            float k = Mathf.Clamp01(health / NetworkApe.GunFullHealth);
            Vector3 at;
            Quaternion face;
            float width = 0.3f * size;
            if (mine)
            {
                Transform hand = ape.leftHand;
                if (hand == null || cam == null)
                {
                    l.barBack.gameObject.SetActive(false);
                    l.barFill.gameObject.SetActive(false);
                    continue;
                }
                at = hand.position + Vector3.up * (0.1f * size);
                width = 0.14f * size;
                face = Quaternion.LookRotation(at - cam.transform.position, Vector3.up);
            }
            else
            {
                at = ape.head.position + Vector3.up * (0.32f * size);
                face = cam != null ? Quaternion.LookRotation(at - cam.transform.position, Vector3.up) : Quaternion.identity;
            }
            l.barBack.gameObject.SetActive(true);
            l.barFill.gameObject.SetActive(true);
            l.barBack.SetPositionAndRotation(at, face);
            l.barBack.localScale = new Vector3(width, 0.03f * size, 0.004f);
            Vector3 right = face * Vector3.right;
            l.barFill.SetPositionAndRotation(at - right * (width * (1f - k) * 0.5f) - (face * Vector3.forward) * 0.003f, face);
            l.barFill.localScale = new Vector3(Mathf.Max(width * k, 0.0005f), 0.026f * size, 0.004f);
            GillaFishing.Tint(l.barFillLook, Color.Lerp(new Color(0.9f, 0.15f, 0.1f), new Color(0.2f, 0.9f, 0.25f), k));
        }
    }
}

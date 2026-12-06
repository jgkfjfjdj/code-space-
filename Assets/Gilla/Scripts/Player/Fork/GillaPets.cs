// Redux addition: pets. Buy one with coins on the computer's PETS page and it follows you about, at your
// shoulder (the fliers) or hopping along the ground beside you (the walkers); everyone sees it
// (NetworkApe.Pets.cs). Touch a pet with a hand and it's happy: a spin, a few sparks and a buzz.
// What you own and which one is out are kept on this device (PlayerPrefs "GillaPetsOwned", "GillaPet").
// Pets are built from Unity's primitives, tinted, so they need no art.
// Redux: pets level up (1-10) from time out with you (1 XP every 10 s in a room) and being petted by you
// (3 XP, at most every 10 s), grow a little each level, and learn tricks: HOP (level 2), SPIN (3),
// FLIP (5), DANCE (7) and SPARKLE (10, and a level 10 pet sparkles now and then). A pet does one when
// you backflip, emote or high-five, or when you ask (PETS page, OPTION 2); everyone sees it
// (NetworkApe.PetLevel / PetTrick). XP is kept per pet with the fork's progress (GillaForkSave "px<kind>":
// the device and the account).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

public class GillaPets : MonoBehaviour
{
    public struct Pet
    {
        public string name;
        public int price;      // coins
        public bool flies;
        public Color body;
    }

    // Kinds 1.. (0 is none).
    public static readonly Pet[] Pets =
    {
        new Pet { name = "", price = 0, flies = false, body = Color.white },
        new Pet { name = "SLIME", price = 500, flies = false, body = new Color(0.35f, 0.9f, 0.3f) },
        new Pet { name = "BAT", price = 750, flies = true, body = new Color(0.28f, 0.18f, 0.36f) },
        new Pet { name = "DRONE", price = 1000, flies = true, body = new Color(0.55f, 0.58f, 0.62f) },
        new Pet { name = "GHOST", price = 1500, flies = true, body = new Color(0.92f, 0.95f, 1f) },
        new Pet { name = "ROCKY", price = 2000, flies = false, body = new Color(0.45f, 0.43f, 0.4f) },
        new Pet { name = "GLOWBUG", price = 3000, flies = true, body = new Color(1f, 0.9f, 0.25f) },
    };

    public static int Count
    {
        get { return Pets.Length - 1; }
    }

    // ---- Owning them (this device) ----

    private const string OwnedKey = "GillaPetsOwned";
    private const string WornKey = "GillaPet";

    public static bool Owns(int kind)
    {
        return kind > 0 && kind < Pets.Length && (PlayerPrefs.GetInt(OwnedKey, 0) & (1 << kind)) != 0;
    }

    public static int Out
    {
        get
        {
            int k = PlayerPrefs.GetInt(WornKey, 0);
            return Owns(k) ? k : 0;
        }
    }

    public static void PutOut(int kind)
    {
        PlayerPrefs.SetInt(WornKey, Owns(kind) ? kind : 0);
        PlayerPrefs.Save();
    }

    // Trading (GillaTrade): a pet given to you, or given away (put away first if it's out).
    public static bool Grant(int kind)
    {
        if (kind <= 0 || kind >= Pets.Length || Owns(kind)) return false;
        PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) | (1 << kind));
        PlayerPrefs.Save();
        return true;
    }

    public static bool Revoke(int kind)
    {
        if (!Owns(kind)) return false;
        if (Out == kind) PutOut(0);
        PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) & ~(1 << kind));
        PlayerPrefs.Save();
        return true;
    }

    // Press a pet's number: buy it if you can (and put it out), put it out if you own it, away if it's out.
    public static string Choose(int kind)
    {
        if (kind <= 0 || kind >= Pets.Length)
        {
            return "";
        }
        Pet p = Pets[kind];
        if (Owns(kind))
        {
            if (Out == kind)
            {
                PutOut(0);
                return p.name + " PUT AWAY";
            }
            PutOut(kind);
            return p.name + " IS OUT";
        }
        if (Coins.Balance < p.price)
        {
            return "NEED " + p.price.ToString("N0") + " COINS";
        }
        Coins.Add(-p.price);
        if (GillaEconomy.Active) GillaEconomy.SubtractCurrency(GillaEconomy.CoinCode, p.price);
        PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) | (1 << kind));
        PutOut(kind);
        return "BOUGHT " + p.name + "!";
    }

    // ---- Levels and tricks ----

    public const int MaxLevel = 10;
    public const int XpEvery = 10;      // seconds out (in a room) for 1 XP
    public const int PetXp = 3;         // for being petted by you
    public const float PetXpEvery = 10f;   // (at most this often)

    public enum Trick : byte
    {
        None = 0,
        Hop = 1,
        Spin = 2,
        Flip = 3,
        Dance = 4,
        Sparkle = 5
    }

    public static readonly string[] TrickNames = { "", "HOP", "SPIN", "FLIP", "DANCE", "SPARKLE" };
    public static readonly int[] TrickLevels = { 0, 2, 3, 5, 7, 10 };

    private static string XpKey(int kind)
    {
        return "px" + kind;
    }

    public static int XpOf(int kind)
    {
        return kind > 0 && kind < Pets.Length ? GillaForkSave.Get(XpKey(kind)) : 0;
    }

    public static int LevelOf(int kind)
    {
        return LevelFor(XpOf(kind));
    }

    // All the XP it takes to be at a level (level 1: 0; 2: 40; 3: 120; ... 10: 1800).
    public static int XpFor(int level)
    {
        level = Mathf.Clamp(level, 1, MaxLevel);
        return 20 * (level - 1) * level;
    }

    public static int LevelFor(int xp)
    {
        int level = 1;
        while (level < MaxLevel && xp >= XpFor(level + 1)) level++;
        return level;
    }

    public static bool Knows(int level, Trick t)
    {
        int i = (int)t;
        return i > 0 && i < TrickLevels.Length && level >= TrickLevels[i];
    }

    // The trick a pet of this level does for something you did.
    public static Trick TrickFor(GillaQuests.Stat what, int level)
    {
        switch (what)
        {
            case GillaQuests.Stat.Backflips:
                return Knows(level, Trick.Flip) ? Trick.Flip : Knows(level, Trick.Spin) ? Trick.Spin : Knows(level, Trick.Hop) ? Trick.Hop : Trick.None;
            case GillaQuests.Stat.Emotes:
                return Knows(level, Trick.Dance) ? Trick.Dance : Knows(level, Trick.Spin) ? Trick.Spin : Knows(level, Trick.Hop) ? Trick.Hop : Trick.None;
            case GillaQuests.Stat.HighFives:
                return Knows(level, Trick.Hop) ? Trick.Hop : Trick.None;
        }
        return Trick.None;
    }

    // Your pet gains XP (and maybe a level).
    public static void GainXp(int kind, int amount)
    {
        if (amount <= 0 || !Owns(kind)) return;
        int before = LevelOf(kind);
        GillaForkSave.Add(XpKey(kind), amount);
        int after = LevelOf(kind);
        GillaAchievements.Max(GillaAchievements.Stat.PetLevel, after);
        if (after > before)
        {
            string learned = "";
            for (int t = 1; t < TrickLevels.Length; t++)
            {
                if (TrickLevels[t] > before && TrickLevels[t] <= after) learned = "LEARNED " + TrickNames[t] + "!";
            }
            GillaToast.Show(1, Pets[kind].name + " IS LEVEL " + after + "!", learned.Length > 0 ? learned : "IT GREW A LITTLE", false);
            DoTrick(after >= MaxLevel ? Trick.Sparkle : Trick.Hop);
        }
    }

    // GillaAchievements.Quest, for whatever you did: your pet joins in.
    public static void QuestDone(GillaQuests.Stat what)
    {
        int kind = Out;
        if (kind <= 0) return;
        Trick t = TrickFor(what, LevelOf(kind));
        if (t != Trick.None) DoTrick(t);
    }

    // The PETS page's OPTION 2: the best trick it knows, a different one each time.
    private static int asked;

    public static string AskTrick()
    {
        int kind = Out;
        if (kind <= 0) return "PUT A PET OUT FIRST";
        int level = LevelOf(kind);
        if (!Knows(level, Trick.Hop)) return Pets[kind].name + " LEARNS ITS FIRST TRICK AT LEVEL 2";
        int known = 0;
        for (int t = 1; t < TrickLevels.Length; t++) if (Knows(level, (Trick)t)) known++;
        asked = asked % known + 1;
        DoTrick((Trick)asked);
        return Pets[kind].name + ": " + TrickNames[asked] + "!";
    }

    private static void DoTrick(Trick t)
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null && t != Trick.None) me.DoPetTrick((byte)t);
    }

    // How far through a trick (0-1) is done, and how long each takes.
    public static float TrickSeconds(Trick t)
    {
        return t == Trick.Dance ? 2f : t == Trick.Sparkle ? 1.2f : 0.8f;
    }

    // ---- Where a pet wants to be (static and pure, so they can be tested) ----

    // Beside the ape's head: to its right and a little behind, up at the shoulder for a flier.
    public static Vector3 Spot(Vector3 head, Vector3 facing, float size, bool flies)
    {
        facing.y = 0f;
        if (facing.sqrMagnitude < 1e-6f) facing = Vector3.forward;
        facing.Normalize();
        Vector3 right = new Vector3(facing.z, 0f, -facing.x);
        Vector3 at = head + (right * 0.4f - facing * 0.2f) * size;
        at.y += (flies ? 0.05f : -0.5f) * size;
        return at;
    }

    // A walker's hop: how high off the ground it is, given how fast it's going and the time.
    public static float Hop(float speed, float time)
    {
        float amount = Mathf.Clamp01(speed / 1.5f);
        return Mathf.Abs(Mathf.Sin(time * 9f)) * 0.08f * amount;
    }

    // ---- Every frame ----

    private class Body
    {
        public int kind;
        public GameObject root;
        public Transform look;
        public Transform[] spin = new Transform[0];   // wings / rotors
        public Vector3 vel;
        public float happyUntil;
        public float speed;
        public byte trickSeen;      // the last PetTrick this pet's ape had
        public Trick trick;
        public float trickAt;
        public float sparkleAt;
    }

    private static GillaPets here;
    private readonly Dictionary<NetworkApe, Body> bodies = new Dictionary<NetworkApe, Body>();
    private readonly List<NetworkApe> gone = new List<NetworkApe>();
    private float pettedAt;
    private float outFor;
    private float petXpAt = -100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null)
        {
            return;
        }
        GameObject go = new GameObject("GillaPets");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaPets>();
    }

    private void Update()
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null)
        {
            int outNow = MonsterPlayer.IsMonster ? 0 : Out;
            me.SetPet((byte)outNow);
            me.SetPetLevel((byte)(outNow > 0 ? LevelOf(outNow) : 0));
            // XP for time out with you, in a room
            if (outNow > 0)
            {
                outFor += Time.deltaTime;
                if (outFor >= XpEvery)
                {
                    outFor -= XpEvery;
                    GainXp(outNow, 1);
                }
            }
        }
        gone.Clear();
        foreach (KeyValuePair<NetworkApe, Body> kv in bodies)
        {
            if (kv.Key == null || kv.Key.PetKind != kv.Value.kind || kv.Key.head == null)
            {
                gone.Add(kv.Key);
            }
        }
        for (int i = 0; i < gone.Count; i++)
        {
            Body b = bodies[gone[i]];
            if (b.root != null) Destroy(b.root);
            bodies.Remove(gone[i]);
        }
        float dt = Time.deltaTime;
        for (int i = 0; i < NetworkApe.All.Count; i++)
        {
            NetworkApe ape = NetworkApe.All[i];
            if (ape == null || ape.head == null)
            {
                continue;
            }
            int kind = ape.PetKind;
            if (kind <= 0 || kind >= Pets.Length)
            {
                continue;
            }
            Body b;
            if (!bodies.TryGetValue(ape, out b))
            {
                b = Build(kind);
                b.root.transform.position = Spot(ape.head.position, ape.head.forward, Mathf.Max(ape.SizeNow, 0.1f), Pets[kind].flies);
                b.trickSeen = ape.PetTrick;     // not a trick it did before we saw it
                bodies[ape] = b;
            }
            if (ape.PetTrick != b.trickSeen)
            {
                b.trickSeen = ape.PetTrick;
                b.trick = (Trick)(ape.PetTrick & 0xF);
                b.trickAt = Time.time;
                if (b.trick == Trick.Sparkle) ModMenu.Burst(b.root.transform.position + Vector3.up * 0.1f, 14, 0.8f, 0.02f, 0.9f, -0.1f);
            }
            Follow(ape, b, dt);
            Petting(me, ape, b);
        }
    }

    private void Follow(NetworkApe ape, Body b, float dt)
    {
        float size = Mathf.Max(ape.SizeNow, 0.1f);
        Pet p = Pets[b.kind];
        float t = Time.time + ape.GetInstanceID() * 0.37f;
        Vector3 want = Spot(ape.head.position, ape.head.forward, size, p.flies);
        if (b.kind == 6)
        {
            // the glowbug circles your head
            want = ape.head.position + new Vector3(Mathf.Cos(t * 1.6f), 0.12f + Mathf.Sin(t * 2.3f) * 0.05f, Mathf.Sin(t * 1.6f)) * (0.35f * size);
        }
        else if (p.flies)
        {
            want.y += Mathf.Sin(t * 2f) * 0.04f * size;
        }
        else
        {
            RaycastHit hit;
            if (Physics.Raycast(want + Vector3.up * 0.5f * size, Vector3.down, out hit, 3f * size, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<NetworkApe>() == null)
            {
                want = hit.point + Vector3.up * (0.08f * size + Hop(b.speed, t));
            }
        }
        Transform tr = b.root.transform;
        if ((tr.position - want).sqrMagnitude > 64f * size * size)
        {
            tr.position = want;      // left far behind (a teleport, a respawn): catch up at once
            b.vel = Vector3.zero;
        }
        tr.position = Vector3.SmoothDamp(tr.position, want, ref b.vel, p.flies ? 0.25f : 0.18f, 12f * size, dt);
        b.speed = b.vel.magnitude;
        int level = Mathf.Clamp(ape.PetLevel, 1, MaxLevel);
        tr.localScale = Vector3.one * size * (1f + 0.03f * (level - 1));
        // a level 10 pet sparkles now and then
        if (level >= MaxLevel && Time.time - b.sparkleAt > 1.5f)
        {
            b.sparkleAt = Time.time;
            ModMenu.Burst(tr.position + Vector3.up * 0.08f * size, 2, 0.25f, 0.012f, 0.6f, -0.05f);
        }
        Vector3 face = b.vel;
        face.y = 0f;
        if (face.sqrMagnitude < 0.01f)
        {
            face = ape.head.position - tr.position;
            face.y = 0f;
        }
        if (face.sqrMagnitude > 1e-6f)
        {
            tr.rotation = Quaternion.Slerp(tr.rotation, Quaternion.LookRotation(face.normalized, Vector3.up), 1f - Mathf.Exp(-dt * 8f));
        }
        // its own little moves
        float happy = Time.time < b.happyUntil ? 1f : 0f;
        if (b.look != null)
        {
            if (b.kind == 1)
            {
                float squash = 1f + Mathf.Sin(t * 9f) * 0.1f * Mathf.Clamp01(b.speed);
                b.look.localScale = new Vector3(0.18f / Mathf.Sqrt(squash), 0.13f * squash, 0.18f / Mathf.Sqrt(squash));
            }
            b.look.localRotation = Quaternion.Euler(0f, happy * Time.time * 720f, b.kind == 4 ? Mathf.Sin(t * 1.5f) * 8f : 0f);
            Vector3 lift;
            Quaternion turn;
            TrickPose(b.trick, (Time.time - b.trickAt) / TrickSeconds(b.trick), out lift, out turn);
            b.look.localRotation = turn * b.look.localRotation;
            b.look.localPosition = lift;
        }
        for (int i = 0; i < b.spin.Length; i++)
        {
            Transform s = b.spin[i];
            if (b.kind == 2 || b.kind == 6)
            {
                float flap = Mathf.Sin(t * (b.kind == 6 ? 40f : 14f)) * 40f;
                s.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? flap : -flap);
            }
            else if (b.kind == 3)
            {
                s.localRotation = Quaternion.Euler(0f, Time.time * 1500f, 0f);
            }
        }
    }

    // Where a trick has the pet's look, p of the way through it (outside 0-1: none).
    public static void TrickPose(Trick t, float p, out Vector3 lift, out Quaternion turn)
    {
        lift = Vector3.zero;
        turn = Quaternion.identity;
        if (t == Trick.None || p < 0f || p >= 1f) return;
        float arc = Mathf.Sin(p * Mathf.PI);
        switch (t)
        {
            case Trick.Hop:
                lift = new Vector3(0f, arc * 0.25f, 0f);
                break;
            case Trick.Spin:
                turn = Quaternion.Euler(0f, p * 720f, 0f);
                lift = new Vector3(0f, arc * 0.05f, 0f);
                break;
            case Trick.Flip:
                turn = Quaternion.Euler(-p * 360f, 0f, 0f);
                lift = new Vector3(0f, arc * 0.2f, 0f);
                break;
            case Trick.Dance:
                turn = Quaternion.Euler(0f, Mathf.Sin(p * Mathf.PI * 8f) * 35f, Mathf.Sin(p * Mathf.PI * 4f) * 15f);
                lift = new Vector3(0f, Mathf.Abs(Mathf.Sin(p * Mathf.PI * 8f)) * 0.06f, 0f);
                break;
            case Trick.Sparkle:
                turn = Quaternion.Euler(0f, p * 360f, 0f);
                lift = new Vector3(0f, arc * 0.15f, 0f);
                break;
        }
    }

    // A local hand on any pet makes it happy (only you see this one); yours gains XP for it.
    private void Petting(NetworkApe me, NetworkApe owner, Body b)
    {
        if (me == null || b.root == null || Time.time - pettedAt < 0.8f)
        {
            return;
        }
        float reach = 0.13f * Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        Vector3 at = b.root.transform.position;
        for (int h = 0; h < 2; h++)
        {
            Transform hand = h == 0 ? me.leftHand : me.rightHand;
            if (hand != null && (hand.position - at).sqrMagnitude <= reach * reach)
            {
                pettedAt = Time.time;
                b.happyUntil = Time.time + 0.5f;
                if (owner == me && Time.time - petXpAt >= PetXpEvery)
                {
                    petXpAt = Time.time;
                    GainXp(b.kind, PetXp);
                }
                ModMenu.Burst(at + Vector3.up * 0.1f, 6, 0.5f, 0.02f, 0.7f, -0.2f);
                UnityEngine.XR.InputDevice d = InputDevices.GetDeviceAtXRNode(h == 0 ? XRNode.LeftHand : XRNode.RightHand);
                if (d.isValid) d.SendHapticImpulse(0, 0.35f, 0.08f);
                return;
            }
        }
    }

    // ---- Building one ----

    private Body Build(int kind)
    {
        Body b = new Body { kind = kind };
        b.root = new GameObject("Pet " + Pets[kind].name);
        b.root.transform.SetParent(transform, false);
        GameObject lookGo = new GameObject("Look");
        lookGo.transform.SetParent(b.root.transform, false);
        b.look = lookGo.transform;
        Transform l = b.look;
        Color c = Pets[kind].body;
        Color eye = new Color(0.05f, 0.05f, 0.05f);
        List<Transform> spin = new List<Transform>();
        switch (kind)
        {
            case 1: // SLIME: a squashy ball
                Part(PrimitiveType.Sphere, l, c, Vector3.zero, new Vector3(1f, 1f, 1f));
                Eyes(l, eye, 0.2f, 0.35f, 0.42f, 0.14f);
                b.look.localScale = new Vector3(0.18f, 0.13f, 0.18f);
                break;
            case 2: // BAT: a dark ball with flapping wings and big ears
                b.look.localScale = Vector3.one * 0.12f;
                Part(PrimitiveType.Sphere, l, c, Vector3.zero, Vector3.one);
                spin.Add(Wing(l, c, -1f));
                spin.Add(Wing(l, c, 1f));
                Part(PrimitiveType.Cube, l, c, new Vector3(-0.25f, 0.5f, 0f), new Vector3(0.18f, 0.35f, 0.08f));
                Part(PrimitiveType.Cube, l, c, new Vector3(0.25f, 0.5f, 0f), new Vector3(0.18f, 0.35f, 0.08f));
                Eyes(l, new Color(1f, 0.25f, 0.2f), 0.18f, 0.12f, 0.45f, 0.16f);
                break;
            case 3: // DRONE: a box with four spinning rotors and a red eye
                b.look.localScale = Vector3.one * 0.14f;
                Part(PrimitiveType.Cube, l, c, Vector3.zero, new Vector3(1f, 0.35f, 1f));
                for (int i = 0; i < 4; i++)
                {
                    float x = (i & 1) == 0 ? -0.6f : 0.6f;
                    float z = (i & 2) == 0 ? -0.6f : 0.6f;
                    GameObject hub = new GameObject("Rotor");
                    hub.transform.SetParent(l, false);
                    hub.transform.localPosition = new Vector3(x, 0.25f, z);
                    Part(PrimitiveType.Cube, hub.transform, new Color(0.15f, 0.15f, 0.15f), Vector3.zero, new Vector3(0.7f, 0.04f, 0.08f));
                    spin.Add(hub.transform);
                }
                Part(PrimitiveType.Sphere, l, new Color(1f, 0.1f, 0.1f), new Vector3(0f, 0f, 0.5f), Vector3.one * 0.22f);
                break;
            case 4: // GHOST: a pale capsule with dark eyes
                b.look.localScale = Vector3.one * 0.14f;
                Part(PrimitiveType.Capsule, l, c, Vector3.zero, new Vector3(1f, 0.8f, 1f));
                Eyes(l, eye, 0.22f, 0.3f, 0.45f, 0.2f);
                Part(PrimitiveType.Sphere, l, eye, new Vector3(0f, 0f, 0.47f), new Vector3(0.18f, 0.22f, 0.1f));
                break;
            case 5: // ROCKY: a lumpy stone with eyes
                b.look.localScale = Vector3.one * 0.16f;
                Part(PrimitiveType.Cube, l, c, Vector3.zero, new Vector3(1f, 0.8f, 0.9f)).transform.localRotation = Quaternion.Euler(8f, 20f, 5f);
                Part(PrimitiveType.Cube, l, c * 0.9f, new Vector3(0.2f, 0.35f, -0.1f), new Vector3(0.5f, 0.4f, 0.5f)).transform.localRotation = Quaternion.Euler(30f, 10f, 15f);
                Eyes(l, new Color(0.4f, 1f, 1f), 0.2f, 0.15f, 0.5f, 0.15f);
                break;
            case 6: // GLOWBUG: a little bright bug with buzzing wings
                b.look.localScale = Vector3.one * 0.06f;
                Part(PrimitiveType.Sphere, l, c, Vector3.zero, new Vector3(1f, 0.9f, 1.3f));
                spin.Add(Wing(l, new Color(1f, 1f, 1f), -1f));
                spin.Add(Wing(l, new Color(1f, 1f, 1f), 1f));
                Eyes(l, eye, 0.2f, 0.15f, 0.55f, 0.2f);
                break;
        }
        b.spin = spin.ToArray();
        return b;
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

    private static void Eyes(Transform under, Color c, float apart, float up, float forward, float size)
    {
        Part(PrimitiveType.Sphere, under, c, new Vector3(-apart, up, forward), Vector3.one * size);
        Part(PrimitiveType.Sphere, under, c, new Vector3(apart, up, forward), Vector3.one * size);
    }

    // A wing on a hinge at the body's side (side -1 left, 1 right): the hinge is what flaps.
    private static Transform Wing(Transform under, Color c, float side)
    {
        GameObject hinge = new GameObject("Wing");
        hinge.transform.SetParent(under, false);
        hinge.transform.localPosition = new Vector3(0.4f * side, 0.1f, 0f);
        Part(PrimitiveType.Cube, hinge.transform, c, new Vector3(0.55f * side, 0f, 0f), new Vector3(1.1f, 0.05f, 0.6f));
        return hinge.transform;
    }
}

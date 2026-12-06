// Redux addition: fishing. Click the right stick (G on PC) to take out a rod; it's held in your right hand
// and everyone sees it (NetworkApe.Fishing.cs). Hold the right trigger, swing and let go to cast (C on PC);
// the bobber flies, and if it comes down in the cave's water (GillaCaveWater) it floats there. After a
// while it dips and the controller buzzes: yank the rod (or pull the trigger; C on PC) within the bite to
// hook what's on the line, and it reels in. Too soon and you reel in nothing; too late and it gets away.
// A catch pays bolts (Coins.AddBolts), bigger ones more, and everyone sees it held up over you.
// The rod isn't offered in the Sandbox (its tablet has the right stick's click), in GUN PVP (the trigger
// fires the gun there) or as a monster.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;

public class GillaFishing : MonoBehaviour
{
    // ---- What bites ----

    public struct Catch
    {
        public string name;
        public int bolts;        // at middling size
        public int weight;       // how often, against the others
        public Color colour;
        public int smallest;     // centimetres
        public int biggest;
        public bool junk;
    }

    public static readonly Catch[] Catches =
    {
        new Catch { name = "OLD BOOT", bolts = 1, weight = 14, colour = new Color(0.32f, 0.22f, 0.14f), smallest = 20, biggest = 30, junk = true },
        new Catch { name = "TIN CAN", bolts = 2, weight = 10, colour = new Color(0.62f, 0.64f, 0.66f), smallest = 8, biggest = 12, junk = true },
        new Catch { name = "MINNOW", bolts = 6, weight = 26, colour = new Color(0.55f, 0.7f, 0.75f), smallest = 4, biggest = 9, junk = false },
        new Catch { name = "CAVE PERCH", bolts = 14, weight = 20, colour = new Color(0.48f, 0.56f, 0.3f), smallest = 12, biggest = 30, junk = false },
        new Catch { name = "GLOWFISH", bolts = 30, weight = 14, colour = new Color(0.3f, 1f, 0.85f), smallest = 10, biggest = 25, junk = false },
        new Catch { name = "BLIND EEL", bolts = 60, weight = 9, colour = new Color(0.82f, 0.78f, 0.86f), smallest = 40, biggest = 110, junk = false },
        new Catch { name = "CRYSTAL CARP", bolts = 150, weight = 5, colour = new Color(0.66f, 0.34f, 1f), smallest = 30, biggest = 70, junk = false },
        new Catch { name = "GOLDEN GILLAFISH", bolts = 500, weight = 2, colour = new Color(1f, 0.72f, 0.05f), smallest = 25, biggest = 60, junk = false },
    };

    // Which catch a roll (0 to 1) lands on, by the weights.
    public static int Roll(float r)
    {
        int sum = 0;
        for (int i = 0; i < Catches.Length; i++) sum += Catches[i].weight;
        float at = Mathf.Clamp01(r) * sum;
        for (int i = 0; i < Catches.Length; i++)
        {
            at -= Catches[i].weight;
            if (at < 0f) return i;
        }
        return Catches.Length - 1;
    }

    // A catch's size in centimetres for a roll (0 to 1) between its smallest and biggest.
    public static int SizeOf(int kind, float r)
    {
        Catch c = Catches[Mathf.Clamp(kind, 0, Catches.Length - 1)];
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(c.smallest, c.biggest, Mathf.Clamp01(r))), 1, 255);
    }

    // What it's worth: its bolts, from three quarters (the smallest) to one and a half times (the biggest).
    public static int BoltsFor(int kind, int size)
    {
        Catch c = Catches[Mathf.Clamp(kind, 0, Catches.Length - 1)];
        float t = c.biggest > c.smallest ? Mathf.InverseLerp(c.smallest, c.biggest, size) : 0.5f;
        return Mathf.Max(1, Mathf.RoundToInt(c.bolts * Mathf.Lerp(0.75f, 1.5f, t)));
    }

    // How long the bobber floats before a bite: shorter in the rain (GillaWeather), and a bit at random.
    public static float WaitFor(float r, bool raining)
    {
        float wait = Mathf.Lerp(4f, 15f, Mathf.Clamp01(r));
        return raining ? wait * 0.7f : wait;
    }

    // Whether a swing of the rod's tip this fast counts as a yank (a hook, or a reel in).
    public static bool Yanked(float tipSpeed, float size)
    {
        return tipSpeed >= YankSpeed * Mathf.Max(size, 0.1f);
    }

    // ---- Tuning ----

    private const float RodLength = 1.3f;
    private const float Gravity = -9.81f;
    private const float FastestCast = 14f;
    private const float SlowestCast = 1.6f;      // a release slower than this doesn't cast
    private const float YankSpeed = 2.4f;
    private const float BiteLasts = 1.1f;
    private const float ReelTakes = 0.7f;
    private const float FurthestLine = 30f;
    private const float LongestFlight = 4f;
    private const float ShowCatchFor = 2.5f;
    private const float BobberSize = 0.05f;

    private enum State
    {
        Away,
        Held,
        Flying,
        Floating,
        Biting,
        Reeling
    }

    // ---- What's going on ----

    private static GillaFishing here;
    private State state;
    private Vector3 bob;
    private Vector3 vel;
    private float flewAt;
    private float biteAt;
    private float biteEnds;
    private float waterTop;
    private float reelAt;
    private Vector3 reelFrom;
    private int hooked = -1;
    private int hookedSize;
    private bool landedOff;     // came down on ground, not water
    private Vector3 lastTip;
    private Vector3 tipVel;
    private bool trigWas;
    private bool held;
    private bool clickWas;
    private float nextBuzz;

    // Everyone's rod, line and bobber (yours too).
    private readonly Dictionary<NetworkApe, Rig> rigs = new Dictionary<NetworkApe, Rig>();
    private readonly List<NetworkApe> gone = new List<NetworkApe>();
    private static AudioClip plop;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
        plop = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null)
        {
            return;
        }
        GameObject go = new GameObject("GillaFishing");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaFishing>();
    }

    public static bool RodOut
    {
        get { return here != null && here.state != State.Away; }
    }

    // ---- Every frame ----

    private void Update()
    {
        NetworkApe me = NetworkApe.Local;
        bool can = me != null && me.rightHand != null && me.head != null && !MonsterPlayer.IsMonster && !GillaSandbox.InSandboxRoom && !GillaFreecam.On && !GillaGunPvp.InPvp;
        bool toggle = Toggled();
        if (!can)
        {
            if (state != State.Away) PutAway(me);
        }
        else
        {
            if (toggle)
            {
                if (state == State.Away) TakeOut();
                else PutAway(me);
            }
            if (state != State.Away)
            {
                Fish(me);
            }
        }
        DrawRigs();
    }

    // The right stick's click (outside the Sandbox), or G on PC.
    private bool Toggled()
    {
        if (!XRSettings.isDeviceActive)
        {
            Keyboard k = Keyboard.current;
            return k != null && k.gKey.wasPressedThisFrame;
        }
        bool click = GillaSticks.Click(XRNode.RightHand);
        bool down = click && !clickWas;
        clickWas = click;
        return down;
    }

    private void TakeOut()
    {
        state = State.Held;
        hooked = -1;
        NetworkApe me = NetworkApe.Local;
        if (me != null)
        {
            lastTip = Tip(me);
            bob = lastTip;
        }
        tipVel = Vector3.zero;
        Buzz(0.3f, 0.05f);
    }

    private void PutAway(NetworkApe me)
    {
        state = State.Away;
        hooked = -1;
        if (me != null) me.SetRod(NetworkApe.RodAway, Vector3.zero);
    }

    private static float Size
    {
        get { return Mathf.Max(MonsterPlayer.ApeSize, 0.1f); }
    }

    // The rod runs out of the hand away from the head, tipped up: it doesn't need to know how the hand turns.
    private static Vector3 RodWay(NetworkApe ape)
    {
        Vector3 out_ = ape.rightHand.position - ape.head.position;
        out_.y = 0f;
        if (out_.sqrMagnitude < 1e-4f) out_ = ape.head.forward;
        out_.y = 0f;
        if (out_.sqrMagnitude < 1e-4f) out_ = Vector3.forward;
        return (out_.normalized + Vector3.up * 0.75f).normalized;
    }

    private static float SizeOf(NetworkApe ape)
    {
        return ape.IsLocal ? Size : Mathf.Max(ape.SizeNow, 0.1f);
    }

    private static Vector3 Tip(NetworkApe ape)
    {
        return ape.rightHand.position + RodWay(ape) * (RodLength * SizeOf(ape));
    }

    private void Fish(NetworkApe me)
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        float now = Time.time;
        Vector3 tip = Tip(me);
        tipVel = Vector3.Lerp(tipVel, (tip - lastTip) / dt, 0.5f);
        lastTip = tip;
        bool vr = XRSettings.isDeviceActive;
        bool trig = vr ? GillaSticks.Trigger(XRNode.RightHand) > 0.6f : false;
        bool trigDown = trig && !trigWas;
        bool trigUp = !trig && trigWas;
        trigWas = trig;
        Keyboard k = Keyboard.current;
        bool key = !vr && k != null && k.cKey.wasPressedThisFrame;
        bool yank = Yanked(tipVel.magnitude, Size) || trigDown || key;

        switch (state)
        {
            case State.Held:
                bob = tip;
                if (vr && trig) held = true;
                if (vr && trigUp && held)
                {
                    held = false;
                    if (tipVel.magnitude >= SlowestCast * Size) Cast(tip, tipVel * 1.25f);
                }
                else if (key)
                {
                    Camera cam = Camera.main;
                    Vector3 fwd = cam != null ? cam.transform.forward : me.head.forward;
                    Cast(tip, (fwd * 7f + Vector3.up * 3f) * Size);
                }
                break;

            case State.Flying:
                Fly(dt, now);
                break;

            case State.Floating:
                bob.y = waterTop + Mathf.Sin(now * 2.2f) * 0.008f;
                if (landedOff)
                {
                    if (now - flewAt > 0.8f) ReelIn(-1);
                }
                else if (now >= biteAt)
                {
                    state = State.Biting;
                    biteEnds = now + BiteLasts;
                    hooked = Roll(Random.value);
                    hookedSize = SizeOf(hooked, Random.value * Random.value);   // big ones are rarer
                    nextBuzz = 0f;
                }
                else if (yank && now - flewAt > 0.5f)
                {
                    hooked = -1;
                    ReelIn(-1);     // too soon
                }
                if ((bob - tip).sqrMagnitude > FurthestLine * FurthestLine) ReelIn(-1);
                break;

            case State.Biting:
                bob.y = waterTop - 0.05f * Size + Mathf.Sin(now * 30f) * 0.01f;
                if (now >= nextBuzz)
                {
                    nextBuzz = now + 0.18f;
                    Buzz(0.7f, 0.06f);
                }
                if (yank)
                {
                    Buzz(1f, 0.15f);
                    ReelIn(hooked);
                }
                else if (now >= biteEnds)
                {
                    hooked = -1;
                    state = State.Floating;
                    biteAt = now + WaitFor(Random.value, Raining());
                    GillaToast.Show(1, "IT GOT AWAY", "YANK THE ROD WHEN IT BITES", false);
                }
                break;

            case State.Reeling:
                float t = Mathf.Clamp01((now - reelAt) / ReelTakes);
                Vector3 mid = Vector3.Lerp(reelFrom, tip, 0.5f) + Vector3.up * (0.6f * Size);
                bob = Vector3.Lerp(Vector3.Lerp(reelFrom, mid, t), Vector3.Lerp(mid, tip, t), t);
                if (t >= 1f) Landed(me);
                break;
        }

        byte net = state == State.Held ? NetworkApe.RodHeld : state == State.Reeling ? NetworkApe.RodReeling : NetworkApe.RodCast;
        me.SetRod(net, bob);
    }

    private void Cast(Vector3 from, Vector3 v)
    {
        if (v.magnitude > FastestCast) v = v.normalized * FastestCast;
        bob = from;
        vel = v;
        flewAt = Time.time;
        landedOff = false;
        state = State.Flying;
        Buzz(0.4f, 0.05f);
    }

    private void Fly(float dt, float now)
    {
        Vector3 was = bob;
        vel += Vector3.up * Gravity * dt;
        vel *= 1f - 0.15f * dt;
        bob += vel * dt;
        float top;
        if (GillaCaveWater.Wet(bob, 2f, out top) && bob.y <= top + 0.01f)
        {
            bob.y = top;
            waterTop = top;
            state = State.Floating;
            landedOff = false;
            flewAt = now;
            biteAt = now + WaitFor(Random.value, Raining());
            NetworkApe me = NetworkApe.Local;
            if (me != null && me.Object != null && me.Object.IsValid) me.RPC_BobberSplash(bob);
            else Splashed(bob);
            return;
        }
        Vector3 step = bob - was;
        RaycastHit hit;
        if (now - flewAt > 0.1f && step.sqrMagnitude > 1e-8f && Physics.Raycast(was, step.normalized, out hit, step.magnitude + BobberSize, ~0, QueryTriggerInteraction.Ignore) && !Ours(hit.collider))
        {
            bob = hit.point + hit.normal * BobberSize;
            waterTop = bob.y;
            state = State.Floating;
            landedOff = true;       // no water there: it lies a moment and comes back
            flewAt = now;
            return;
        }
        NetworkApe ape = NetworkApe.Local;
        bool tooFar = ape != null && (bob - Tip(ape)).sqrMagnitude > FurthestLine * FurthestLine;
        if (now - flewAt > LongestFlight || tooFar)
        {
            ReelIn(-1);
        }
    }

    // A collider that's an ape (or a part of one): the line passes through.
    private static bool Ours(Collider c)
    {
        return c != null && (c.GetComponentInParent<NetworkApe>() != null || c.GetComponentInParent<GorillaLocomotion.Player>() != null);
    }

    private void ReelIn(int catchKind)
    {
        hooked = catchKind;
        reelFrom = bob;
        reelAt = Time.time;
        state = State.Reeling;
    }

    private void Landed(NetworkApe me)
    {
        state = State.Held;
        held = false;
        if (hooked < 0)
        {
            return;
        }
        int kind = hooked;
        int size = hookedSize;
        hooked = -1;
        int bolts = BoltsFor(kind, size);
        Coins.AddBolts(bolts);
        Catch c = Catches[kind];
        GillaAchievements.Report(GillaAchievements.Stat.FishCaught);   // Redux: achievements
        if (c.name == "GOLDEN GILLAFISH") GillaAchievements.Report(GillaAchievements.Stat.GoldenFish);
        GillaToast.Show(1, c.name + "!", size + " CM  +" + bolts.ToString("N0") + " BOLTS", false);
        if (me.Object != null && me.Object.IsValid) me.RPC_FishCaught((byte)kind, (byte)size);
        else Caught(me, (byte)kind, (byte)size);
    }

    private static bool Raining()
    {
        GillaWeather.Kind w = GillaWeather.Current;
        return w == GillaWeather.Kind.Rain || w == GillaWeather.Kind.Storm;
    }

    private static void Buzz(float amp, float secs)
    {
        UnityEngine.XR.InputDevice d = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (d.isValid) d.SendHapticImpulse(0, amp, secs);
    }

    // ---- What everyone sees (from the RPCs) ----

    public static void Caught(NetworkApe ape, byte kind, byte size)
    {
        if (here == null || ape == null || kind >= Catches.Length)
        {
            return;
        }
        Rig r = here.RigOf(ape);
        r.showKind = kind;
        r.showSize = size;
        r.showUntil = Time.time + ShowCatchFor;
        if (ape.head != null)
        {
            ModMenu.Burst(ape.head.position + Vector3.up * 0.3f, 10, 0.8f, 0.025f, 0.8f, 0.4f);
            if (!ape.IsLocal && Catches[kind].bolts >= 60)
            {
                GillaToast.Show(1, ape.PlayerName + " CAUGHT", "A " + Catches[kind].name + " (" + size + " CM)", false);
            }
        }
    }

    public static void Splashed(Vector3 at)
    {
        ModMenu.Burst(at, 12, 1.4f, 0.03f, 0.6f, 1.2f);
        if (plop == null) plop = MakePlop();
        AudioSource.PlayClipAtPoint(plop, at, 0.6f);
    }

    // A short falling "bloop".
    private static AudioClip MakePlop()
    {
        const int rate = 22050;
        int n = rate / 4;
        float[] data = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float f = Mathf.Lerp(900f, 260f, Mathf.Min(t / 0.12f, 1f));
            phase += f / rate * Mathf.PI * 2f;
            data[i] = Mathf.Sin(phase) * Mathf.Exp(-t * 18f) * 0.8f;
        }
        AudioClip c = AudioClip.Create("Fishing Plop", n, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    // ---- Drawing everyone's rods ----

    private class Rig
    {
        public GameObject root;
        public Transform rod;
        public Transform bobber;
        public Transform fish;
        public Renderer fishLook;
        public LineRenderer line;
        public Vector3 shownBob;
        public int showKind = -1;
        public int showSize;
        public float showUntil;
    }

    private Rig RigOf(NetworkApe ape)
    {
        Rig r;
        if (rigs.TryGetValue(ape, out r) && r.root != null)
        {
            return r;
        }
        r = new Rig();
        r.root = new GameObject("Fishing Rod");
        r.root.transform.SetParent(transform, false);
        r.rod = Part(PrimitiveType.Cylinder, r.root.transform, new Color(0.42f, 0.27f, 0.12f)).transform;
        r.bobber = Part(PrimitiveType.Sphere, r.root.transform, new Color(0.9f, 0.12f, 0.1f)).transform;
        GameObject fish = Part(PrimitiveType.Capsule, r.root.transform, Color.white);
        r.fish = fish.transform;
        r.fishLook = fish.GetComponent<Renderer>();
        GameObject l = new GameObject("Line");
        l.transform.SetParent(r.root.transform, false);
        r.line = l.AddComponent<LineRenderer>();
        r.line.positionCount = 2;
        r.line.useWorldSpace = true;
        r.line.shadowCastingMode = ShadowCastingMode.Off;
        r.line.receiveShadows = false;
        r.line.sharedMaterial = r.rod.GetComponent<Renderer>().sharedMaterial;
        Tint(r.line, new Color(0.9f, 0.9f, 0.9f));
        rigs[ape] = r;
        return r;
    }

    private static GameObject Part(PrimitiveType type, Transform under, Color c)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(under, false);
        Renderer rend = go.GetComponent<Renderer>();
        rend.shadowCastingMode = ShadowCastingMode.Off;
        Tint(rend, c);
        return go;
    }

    private static MaterialPropertyBlock block;

    public static void Tint(Renderer r, Color c)
    {
        if (block == null) block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetColor("_BaseColor", c);
        block.SetColor("_Color", c);
        r.SetPropertyBlock(block);
    }

    private void DrawRigs()
    {
        gone.Clear();
        foreach (KeyValuePair<NetworkApe, Rig> kv in rigs)
        {
            if (kv.Key == null || kv.Key.RodState == NetworkApe.RodAway && !(kv.Key.IsLocal && state != State.Away))
            {
                gone.Add(kv.Key);
            }
        }
        for (int i = 0; i < gone.Count; i++)
        {
            Rig r = rigs[gone[i]];
            if (r.root != null) Destroy(r.root);
            rigs.Remove(gone[i]);
        }
        for (int i = 0; i < NetworkApe.All.Count; i++)
        {
            NetworkApe ape = NetworkApe.All[i];
            if (ape == null || ape.rightHand == null || ape.head == null)
            {
                continue;
            }
            bool mine = ape.IsLocal;
            byte st = mine ? (state == State.Away ? NetworkApe.RodAway : NetworkApe.RodHeld) : ape.RodState;
            if (st == NetworkApe.RodAway)
            {
                continue;
            }
            Rig r = RigOf(ape);
            float size = SizeOf(ape);
            Vector3 hand = ape.rightHand.position;
            Vector3 tip = Tip(ape);
            r.rod.position = (hand + tip) * 0.5f;
            r.rod.rotation = Quaternion.FromToRotation(Vector3.up, tip - hand);
            r.rod.localScale = new Vector3(0.018f * size, RodLength * size * 0.5f, 0.018f * size);
            Vector3 b;
            if (mine)
            {
                b = state == State.Held ? tip + Vector3.down * (0.25f * size) : bob;
            }
            else
            {
                Vector3 want = ape.RodState == NetworkApe.RodHeld ? tip + Vector3.down * (0.25f * size) : ape.Bobber;
                r.shownBob = (r.shownBob - want).sqrMagnitude > 25f ? want : Vector3.Lerp(r.shownBob, want, 1f - Mathf.Exp(-Time.deltaTime * 15f));
                b = r.shownBob;
            }
            r.bobber.position = b;
            r.bobber.localScale = Vector3.one * (BobberSize * size);
            r.line.startWidth = 0.004f * size;
            r.line.endWidth = 0.004f * size;
            r.line.SetPosition(0, tip);
            r.line.SetPosition(1, b);
            bool showing = r.showKind >= 0 && Time.time < r.showUntil;
            bool reelingOne = mine && state == State.Reeling && hooked >= 0;
            r.fish.gameObject.SetActive(showing || reelingOne);
            if (showing || reelingOne)
            {
                int kind = reelingOne ? hooked : r.showKind;
                int cm = reelingOne ? hookedSize : r.showSize;
                float len = Mathf.Clamp(cm / 100f, 0.06f, 0.6f) * size;
                Catch c = Catches[kind];
                r.fish.localScale = new Vector3(len * 0.35f, len * 0.5f, len * (c.junk ? 0.35f : 0.18f));
                r.fish.position = showing ? ape.head.position + Vector3.up * (0.35f * size + len * 0.5f) : b + Vector3.down * (len * 0.5f);
                r.fish.rotation = Quaternion.Euler(0f, Time.time * 90f, Mathf.Sin(Time.time * 12f) * 15f);
                Tint(r.fishLook, c.colour);
            }
        }
    }
}

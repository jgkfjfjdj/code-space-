// HOT POTATO: a lobby of its own (NetworkBootstrap.Lobby.Potato, room code "POTATO"), joined from a
// GillaModeButton whose Room is POTATO, like BE THE MONSTER's and DON'T SPLASH's.
//
// One player holds the potato. Touch another player's head or hands with either hand to pass it
// on. Its fuse is hidden (15-30 s, ticking faster in your hands near the end); whoever holds it
// when it goes off blows up and is out. The potato goes to someone new until one player is left,
// who wins; then everyone's back in.
//
// Who runs it: the room's master client is the referee (starts rounds, hands out the potato,
// calls the winner); the holder's own game runs the fuse and the passing. The state is two flags
// on each NetworkApe (NetworkApe.HotPotato.cs), so nothing is lost when the referee leaves: the
// next master client carries on. Sets itself up on NetworkBootstrap's object.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Fusion;

[DisallowMultipleComponent]
public class GillaHotPotato : MonoBehaviour
{
    public const float Grace = 0.75f;        // a new holder's moment before it can pass it on
    public const float NoPassBack = 2f;      // no passing straight back to whoever gave it you
    private const float Quiet = 2f;          // the referee waits this long after acting, for the flags to arrive

    [Tooltip("The shortest and longest a fuse can be, seconds (each potato gets one in between).")]
    public float shortestFuse = 15f;
    [Tooltip("The shortest and longest a fuse can be, seconds (each potato gets one in between).")]
    public float longestFuse = 30f;
    [Tooltip("Seconds before a new game's first potato.")]
    public float startDelay = 5f;
    [Tooltip("Seconds after a blow-up before the next potato.")]
    public float nextDelay = 3f;
    [Tooltip("Seconds the winner is shown before everyone's back in.")]
    public float overFor = 6f;
    [Tooltip("How close a hand has to come to someone's head or hands to pass it, metres.")]
    public float reach = 0.3f;
    [Tooltip("The blow-up is the dynamite's: on, it hurts whoever's near (as dynamite does); off, it's only the bang.")]
    public bool hurts = true;
    [Tooltip("Played as you pass it (one of them). Optional.")]
    public AudioClip[] passSounds;

    public enum Call { Wait, Countdown, Give, Winner, Reset }

    public struct Referee
    {
        public float nextAt;
        public float resetAt;
        public float quietUntil;
        public bool announced;

        public static Referee Fresh
        {
            get { return new Referee { nextAt = -1f, resetAt = -1f, quietUntil = -1f }; }
        }
    }

    private static GillaHotPotato here;
    private static bool hooked;
    private static GillaBlast blast;
    private Referee referee = Referee.Fresh;
    private float nextTick;
    private readonly Dictionary<NetworkApe, Transform> shown = new Dictionary<NetworkApe, Transform>();
    private readonly List<NetworkApe> gone = new List<NetworkApe>();
    private Mesh potatoMesh;
    private Material potatoMaterial;
    private MaterialPropertyBlock potatoBlock;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly Color PotatoColour = new Color(0.85f, 0.45f, 0.12f, 1f);

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        hooked = false;
        here = null;
        blast = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!hooked)
        {
            SceneManager.sceneLoaded += Loaded;
            hooked = true;
        }
        Attach();
    }

    private static void Loaded(Scene scene, LoadSceneMode mode)
    {
        Attach();
    }

    private static void Attach()
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (boot == null || boot.GetComponent<GillaHotPotato>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaHotPotato>();
        Debug.Log("[GillaHotPotato] ready: a GillaModeButton with Room POTATO joins its lobby");
    }

    private void Awake()
    {
        here = this;
    }

    private void OnDestroy()
    {
        if (here == this) here = null;
    }

    // ---- Every frame ----

    private static NetworkRunner PotatoRunner()
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (boot == null || boot.Kind != NetworkBootstrap.Lobby.Potato || boot.Joining)
        {
            return null;
        }
        NetworkRunner runner = boot.Runner;
        return runner != null && runner.IsRunning ? runner : null;
    }

    private void Update()
    {
        NetworkRunner runner = PotatoRunner();
        if (runner == null)
        {
            referee = Referee.Fresh;
            ShowPotatoes(false);
            return;
        }
        Hold();
        if (runner.IsSharedModeMasterClient)
        {
            Ref();
        }
        else
        {
            referee = Referee.Fresh;
        }
        ShowPotatoes(true);
    }

    // ---- The holder's own game: the fuse and the passing ----

    private void Hold()
    {
        NetworkApe me = NetworkApe.Local;
        if (me == null || !me.HasPotato)
        {
            return;
        }
        float left = me.PotatoLeft;
        if (left <= 0f)
        {
            me.BlowPotato();
            return;
        }
        Tick(left);
        if (!me.PotatoReady)
        {
            return;
        }
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        Transform l = boot.leftHand;
        Transform r = boot.rightHand;
        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe other = all[i];
            if (other == null || other == me || other.OutOfPotato || other.HasPotato || !me.MayPassPotatoTo(other))
            {
                continue;
            }
            if (Touches(l, other) || Touches(r, other))
            {
                me.LetGoOfPotato();
                other.RPC_TakePotato(left, me.ownerRef);
                Sfx.Play(passSounds, other.head != null ? other.head.position : other.transform.position, 0.7f, 0.95f, 1.1f);
                Buzz(0.6f, 0.08f);
                Say("PASSED IT!", "TO " + Name(other));
                return;
            }
        }
    }

    private bool Touches(Transform hand, NetworkApe other)
    {
        if (hand == null)
        {
            return false;
        }
        Vector3 p = hand.position;
        float near = reach * reach;
        return Near(p, other.head, near * 1.5f) || Near(p, other.leftHand, near) || Near(p, other.rightHand, near);
    }

    private static bool Near(Vector3 p, Transform t, float sqr)
    {
        return t != null && (t.position - p).sqrMagnitude <= sqr;
    }

    // A buzz in both hands now and then, faster as the fuse runs down (from 10 s left).
    private void Tick(float left)
    {
        if (Time.time < nextTick)
        {
            return;
        }
        float every = Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(left / 10f));
        nextTick = Time.time + every;
        Buzz(left < 3f ? 0.5f : 0.2f, 0.04f);
    }

    private static void Buzz(float amplitude, float seconds)
    {
        InputDevice l = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        InputDevice r = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (l.isValid) l.SendHapticImpulse(0, amplitude, seconds);
        if (r.isValid) r.SendHapticImpulse(0, amplitude, seconds);
    }

    // ---- The referee (the master client) ----

    private void Ref()
    {
        List<NetworkApe> all = NetworkApe.All;
        int players = 0, holders = 0, outCount = 0;
        List<NetworkApe> alive = new List<NetworkApe>();
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe ape = all[i];
            if (ape == null || ape.Object == null || !ape.Object.IsValid)
            {
                continue;
            }
            players++;
            if (ape.HasPotato) holders++;
            if (ape.OutOfPotato) outCount++;
            else alive.Add(ape);
        }
        Call call = Decide(players, holders, alive.Count, outCount, Time.time, ref referee, startDelay, nextDelay, overFor);
        NetworkApe me = NetworkApe.Local;
        switch (call)
        {
            case Call.Countdown:
                Announce(me, outCount == 0 ? "HOT POTATO!" : "NEXT POTATO", "IN " + Mathf.RoundToInt(outCount == 0 ? startDelay : nextDelay) + " SECONDS");
                break;
            case Call.Give:
                NetworkApe to = alive[Random.Range(0, alive.Count)];
                to.RPC_TakePotato(Random.Range(shortestFuse, longestFuse), PlayerRef.None);
                Announce(me, Name(to) + " HAS IT!", "DON'T GET CAUGHT HOLDING IT");
                break;
            case Call.Winner:
                Announce(me, alive.Count == 1 ? Name(alive[0]) + " WINS!" : "NOBODY WINS!", "HOT POTATO");
                break;
            case Call.Reset:
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] != null && all[i].Object != null && all[i].Object.IsValid)
                    {
                        all[i].RPC_PotatoNewGame();
                    }
                }
                break;
        }
    }

    // What the referee does next. Kept apart from the game so it can be tested on its own.
    //   holders: players holding a potato; alive: players not out; outCount: players out.
    public static Call Decide(int players, int holders, int alive, int outCount, float now, ref Referee st, float startDelay, float nextDelay, float overFor)
    {
        if (now < st.quietUntil)
        {
            return Call.Wait;
        }
        if (holders > 0)
        {
            st.nextAt = -1f;
            return Call.Wait;
        }
        if (outCount > 0 && alive <= 1)
        {
            if (!st.announced)
            {
                st.announced = true;
                st.resetAt = now + overFor;
                return Call.Winner;
            }
            if (now >= st.resetAt)
            {
                st.announced = false;
                st.nextAt = -1f;
                st.quietUntil = now + Quiet;
                return Call.Reset;
            }
            return Call.Wait;
        }
        st.announced = false;
        if (alive < 2 || players < 2)
        {
            st.nextAt = -1f;
            return Call.Wait;
        }
        if (st.nextAt < 0f)
        {
            st.nextAt = now + (outCount == 0 ? startDelay : nextDelay);
            return Call.Countdown;
        }
        if (now >= st.nextAt)
        {
            st.nextAt = -1f;
            st.quietUntil = now + Quiet;
            return Call.Give;
        }
        return Call.Wait;
    }

    private static void Announce(NetworkApe me, string top, string bottom)
    {
        if (me != null && me.IsLocal)
        {
            me.RPC_PotatoSay(top, bottom);
        }
        else
        {
            Say(top, bottom);
        }
    }

    // ---- Every player's game ----

    public static void Say(string top, string bottom)
    {
        GillaHud hud = GillaHud.Instance;
        if (hud != null)
        {
            hud.Show(top, bottom);
        }
    }

    public static void YouGotIt(bool passed)
    {
        Say(passed ? "YOU GOT THE POTATO!" : "YOU HAVE THE POTATO!", "TOUCH SOMEONE TO PASS IT");
        Buzz(0.8f, 0.15f);
    }

    public static void Boom(NetworkApe ape, Vector3 at)
    {
        GillaBlast prefab = BlastPrefab();
        if (prefab != null)
        {
            if (here == null || here.hurts)
            {
                GillaBlast.Go(prefab, at, at);
            }
            else
            {
                Instantiate(prefab, at, Quaternion.identity);
            }
        }
        if (ape != null && ape.IsLocal)
        {
            Say("BOOM! YOU'RE OUT", "WAIT FOR THE NEXT GAME");
        }
        else
        {
            Say(Name(ape) + " BLEW UP!", "");
        }
    }

    // The dynamite's own blast (GillaSpawnables' dynamite prefab).
    private static GillaBlast BlastPrefab()
    {
        if (blast != null)
        {
            return blast;
        }
        GillaSpawnables spawnables = GillaSpawnables.Get();
        if (spawnables == null || spawnables.dynamite == null)
        {
            return null;
        }
        GillaDynamite dynamite = spawnables.dynamite.GetComponent<GillaDynamite>();
        if (dynamite != null)
        {
            blast = dynamite.blast;
        }
        return blast;
    }

    private static string Name(NetworkApe ape)
    {
        if (ape == null || string.IsNullOrEmpty(ape.PlayerName))
        {
            return "SOMEONE";
        }
        return ape.PlayerName.ToUpperInvariant();
    }

    // ---- The potato in the holder's hand (an egg, browned) ----

    private void ShowPotatoes(bool inLobby)
    {
        gone.Clear();
        foreach (KeyValuePair<NetworkApe, Transform> pair in shown)
        {
            NetworkApe ape = pair.Key;
            bool holds = inLobby && ape != null && ape.HasPotato;
            if (pair.Value != null)
            {
                pair.Value.gameObject.SetActive(holds);
            }
            if (ape == null)
            {
                gone.Add(ape);
                if (pair.Value != null) Destroy(pair.Value.gameObject);
            }
        }
        for (int i = 0; i < gone.Count; i++)
        {
            shown.Remove(gone[i]);
        }
        if (!inLobby)
        {
            return;
        }
        List<NetworkApe> all = NetworkApe.All;
        float pulse = 1f + Mathf.Sin(Time.time * 12f) * 0.08f;
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe ape = all[i];
            if (ape == null || !ape.HasPotato)
            {
                continue;
            }
            Transform potato;
            if (!shown.TryGetValue(ape, out potato) || potato == null)
            {
                potato = MakePotato();
                shown[ape] = potato;
            }
            potato.gameObject.SetActive(true);
            Transform hand = ape.IsLocal && NetworkBootstrap.Instance.rightHand != null ? NetworkBootstrap.Instance.rightHand : ape.rightHand;
            if (hand == null) hand = ape.head;
            if (hand == null) continue;
            potato.position = hand.position + hand.forward * 0.06f;
            potato.rotation = hand.rotation;
            potato.localScale = Vector3.one * 0.12f * pulse;
        }
    }

    private Transform MakePotato()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "HotPotato";
        Destroy(go.GetComponent<Collider>());
        Renderer renderer = go.GetComponent<Renderer>();
        if (potatoMesh == null)
        {
            // The egg's look if there is one (GillaSpawnables), browned: else a plain ball.
            GillaSpawnables spawnables = GillaSpawnables.Get();
            if (spawnables != null && spawnables.egg != null)
            {
                MeshFilter mf = spawnables.egg.GetComponentInChildren<MeshFilter>(true);
                Renderer er = spawnables.egg.GetComponentInChildren<Renderer>(true);
                if (mf != null && er != null)
                {
                    potatoMesh = mf.sharedMesh;
                    potatoMaterial = er.sharedMaterial;
                }
            }
        }
        if (potatoMesh != null)
        {
            go.GetComponent<MeshFilter>().sharedMesh = potatoMesh;
            renderer.sharedMaterial = potatoMaterial;
        }
        if (potatoBlock == null)
        {
            potatoBlock = new MaterialPropertyBlock();
            potatoBlock.SetColor(BaseColorId, PotatoColour);
        }
        renderer.SetPropertyBlock(potatoBlock);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.transform.SetParent(transform, false);
        return go.transform;
    }
}

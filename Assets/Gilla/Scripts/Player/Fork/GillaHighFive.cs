// High fives: bring a hand into another player's hand, fast, and you both get a slap, a burst and a
// buzz, and everyone near hears it. Each one counts for the GIVE 3 HIGH FIVES daily quest (once
// per partner every 10 seconds, so two players can't farm it by patting hands).
//
// Each player's game looks only at its own hands: when one of them meets another player's hand,
// closing at speed, it sends NetworkApe.RPC_HighFive (NetworkApe.HighFive.cs) and every game in
// the room plays it. Both players' games can see the same slap; the second one is dropped.
// In Freeze Tag a runner's high five thaws a frozen player (GillaFreezeTag.HighFived).
// Sets itself up on NetworkBootstrap's object, in every lobby.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Fusion;

[DisallowMultipleComponent]
public class GillaHighFive : MonoBehaviour
{
    [Tooltip("How close two hands must come, metres (times the ape's size).")]
    public float reach = 0.16f;
    [Tooltip("How fast the hands must be closing on each other, metres a second.")]
    public float speed = 1.2f;
    [Tooltip("Seconds before the same two players can high-five again.")]
    public float again = 0.8f;
    [Tooltip("Seconds before a high five with the same player counts for the quest again.")]
    public float countsEvery = 10f;
    [Tooltip("Played on a high five (one of them). Empty: the game's soft-surface sounds.")]
    public AudioClip[] slapSounds;

    private struct Hands
    {
        public Vector3 left;
        public Vector3 right;
        public bool set;
    }

    private static bool hooked;
    private static GillaHighFive here;
    private Vector3 myLeftWas;
    private Vector3 myRightWas;
    private bool myHandsSet;
    private readonly Dictionary<NetworkApe, Hands> was = new Dictionary<NetworkApe, Hands>();
    private readonly List<NetworkApe> gone = new List<NetworkApe>();
    private static readonly Dictionary<long, float> lastPair = new Dictionary<long, float>();
    private static readonly Dictionary<PlayerRef, float> lastCounted = new Dictionary<PlayerRef, float>();

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        hooked = false;
        here = null;
        lastPair.Clear();
        lastCounted.Clear();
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
        if (boot == null || boot.GetComponent<GillaHighFive>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaHighFive>();
    }

    private void Awake()
    {
        here = this;
    }

    private void OnDestroy()
    {
        if (here == this) here = null;
    }

    // ---- Your own hands ----

    private void Update()
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        NetworkApe me = NetworkApe.Local;
        float dt = Time.deltaTime;
        if (boot == null || me == null || !me.IsLocal || boot.leftHand == null || boot.rightHand == null || dt <= 0f)
        {
            myHandsSet = false;
            was.Clear();
            return;
        }
        Vector3 myLeft = boot.leftHand.position;
        Vector3 myRight = boot.rightHand.position;
        Vector3 myLeftV = myHandsSet ? (myLeft - myLeftWas) / dt : Vector3.zero;
        Vector3 myRightV = myHandsSet ? (myRight - myRightWas) / dt : Vector3.zero;
        bool canSlap = myHandsSet;
        myLeftWas = myLeft;
        myRightWas = myRight;
        myHandsSet = true;
        float size = Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        float near = reach * size;

        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe other = all[i];
            if (other == null || other == me || other.leftHand == null || other.rightHand == null)
            {
                continue;
            }
            Vector3 theirLeft = other.leftHand.position;
            Vector3 theirRight = other.rightHand.position;
            Hands before;
            bool known = was.TryGetValue(other, out before) && before.set;
            was[other] = new Hands { left = theirLeft, right = theirRight, set = true };
            if (!canSlap || !known)
            {
                continue;
            }
            Vector3 theirLeftV = (theirLeft - before.left) / dt;
            Vector3 theirRightV = (theirRight - before.right) / dt;
            Vector3 at;
            if (Slaps(myLeft, myLeftV, theirLeft, theirLeftV, near, out at)
                || Slaps(myLeft, myLeftV, theirRight, theirRightV, near, out at)
                || Slaps(myRight, myRightV, theirLeft, theirLeftV, near, out at)
                || Slaps(myRight, myRightV, theirRight, theirRightV, near, out at))
            {
                if (!Recently(me.ownerRef, other.ownerRef, false))
                {
                    me.RPC_HighFive(other.ownerRef, at);
                }
            }
        }
        // Forget players who left.
        gone.Clear();
        foreach (KeyValuePair<NetworkApe, Hands> pair in was)
        {
            if (pair.Key == null) gone.Add(pair.Key);
        }
        for (int i = 0; i < gone.Count; i++)
        {
            was.Remove(gone[i]);
        }
    }

    // Two hands close together and closing fast enough.
    private bool Slaps(Vector3 mine, Vector3 myV, Vector3 theirs, Vector3 theirV, float near, out Vector3 at)
    {
        at = (mine + theirs) * 0.5f;
        Vector3 apart = theirs - mine;
        if (apart.sqrMagnitude > near * near)
        {
            return false;
        }
        Vector3 closing = myV - theirV;
        float towards = apart.sqrMagnitude > 1e-6f ? Vector3.Dot(closing, apart.normalized) : closing.magnitude;
        return towards >= speed;
    }

    // ---- Every player's game ----

    private static long PairKey(PlayerRef a, PlayerRef b)
    {
        int x = a.PlayerId;
        int y = b.PlayerId;
        if (x > y)
        {
            int t = x; x = y; y = t;
        }
        return ((long)x << 32) | (uint)y;
    }

    // Was there a high five between these two just now? (mark: and note this one.)
    private static bool Recently(PlayerRef a, PlayerRef b, bool mark)
    {
        long key = PairKey(a, b);
        float at;
        float gap = here != null ? here.again : 0.8f;
        if (lastPair.TryGetValue(key, out at) && Time.time - at < gap)
        {
            return true;
        }
        if (mark)
        {
            lastPair[key] = Time.time;
        }
        return false;
    }

    // NetworkApe.RPC_HighFive, from the player whose hand saw it.
    public static void Received(NetworkApe from, PlayerRef with, Vector3 at)
    {
        if (from == null || Recently(from.ownerRef, with, true))
        {
            return;
        }
        ModMenu.Burst(at, 14, 1.4f, 0.025f, 0.45f, 2f);
        Sfx.Play(Sounds(), at, 0.9f, 0.9f, 1.15f);
        NetworkApe me = NetworkApe.Local;
        if (me == null)
        {
            return;
        }
        NetworkApe partner = null;
        if (from == me)
        {
            partner = Find(with);
        }
        else if (with == me.ownerRef)
        {
            partner = from;
        }
        if (partner == null)
        {
            return;
        }
        Buzz(0.7f, 0.08f);
        GillaToast.Show(0, "HIGH FIVE!", Name(partner), false);
        GillaFreezeTag.HighFived(me, partner);     // Freeze Tag: a runner's high five thaws the frozen
        float counted;
        float every = here != null ? here.countsEvery : 10f;
        if (!lastCounted.TryGetValue(partner.ownerRef, out counted) || Time.time - counted >= every)
        {
            lastCounted[partner.ownerRef] = Time.time;
            GillaQuests.Report(GillaQuests.Stat.HighFives, 1);
        }
    }

    private static AudioClip[] Sounds()
    {
        if (here != null && here.slapSounds != null && here.slapSounds.Length > 0)
        {
            return here.slapSounds;
        }
        GillaSounds sounds = GillaSounds.Get();
        if (sounds == null)
        {
            return null;
        }
        GillaSounds.SurfaceSet set = sounds.For(SurfaceKind.Soft);
        return set != null ? set.clips : null;
    }

    private static NetworkApe Find(PlayerRef player)
    {
        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null && all[i].ownerRef == player)
            {
                return all[i];
            }
        }
        return null;
    }

    private static string Name(NetworkApe ape)
    {
        if (ape == null || string.IsNullOrEmpty(ape.PlayerName))
        {
            return "SOMEONE";
        }
        return ape.PlayerName.ToUpperInvariant();
    }

    private static void Buzz(float amplitude, float seconds)
    {
        InputDevice l = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        InputDevice r = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (l.isValid) l.SendHapticImpulse(0, amplitude, seconds);
        if (r.isValid) r.SendHapticImpulse(0, amplitude, seconds);
    }
}

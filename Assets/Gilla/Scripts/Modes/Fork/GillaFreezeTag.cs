// FREEZE TAG: a lobby of its own (NetworkBootstrap.Lobby.Freeze), joined from the computer's MODES
// page or a GillaModeButton whose Room is FREEZE. Played in the base.
//
// One player in four (at least one) is a TAGGER; everyone else runs. A tagger's hand on a runner
// (head or hands) freezes them where they stand: they can't move until another runner HIGH-FIVES
// them (GillaHighFive), which thaws them. The taggers win if everyone's frozen at once; the runners
// win if anyone's still running when the 3 minutes are up. Taggers and frozen players have the word
// over their heads (GillaEmoteBubble.Hold), and frozen ones give off frost.
//
// Who runs it: the room's master client is the referee (starts rounds, picks the taggers, runs the
// clock, calls the winner); each player's own game does the freezing, being frozen and the thawing.
// Each ape's role is a byte on its NetworkApe (NetworkApe.FreezeTag.cs). Sets itself up on
// NetworkBootstrap's object.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Fusion;
using GorillaLocomotion;

[DisallowMultipleComponent]
public class GillaFreezeTag : MonoBehaviour
{
    public const byte PhaseNone = 0;
    public const byte PhasePlaying = 1;
    public const byte PhaseOver = 2;
    private const float Quiet = 2f;          // the referee waits this long after acting, for the roles to arrive

    [Tooltip("Seconds before a round starts once there are enough players.")]
    public float startDelay = 8f;
    [Tooltip("Seconds a round lasts.")]
    public float roundSeconds = 180f;
    [Tooltip("Seconds the winner is shown before the next round.")]
    public float overFor = 6f;
    [Tooltip("How close a tagger's hand must come to a runner's head or hands, metres.")]
    public float reach = 0.3f;
    [Tooltip("One tagger for this many players (at least one).")]
    public int playersPerTagger = 4;
    [Tooltip("Seconds a runner is safe after being thawed.")]
    public float thawedSafeFor = 2f;

    public enum Call { Wait, Countdown, Start, TaggersWin, RunnersWin, Reset }

    public struct Referee
    {
        public byte phase;          // 0 waiting, 1 counting down, 2 playing, 3 over
        public float until;
        public float quietUntil;

        public static Referee Fresh
        {
            get { return new Referee(); }
        }
    }

    private static bool hooked;
    private static GillaFreezeTag here;
    private static byte phase;
    private static float phaseEnds;
    private static float safeUntil;
    private Referee referee = Referee.Fresh;
    private readonly List<NetworkApe> players = new List<NetworkApe>();
    private readonly Dictionary<NetworkApe, float> freezeAsked = new Dictionary<NetworkApe, float>();
    private bool heldStill;              // this mode set disableMovement
    private float nextFrost;
    private int shownSecond = -1;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        hooked = false;
        here = null;
        phase = PhaseNone;
        phaseEnds = 0f;
        safeUntil = 0f;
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
        if (boot == null || boot.GetComponent<GillaFreezeTag>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaFreezeTag>();
    }

    private void Awake()
    {
        here = this;
    }

    private void OnDisable()
    {
        HoldStill(false);
    }

    private void OnDestroy()
    {
        if (here == this) here = null;
    }

    // ---- Every frame ----

    private void Update()
    {
        NetworkRunner runner = GillaForkModes.Runner(NetworkBootstrap.Lobby.Freeze);
        if (runner == null)
        {
            referee = Referee.Fresh;
            phase = PhaseNone;
            HoldStill(false);
            return;
        }
        GillaForkModes.Players(players);
        Play();
        if (runner.IsSharedModeMasterClient)
        {
            Ref();
        }
        else
        {
            referee = Referee.Fresh;
        }
    }

    // ---- Your own game ----

    private void Play()
    {
        NetworkApe me = NetworkApe.Local;
        byte role = me != null ? me.FreezeRole : NetworkApe.NotFreezing;
        HoldStill(role == NetworkApe.FrozenStiff);
        Marks(me);
        if (me == null || role == NetworkApe.NotFreezing)
        {
            return;
        }
        if (phase == PhasePlaying)
        {
            int left = Mathf.CeilToInt(phaseEnds - Time.time);
            if (left != shownSecond && left > 0 && (left == 60 || left == 30 || left <= 5))
            {
                shownSecond = left;
                GillaForkModes.Say(left + " SECONDS LEFT", role == NetworkApe.Tagging ? "FREEZE THEM ALL" : "KEEP RUNNING");
            }
        }
        if (role == NetworkApe.Tagging && phase == PhasePlaying)
        {
            Tag(me);
        }
    }

    // A tagger's hands on a runner: frozen.
    private void Tag(NetworkApe me)
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        Transform l = boot.leftHand;
        Transform r = boot.rightHand;
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe other = players[i];
            if (other == me || other.FreezeRole != NetworkApe.Running)
            {
                continue;
            }
            float asked;
            if (freezeAsked.TryGetValue(other, out asked) && Time.time - asked < 1f)
            {
                continue;
            }
            if (GillaForkModes.Touches(l, other, reach) || GillaForkModes.Touches(r, other, reach))
            {
                freezeAsked[other] = Time.time;
                other.RPC_Freeze(me.ownerRef);
                GillaForkModes.Buzz(0.6f, 0.08f);
                GillaForkModes.Say("FROZE " + GillaForkModes.Name(other) + "!", "");
            }
        }
    }

    // The words over the others' heads, and frost round the frozen.
    private void Marks(NetworkApe me)
    {
        bool frost = Time.time >= nextFrost;
        if (frost)
        {
            nextFrost = Time.time + 0.5f;
        }
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe ape = players[i];
            byte role = ape.FreezeRole;
            if (role != NetworkApe.Tagging && role != NetworkApe.FrozenStiff)
            {
                continue;
            }
            if (frost && role == NetworkApe.FrozenStiff && ape.head != null)
            {
                ModMenu.Burst(ape.head.position, 6, 0.3f, 0.02f, 0.8f, 0.2f);
            }
            if (ape == me)
            {
                continue;
            }
            GillaEmoteBubble bubble = GillaEmoteBubble.For(ape);
            if (bubble != null)
            {
                bubble.Hold(role == NetworkApe.Tagging ? "TAGGER" : "FROZEN", 0.5f);
            }
        }
    }

    // Frozen: your hands don't move you and you stop where you are.
    private void HoldStill(bool still)
    {
        Player gt = Player.Instance;
        if (gt == null)
        {
            heldStill = false;
            return;
        }
        if (still)
        {
            gt.disableMovement = true;
            gt.Slow(0f);
            heldStill = true;
        }
        else if (heldStill)
        {
            gt.disableMovement = false;     // only what this mode set is undone
            heldStill = false;
        }
    }

    // ---- The referee (the master client) ----

    private void Ref()
    {
        int running = 0, frozen = 0, taggers = 0;
        for (int i = 0; i < players.Count; i++)
        {
            byte role = players[i].FreezeRole;
            if (role == NetworkApe.Running) running++;
            else if (role == NetworkApe.FrozenStiff) frozen++;
            else if (role == NetworkApe.Tagging) taggers++;
        }
        Call call = Decide(players.Count, running, frozen, taggers, Time.time, ref referee, startDelay, roundSeconds, overFor);
        switch (call)
        {
            case Call.Countdown:
                GillaForkModes.Announce("FREEZE TAG", "STARTS IN " + Mathf.RoundToInt(startDelay) + " SECONDS");
                break;
            case Call.Start:
                Deal(TaggersFor(players.Count, playersPerTagger));
                Broadcast(PhasePlaying, roundSeconds);
                break;
            case Call.TaggersWin:
                Broadcast(PhaseOver, overFor);
                GillaForkModes.Announce("THE TAGGERS WIN!", "EVERYONE WAS FROZEN");
                break;
            case Call.RunnersWin:
                Broadcast(PhaseOver, overFor);
                GillaForkModes.Announce("THE RUNNERS WIN!", (running + frozen) > 0 ? running + " STILL RUNNING" : "THE TAGGERS LEFT");
                break;
            case Call.Reset:
                for (int i = 0; i < players.Count; i++)
                {
                    players[i].RPC_SetFreezeRole(NetworkApe.NotFreezing);
                }
                Broadcast(PhaseNone, 0f);
                break;
        }
    }

    // Picks the taggers at random and tells everyone their role.
    private void Deal(int taggers)
    {
        List<NetworkApe> order = new List<NetworkApe>(players);
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            NetworkApe t = order[i];
            order[i] = order[j];
            order[j] = t;
        }
        string names = "";
        for (int i = 0; i < order.Count; i++)
        {
            bool tagger = i < taggers;
            order[i].RPC_SetFreezeRole(tagger ? NetworkApe.Tagging : NetworkApe.Running);
            if (tagger)
            {
                names += (names.Length > 0 ? ", " : "") + GillaForkModes.Name(order[i]);
            }
        }
        GillaForkModes.Announce(taggers > 1 ? "TAGGERS: " + names : names + " IS IT", "RUN! HIGH-FIVE THE FROZEN TO THAW THEM");
    }

    private static void Broadcast(byte p, float seconds)
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null && me.IsLocal)
        {
            me.RPC_FreezePhase(p, seconds);
        }
        else
        {
            PhaseFromReferee(p, seconds);
        }
    }

    // How many taggers a round of this many players gets: one per playersPerTagger, at least one,
    // and always someone left to run.
    public static int TaggersFor(int players, int playersPerTagger)
    {
        if (players < 2)
        {
            return 0;
        }
        int n = Mathf.Max(1, players / Mathf.Max(playersPerTagger, 1));
        return Mathf.Min(n, players - 1);
    }

    // What the referee does next. Kept apart from the game so it can be tested on its own.
    public static Call Decide(int players, int running, int frozen, int taggers, float now, ref Referee st, float startDelay, float roundSeconds, float overFor)
    {
        if (now < st.quietUntil)
        {
            return Call.Wait;
        }
        switch (st.phase)
        {
            case 0:     // waiting for players
                if (running + frozen + taggers > 0)
                {
                    st.quietUntil = now + Quiet;     // left over from a referee who left: start clean
                    return Call.Reset;
                }
                if (players < 2)
                {
                    return Call.Wait;
                }
                st.phase = 1;
                st.until = now + startDelay;
                return Call.Countdown;
            case 1:     // counting down
                if (players < 2)
                {
                    st.phase = 0;
                    return Call.Wait;
                }
                if (now < st.until)
                {
                    return Call.Wait;
                }
                st.phase = 2;
                st.until = now + roundSeconds;
                st.quietUntil = now + Quiet;
                return Call.Start;
            case 2:     // playing
                if (players < 2)
                {
                    st.phase = 0;
                    st.quietUntil = now + Quiet;
                    return Call.Reset;
                }
                if (running == 0 && frozen > 0)
                {
                    st.phase = 3;
                    st.until = now + overFor;
                    return Call.TaggersWin;
                }
                if (taggers == 0 || now >= st.until)
                {
                    st.phase = 3;
                    st.until = now + overFor;
                    return Call.RunnersWin;
                }
                return Call.Wait;
            default:    // over: show the winner, then start again
                if (now < st.until)
                {
                    return Call.Wait;
                }
                st.phase = 0;
                st.quietUntil = now + Quiet;
                return Call.Reset;
        }
    }

    // ---- From the network ----

    public static void PhaseFromReferee(byte p, float seconds)
    {
        phase = p;
        phaseEnds = Time.time + seconds;
        if (here != null)
        {
            here.shownSecond = -1;
        }
    }

    public static void YourRole(byte role)
    {
        if (role == NetworkApe.Tagging)
        {
            GillaForkModes.Say("YOU'RE A TAGGER!", "TOUCH THEM TO FREEZE THEM");
            GillaForkModes.Buzz(0.7f, 0.15f);
        }
        else if (role == NetworkApe.Running)
        {
            GillaForkModes.Say("RUN!", "DON'T LET THE TAGGERS TOUCH YOU");
            GillaForkModes.Buzz(0.4f, 0.1f);
        }
    }

    public static void YouWereFrozen(PlayerRef by)
    {
        GillaForkModes.Say("FROZEN!", "A RUNNER CAN HIGH-FIVE YOU FREE");
        GillaForkModes.Buzz(0.9f, 0.25f);
    }

    // GillaHighFive, on your game, when you high-fived another player: a runner's high five thaws a
    // frozen player (each game thaws only itself).
    public static void HighFived(NetworkApe me, NetworkApe partner)
    {
        if (me == null || partner == null || GillaForkModes.Runner(NetworkBootstrap.Lobby.Freeze) == null || phase != PhasePlaying)
        {
            return;
        }
        byte mine = me.FreezeRole;
        byte theirs = partner.FreezeRole;
        if (mine == NetworkApe.FrozenStiff && theirs == NetworkApe.Running)
        {
            if (me.ThawSelf())
            {
                safeUntil = Time.time + (here != null ? here.thawedSafeFor : 2f);
                GillaForkModes.Say("THAWED!", GillaForkModes.Name(partner) + " SET YOU FREE");
                GillaForkModes.Buzz(0.6f, 0.12f);
            }
        }
        else if (mine == NetworkApe.Running && theirs == NetworkApe.FrozenStiff)
        {
            GillaForkModes.Say("YOU FREED " + GillaForkModes.Name(partner) + "!", "");
        }
    }

    // A runner just thawed can't be frozen again straight away (asked by RPC_Freeze on their game).
    public static bool JustThawed
    {
        get { return Time.time < safeUntil; }
    }
}

// MINING RUSH: a lobby of its own (NetworkBootstrap.Lobby.Rush), joined from the computer's MODES page
// or a GillaModeButton whose Room is RUSH. Played in the base's cave.
//
// Two teams, RED and BLUE, race for 5 minutes to break the most ore in the cave. Every ore you break
// scores for your team by what it is: copper 1, amethyst 3, silver 2, gold 4, cyanite 6, emerald 8.
// Everyone gets a metal pickaxe at the start (if there isn't one by them already). The team with the
// most points when time's up wins, and each of its players gets coins (winCoins; a draw pays
// everyone half). What you mine still drops as it always does, so you keep the loot too.
//
// Who runs it: the room's master client is the referee (starts rounds, deals the teams, puts late
// joiners on the smaller team, runs the clock, calls the winner). Whoever owns the cave's ore
// (GillaOreField, the master client too) tells a player when an ore they broke counts
// (NetworkApe.RPC_RushMined), and each player's own game adds it to its points. Teams and points are
// on each NetworkApe (NetworkApe.MiningRush.cs), so a referee who leaves loses nothing. Sets itself
// up on NetworkBootstrap's object.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Fusion;

[DisallowMultipleComponent]
public class GillaMiningRush : MonoBehaviour
{
    public const byte PhaseNone = 0;
    public const byte PhasePlaying = 1;
    public const byte PhaseOver = 2;
    private const float Quiet = 2f;          // the referee waits this long after acting, for the teams to arrive

    [Tooltip("Seconds before a round starts once there are enough players.")]
    public float startDelay = 10f;
    [Tooltip("Seconds a round lasts.")]
    public float roundSeconds = 300f;
    [Tooltip("Seconds the winner is shown before the next round.")]
    public float overFor = 10f;
    [Tooltip("Coins each player on the winning team gets (half each on a draw).")]
    public int winCoins = 100;
    [Tooltip("Give everyone a metal pickaxe when a round starts.")]
    public bool givePicks = true;

    public enum Call { Wait, Countdown, Start, TimeUp, Reset }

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
    private static GillaMiningRush here;
    private static byte phase;
    private static float phaseEnds;
    private Referee referee = Referee.Fresh;
    private readonly List<NetworkApe> players = new List<NetworkApe>();
    private readonly Dictionary<NetworkApe, float> teamAsked = new Dictionary<NetworkApe, float>();
    private int shownRed = -1;
    private int shownBlue = -1;
    private float nextScore;
    private int shownSecond = -1;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        GillaOreField.Broke -= OreBroke;
        hooked = false;
        here = null;
        phase = PhaseNone;
        phaseEnds = 0f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!hooked)
        {
            SceneManager.sceneLoaded += Loaded;
            GillaOreField.Broke += OreBroke;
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
        if (boot == null || boot.GetComponent<GillaMiningRush>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaMiningRush>();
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

    private void Update()
    {
        NetworkRunner runner = GillaForkModes.Runner(NetworkBootstrap.Lobby.Rush);
        if (runner == null)
        {
            referee = Referee.Fresh;
            phase = PhaseNone;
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
        Marks(me);
        if (me == null || me.RushTeam == NetworkApe.NoTeam || phase != PhasePlaying)
        {
            return;
        }
        int red, blue;
        Score(players, out red, out blue);
        int left = Mathf.CeilToInt(phaseEnds - Time.time);
        if (left != shownSecond && left > 0 && (left == 120 || left == 60 || left == 30 || left <= 5))
        {
            shownSecond = left;
            GillaForkModes.Say(left + " SECONDS LEFT", ScoreLine(red, blue));
            nextScore = Time.time + 3f;
            return;
        }
        if ((red != shownRed || blue != shownBlue) && Time.time >= nextScore)
        {
            shownRed = red;
            shownBlue = blue;
            nextScore = Time.time + 3f;
            GillaForkModes.Say(ScoreLine(red, blue), "YOU'RE " + TeamName(me.RushTeam) + " - " + me.RushPoints + " YOURS");
        }
    }

    // Everyone else's team over their head.
    private void Marks(NetworkApe me)
    {
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe ape = players[i];
            byte team = ape.RushTeam;
            if (ape == me || team == NetworkApe.NoTeam)
            {
                continue;
            }
            GillaEmoteBubble bubble = GillaEmoteBubble.For(ape);
            if (bubble != null)
            {
                bubble.Hold(TeamName(team), 0.5f);
            }
        }
    }

    // A metal pickaxe in front of you, unless there's a mining pick by you already.
    private void GivePick()
    {
        if (!givePicks)
        {
            return;
        }
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        NetworkRunner runner = boot != null ? boot.Runner : null;
        Camera cam = Camera.main;
        GillaSpawnables s = GillaSpawnables.Get();
        GameObject prefab = s != null ? s.metalPickaxe : null;
        if (runner == null || !runner.IsRunning || boot.Joining || cam == null || prefab == null)
        {
            return;
        }
        Vector3 head = cam.transform.position;
        foreach (GillaMinePick pick in Object.FindObjectsByType<GillaMinePick>(FindObjectsSortMode.None))
        {
            if (pick != null && (pick.transform.position - head).sqrMagnitude < 3f * 3f)
            {
                return;
            }
        }
        Vector3 flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
        flat.Normalize();
        float size = Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        Vector3 at = head + flat * (0.45f * size) - Vector3.up * (0.35f * size);
        NetworkObject net;
        if (prefab.TryGetComponent<NetworkObject>(out net))
        {
            runner.Spawn(net, at, Quaternion.LookRotation(flat, Vector3.up), null, null, (NetworkSpawnFlags)4);
        }
    }

    // ---- The cave's ore (on whoever owns it) ----

    // GillaOreField: an ore broke, by `by`'s strike.
    private static void OreBroke(PlayerRef by, GillaOre.Kind kind)
    {
        if (phase != PhasePlaying || by.IsNone || GillaForkModes.Runner(NetworkBootstrap.Lobby.Rush) == null)
        {
            return;
        }
        int points = PointsFor(kind);
        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe ape = all[i];
            if (ape != null && ape.ownerRef == by && ape.RushTeam != NetworkApe.NoTeam)
            {
                ape.RPC_RushMined((byte)points, (byte)kind);
                return;
            }
        }
    }

    // What an ore's worth to your team.
    public static int PointsFor(GillaOre.Kind kind)
    {
        switch (kind)
        {
            case GillaOre.Kind.Copper: return 1;
            case GillaOre.Kind.Silver: return 2;
            case GillaOre.Kind.Amethyst: return 3;
            case GillaOre.Kind.Gold: return 4;
            case GillaOre.Kind.Cyanite: return 6;
            case GillaOre.Kind.Emerald: return 8;
        }
        return 0;
    }

    // ---- The referee (the master client) ----

    private void Ref()
    {
        int teamed = 0;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].RushTeam != NetworkApe.NoTeam) teamed++;
        }
        Call call = Decide(players.Count, teamed, Time.time, ref referee, startDelay, roundSeconds, overFor);
        switch (call)
        {
            case Call.Countdown:
                GillaForkModes.Announce("MINING RUSH", "STARTS IN " + Mathf.RoundToInt(startDelay) + " SECONDS");
                break;
            case Call.Start:
                Deal();
                Broadcast(PhasePlaying, roundSeconds);
                GillaForkModes.Announce("RED VS BLUE!", "GET TO THE CAVE - MOST ORE IN " + Mathf.RoundToInt(roundSeconds / 60f) + " MINUTES WINS");
                break;
            case Call.TimeUp:
                int red, blue;
                Score(players, out red, out blue);
                byte winner = Winner(red, blue);
                Broadcast(PhaseOver, overFor);
                NetworkApe me = NetworkApe.Local;
                if (me != null && me.IsLocal)
                {
                    me.RPC_RushOver(winner, red, blue);
                }
                else
                {
                    RoundOver(winner, red, blue);
                }
                break;
            case Call.Reset:
                for (int i = 0; i < players.Count; i++)
                {
                    players[i].RPC_SetRushTeam(NetworkApe.NoTeam);
                }
                teamAsked.Clear();
                Broadcast(PhaseNone, 0f);
                break;
            case Call.Wait:
                if (referee.phase == 2)
                {
                    LateJoiners();
                }
                break;
        }
    }

    // Splits the room into two teams at random (the odd one out goes to whichever's first).
    private void Deal()
    {
        List<NetworkApe> order = new List<NetworkApe>(players);
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            NetworkApe t = order[i];
            order[i] = order[j];
            order[j] = t;
        }
        byte first = Random.value < 0.5f ? NetworkApe.TeamRed : NetworkApe.TeamBlue;
        byte second = first == NetworkApe.TeamRed ? NetworkApe.TeamBlue : NetworkApe.TeamRed;
        teamAsked.Clear();
        for (int i = 0; i < order.Count; i++)
        {
            order[i].RPC_SetRushTeam(i % 2 == 0 ? first : second);
            teamAsked[order[i]] = Time.time;
        }
    }

    // Someone who came in during a round goes on the smaller team.
    private void LateJoiners()
    {
        int reds = 0, blues = 0;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].RushTeam == NetworkApe.TeamRed) reds++;
            else if (players[i].RushTeam == NetworkApe.TeamBlue) blues++;
        }
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe ape = players[i];
            float asked;
            if (ape.RushTeam != NetworkApe.NoTeam || (teamAsked.TryGetValue(ape, out asked) && Time.time - asked < Quiet))
            {
                continue;
            }
            byte team = SmallerTeam(reds, blues);
            ape.RPC_SetRushTeam(team);
            teamAsked[ape] = Time.time;
            if (team == NetworkApe.TeamRed) reds++; else blues++;
        }
    }

    private static void Broadcast(byte p, float seconds)
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null && me.IsLocal)
        {
            me.RPC_RushPhase(p, seconds);
        }
        else
        {
            PhaseFromReferee(p, seconds);
        }
    }

    // ---- The rules, kept apart from the game so they can be tested on their own ----

    public static byte SmallerTeam(int reds, int blues)
    {
        return blues < reds ? NetworkApe.TeamBlue : NetworkApe.TeamRed;
    }

    public static byte Winner(int red, int blue)
    {
        if (red > blue) return NetworkApe.TeamRed;
        if (blue > red) return NetworkApe.TeamBlue;
        return NetworkApe.NoTeam;
    }

    // What a player on `team` gets when `winner` won (NoTeam: a draw; a draw with no points pays nothing).
    public static int CoinsFor(byte team, byte winner, int red, int blue, int winCoins)
    {
        if (team == NetworkApe.NoTeam)
        {
            return 0;
        }
        if (winner == NetworkApe.NoTeam)
        {
            return red + blue > 0 ? winCoins / 2 : 0;
        }
        return team == winner ? winCoins : 0;
    }

    public static void Score(List<NetworkApe> players, out int red, out int blue)
    {
        red = 0;
        blue = 0;
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe ape = players[i];
            if (ape == null) continue;
            if (ape.RushTeam == NetworkApe.TeamRed) red += ape.RushPoints;
            else if (ape.RushTeam == NetworkApe.TeamBlue) blue += ape.RushPoints;
        }
    }

    public static string TeamName(byte team)
    {
        return team == NetworkApe.TeamRed ? "RED" : (team == NetworkApe.TeamBlue ? "BLUE" : "");
    }

    public static string ScoreLine(int red, int blue)
    {
        return "RED " + red + " - BLUE " + blue;
    }

    public static Call Decide(int players, int teamed, float now, ref Referee st, float startDelay, float roundSeconds, float overFor)
    {
        if (now < st.quietUntil)
        {
            return Call.Wait;
        }
        switch (st.phase)
        {
            case 0:     // waiting for players
                if (teamed > 0)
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
                if (now >= st.until)
                {
                    st.phase = 3;
                    st.until = now + overFor;
                    return Call.TimeUp;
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
            here.shownRed = -1;
            here.shownBlue = -1;
        }
    }

    public static void YourTeam(byte team)
    {
        if (team == NetworkApe.NoTeam)
        {
            return;
        }
        GillaForkModes.Say("YOU'RE ON " + TeamName(team) + "!", "BREAK ORE IN THE CAVE FOR YOUR TEAM");
        GillaForkModes.Buzz(0.5f, 0.12f);
        if (here != null)
        {
            here.GivePick();
        }
    }

    public static void YouMined(int points, byte kind)
    {
        string name = kind < GillaOre.Kinds.Length ? GillaOre.Kinds[kind].name.ToUpperInvariant() : "ORE";
        GillaToast.Show(1, "+" + points + " " + name, "FOR YOUR TEAM", false);
    }

    public static void RoundOver(byte winner, int red, int blue)
    {
        string top = winner == NetworkApe.NoTeam ? "IT'S A DRAW!" : TeamName(winner) + " WINS!";
        NetworkApe me = NetworkApe.Local;
        byte mine = me != null ? me.RushTeam : NetworkApe.NoTeam;
        int coins = CoinsFor(mine, winner, red, blue, here != null ? here.winCoins : 100);
        string bottom = ScoreLine(red, blue) + (coins > 0 ? "  +" + coins + " COINS" : "");
        GillaForkModes.Say(top, bottom);
        if (winner != NetworkApe.NoTeam && mine == winner) GillaAchievements.Report(GillaAchievements.Stat.ModeWins);
        if (coins > 0)
        {
            Coins.Add(coins);
            GillaForkModes.Buzz(0.8f, 0.2f);
        }
    }
}

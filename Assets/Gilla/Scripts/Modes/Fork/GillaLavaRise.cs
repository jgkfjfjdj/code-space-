// LAVA RISE: a lobby of its own (NetworkBootstrap.Lobby.Lava, room "LAVA"), joined from the computer's
// MODES page or a GillaModeButton whose Room is LAVA. Played in the base.
//
// Lava starts a little under the lowest player and rises, slowly at first and faster as the round goes
// on. Climb! Whoever's head goes under is out (they can still move about and watch). The last ape out of
// the lava wins winCoins; if the clock runs out first, everyone still up gets half.
//
// Who runs it: the room's master client is the referee. It counts down, starts rounds, raises the lava
// and calls the winner. The round (its part, number, the lava's height and the clock) is kept on the
// referee's own ape (NetworkApe.LavaRise.cs), so anyone joining mid-round sees the same lava and waits
// for the next round. Each player's own game decides when it has gone under (the lava you see is the
// lava that gets you) and tells everyone (RPC_LavaFell). If the referee leaves, the new one starts over.
// Sets itself up on NetworkBootstrap's object.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Fusion;

[DisallowMultipleComponent]
public class GillaLavaRise : MonoBehaviour
{
    // The round's part, as the referee's ape carries it (0: that ape isn't refereeing).
    public const byte PhaseWaiting = 1;
    public const byte PhaseCountdown = 2;
    public const byte PhasePlaying = 3;
    public const byte PhaseOver = 4;

    private const float Quiet = 2f;              // the referee waits this long after a reset
    private const float JoinWindow = 4f;         // a round's first seconds: who's here then is in it
    private const float HeadDepth = 0.3f;        // how far under your eyes the lava must be to get you (x ape size)

    [Tooltip("Seconds before a round starts once there are enough players.")]
    public float startDelay = 10f;
    [Tooltip("The longest a round lasts (s).")]
    public float roundSeconds = 300f;
    [Tooltip("Seconds the winner is shown before the next round.")]
    public float overFor = 8f;
    [Tooltip("Seconds the lava waits before it starts to rise.")]
    public float grace = 10f;
    [Tooltip("How fast the lava rises at first (m/s).")]
    public float riseSpeed = 0.12f;
    [Tooltip("How much faster it gets each second (m/s²).")]
    public float riseAccel = 0.0008f;
    [Tooltip("Coins for the last ape standing (half each to everyone still up if time runs out).")]
    public int winCoins = 150;

    public enum Call { Wait, Countdown, Start, End, Reset }

    public struct Referee
    {
        public byte phase;          // 0 waiting, 1 counting down, 2 playing, 3 over
        public float until;
        public float started;
        public float quietUntil;
        public int peak;            // the most players alive at once this round

        public static Referee Fresh
        {
            get { return new Referee(); }
        }
    }

    private static bool hooked;
    private static GillaLavaRise here;

    private Referee referee = Referee.Fresh;
    private byte round;
    private float startLevel;
    private readonly List<NetworkApe> players = new List<NetworkApe>();

    // Your own game.
    private NetworkApe seenRef;
    private byte seenRound;
    private int shownSecond = -1;
    private float nextHeat;
    private float lavaShown = float.NaN;

    // The lava you see.
    private GameObject lava;
    private Material lavaMat;
    private Material underMat;
    private Texture2D lavaTex;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        hooked = false;
        here = null;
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
        if (boot == null || boot.GetComponent<GillaLavaRise>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaLavaRise>();
    }

    private void Awake()
    {
        here = this;
    }

    private void OnDestroy()
    {
        if (here == this) here = null;
        if (lava != null) Destroy(lava);
        if (lavaMat != null) Destroy(lavaMat);
        if (underMat != null) Destroy(underMat);
        if (lavaTex != null) Destroy(lavaTex);
    }

    // ---- Every frame ----

    private void Update()
    {
        NetworkRunner runner = GillaForkModes.Runner(NetworkBootstrap.Lobby.Lava);
        if (runner == null)
        {
            referee = Referee.Fresh;
            seenRef = null;
            seenRound = 0;
            ShowLava(false, 0f);
            return;
        }
        GillaForkModes.Players(players);
        if (runner.IsSharedModeMasterClient)
        {
            Ref();
        }
        else
        {
            referee = Referee.Fresh;
            NetworkApe me = NetworkApe.Local;
            if (me != null && me.IsLocal && me.LavaPhase != 0)
            {
                me.SetLavaRound(0, 0, 0f, 0);     // not refereeing (any more): no round on our ape
            }
        }
        Play();
    }

    // ---- Your own game ----

    // The ape the round is kept on: the one refereeing (the newest round if two think they are).
    public static NetworkApe RefereeApe(List<NetworkApe> players)
    {
        NetworkApe best = null;
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe a = players[i];
            if (a == null || a.LavaPhase == 0) continue;
            if (best == null || (byte)(a.LavaRound - best.LavaRound) < 128 && a.LavaRound != best.LavaRound) best = a;
        }
        return best;
    }

    private void Play()
    {
        NetworkApe me = NetworkApe.Local;
        NetworkApe rf = RefereeApe(players);
        byte p = rf != null ? rf.LavaPhase : (byte)0;
        bool lavaOn = p == PhasePlaying || p == PhaseOver;
        ShowLava(lavaOn, rf != null ? rf.LavaLevel : 0f);
        if (me == null || !me.IsLocal)
        {
            return;
        }
        if (p != PhasePlaying && p != PhaseOver)
        {
            me.SetLavaState(NetworkApe.LavaNotIn);
            if (p == PhaseCountdown) Countdown(rf.LavaClock);
            return;
        }
        if (p == PhasePlaying && (rf != seenRef || rf.LavaRound != seenRound))
        {
            seenRef = rf;
            seenRound = rf.LavaRound;
            shownSecond = -1;
            if (rf.LavaClock <= JoinWindow)
            {
                me.SetLavaState(NetworkApe.LavaAlive);
                GillaForkModes.Say("LAVA RISE!", "CLIMB! LAST APE OUT OF THE LAVA WINS");
                GillaForkModes.Buzz(0.6f, 0.15f);
            }
            else
            {
                me.SetLavaState(NetworkApe.LavaNotIn);
                GillaForkModes.Say("A ROUND IS ON", "WATCH - YOU'RE IN THE NEXT ONE");
            }
        }
        if (p != PhasePlaying || me.LavaState != NetworkApe.LavaAlive)
        {
            return;
        }
        Camera cam = Camera.main;
        if (cam == null)
        {
            return;
        }
        float size = Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        float level = rf.LavaLevel;
        float headY = cam.transform.position.y;
        if (Under(headY, level, size))
        {
            me.SetLavaState(NetworkApe.LavaOut);
            me.RPC_LavaFell();
            GillaForkModes.Say("YOU FELL IN THE LAVA!", "WATCH THE OTHERS - NEXT ROUND SOON");
            GillaForkModes.Buzz(1f, 0.4f);
            return;
        }
        float above = headY - level;
        if (above < 1.5f * size && Time.time >= nextHeat)
        {
            nextHeat = Time.time + 0.5f;
            GillaForkModes.Buzz(Mathf.Lerp(0.6f, 0.15f, above / (1.5f * size)), 0.08f);
        }
        int left = Mathf.Max(0, Mathf.RoundToInt(roundSeconds) - rf.LavaClock);
        if (left != shownSecond && (left == 60 || left == 30 || (left <= 5 && left > 0)))
        {
            shownSecond = left;
            GillaForkModes.Say(left + " SECONDS LEFT", Alive(players) + " APES STILL UP");
        }
    }

    private void Countdown(int secondsLeft)
    {
        if (secondsLeft != shownSecond && secondsLeft > 0 && secondsLeft <= 5)
        {
            shownSecond = secondsLeft;
            GillaForkModes.Say("LAVA IN " + secondsLeft, "GET READY TO CLIMB");
        }
    }

    // ---- The referee (the master client) ----

    private void Ref()
    {
        NetworkApe me = NetworkApe.Local;
        if (me == null || !me.IsLocal)
        {
            return;
        }
        int alive = Alive(players);
        if (referee.phase == 2 && alive > referee.peak) referee.peak = alive;
        float now = Time.time;
        Call call = Decide(players.Count, alive, now, ref referee, startDelay, roundSeconds, overFor, JoinWindow);
        switch (call)
        {
            case Call.Countdown:
                GillaForkModes.Announce("LAVA RISE", "STARTS IN " + Mathf.RoundToInt(startDelay) + " SECONDS");
                break;
            case Call.Start:
                round++;
                startLevel = StartLevel(players, Mathf.Max(MonsterPlayer.ApeSize, 0.1f));
                break;
            case Call.End:
                {
                    PlayerRef winner = PlayerRef.None;
                    int survivors = 0;
                    for (int i = 0; i < players.Count; i++)
                    {
                        if (players[i].LavaState != NetworkApe.LavaAlive) continue;
                        survivors++;
                        winner = players[i].Owner;
                    }
                    if (survivors != 1) winner = PlayerRef.None;
                    me.RPC_LavaOver(winner, (byte)Mathf.Min(survivors, 255));
                }
                break;
        }
        byte shown;
        float level = startLevel;
        int clock = 0;
        switch (referee.phase)
        {
            case 1:
                shown = PhaseCountdown;
                clock = Mathf.CeilToInt(referee.until - now);
                break;
            case 2:
                shown = PhasePlaying;
                clock = Mathf.FloorToInt(now - referee.started);
                level = LevelAt(startLevel, now - referee.started, grace, riseSpeed, riseAccel);
                break;
            case 3:
                shown = PhaseOver;
                level = me.LavaLevel;      // stays where it got to
                break;
            default:
                shown = PhaseWaiting;
                break;
        }
        me.SetLavaRound(shown, round, level, clock);
    }

    // ---- The rules, kept apart from the game so they can be tested on their own ----

    public static bool Under(float headY, float level, float apeSize)
    {
        return headY - HeadDepth * apeSize < level;
    }

    public static int Alive(List<NetworkApe> players)
    {
        int n = 0;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i] != null && players[i].LavaState == NetworkApe.LavaAlive) n++;
        }
        return n;
    }

    // How high the lava is `elapsed` seconds into a round: still for `grace`, then rising faster and faster.
    public static float LevelAt(float start, float elapsed, float grace, float speed, float accel)
    {
        float t = Mathf.Max(0f, elapsed - grace);
        return start + speed * t + accel * t * t;
    }

    // Where the lava starts: a little under the lowest player's feet.
    public static float StartLevel(List<NetworkApe> players, float apeSize)
    {
        float low = float.PositiveInfinity;
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe a = players[i];
            if (a == null) continue;
            Transform h = a.head != null ? a.head : a.transform;
            low = Mathf.Min(low, h.position.y);
        }
        if (float.IsPositiveInfinity(low))
        {
            Camera cam = Camera.main;
            low = cam != null ? cam.transform.position.y : 0f;
        }
        return FeetLevel(low, apeSize);
    }

    public static float FeetLevel(float lowestHead, float apeSize)
    {
        return lowestHead - 1.6f * apeSize - 1f;
    }

    // Coins for you when a round's over: the winner gets all, those still up at time get half.
    public static int CoinsFor(bool you, bool youWereUp, byte survivors, int winCoins)
    {
        if (you) return winCoins;
        if (youWereUp && survivors > 1) return winCoins / 2;
        return 0;
    }

    public static Call Decide(int players, int alive, float now, ref Referee st, float startDelay, float roundSeconds, float overFor, float joinWindow)
    {
        if (now < st.quietUntil)
        {
            return Call.Wait;
        }
        switch (st.phase)
        {
            case 0:     // waiting for players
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
                    return Call.Reset;
                }
                if (now < st.until)
                {
                    return Call.Wait;
                }
                st.phase = 2;
                st.started = now;
                st.until = now + roundSeconds;
                st.peak = 0;
                return Call.Start;
            case 2:     // playing
                if (now - st.started < joinWindow + 1f)
                {
                    return Call.Wait;       // players are still getting in
                }
                if (st.peak < 2 || alive <= 1 || now >= st.until)
                {
                    st.phase = 3;
                    st.until = now + overFor;
                    return Call.End;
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

    public static void Fell(NetworkApe ape)
    {
        if (ape == null || ape.IsLocal || here == null)
        {
            return;
        }
        int left = Alive(here.players);
        GillaToast.Show(1, GillaForkModes.Name(ape) + " FELL IN!", left + " STILL UP", false);
    }

    public static void RoundOver(PlayerRef winner, byte survivors)
    {
        NetworkApe me = NetworkApe.Local;
        bool you = me != null && !winner.IsNone && me.Owner == winner;
        bool up = me != null && me.LavaState == NetworkApe.LavaAlive;
        string top;
        if (!winner.IsNone)
        {
            NetworkApe w = null;
            List<NetworkApe> all = NetworkApe.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].Owner == winner) w = all[i];
            }
            top = you ? "YOU WIN!" : GillaForkModes.Name(w) + " WINS!";
        }
        else
        {
            top = survivors > 1 ? "TIME'S UP!" : "NOBODY MADE IT!";
        }
        int coins = CoinsFor(you, up, survivors, here != null ? here.winCoins : 150);
        string bottom = survivors > 1 ? survivors + " APES SURVIVED" : "THE LAVA WINS THIS TIME";
        if (you)
        {
            bottom = "LAST APE STANDING";
            GillaAchievements.Report(GillaAchievements.Stat.LavaWins);
            GillaAchievements.Report(GillaAchievements.Stat.ModeWins);
        }
        if (coins > 0)
        {
            bottom += "  +" + coins + " COINS";
            Coins.Add(coins);
            GillaForkModes.Buzz(0.8f, 0.2f);
        }
        GillaForkModes.Say(top, bottom);
    }

    // ---- The lava you see ----

    private void ShowLava(bool on, float level)
    {
        if (!on)
        {
            if (lava != null && lava.activeSelf) lava.SetActive(false);
            lavaShown = float.NaN;
            return;
        }
        if (lava == null && !MakeLava())
        {
            return;
        }
        if (!lava.activeSelf)
        {
            lava.SetActive(true);
            lavaShown = level;
            Camera c = Camera.main;
            Vector3 centre = c != null ? c.transform.position : Vector3.zero;
            lava.transform.position = new Vector3(centre.x, level, centre.z);
        }
        // Eased, so the networked height's steps don't show.
        lavaShown = float.IsNaN(lavaShown) ? level : Mathf.Lerp(lavaShown, level, 1f - Mathf.Exp(-6f * Time.deltaTime));
        Vector3 p = lava.transform.position;
        p.y = lavaShown;
        lava.transform.position = p;
        float t = Time.time;
        if (lavaMat != null)
        {
            lavaMat.SetTextureOffset("_BaseMap", new Vector2(t * 0.011f, t * 0.007f));
        }
    }

    private bool MakeLava()
    {
        Shader glow = Shader.Find("Gilla/GlowUnlit");
        if (glow == null)
        {
            glow = Shader.Find("Universal Render Pipeline/Unlit");
        }
        if (glow == null)
        {
            return false;
        }
        lavaTex = LavaTexture(64);
        lavaMat = new Material(glow) { name = "GillaLava" };
        lavaMat.SetTexture("_BaseMap", lavaTex);
        lavaMat.SetTextureScale("_BaseMap", new Vector2(60f, 60f));
        lavaMat.SetColor("_BaseColor", Color.white);
        if (lavaMat.HasProperty("_Glow")) lavaMat.SetFloat("_Glow", 2.2f);
        if (lavaMat.HasProperty("_Pulse")) lavaMat.SetFloat("_Pulse", 0.25f);
        underMat = new Material(lavaMat) { name = "GillaLavaUnder" };
        underMat.SetColor("_BaseColor", new Color(0.8f, 0.15f, 0.02f, 1f));

        lava = new GameObject("GillaLava");
        DontDestroyOnLoad(lava);
        Part("Top", lavaMat, Quaternion.identity);
        Part("Under", underMat, Quaternion.Euler(180f, 0f, 0f));   // seen from under it, once you're in
        lava.SetActive(false);
        return true;
    }

    private void Part(string name, Material mat, Quaternion turn)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Plane);
        go.name = name;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);     // nothing stands on lava
        go.transform.SetParent(lava.transform, false);
        go.transform.localRotation = turn;
        go.transform.localScale = new Vector3(60f, 1f, 60f);    // 600 m across
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // Glowing rock and molten cracks, tiling (made of whole waves across the texture).
    private static Texture2D LavaTexture(int n)
    {
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;
        tex.name = "GillaLava";
        Color32[] px = new Color32[n * n];
        float k = Mathf.PI * 2f / n;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float v = Mathf.Sin(x * k * 2f + Mathf.Sin(y * k * 3f) * 1.7f)
                        + Mathf.Sin(y * k * 2f + Mathf.Sin(x * k * 1f) * 2.1f)
                        + 0.6f * Mathf.Sin((x + y) * k * 3f);
                float hot = Mathf.Clamp01(1f - Mathf.Abs(v) * 0.55f);   // bright where the waves cross zero: cracks
                hot = hot * hot;
                Color c = Color.Lerp(new Color(0.35f, 0.04f, 0.01f), new Color(1f, 0.45f, 0.05f), hot);
                c = Color.Lerp(c, new Color(1f, 0.9f, 0.4f), Mathf.Clamp01(hot - 0.7f) * 2.5f);
                px[y * n + x] = c;
            }
        }
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return tex;
    }
}

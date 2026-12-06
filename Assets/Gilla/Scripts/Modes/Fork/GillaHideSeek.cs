// HIDE AND SEEK IN THE DARK: a lobby of its own (NetworkBootstrap.Lobby.HideSeek), joined from the
// computer's MODES page or a GillaModeButton whose Room is HIDESEEK.
//
// The lights go out for everyone. One player seeks: they're blindfolded (all black) for the first
// 30 seconds while everyone else hides, then they get the flashlight and 2.5 minutes to find them.
// Touch a hider (head or hands) to find them; found hiders seek too. Every 20 seconds or so each
// hider gives off a glimmer and a sound where they are. The seekers win if they find everyone;
// the hiders win if anyone's still hidden when time runs out.
//
// Who runs it: the room's master client is the referee (starts rounds, picks the seeker, runs the
// clock, calls the winner); each player's own game runs the darkness, the blindfold, the
// flashlight, finding and the glimmers. Each ape's role is a byte on its NetworkApe
// (NetworkApe.Modes.cs). Sets itself up on NetworkBootstrap's object.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Fusion;

[DisallowMultipleComponent]
public class GillaHideSeek : MonoBehaviour
{
    public const byte PhaseNone = 0;
    public const byte PhaseHiding = 1;
    public const byte PhaseSeeking = 2;
    public const byte PhaseOver = 3;
    private const float Quiet = 2f;          // the referee waits this long after acting, for the roles to arrive

    [Tooltip("Seconds before a round starts once there are enough players.")]
    public float startDelay = 8f;
    [Tooltip("Seconds the hiders have to hide while the seeker can't see.")]
    public float hideSeconds = 30f;
    [Tooltip("Seconds the seekers have to find everyone.")]
    public float seekSeconds = 150f;
    [Tooltip("Seconds the winner is shown before the lights come back on.")]
    public float overFor = 6f;
    [Tooltip("How close a seeker's hand must come to a hider's head or hands, metres.")]
    public float reach = 0.3f;
    [Tooltip("About how often each hider glimmers, seconds.")]
    public float glimmerEvery = 20f;
    [Tooltip("How much light is left in the dark (0 none, 1 all of it).")]
    [Range(0f, 1f)]
    public float lightLeft = 0.12f;
    [Tooltip("The darkness's shader (Gilla/Dark). Empty: borrowed from DON'T SPLASH's lobby, so a build has it.")]
    public Shader darkShader;

    public enum Call { Wait, Countdown, Start, Seek, SeekersWin, HidersWin, Reset }

    public struct Referee
    {
        public byte phase;          // 0 waiting, 1 counting down, 2 hiding, 3 seeking, 4 over
        public float until;
        public float quietUntil;

        public static Referee Fresh
        {
            get { return new Referee(); }
        }
    }

    private static bool hooked;
    private static GillaHideSeek here;
    private static byte phase;
    private static float phaseEnds;
    private Referee referee = Referee.Fresh;
    private readonly List<NetworkApe> players = new List<NetworkApe>();
    private readonly Dictionary<NetworkApe, float> foundAsked = new Dictionary<NetworkApe, float>();
    private Renderer shell;
    private Material shellMat;
    private bool lampMine;
    private float nextGlimmer;
    private int shownSecond = -1;
    private static readonly int DarkId = Shader.PropertyToID("_Dark");
    private static readonly int BeamId = Shader.PropertyToID("_Beam");

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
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
        if (boot == null || boot.GetComponent<GillaHideSeek>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaHideSeek>();
    }

    private void Awake()
    {
        here = this;
    }

    private void OnDisable()
    {
        Lights(false, false, false);
    }

    private void OnDestroy()
    {
        if (here == this) here = null;
        if (shell != null) Destroy(shell.gameObject);
        if (shellMat != null) Destroy(shellMat);
    }

    // ---- Every frame ----

    private void Update()
    {
        NetworkRunner runner = GillaForkModes.Runner(NetworkBootstrap.Lobby.HideSeek);
        if (runner == null)
        {
            referee = Referee.Fresh;
            phase = PhaseNone;
            Lights(false, false, false);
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
        byte role = me != null ? me.HideSeekRole : NetworkApe.NotSeeking;
        bool roundOn = false;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].HideSeekRole != NetworkApe.NotSeeking)
            {
                roundOn = true;
                break;
            }
        }
        bool hiding = phase == PhaseHiding && Time.time < phaseEnds;
        bool blind = role == NetworkApe.Seeker && hiding;
        bool lamp = role == NetworkApe.Seeker && !hiding && roundOn;
        Lights(roundOn, blind, lamp);
        if (!roundOn || me == null)
        {
            return;
        }
        if (blind)
        {
            int left = Mathf.CeilToInt(phaseEnds - Time.time);
            if (left != shownSecond && (left % 5 == 0 || left <= 3))
            {
                shownSecond = left;
                GillaForkModes.Say("COUNTING... " + left, "NO PEEKING");
            }
            return;
        }
        if (role == NetworkApe.Seeker && phase == PhaseSeeking)
        {
            Seek(me);
        }
        else if (role == NetworkApe.Hider && phase == PhaseSeeking && Time.time >= nextGlimmer)
        {
            nextGlimmer = Time.time + glimmerEvery * Random.Range(0.75f, 1.25f);
            if (me.head != null)
            {
                me.RPC_HideSeekPing(me.head.position);
            }
        }
    }

    // A seeker's hands on a hider: found.
    private void Seek(NetworkApe me)
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        Transform l = boot.leftHand;
        Transform r = boot.rightHand;
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe other = players[i];
            if (other == me || other.HideSeekRole != NetworkApe.Hider)
            {
                continue;
            }
            float asked;
            if (foundAsked.TryGetValue(other, out asked) && Time.time - asked < 1f)
            {
                continue;
            }
            if (GillaForkModes.Touches(l, other, reach) || GillaForkModes.Touches(r, other, reach))
            {
                foundAsked[other] = Time.time;
                other.RPC_Found(me.ownerRef);
                GillaForkModes.Buzz(0.6f, 0.08f);
                GillaForkModes.Say("FOUND " + GillaForkModes.Name(other) + "!", "");
            }
        }
    }

    // The dark (dark), all black (blind) and your flashlight (lamp).
    private void Lights(bool dark, bool blind, bool lamp)
    {
        if (lamp != lampMine)
        {
            // Only the flashlight this mode turned on is turned off again.
            if (lamp || GillaHeadlamp.Lit)
            {
                GillaHeadlamp.Set(lamp);
            }
            lampMine = lamp;
        }
        if (!dark)
        {
            if (shell != null) shell.enabled = false;
            return;
        }
        if (shell == null && !Build())
        {
            return;
        }
        shell.enabled = true;
        shellMat.SetFloat(DarkId, blind ? 0f : lightLeft);
        shellMat.SetFloat(BeamId, !blind && GillaHeadlamp.Lit ? 1f : 0f);
    }

    private bool Build()
    {
        Camera cam = Camera.main;
        Shader shader = DarkShader();
        if (cam == null || shader == null)
        {
            return false;
        }
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "HideSeek Darkness";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(cam.transform, false);
        go.transform.localScale = Vector3.one * 0.6f;
        go.layer = cam.gameObject.layer;
        shellMat = new Material(shader);
        shell = go.GetComponent<Renderer>();
        shell.sharedMaterial = shellMat;
        shell.shadowCastingMode = ShadowCastingMode.Off;
        shell.receiveShadows = false;
        return true;
    }

    private Shader DarkShader()
    {
        if (darkShader != null)
        {
            return darkShader;
        }
        GillaSplashLobby splash = Object.FindAnyObjectByType<GillaSplashLobby>(FindObjectsInactive.Include);
        if (splash != null && splash.darkShader != null)
        {
            darkShader = splash.darkShader;
            return darkShader;
        }
        darkShader = Shader.Find("Gilla/Dark");
        return darkShader;
    }

    // ---- The referee (the master client) ----

    private void Ref()
    {
        int hiders = 0, seekers = 0;
        for (int i = 0; i < players.Count; i++)
        {
            byte role = players[i].HideSeekRole;
            if (role == NetworkApe.Hider) hiders++;
            else if (role == NetworkApe.Seeker) seekers++;
        }
        Call call = Decide(players.Count, hiders, seekers, Time.time, ref referee, startDelay, hideSeconds, seekSeconds, overFor);
        switch (call)
        {
            case Call.Countdown:
                GillaForkModes.Announce("HIDE AND SEEK", "STARTS IN " + Mathf.RoundToInt(startDelay) + " SECONDS");
                break;
            case Call.Start:
                NetworkApe seeker = players[Random.Range(0, players.Count)];
                for (int i = 0; i < players.Count; i++)
                {
                    players[i].RPC_SetSeekRole(players[i] == seeker ? NetworkApe.Seeker : NetworkApe.Hider);
                }
                Broadcast(PhaseHiding, hideSeconds);
                GillaForkModes.Announce(GillaForkModes.Name(seeker) + " IS SEEKING", "LIGHTS OUT! HIDE!");
                break;
            case Call.Seek:
                Broadcast(PhaseSeeking, seekSeconds);
                GillaForkModes.Announce("READY OR NOT...", "HERE THEY COME");
                break;
            case Call.SeekersWin:
                Broadcast(PhaseOver, overFor);
                GillaForkModes.Announce("THE SEEKERS WIN!", "EVERYONE WAS FOUND");
                break;
            case Call.HidersWin:
                Broadcast(PhaseOver, overFor);
                GillaForkModes.Announce("THE HIDERS WIN!", hiders + " STAYED HIDDEN");
                break;
            case Call.Reset:
                for (int i = 0; i < players.Count; i++)
                {
                    players[i].RPC_SetSeekRole(NetworkApe.NotSeeking);
                }
                Broadcast(PhaseNone, 0f);
                break;
        }
    }

    private static void Broadcast(byte p, float seconds)
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null && me.IsLocal)
        {
            me.RPC_HideSeekPhase(p, seconds);
        }
        else
        {
            PhaseFromReferee(p, seconds);
        }
    }

    // What the referee does next. Kept apart from the game so it can be tested on its own.
    public static Call Decide(int players, int hiders, int seekers, float now, ref Referee st, float startDelay, float hideSeconds, float seekSeconds, float overFor)
    {
        if (now < st.quietUntil)
        {
            return Call.Wait;
        }
        switch (st.phase)
        {
            case 0:     // waiting for players
                if (hiders + seekers > 0)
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
                st.until = now + hideSeconds;
                st.quietUntil = now + Quiet;
                return Call.Start;
            case 2:     // hiding
            case 3:     // seeking
                if (players < 2)
                {
                    st.phase = 0;
                    st.quietUntil = now + Quiet;
                    return Call.Reset;
                }
                if (hiders == 0)
                {
                    st.phase = 4;
                    st.until = now + overFor;
                    return Call.SeekersWin;
                }
                if (seekers == 0 || (st.phase == 3 && now >= st.until))
                {
                    st.phase = 4;
                    st.until = now + overFor;
                    return Call.HidersWin;
                }
                if (st.phase == 2 && now >= st.until)
                {
                    st.phase = 3;
                    st.until = now + seekSeconds;
                    return Call.Seek;
                }
                return Call.Wait;
            default:    // over: show the winner, then the lights come back on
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
            here.nextGlimmer = Time.time + (here.glimmerEvery * Random.Range(0.5f, 1f));
        }
    }

    public static void YourRole(byte role)
    {
        if (role == NetworkApe.Seeker)
        {
            GillaForkModes.Say("YOU'RE THE SEEKER!", "COUNT IN THE DARK, THEN FIND THEM");
            GillaForkModes.Buzz(0.7f, 0.15f);
        }
        else if (role == NetworkApe.Hider)
        {
            GillaForkModes.Say("HIDE!", "THE SEEKER CAN'T SEE YET");
            GillaForkModes.Buzz(0.4f, 0.1f);
        }
    }

    public static void YouWereFound(PlayerRef by)
    {
        GillaForkModes.Say("FOUND!", "NOW HELP FIND THE REST");
        GillaForkModes.Buzz(0.8f, 0.2f);
    }

    // A hider's glimmer: a puff of light and a soft sound where they are.
    public static void Pinged(NetworkApe ape, Vector3 at)
    {
        ModMenu.Burst(at, 18, 0.6f, 0.03f, 1.2f, -0.3f);
        GillaSounds sounds = GillaSounds.Get();
        GillaSounds.SurfaceSet set = sounds != null ? sounds.For(SurfaceKind.Soft) : null;
        if (set != null)
        {
            Sfx.Play(set.clips, at, 0.8f, 1.3f, 1.6f);
        }
    }
}

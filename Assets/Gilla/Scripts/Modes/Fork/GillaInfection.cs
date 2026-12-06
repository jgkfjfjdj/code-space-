// INFECTION: a lobby of its own (NetworkBootstrap.Lobby.Infection), joined from the computer's
// MODES page or a GillaModeButton whose Room is INFECTION.
//
// One player starts infected and turns into a monster. Anyone a monster catches (dies, the way a
// monster kills an ape) comes back infected, and a monster too. The infection wins when nobody's
// left; the survivors win if anyone lasts the round (3 minutes), and with 3 or more players the
// last one standing wins outright. Then everyone's an ape again for the next game.
//
// Who runs it: the room's master client is the referee (starts games, picks who starts it, calls
// the winner); each player's own game turns them into a monster when they're infected, and marks
// them infected when they're caught. The state is one flag on each NetworkApe
// (NetworkApe.Modes.cs), so nothing is lost when the referee leaves. Sets itself up on
// NetworkBootstrap's object.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Fusion;

[DisallowMultipleComponent]
public class GillaInfection : MonoBehaviour
{
    private const float Quiet = 2f;          // the referee waits this long after acting, for the flags to arrive

    [Tooltip("The monster the infected play (MonsterCatalog's name; the first one if there's no such monster).")]
    public string monsterName = "Grinner";
    [Tooltip("Seconds before a game starts once there are enough players.")]
    public float startDelay = 8f;
    [Tooltip("How long the survivors have to last, seconds.")]
    public float roundSeconds = 180f;
    [Tooltip("Seconds the winner is shown before everyone's an ape again.")]
    public float overFor = 6f;

    public enum Call { Wait, Countdown, Start, NewZero, InfectionWins, LastSurvivor, SurvivorsWin, Reset }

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
    private static GillaInfection here;
    private Referee referee = Referee.Fresh;
    private readonly List<NetworkApe> players = new List<NetworkApe>();
    private bool madeMonster;
    private float nextTry;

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
        if (boot == null || boot.GetComponent<GillaInfection>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaInfection>();
    }

    private void Awake()
    {
        here = this;
    }

    private void OnEnable()
    {
        KillCam.Died += OnDied;
    }

    private void OnDisable()
    {
        KillCam.Died -= OnDied;
    }

    private void OnDestroy()
    {
        if (here == this) here = null;
    }

    // ---- Every frame ----

    private void Update()
    {
        NetworkRunner runner = GillaForkModes.Runner(NetworkBootstrap.Lobby.Infection);
        if (runner == null)
        {
            referee = Referee.Fresh;
            BeAnApe();
            return;
        }
        Turn();
        if (runner.IsSharedModeMasterClient)
        {
            Ref();
        }
        else
        {
            referee = Referee.Fresh;
        }
    }

    // Your own game: a monster while you're infected, an ape again when you're not.
    private void Turn()
    {
        NetworkApe me = NetworkApe.Local;
        MonsterPlayer body = MonsterPlayer.Local;
        if (me == null || body == null || Time.time < nextTry)
        {
            return;
        }
        if (KillCam.Local != null && KillCam.Local.Busy)
        {
            return;     // dying or coming back: turn once you're back
        }
        if (me.IsInfected && !MonsterPlayer.IsMonster)
        {
            nextTry = Time.time + 1f;
            int monster = MonsterNumber();
            if (monster > 0)
            {
                body.Become(monster);
                madeMonster = MonsterPlayer.IsMonster;
            }
        }
        else if (!me.IsInfected)
        {
            BeAnApe();
        }
    }

    // Only undoes a monster this mode made (not one from the owner's menu).
    private void BeAnApe()
    {
        if (!madeMonster)
        {
            return;
        }
        if (KillCam.Local != null && KillCam.Local.Busy)
        {
            return;
        }
        madeMonster = false;
        if (MonsterPlayer.IsMonster && MonsterPlayer.Local != null)
        {
            MonsterPlayer.Local.Become(0);
        }
    }

    private int MonsterNumber()
    {
        MonsterCatalog catalog = MonsterCatalog.Get();
        if (catalog == null || catalog.monsters.Length == 0)
        {
            return 0;
        }
        for (int i = 0; i < catalog.monsters.Length; i++)
        {
            if (catalog.monsters[i] != null && catalog.monsters[i].name == monsterName)
            {
                return i + 1;
            }
        }
        return 1;
    }

    // Caught while a game's on: you're infected now.
    private void OnDied()
    {
        if (GillaForkModes.Runner(NetworkBootstrap.Lobby.Infection) == null)
        {
            return;
        }
        NetworkApe me = NetworkApe.Local;
        if (me == null || me.IsInfected || !GameOn())
        {
            return;
        }
        me.InfectSelf();
    }

    // A game's on when anyone's infected.
    private bool GameOn()
    {
        GillaForkModes.Players(players);
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].IsInfected) return true;
        }
        return false;
    }

    // ---- The referee (the master client) ----

    private void Ref()
    {
        GillaForkModes.Players(players);
        int infected = 0;
        List<NetworkApe> survivors = new List<NetworkApe>();
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].IsInfected) infected++;
            else survivors.Add(players[i]);
        }
        Call call = Decide(players.Count, infected, survivors.Count, Time.time, ref referee, startDelay, roundSeconds, overFor);
        switch (call)
        {
            case Call.Countdown:
                GillaForkModes.Announce("INFECTION", "STARTS IN " + Mathf.RoundToInt(startDelay) + " SECONDS");
                break;
            case Call.Start:
            case Call.NewZero:
                if (survivors.Count == 0) break;
                NetworkApe zero = survivors[Random.Range(0, survivors.Count)];
                zero.RPC_Infect();
                GillaForkModes.Announce(GillaForkModes.Name(zero) + " IS INFECTED!", call == Call.Start ? "RUN! DON'T GET CAUGHT" : "THE INFECTION'S BACK");
                break;
            case Call.InfectionWins:
                GillaForkModes.Announce("THE INFECTION WINS!", "EVERYONE'S INFECTED");
                break;
            case Call.LastSurvivor:
                GillaForkModes.Announce(GillaForkModes.Name(survivors[0]) + " SURVIVED!", "LAST ONE STANDING");
                break;
            case Call.SurvivorsWin:
                GillaForkModes.Announce("THE SURVIVORS WIN!", survivors.Count + " MADE IT");
                break;
            case Call.Reset:
                for (int i = 0; i < players.Count; i++)
                {
                    players[i].RPC_InfectionNewGame();
                }
                break;
        }
    }

    // What the referee does next. Kept apart from the game so it can be tested on its own.
    public static Call Decide(int players, int infected, int survivors, float now, ref Referee st, float startDelay, float roundSeconds, float overFor)
    {
        if (now < st.quietUntil)
        {
            return Call.Wait;
        }
        switch (st.phase)
        {
            case 0:     // waiting for players
                if (infected > 0)
                {
                    // Left over (a new referee, or a game whose referee left): start clean.
                    st.quietUntil = now + Quiet;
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
                if (survivors == 0)
                {
                    st.phase = 3;
                    st.until = now + overFor;
                    return Call.InfectionWins;
                }
                if (infected == 0)
                {
                    // Whoever had it left: someone new gets it.
                    st.quietUntil = now + Quiet;
                    return Call.NewZero;
                }
                if (survivors == 1 && players >= 3)
                {
                    st.phase = 3;
                    st.until = now + overFor;
                    return Call.LastSurvivor;
                }
                if (now >= st.until)
                {
                    st.phase = 3;
                    st.until = now + overFor;
                    return Call.SurvivorsWin;
                }
                return Call.Wait;
            default:    // over: show the winner, then everyone's an ape again
                if (now < st.until)
                {
                    return Call.Wait;
                }
                st.phase = 0;
                st.quietUntil = now + Quiet;
                return Call.Reset;
        }
    }

    // ---- Your own game ----

    public static void YouAreInfected(bool first)
    {
        GillaForkModes.Say(first ? "YOU'RE PATIENT ZERO!" : "YOU'RE INFECTED!", "CATCH THE SURVIVORS");
        GillaForkModes.Buzz(0.8f, 0.2f);
    }
}

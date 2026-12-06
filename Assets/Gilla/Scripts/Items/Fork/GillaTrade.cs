// Redux addition: player trading, done on the computer's TRADE page (GillaComputer.Trade.cs).
//
// What can be traded: what you've kept in your stash (GillaStashSave, by label) and your pets
// (GillaPets). Not coins or bolts: those are kept by the server, which has no trade handler.
//
// How a trade goes:
//  1. You pick a player near you (within Reach) and they pick you: the trade is open.
//  2. Each of you puts things in (your offer, NetworkApe.TradeOffer); both of you see both offers.
//  3. Each presses ENTER to agree. What you agree to is a hash of both offers (Deal), so any change to
//     either offer undoes both agreements.
//  4. When your game sees you both agree to the same deal, it checks you still have what you're giving
//     and have room for what you're getting, then makes the swap on your side: takes your things out,
//     puts theirs in. Theirs does the same on their side. Each then marks the deal done (TradeDone), and
//     once both are done each tidies its side away.
// Walking away (further than Reach), leaving, or OPTION 1 on the page calls it off.
//
// Each game makes its own side of the swap, the way the stash is kept by each player's own game; the
// server doesn't check it. If one game stops in the middle (closed right then), the two sides can end
// up different.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Fusion;

[DisallowMultipleComponent]
public class GillaTrade : MonoBehaviour
{
    public const float Reach = 6f;           // m between heads, to start a trade and to keep it going
    public const int MostEntries = 8;        // kinds of thing in one offer
    private const float TidyAfter = 10f;     // s to wait for the other side to finish before tidying anyway

    // ---- An offer ----

    public sealed class Offer
    {
        public readonly List<KeyValuePair<string, int>> items = new List<KeyValuePair<string, int>>();
        public readonly List<int> pets = new List<int>();

        public bool Empty
        {
            get { return items.Count == 0 && pets.Count == 0; }
        }

        public int ItemCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < items.Count; i++) n += items[i].Value;
                return n;
            }
        }

        public int CountOf(string label)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Key == label) return items[i].Value;
            }
            return 0;
        }

        public void Add(string label, int n)
        {
            if (string.IsNullOrEmpty(label) || n <= 0) return;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Key == label)
                {
                    items[i] = new KeyValuePair<string, int>(label, items[i].Value + n);
                    return;
                }
            }
            items.Add(new KeyValuePair<string, int>(label, n));
        }

        public bool Remove(string label)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Key != label) continue;
                if (items[i].Value > 1) items[i] = new KeyValuePair<string, int>(label, items[i].Value - 1);
                else items.RemoveAt(i);
                return true;
            }
            return false;
        }

        // "LABEL=count|LABEL=count|=petKind" (labels can't hold '=' or '|': the stash keeps them out).
        public string Encode()
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (b.Length > 0) b.Append('|');
                b.Append(items[i].Key).Append('=').Append(items[i].Value);
            }
            for (int i = 0; i < pets.Count; i++)
            {
                if (b.Length > 0) b.Append('|');
                b.Append('=').Append(pets[i]);
            }
            return b.ToString();
        }

        // Anything odd in it is left out: unknown pets, nonsense counts, more than MostEntries kinds.
        public static Offer Decode(string s, int petKinds, int mostOfOne)
        {
            Offer o = new Offer();
            if (string.IsNullOrEmpty(s)) return o;
            string[] parts = s.Split('|');
            for (int i = 0; i < parts.Length && o.items.Count + o.pets.Count < MostEntries; i++)
            {
                string p = parts[i];
                int eq = p.LastIndexOf('=');
                if (eq < 0) continue;
                int n;
                if (!int.TryParse(p.Substring(eq + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n)) continue;
                if (eq == 0)
                {
                    if (n >= 1 && n <= petKinds && !o.pets.Contains(n)) o.pets.Add(n);
                    continue;
                }
                string label = p.Substring(0, eq).Trim();
                if (label.Length == 0 || label.Length > 32 || label.IndexOf('=') >= 0) continue;
                if (n < 1 || n > mostOfOne) continue;
                int had = o.CountOf(label);
                if (had > 0) n = Math.Min(n, mostOfOne - had);
                if (n > 0) o.Add(label, n);
            }
            return o;
        }

        public string Describe(Func<int, string> petName)
        {
            if (Empty) return "NOTHING";
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (b.Length > 0) b.Append(", ");
                if (items[i].Value > 1) b.Append(items[i].Value).Append(' ');
                b.Append(items[i].Key.ToUpperInvariant());
            }
            for (int i = 0; i < pets.Count; i++)
            {
                if (b.Length > 0) b.Append(", ");
                b.Append(petName != null ? petName(pets[i]) : "PET " + pets[i]).Append(" (PET)");
            }
            return b.ToString();
        }
    }

    // ---- The rules, kept apart from the game so they can be tested on their own ----

    // What two players agree to: the same number on both games (it doesn't matter who works it out).
    public static int Deal(int playerA, string offerA, int playerB, string offerB)
    {
        if (playerB < playerA)
        {
            int t = playerA; playerA = playerB; playerB = t;
            string s = offerA; offerA = offerB; offerB = s;
        }
        string all = playerA + ":" + (offerA ?? "") + "#" + playerB + ":" + (offerB ?? "");
        unchecked
        {
            uint h = 2166136261u;
            for (int i = 0; i < all.Length; i++)
            {
                h ^= all[i];
                h *= 16777619u;
            }
            int d = (int)h;
            return d == 0 ? 1 : d;
        }
    }

    // Whether this swap can be made on your side ("" yes, else why not).
    //  have: how many of a label your stash has; owns: whether you own a pet;
    //  total: everything in your stash; most / mostOfOne: the stash's limits.
    public static string Check(Offer mine, Offer theirs, Func<string, int> have, Func<int, bool> owns, int total, int most, int mostOfOne)
    {
        if (mine.Empty && theirs.Empty) return "NOTHING TO TRADE";
        for (int i = 0; i < mine.items.Count; i++)
        {
            if (have(mine.items[i].Key) < mine.items[i].Value) return "YOU DON'T HAVE " + mine.items[i].Key.ToUpperInvariant();
        }
        for (int i = 0; i < mine.pets.Count; i++)
        {
            if (!owns(mine.pets[i])) return "YOU DON'T OWN THAT PET";
        }
        if (total - mine.ItemCount + theirs.ItemCount > most) return "NO ROOM IN YOUR STASH";
        for (int i = 0; i < theirs.items.Count; i++)
        {
            string l = theirs.items[i].Key;
            if (have(l) - mine.CountOf(l) + theirs.items[i].Value > mostOfOne) return "TOO MANY " + l.ToUpperInvariant();
        }
        for (int i = 0; i < theirs.pets.Count; i++)
        {
            if (owns(theirs.pets[i]) && !mine.pets.Contains(theirs.pets[i])) return "YOU HAVE THAT PET ALREADY";
        }
        return "";
    }

    public static bool Near(Vector3 a, Vector3 b)
    {
        return (a - b).sqrMagnitude <= Reach * Reach;
    }

    // ---- Setting itself up ----

    private static bool hooked;
    private static GillaTrade here;

    // What's shown on the TRADE page (and kept for its redraws).
    public static string Said { get; private set; } = "";

    private readonly List<NetworkApe> players = new List<NetworkApe>();
    private readonly HashSet<PlayerRef> told = new HashSet<PlayerRef>();
    private readonly List<string> added = new List<string>();   // what you put in, in order (for BACK): a label, or "=kind"
    private float doneAt;
    private float nextState;
    private string shown = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        hooked = false;
        here = null;
        Said = "";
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
        if (boot == null || boot.GetComponent<GillaTrade>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaTrade>();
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
        NetworkApe me = Me();
        if (me == null)
        {
            told.Clear();
            added.Clear();
            return;
        }
        GillaForkModes.Players(players);
        NoticeAsks(me);
        Keep(me);
        if (Time.unscaledTime < nextState)
        {
            return;
        }
        nextState = Time.unscaledTime + 0.25f;     // the page needn't hear sooner (and it saves making strings)
        string now = State(me);
        if (now != shown)
        {
            shown = now;
            GillaComputer.TradeChanged();
        }
    }

    private static NetworkApe Me()
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (boot == null || boot.Joining || boot.Runner == null || !boot.Runner.IsRunning) return null;
        NetworkApe me = NetworkApe.Local;
        return me != null && me.IsLocal && me.Object != null && me.Object.IsValid ? me : null;
    }

    private NetworkApe Find(PlayerRef who)
    {
        if (who.IsNone) return null;
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i] != null && players[i].Owner == who) return players[i];
        }
        return null;
    }

    private static Vector3 HeadOf(NetworkApe a)
    {
        if (a.IsLocal && Camera.main != null) return Camera.main.transform.position;
        return a.head != null ? a.head.position : a.transform.position;
    }

    // Someone picked you: tell you once (till they stop).
    private void NoticeAsks(NetworkApe me)
    {
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe a = players[i];
            if (a == null || a == me) continue;
            bool asks = a.TradeWith == me.Owner && me.TradeWith != a.Owner;
            if (asks && told.Add(a.Owner))
            {
                GillaToast.Show(1, GillaForkModes.Name(a) + " WANTS TO TRADE", "PICK THEM ON THE COMPUTER'S TRADE PAGE", false);
            }
            else if (!asks)
            {
                told.Remove(a.Owner);
            }
        }
    }

    // Keeps your side of the trade going: calls it off, drops a stale agreement, makes the swap, tidies up.
    private void Keep(NetworkApe me)
    {
        if (me.TradeWith.IsNone)
        {
            if (me.TradeOffer.Length > 0 || me.TradeAgree != 0 || me.TradeDone != 0)
            {
                me.SetTrade(PlayerRef.None, "", 0, 0);
            }
            added.Clear();
            return;
        }
        NetworkApe them = Find(me.TradeWith);
        if (them == null)
        {
            CallOff(me, me.TradeDone != 0 ? "TRADE DONE!" : "THEY LEFT");
            return;
        }
        int deal = Deal(me.Owner.PlayerId, me.TradeOffer, them.Owner.PlayerId, them.TradeOffer);
        if (me.TradeDone != 0)
        {
            // Your side's done: wait for theirs, then tidy away.
            if (them.TradeDone == me.TradeDone || them.TradeWith != me.Owner || Time.time - doneAt > TidyAfter)
            {
                CallOff(me, "TRADE DONE!");
            }
            return;
        }
        if (!Near(HeadOf(me), HeadOf(them)))
        {
            CallOff(me, "TOO FAR APART - TRADE OFF");
            return;
        }
        if (them.TradeWith != me.Owner)
        {
            if (me.TradeAgree != 0) me.SetTrade(me.TradeWith, me.TradeOffer, 0, 0);
            return;     // not open (yet)
        }
        if (me.TradeAgree != 0 && me.TradeAgree != deal)
        {
            me.SetTrade(me.TradeWith, me.TradeOffer, 0, 0);     // an offer changed: agree again
            Said = "OFFERS CHANGED - AGREE AGAIN";
            return;
        }
        if (me.TradeAgree == deal && (them.TradeAgree == deal || them.TradeDone == deal))
        {
            Swap(me, them, deal);
        }
    }

    private void Swap(NetworkApe me, NetworkApe them, int deal)
    {
        Offer mine = Mine(me);
        Offer theirs = Theirs(them);
        string why = CheckHere(mine, theirs);
        if (why.Length > 0)
        {
            me.SetTrade(me.TradeWith, me.TradeOffer, 0, 0);
            Said = why;
            return;
        }
        for (int i = 0; i < mine.items.Count; i++)
        {
            for (int n = 0; n < mine.items[i].Value; n++) GillaStashSave.Take(mine.items[i].Key);
        }
        for (int i = 0; i < mine.pets.Count; i++) GillaPets.Revoke(mine.pets[i]);
        for (int i = 0; i < theirs.items.Count; i++)
        {
            for (int n = 0; n < theirs.items[i].Value; n++) GillaStashSave.Add(theirs.items[i].Key);
        }
        for (int i = 0; i < theirs.pets.Count; i++) GillaPets.Grant(theirs.pets[i]);
        me.SetTrade(me.TradeWith, me.TradeOffer, deal, deal);
        doneAt = Time.time;
        added.Clear();
        Said = "TRADE DONE!";
        GillaAchievements.Report(GillaAchievements.Stat.Trades);
        GillaToast.Show(1, "TRADE DONE!", "YOU GOT " + theirs.Describe(PetName), false);
        GillaForkModes.Buzz(0.6f, 0.15f);
    }

    private void CallOff(NetworkApe me, string why)
    {
        me.SetTrade(PlayerRef.None, "", 0, 0);
        added.Clear();
        Said = why;
    }

    private static Offer Mine(NetworkApe me)
    {
        return Offer.Decode(me.TradeOffer, GillaPets.Count, GillaStashSave.MostOfOne);
    }

    private static Offer Theirs(NetworkApe them)
    {
        return Offer.Decode(them.TradeOffer, GillaPets.Count, GillaStashSave.MostOfOne);
    }

    private static string CheckHere(Offer mine, Offer theirs)
    {
        return Check(mine, theirs, GillaStashSave.CountOf, GillaPets.Owns, GillaStashSave.Count, GillaStashSave.Most, GillaStashSave.MostOfOne);
    }

    public static string PetName(int kind)
    {
        return kind > 0 && kind < GillaPets.Pets.Length ? GillaPets.Pets[kind].name : "PET";
    }

    // ---- What the TRADE page asks for ----

    public enum Stage { NoRoom, Picking, Waiting, Open, Done }

    public static Stage StageNow
    {
        get
        {
            NetworkApe me = Me();
            if (me == null || here == null) return Stage.NoRoom;
            if (me.TradeWith.IsNone) return Stage.Picking;
            if (me.TradeDone != 0) return Stage.Done;
            NetworkApe them = here.Find(me.TradeWith);
            return them != null && them.TradeWith == me.Owner ? Stage.Open : Stage.Waiting;
        }
    }

    // The players near enough to trade with, nearest first (at most `most`).
    public static List<NetworkApe> Nearby(int most)
    {
        List<NetworkApe> near = new List<NetworkApe>();
        NetworkApe me = Me();
        if (me == null || here == null) return near;
        Vector3 at = HeadOf(me);
        for (int i = 0; i < here.players.Count; i++)
        {
            NetworkApe a = here.players[i];
            if (a != null && a != me && Near(at, HeadOf(a))) near.Add(a);
        }
        near.Sort((x, y) => (HeadOf(x) - at).sqrMagnitude.CompareTo((HeadOf(y) - at).sqrMagnitude));
        if (near.Count > most) near.RemoveRange(most, near.Count - most);
        return near;
    }

    public static NetworkApe Partner
    {
        get
        {
            NetworkApe me = Me();
            return me != null && here != null ? here.Find(me.TradeWith) : null;
        }
    }

    public static bool Asks(NetworkApe a)
    {
        NetworkApe me = Me();
        return me != null && a != null && a.TradeWith == me.Owner;
    }

    public static void Pick(NetworkApe a)
    {
        NetworkApe me = Me();
        if (me == null || a == null || a == me) return;
        me.SetTrade(a.Owner, "", 0, 0);
        if (here != null) here.added.Clear();
        Said = a.TradeWith == me.Owner ? "TRADE OPEN" : "ASKED " + GillaForkModes.Name(a);
    }

    public static void CallOff()
    {
        NetworkApe me = Me();
        if (me == null || here == null) return;
        here.CallOff(me, "TRADE CALLED OFF");
    }

    // The things you could put in: (what the page shows, what's added) - stash labels, then pets you own.
    public static List<KeyValuePair<string, string>> Things()
    {
        List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
        NetworkApe me = Me();
        Offer mine = me != null ? Mine(me) : new Offer();
        IReadOnlyList<(string label, int count)> items = GillaStashSave.Items;
        for (int i = 0; i < items.Count; i++)
        {
            int left = items[i].count - mine.CountOf(items[i].label);
            if (left > 0) list.Add(new KeyValuePair<string, string>(items[i].label.ToUpperInvariant() + " x" + left, items[i].label));
        }
        for (int k = 1; k <= GillaPets.Count; k++)
        {
            if (GillaPets.Owns(k) && !mine.pets.Contains(k)) list.Add(new KeyValuePair<string, string>(PetName(k) + " (PET)", "=" + k));
        }
        return list;
    }

    public static void Put(string token)
    {
        NetworkApe me = Me();
        if (me == null || here == null || StageNow != Stage.Open || string.IsNullOrEmpty(token)) return;
        Offer mine = Mine(me);
        if (token[0] == '=')
        {
            int k;
            if (!int.TryParse(token.Substring(1), out k) || !GillaPets.Owns(k) || mine.pets.Contains(k)) return;
            mine.pets.Add(k);
        }
        else
        {
            if (GillaStashSave.CountOf(token) <= mine.CountOf(token)) return;
            mine.Add(token, 1);
        }
        string s = mine.Encode();
        if (s.Length > NetworkApe.TradeOfferLength || mine.items.Count + mine.pets.Count > MostEntries)
        {
            Said = "YOUR OFFER IS FULL";
            return;
        }
        here.added.Add(token);
        me.SetTrade(me.TradeWith, s, 0, 0);
        Said = "";
    }

    public static void TakeBack()
    {
        NetworkApe me = Me();
        if (me == null || here == null || StageNow != Stage.Open) return;
        Offer mine = Mine(me);
        string token = here.added.Count > 0 ? here.added[here.added.Count - 1] : null;
        if (token != null) here.added.RemoveAt(here.added.Count - 1);
        bool took = false;
        if (token != null && token[0] == '=')
        {
            int k;
            if (int.TryParse(token.Substring(1), out k)) took = mine.pets.Remove(k);
        }
        else if (token != null)
        {
            took = mine.Remove(token);
        }
        if (!took)
        {
            // Nothing remembered: take the last thing in the offer.
            if (mine.pets.Count > 0) mine.pets.RemoveAt(mine.pets.Count - 1);
            else if (mine.items.Count > 0) mine.Remove(mine.items[mine.items.Count - 1].Key);
        }
        me.SetTrade(me.TradeWith, mine.Encode(), 0, 0);
        Said = "";
    }

    public static void Agree()
    {
        NetworkApe me = Me();
        NetworkApe them = Partner;
        if (me == null || them == null || StageNow != Stage.Open) return;
        Offer mine = Mine(me);
        Offer theirs = Theirs(them);
        string why = CheckHere(mine, theirs);
        if (why.Length > 0)
        {
            Said = why;
            return;
        }
        me.SetTrade(me.TradeWith, me.TradeOffer, Deal(me.Owner.PlayerId, me.TradeOffer, them.Owner.PlayerId, them.TradeOffer), 0);
        Said = them.TradeAgree != 0 ? "" : "WAITING FOR THEM TO AGREE";
    }

    public static string YourOffer()
    {
        NetworkApe me = Me();
        return me != null ? Mine(me).Describe(PetName) : "";
    }

    public static string TheirOffer()
    {
        NetworkApe them = Partner;
        return them != null ? Theirs(them).Describe(PetName) : "";
    }

    public static bool YouAgreed
    {
        get
        {
            NetworkApe me = Me();
            return me != null && me.TradeAgree != 0;
        }
    }

    public static bool TheyAgreed
    {
        get
        {
            NetworkApe me = Me();
            NetworkApe them = Partner;
            return me != null && them != null && them.TradeAgree != 0
                && them.TradeAgree == Deal(me.Owner.PlayerId, me.TradeOffer, them.Owner.PlayerId, them.TradeOffer);
        }
    }

    // For the page's redraws: changes whenever anything it shows does.
    public static string State()
    {
        NetworkApe me = Me();
        return here != null && me != null ? here.State(me) : "";
    }

    private string State(NetworkApe me)
    {
        NetworkApe them = Find(me.TradeWith);
        StringBuilder b = new StringBuilder();
        b.Append(me.TradeWith.PlayerId).Append(',').Append(me.TradeOffer).Append(',').Append(me.TradeAgree).Append(',').Append(me.TradeDone);
        if (them != null) b.Append(';').Append(them.TradeWith.PlayerId).Append(',').Append(them.TradeOffer).Append(',').Append(them.TradeAgree);
        b.Append(';').Append(Said).Append(';').Append(GillaStashSave.Count);
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe a = players[i];
            if (a != null && a != me && a.TradeWith == me.Owner) b.Append('+').Append(a.Owner.PlayerId);
        }
        return b.ToString();
    }
}

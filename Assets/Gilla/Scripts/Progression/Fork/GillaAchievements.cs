// Redux addition: achievements, lifetime goals that each unlock a badge. Wear one badge (the computer's
// BADGES page) and it floats over your head for everyone to see (GillaWearables, NetworkApe.Wear.cs).
// The counts are kept with the fork's progress (GillaForkSave: the device and the account), as "a<stat>".
// Where they're counted:
//   - most of them from what daily quests already count (GillaQuests.Report -> FromQuest);
//   - ore you break (GillaOreField.Broke), fish you land (GillaFishing), trades (GillaTrade), crafting
//     (GillaCrafting), your pet's level (GillaPets), your login streak (GillaStreak), stash space
//     (GillaStashUpgrades), Gun PvP shots that kill (GillaGunPvp);
//   - mode wins from the referee's end-of-round words (NetworkApe.RPC_ModeSay -> HeardModeEnd), read
//     against your own role, and from Lava Rise and Mining Rush paying you as a winner.
using System;
using UnityEngine;

public static class GillaAchievements
{
    public enum Stat
    {
        Backflips = 0,
        Emotes = 1,
        HighFives = 2,
        EggHits = 3,
        Dynamite = 4,
        Recycled = 5,
        Doors = 6,
        Metres = 7,
        OreMined = 8,
        FishCaught = 9,
        GoldenFish = 10,
        Trades = 11,
        Crafts = 12,
        PetLevel = 13,     // the highest level any pet of yours has reached (Max)
        Streak = 14,       // the longest daily streak (Max)
        ModeWins = 15,
        LavaWins = 16,
        PvpKills = 17,
        StashLevel = 18,   // (Max)
    }

    public enum Shape : byte
    {
        Gem = 0,
        Orb = 1,
        Coin = 2,
        Star = 3,
        Diamond = 4,
    }

    public struct Achievement
    {
        public string name;
        public string text;
        public Stat stat;
        public int goal;
        public Shape shape;
        public Color colour;
    }

    // Badges are numbered from 1 (0: none), in this order: new ones go on the end only.
    public static readonly Achievement[] All =
    {
        new Achievement { name = "FLIPPER", text = "DO 100 BACKFLIPS", stat = Stat.Backflips, goal = 100, shape = Shape.Star, colour = new Color(0.3f, 0.8f, 1f) },
        new Achievement { name = "SHOWOFF", text = "SEND 100 EMOTES", stat = Stat.Emotes, goal = 100, shape = Shape.Orb, colour = new Color(1f, 0.45f, 0.8f) },
        new Achievement { name = "BEST BUDS", text = "GIVE 50 HIGH FIVES", stat = Stat.HighFives, goal = 50, shape = Shape.Coin, colour = new Color(1f, 0.75f, 0.3f) },
        new Achievement { name = "EGGSPERT", text = "HIT 10 APES WITH EGGS", stat = Stat.EggHits, goal = 10, shape = Shape.Orb, colour = new Color(1f, 0.97f, 0.85f) },
        new Achievement { name = "DEMOLITION", text = "LIGHT 25 DYNAMITE", stat = Stat.Dynamite, goal = 25, shape = Shape.Diamond, colour = new Color(1f, 0.25f, 0.15f) },
        new Achievement { name = "RECYCLER", text = "RECYCLE 250 THINGS", stat = Stat.Recycled, goal = 250, shape = Shape.Coin, colour = new Color(0.3f, 0.95f, 0.4f) },
        new Achievement { name = "DOORMAN", text = "OPEN 100 DOORS", stat = Stat.Doors, goal = 100, shape = Shape.Gem, colour = new Color(1f, 0.85f, 0.1f) },
        new Achievement { name = "EXPLORER", text = "TRAVEL 50 KM", stat = Stat.Metres, goal = 50000, shape = Shape.Star, colour = new Color(0.55f, 1f, 0.6f) },
        new Achievement { name = "MINER", text = "BREAK 500 ORE", stat = Stat.OreMined, goal = 500, shape = Shape.Gem, colour = new Color(0.75f, 0.45f, 0.25f) },
        new Achievement { name = "ANGLER", text = "CATCH 50 FISH", stat = Stat.FishCaught, goal = 50, shape = Shape.Orb, colour = new Color(0.2f, 0.55f, 1f) },
        new Achievement { name = "GOLDEN CATCH", text = "CATCH A GOLDEN GILLAFISH", stat = Stat.GoldenFish, goal = 1, shape = Shape.Star, colour = new Color(1f, 0.72f, 0.05f) },
        new Achievement { name = "TRADER", text = "FINISH 10 TRADES", stat = Stat.Trades, goal = 10, shape = Shape.Coin, colour = new Color(0.6f, 0.9f, 0.9f) },
        new Achievement { name = "CRAFTER", text = "CRAFT 5 COSMETICS", stat = Stat.Crafts, goal = 5, shape = Shape.Diamond, colour = new Color(0.7f, 0.4f, 1f) },
        new Achievement { name = "PET PAL", text = "RAISE A PET TO LEVEL 10", stat = Stat.PetLevel, goal = 10, shape = Shape.Orb, colour = new Color(0.4f, 1f, 0.8f) },
        new Achievement { name = "LOYAL", text = "A 7 DAY LOGIN STREAK", stat = Stat.Streak, goal = 7, shape = Shape.Star, colour = new Color(1f, 0.55f, 0.1f) },
        new Achievement { name = "CHAMPION", text = "WIN 25 MODE ROUNDS", stat = Stat.ModeWins, goal = 25, shape = Shape.Diamond, colour = new Color(1f, 0.85f, 0.35f) },
        new Achievement { name = "FLOOR IS LAVA", text = "WIN 5 LAVA RISE ROUNDS", stat = Stat.LavaWins, goal = 5, shape = Shape.Gem, colour = new Color(1f, 0.4f, 0.05f) },
        new Achievement { name = "SHARPSHOOTER", text = "100 GUN PVP KILLS", stat = Stat.PvpKills, goal = 100, shape = Shape.Diamond, colour = new Color(0.9f, 0.1f, 0.2f) },
        new Achievement { name = "HOARDER", text = "MAX OUT YOUR STASH SPACE", stat = Stat.StashLevel, goal = 4, shape = Shape.Coin, colour = new Color(0.85f, 0.85f, 0.95f) },
    };

    // A badge unlocked: (its number, from 1). GillaAchievementsToast shows it.
    public static event Action<int> Unlocked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        Unlocked = null;
    }

    private static string Key(Stat s)
    {
        return "a" + (int)s;
    }

    public static int CountOf(Stat s)
    {
        return GillaForkSave.Get(Key(s));
    }

    public static bool Done(int badge)
    {
        if (badge < 1 || badge > All.Length) return false;
        Achievement a = All[badge - 1];
        return CountOf(a.stat) >= a.goal;
    }

    public static int DoneCount
    {
        get
        {
            int n = 0;
            for (int i = 1; i <= All.Length; i++) if (Done(i)) n++;
            return n;
        }
    }

    // ---- Counting ----

    public static void Report(Stat s, int amount = 1)
    {
        if (amount <= 0) return;
        int before = CountOf(s);
        long after = (long)before + amount;
        Raised(s, before, (int)Math.Min(after, int.MaxValue));
    }

    // For a best-so-far (a level, a streak).
    public static void Max(Stat s, int value)
    {
        int before = CountOf(s);
        if (value > before) Raised(s, before, value);
    }

    private static void Raised(Stat s, int before, int after)
    {
        GillaForkSave.Set(Key(s), after);
        for (int i = 0; i < All.Length; i++)
        {
            if (All[i].stat == s && Crossed(before, after, All[i].goal) && Unlocked != null)
            {
                Unlocked(i + 1);
            }
        }
    }

    // Whether going from `before` to `after` reaches the goal for the first time.
    public static bool Crossed(int before, int after, int goal)
    {
        return before < goal && after >= goal;
    }

    // What the daily quests count, for the ones that are the same thing.
    public static bool FromQuest(GillaQuests.Stat q, out Stat s)
    {
        switch (q)
        {
            case GillaQuests.Stat.Backflips: s = Stat.Backflips; return true;
            case GillaQuests.Stat.Emotes: s = Stat.Emotes; return true;
            case GillaQuests.Stat.HighFives: s = Stat.HighFives; return true;
            case GillaQuests.Stat.EggHits: s = Stat.EggHits; return true;
            case GillaQuests.Stat.DynamiteLit: s = Stat.Dynamite; return true;
            case GillaQuests.Stat.Recycle: s = Stat.Recycled; return true;
            case GillaQuests.Stat.Doors: s = Stat.Doors; return true;
            case GillaQuests.Stat.Metres: s = Stat.Metres; return true;
        }
        s = Stat.Backflips;
        return false;
    }

    // GillaQuests.Report calls this with everything it counts (whether a quest wants it or not).
    public static void Quest(GillaQuests.Stat q, int amount)
    {
        Stat s;
        if (amount > 0 && FromQuest(q, out s)) Report(s, amount);
        GillaPets.QuestDone(q);
    }

    // A referee's end-of-round words (RPC_ModeSay, on everyone's game): a win if they name your side.
    public static void HeardModeEnd(string top)
    {
        NetworkApe me = NetworkApe.Local;
        if (me == null || string.IsNullOrEmpty(top)) return;
        string name = string.IsNullOrEmpty(me.PlayerName) ? "" : GillaForkModes.Name(me);
        if (WonRound(top, me.FreezeRole, me.HideSeekRole, name)) Report(Stat.ModeWins);
    }

    // Pure: whether a round's end line is a win for you, given your roles and name.
    public static bool WonRound(string top, byte freezeRole, byte seekRole, string myName)
    {
        switch (top)
        {
            case "THE TAGGERS WIN!": return freezeRole == NetworkApe.Tagging;
            case "THE RUNNERS WIN!": return freezeRole == NetworkApe.Running || freezeRole == NetworkApe.FrozenStiff;
            case "THE SEEKERS WIN!": return seekRole == NetworkApe.Seeker;
            case "THE HIDERS WIN!": return seekRole == NetworkApe.Hider;
        }
        // Hot Potato: "<NAME> WINS!"
        return !string.IsNullOrEmpty(myName) && top == myName + " WINS!";
    }

    // ---- The badge you wear (0: none) ----

    public static int Worn
    {
        get
        {
            int b = GillaForkSave.Get(GillaForkSave.WornBadge);
            return Done(b) ? b : 0;
        }
    }

    // Wear a badge you've unlocked (the one you wear: take it off). What to say.
    public static string Wear(int badge)
    {
        if (badge < 1 || badge > All.Length) return "";
        if (!Done(badge)) return "NOT UNLOCKED YET";
        if (Worn == badge)
        {
            GillaForkSave.Set(GillaForkSave.WornBadge, 0);
            return "BADGE TAKEN OFF";
        }
        GillaForkSave.Set(GillaForkSave.WornBadge, badge);
        return "WEARING " + All[badge - 1].name;
    }
}

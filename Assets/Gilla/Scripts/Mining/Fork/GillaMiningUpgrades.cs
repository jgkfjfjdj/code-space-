// Redux addition: mining upgrades, bought with bolts on the computer's UPGRADE page (GillaComputer.Upgrades.cs).
//   POWER   - more damage per strike of your pickaxe (GillaMinePick.Hit -> Power), still capped at the ore
//             field's MostPerHit (24), so the network's sanity check never throws a hit away.
//   FORTUNE - more bolts for ore and crystal you recycle (GillaRecycler.Pay -> FortuneBonus).
//   HASTE   - a shorter wait between strikes (GillaMinePick's Again -> Haste).
// Levels are kept on this device (PlayerPrefs "GillaUp<Name>"); the bolts are spent through Coins.SpendBolts,
// which tells the economy (or the old cloud save) like any other bolt purchase.
using UnityEngine;

public static class GillaMiningUpgrades
{
    public enum Kind
    {
        Power,
        Fortune,
        Haste
    }

    public const int MaxLevel = 5;
    public const int MostPerHit = 24;     // GillaOreField.MostPerHit

    public static readonly string[] Names = { "POWER", "FORTUNE", "HASTE" };
    public static readonly string[] Blurbs = { "+25% pick damage", "+10% ore bolts", "-10% strike wait" };

    // Bolts for the next level, from the level you have (0 -> 1 costs Prices[0]).
    public static readonly int[] Prices = { 200, 500, 1200, 2500, 5000 };

    private static readonly int[] levels = new int[3];
    private static bool loaded;

    public static event System.Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        loaded = false;
        Changed = null;
    }

    private static string Key(Kind k)
    {
        return "GillaUp" + Names[(int)k];
    }

    private static void Load()
    {
        if (loaded)
        {
            return;
        }
        loaded = true;
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = Mathf.Clamp(PlayerPrefs.GetInt(Key((Kind)i), 0), 0, MaxLevel);
        }
    }

    public static int Level(Kind k)
    {
        Load();
        return levels[(int)k];
    }

    // What the next level costs, or -1 at the top.
    public static int PriceOf(int level)
    {
        return level < 0 || level >= Prices.Length || level >= MaxLevel ? -1 : Prices[level];
    }

    // Buy the next level of one: false (and why) if it's maxed or you're short of bolts.
    public static bool Buy(Kind k, out string why)
    {
        Load();
        int have = levels[(int)k];
        int price = PriceOf(have);
        if (price < 0)
        {
            why = "MAXED OUT";
            return false;
        }
        if (Coins.Bolts < price)
        {
            why = "NEED " + price.ToString("N0") + " BOLTS";
            return false;
        }
        Coins.SpendBolts(price, "UPGRADE_" + Names[(int)k] + "_" + (have + 1));
        levels[(int)k] = have + 1;
        PlayerPrefs.SetInt(Key(k), have + 1);
        PlayerPrefs.Save();
        why = Names[(int)k] + " " + (have + 1);
        if (Changed != null) Changed();
        return true;
    }

    // ---- The numbers (static and pure, so they can be tested) ----

    // A strike's damage with POWER at this level: +25% a level (at least +1), never past MostPerHit.
    public static int Power(int damage, int level)
    {
        if (damage <= 0 || level <= 0)
        {
            return damage;
        }
        int more = Mathf.Max(level, Mathf.RoundToInt(damage * 0.25f * level));
        return Mathf.Min(damage + more, Mathf.Max(damage, MostPerHit));
    }

    public static int Power(int damage)
    {
        return Power(damage, Level(Kind.Power));
    }

    // The wait between strikes with HASTE at this level: 10% less a level.
    public static float Haste(float wait, int level)
    {
        return wait * (1f - 0.1f * Mathf.Clamp(level, 0, MaxLevel));
    }

    public static float Haste(float wait)
    {
        return Haste(wait, Level(Kind.Haste));
    }

    // Whether a recycled thing's label is ore or crystal (SMALL / BIG COPPER, GOLD, CRYSTAL...; not GOLD BAR).
    public static bool IsOre(string label)
    {
        if (string.IsNullOrEmpty(label))
        {
            return false;
        }
        string s = label;
        if (s.StartsWith("SMALL ")) s = s.Substring(6);
        else if (s.StartsWith("BIG ")) s = s.Substring(4);
        switch (s)
        {
            case "COPPER":
            case "SILVER":
            case "GOLD":
            case "CRYSTAL":
            case "AMETHYST":
            case "CYANITE":
            case "EMERALD":
                return true;
        }
        return false;
    }

    // FORTUNE's extra bolts on one recycled thing: 10% a level (at least 1 a level) of ore; nothing else.
    public static int FortuneBonus(string label, int bolts, int level)
    {
        if (level <= 0 || bolts <= 0 || !IsOre(label))
        {
            return 0;
        }
        return Mathf.Max(level, Mathf.RoundToInt(bolts * 0.1f * level));
    }

    public static int FortuneBonus(string label, int bolts)
    {
        return FortuneBonus(label, bolts, Level(Kind.Fortune));
    }
}

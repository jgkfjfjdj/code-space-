// Redux addition: more room in your stash (GillaStashSave), bought with coins on the computer's UPGRADE
// page (its 4th row, STASH SPACE): 40 to start, then 60, 80, 120 and 160. The level is kept with the fork's
// progress (GillaForkSave: on the device and the account, so a stash that's grown stays grown).
// The stash's own limit (GillaStashSave.Most) reads Space; what's already in it is never thrown away, even
// read on a device that hasn't the upgrade yet (its copy is read up to Top).
using UnityEngine;

public static class GillaStashUpgrades
{
    public static readonly int[] Spaces = { 40, 60, 80, 120, 160 };
    // Coins for the next level, from the level you have (0 -> 1 costs Prices[0]).
    public static readonly int[] Prices = { 1000, 2500, 5000, 10000 };

    public static int MaxLevel
    {
        get { return Spaces.Length - 1; }
    }

    // The most any stash holds, whatever its level (how much of a saved stash is read).
    public static int Top
    {
        get { return Spaces[Spaces.Length - 1]; }
    }

    public static int Level
    {
        get { return Mathf.Clamp(GillaForkSave.Get(GillaForkSave.StashLevel), 0, MaxLevel); }
    }

    public static int Space
    {
        get { return SpaceAt(Level); }
    }

    public static int SpaceAt(int level)
    {
        return Spaces[Mathf.Clamp(level, 0, Spaces.Length - 1)];
    }

    // What the next level costs, or -1 at the top.
    public static int PriceOf(int level)
    {
        return level < 0 || level >= Prices.Length ? -1 : Prices[level];
    }

    public static bool Buy(out string why)
    {
        int have = Level;
        int price = PriceOf(have);
        if (price < 0)
        {
            why = "MAXED OUT";
            return false;
        }
        if (Coins.Balance < price)
        {
            why = "NEED " + price.ToString("N0") + " COINS";
            return false;
        }
        Coins.Add(-price);
        if (GillaEconomy.Active) GillaEconomy.SubtractCurrency(GillaEconomy.CoinCode, price);
        GillaForkSave.Set(GillaForkSave.StashLevel, have + 1);
        GillaAchievements.Max(GillaAchievements.Stat.StashLevel, have + 1);
        why = "STASH SPACE " + SpaceAt(have + 1);
        return true;
    }
}

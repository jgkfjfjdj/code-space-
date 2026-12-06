// Redux addition: the fork's own progress, kept on this device and on the account (PlayFab user data,
// key "Fork", read and saved with the profile like the stash: GillaCloud.Kept). What's in it:
//   stash space level (GillaStashUpgrades), the daily login streak (GillaStreak), achievement counts and
//   the badge you wear (GillaAchievements), pet XP (GillaPets) and crafted cosmetics (GillaCrafting).
// It's a list of whole numbers by name ("name=value;name=value"). Everything in it only goes up, so the
// device's copy and the account's are merged by taking the larger of each (bits: both together), except:
//   - the streak ("sd" days, "sl" last day), taken whole from whichever copy was claimed later;
//   - what you wear ("wb" badge, "wh" hat, "wt" trail), the device's own unless it has none.
// Offline, or before the account's copy has been read, the device's copy is all there is.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public static class GillaForkSave
{
    private const string LocalKey = "Gilla.Fork";
    private const string UnsavedKey = "Gilla.Fork.Unsaved";
    public const string ServerKey = "Fork";

    public const string StreakDays = "sd";
    public const string StreakLast = "sl";
    public const string StreakBest = "sb";
    public const string StashLevel = "st";
    public const string WornBadge = "wb";
    public const string WornHat = "wh";
    public const string WornTrail = "wt";
    public const string Crafted = "cr";

    private static Dictionary<string, int> values;
    private static bool unsaved;
    private static int version;        // goes up with each change, so a save that's overtaken stays unsaved
    private static int sentVersion = -1;
    private static bool accountRead;

    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        values = null;
        unsaved = false;
        version = 0;
        sentVersion = -1;
        accountRead = false;
        Changed = null;
    }

    // The account's copy has been read this session (the streak waits for it).
    public static bool AccountRead
    {
        get { return accountRead; }
    }

    private static void Load()
    {
        if (values != null) return;
        values = Parse(PlayerPrefs.GetString(LocalKey, ""));
        unsaved = PlayerPrefs.GetInt(UnsavedKey, 0) == 1;
    }

    public static int Get(string key, int fallback = 0)
    {
        Load();
        int v;
        return values.TryGetValue(key, out v) ? v : fallback;
    }

    public static void Set(string key, int value)
    {
        Load();
        int v;
        if (values.TryGetValue(key, out v) && v == value) return;
        values[key] = value;
        Store();
    }

    // Raise it to at least this.
    public static void Max(string key, int value)
    {
        if (value > Get(key)) Set(key, value);
    }

    public static void Add(string key, int amount)
    {
        if (amount == 0) return;
        long sum = (long)Get(key) + amount;
        Set(key, (int)Math.Max(0, Math.Min(int.MaxValue, sum)));
    }

    private static void Store()
    {
        version++;
        unsaved = true;
        PlayerPrefs.SetString(LocalKey, Write(values));
        PlayerPrefs.SetInt(UnsavedKey, 1);
        PlayerPrefs.Save();
        GillaCloud.KeptChanged();
        if (Changed != null) Changed();
    }

    // ---- The account (GillaCloud.Kept) ----

    // At sign-in: the account's copy (null: it has none), merged with this device's.
    public static void FromAccount(string account)
    {
        Load();
        accountRead = true;
        if (string.IsNullOrEmpty(account))
        {
            if (values.Count > 0) Store();       // the account has none: send it ours
            return;
        }
        Dictionary<string, int> merged = Merge(values, Parse(account));
        bool differs = Write(merged) != Write(values);
        bool accountBehind = Write(merged) != Write(Parse(account));
        values = merged;
        PlayerPrefs.SetString(LocalKey, Write(values));
        PlayerPrefs.Save();
        if (accountBehind) Store();
        else if (differs && Changed != null) Changed();
    }

    // Into the profile's save: our copy, if it's changed (and the account's has been read), else null.
    public static string ToAccount()
    {
        Load();
        if (!accountRead || !unsaved) return null;
        sentVersion = version;
        return Write(values);
    }

    public static void AccountSaved()
    {
        if (sentVersion >= 0 && sentVersion == version)
        {
            unsaved = false;
            PlayerPrefs.SetInt(UnsavedKey, 0);
            PlayerPrefs.Save();
        }
        sentVersion = -1;
    }

    // ---- Pure (tested) ----

    public static Dictionary<string, int> Parse(string s)
    {
        Dictionary<string, int> d = new Dictionary<string, int>();
        if (string.IsNullOrEmpty(s)) return d;
        string[] parts = s.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            int eq = parts[i].IndexOf('=');
            if (eq <= 0) continue;
            string k = parts[i].Substring(0, eq).Trim();
            int v;
            if (k.Length == 0 || k.Length > 8 || !int.TryParse(parts[i].Substring(eq + 1), out v)) continue;
            d[k] = v;
        }
        return d;
    }

    public static string Write(Dictionary<string, int> d)
    {
        List<string> keys = new List<string>(d.Keys);
        keys.Sort(StringComparer.Ordinal);
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < keys.Count; i++)
        {
            if (sb.Length > 0) sb.Append(';');
            sb.Append(keys[i]).Append('=').Append(d[keys[i]]);
        }
        return sb.ToString();
    }

    private static bool IsWorn(string k)
    {
        return k == WornBadge || k == WornHat || k == WornTrail;
    }

    private static bool IsStreak(string k)
    {
        return k == StreakDays || k == StreakLast;
    }

    private static bool IsBits(string k)
    {
        return k == Crafted;
    }

    public static Dictionary<string, int> Merge(Dictionary<string, int> device, Dictionary<string, int> account)
    {
        Dictionary<string, int> m = new Dictionary<string, int>();
        HashSet<string> keys = new HashSet<string>(device.Keys);
        keys.UnionWith(account.Keys);
        int dv, av;
        foreach (string k in keys)
        {
            bool hasD = device.TryGetValue(k, out dv);
            bool hasA = account.TryGetValue(k, out av);
            if (IsStreak(k)) continue;
            if (IsWorn(k)) m[k] = hasD && dv != 0 ? dv : (hasA ? av : dv);
            else if (IsBits(k)) m[k] = dv | av;
            else m[k] = !hasD ? av : !hasA ? dv : Math.Max(dv, av);
        }
        // the streak: whichever was claimed later, whole (the same day: the longer)
        int dl, dd, al, ad;
        device.TryGetValue(StreakLast, out dl);
        device.TryGetValue(StreakDays, out dd);
        account.TryGetValue(StreakLast, out al);
        account.TryGetValue(StreakDays, out ad);
        bool useAccount = al > dl || (al == dl && ad > dd);
        int last = useAccount ? al : dl;
        int days = useAccount ? ad : dd;
        if (last != 0 || days != 0)
        {
            m[StreakLast] = last;
            m[StreakDays] = days;
        }
        return m;
    }
}

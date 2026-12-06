// Redux addition: the daily login streak. The first time you're signed in on a (UTC) day, you get coins
// for it, more for each day in a row: 50, 75, 100... up to 250 a day, and 500 on every 7th day (7, 14,
// 21...). Miss a day and it starts again from 1. It's kept with the fork's progress on the account
// (GillaForkSave, so it follows you between devices), and only claimed once the account's copy has been
// read (so two devices can't both pay the same day). Offline, there's no streak.
// It's shown on the computer's BADGES page; the LOYAL achievement is a 7 day streak.
// The day comes from this device's clock (as the daily quests' does), so a clock moved back never pays.
using UnityEngine;

public class GillaStreak : MonoBehaviour
{
    private static GillaStreak here;
    private float nextLook;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null) return;
        GameObject go = new GameObject("GillaStreak");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaStreak>();
    }

    public static int Days
    {
        get { return GillaForkSave.Get(GillaForkSave.StreakDays); }
    }

    public static int Best
    {
        get { return Mathf.Max(GillaForkSave.Get(GillaForkSave.StreakBest), Days); }
    }

    public static bool ClaimedToday
    {
        get { return GillaForkSave.Get(GillaForkSave.StreakLast) == GillaQuests.Day; }
    }

    private void Update()
    {
        if (Time.unscaledTime < nextLook) return;
        nextLook = Time.unscaledTime + 2f;
        if (!GillaForkSave.AccountRead) return;
        int last = GillaForkSave.Get(GillaForkSave.StreakLast);
        int days = GillaForkSave.Get(GillaForkSave.StreakDays);
        int today = GillaQuests.Day;
        int newDays;
        int coins = Next(last, days, today, out newDays);
        if (coins <= 0) return;
        GillaForkSave.Set(GillaForkSave.StreakLast, today);
        GillaForkSave.Set(GillaForkSave.StreakDays, newDays);
        GillaForkSave.Max(GillaForkSave.StreakBest, newDays);
        GillaAchievements.Max(GillaAchievements.Stat.Streak, newDays);
        Coins.Add(coins);
        string top = newDays == 1 ? "DAILY LOGIN!" : "DAY " + newDays + " STREAK!";
        GillaForkModes.Say(top, "+" + coins + " COINS  (COME BACK TOMORROW FOR " + RewardFor(newDays + 1) + ")");
        GillaToast.Show(1, top, "+" + coins + " COINS", false);
    }

    // ---- Pure (tested) ----

    // Coins for the nth day in a row.
    public static int RewardFor(int day)
    {
        if (day < 1) return 0;
        if (day % 7 == 0) return 500;
        return Mathf.Min(50 + 25 * (day - 1), 250);
    }

    // Today's claim: the coins (0: nothing to claim today) and the streak after it.
    public static int Next(int lastDay, int days, int today, out int newDays)
    {
        newDays = days;
        if (today <= lastDay) return 0;           // claimed already (or the clock went back)
        newDays = lastDay > 0 && today == lastDay + 1 && days > 0 ? days + 1 : 1;
        return RewardFor(newDays);
    }
}

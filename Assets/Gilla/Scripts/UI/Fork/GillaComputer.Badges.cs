// Redux addition: the computer's BADGES page: your achievements (GillaAchievements), seven at a time
// (LEFT / RIGHT for the others), how far you've got with each, and your daily login streak (GillaStreak).
// 1-7 wears an unlocked badge over your head (again: takes it off).
// (Wired into GillaComputer's pages by: "BADGES" in PageNames, page == BadgesPage -> BadgesKey /
// DrawBadges, and BadgesState() in Redraw's state.)
using UnityEngine;

public partial class GillaComputer
{
    public const int BadgesPage = 9;
    private const int BadgeRows = 7;
    private static int badgeGroup;
    private static string badgesSaid = "";

    private static int BadgeGroups
    {
        get { return (GillaAchievements.All.Length + BadgeRows - 1) / BadgeRows; }
    }

    private static void BadgesKey(string id, bool digit)
    {
        if (id == "LEFT" || id == "BACK")
        {
            badgeGroup = (badgeGroup + BadgeGroups - 1) % BadgeGroups;
            return;
        }
        if (id == "RIGHT" || id == "ENTER")
        {
            badgeGroup = (badgeGroup + 1) % BadgeGroups;
            return;
        }
        if (!digit) return;
        int n = id[0] - '1';
        if (n < 0 || n >= BadgeRows) return;
        int badge = badgeGroup * BadgeRows + n + 1;
        if (badge > GillaAchievements.All.Length) return;
        badgesSaid = GillaAchievements.Wear(badge);
    }

    private static string BadgesState()
    {
        if (page != BadgesPage) return "";
        string s = badgeGroup + "," + GillaAchievements.Worn + "," + GillaStreak.Days + "," + badgesSaid;
        int from = badgeGroup * BadgeRows;
        for (int i = from; i < from + BadgeRows && i < GillaAchievements.All.Length; i++)
        {
            s += "," + GillaAchievements.CountOf(GillaAchievements.All[i].stat);
        }
        return s;
    }

    private void DrawBadges(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style sel = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style dim = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Dim };
        Line(text, 198, 40, "BADGES", head, true);
        string streak = GillaStreak.Days > 0 ? "STREAK " + GillaStreak.Days + (GillaStreak.Days == 1 ? " DAY" : " DAYS") : "NO STREAK YET";
        Line(text, 198, 56, streak + "  " + GillaAchievements.DoneCount + "/" + GillaAchievements.All.Length + " DONE", row, true);
        int worn = GillaAchievements.Worn;
        int y = 68;
        int from = badgeGroup * BadgeRows;
        for (int i = 0; i < BadgeRows && from + i < GillaAchievements.All.Length; i++)
        {
            int badge = from + i + 1;
            GillaAchievements.Achievement a = GillaAchievements.All[badge - 1];
            bool done = GillaAchievements.Done(badge);
            int have = Mathf.Min(GillaAchievements.CountOf(a.stat), a.goal);
            string right = worn == badge ? "WORN" : done ? "DONE" : Short(have) + "/" + Short(a.goal);
            Line(text, worn == badge ? 80 : 86, y, (worn == badge ? ">" : "") + Fit((i + 1) + " " + a.name, 140), done ? sel : row, false);
            Line(text, 252, y, right, done ? sel : dim, false);
            y += 10;
        }
        Line(text, 160, 172, "1-7 WEAR A BADGE  LEFT/RIGHT: MORE (" + (badgeGroup + 1) + "/" + BadgeGroups + ")", hint, true);
        string tip = badgesSaid;
        if (string.IsNullOrEmpty(tip))
        {
            tip = "NEXT LOGIN: +" + GillaStreak.RewardFor(GillaStreak.ClaimedToday ? GillaStreak.Days + 1 : 1) + " COINS";
        }
        Line(text, 160, 181, Fit(tip, 300), hint, true);
    }

    // 50000 -> 50K
    private static string Short(int n)
    {
        return n >= 10000 ? (n / 1000) + "K" : n.ToString();
    }
}

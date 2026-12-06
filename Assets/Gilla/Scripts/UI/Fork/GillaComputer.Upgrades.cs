// Redux addition: the computer's UPGRADE page (GillaMiningUpgrades). 1-3 buys the next level of POWER,
// FORTUNE or HASTE with bolts.
// (Wired into GillaComputer's pages by: "UPGRADE" in PageNames, page == UpgradesPage -> UpgradesKey /
// DrawUpgrades, and UpgradesState() in Redraw's state.)
using UnityEngine;

public partial class GillaComputer
{
    public const int UpgradesPage = 7;
    private static string upgradesSaid = "";

    private static void UpgradesKey(string id, bool digit)
    {
        if (!digit)
        {
            return;
        }
        int n = id[0] - '1';
        if (n < 0 || n >= GillaMiningUpgrades.Names.Length)
        {
            return;
        }
        string why;
        bool ok = GillaMiningUpgrades.Buy((GillaMiningUpgrades.Kind)n, out why);
        upgradesSaid = ok ? "BOUGHT " + why + "!" : why;
    }

    private static string UpgradesState()
    {
        return Coins.Bolts + "," + GillaMiningUpgrades.Level(GillaMiningUpgrades.Kind.Power) + ","
            + GillaMiningUpgrades.Level(GillaMiningUpgrades.Kind.Fortune) + ","
            + GillaMiningUpgrades.Level(GillaMiningUpgrades.Kind.Haste) + "," + upgradesSaid;
    }

    private void DrawUpgrades(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style dim = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Dim };
        Line(text, 198, 40, "UPGRADE", head, true);
        Line(text, 198, 60, "BOLTS: " + Coins.BoltsText, new ScreenFont.Style { scale = 1, slant = 0f, colours = Milk }, true);
        int y = 74;
        for (int i = 0; i < GillaMiningUpgrades.Names.Length; i++)
        {
            int level = GillaMiningUpgrades.Level((GillaMiningUpgrades.Kind)i);
            int price = GillaMiningUpgrades.PriceOf(level);
            Line(text, 86, y, (i + 1) + " " + GillaMiningUpgrades.Names[i] + " " + level + "/" + GillaMiningUpgrades.MaxLevel, row, false);
            Line(text, 250, y, price < 0 ? "MAX" : price.ToString("N0"), row, false);
            Line(text, 98, y + 10, GillaMiningUpgrades.Blurbs[i], dim, false);
            y += 24;
        }
        Line(text, 160, 172, "1-3 buy the next level (bolts)", hint, true);
        if (!string.IsNullOrEmpty(upgradesSaid)) Line(text, 160, 181, upgradesSaid, hint, true);
    }
}

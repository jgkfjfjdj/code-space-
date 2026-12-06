// Redux addition: the computer's CRAFT page (GillaCrafting): HATS or TRAILS (LEFT / RIGHT), four each,
// with what each takes from your stash (ore and crystal) and in bolts. 1-4 crafts one (and wears it),
// wears one you've crafted, or takes it off.
// (Wired into GillaComputer's pages by: "CRAFT" in PageNames, page == CraftPage -> CraftKey / DrawCraft,
// and CraftState() in Redraw's state.)
using System.Collections.Generic;
using UnityEngine;

public partial class GillaComputer
{
    public const int CraftPage = 10;
    private static GillaCrafting.Kind craftKind = GillaCrafting.Kind.Hat;
    private static string craftSaid = "";

    // The recipes of the kind shown, by their ids.
    private static void CraftShown(List<int> into)
    {
        into.Clear();
        for (int i = 1; i <= GillaCrafting.Count; i++)
        {
            if (GillaCrafting.All[i - 1].kind == craftKind) into.Add(i);
        }
    }

    private static readonly List<int> craftIds = new List<int>();

    private static void CraftKey(string id, bool digit)
    {
        if (id == "LEFT" || id == "RIGHT" || id == "ENTER" || id == "BACK")
        {
            craftKind = craftKind == GillaCrafting.Kind.Hat ? GillaCrafting.Kind.Trail : GillaCrafting.Kind.Hat;
            return;
        }
        if (!digit) return;
        CraftShown(craftIds);
        int n = id[0] - '1';
        if (n >= 0 && n < craftIds.Count) craftSaid = GillaCrafting.Choose(craftIds[n]);
    }

    private static string CraftState()
    {
        if (page != CraftPage) return "";
        return (int)craftKind + "," + GillaForkSave.Get(GillaForkSave.Crafted) + "," + GillaCrafting.WornHat + ","
            + GillaCrafting.WornTrail + "," + Coins.Bolts + "," + GillaStashSave.Count + "," + craftSaid;
    }

    private void DrawCraft(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style sel = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style dim = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Dim };
        Line(text, 198, 40, "CRAFT", head, true);
        Line(text, 198, 56, (craftKind == GillaCrafting.Kind.Hat ? "HATS" : "TRAILS") + "  BOLTS: " + Coins.BoltsText, row, true);
        CraftShown(craftIds);
        int worn = craftKind == GillaCrafting.Kind.Hat ? GillaCrafting.WornHat : GillaCrafting.WornTrail;
        int y = 68;
        for (int i = 0; i < craftIds.Count; i++)
        {
            int id = craftIds[i];
            GillaCrafting.Recipe r = GillaCrafting.All[id - 1];
            bool owns = GillaCrafting.Owns(id);
            bool can = !owns && GillaCrafting.Missing(r, GillaStashSave.CountOf, Coins.Bolts).Length == 0;
            string right = worn == id ? "WORN" : owns ? "OWNED" : can ? "CRAFT!" : "";
            Line(text, worn == id ? 80 : 86, y, (worn == id ? ">" : "") + (i + 1) + " " + r.name, owns || can ? sel : row, false);
            Line(text, 262, y, right, sel, false);
            if (!owns) Line(text, 98, y + 9, Fit(GillaCrafting.Describe(r), 214), dim, false);
            y += 19;
        }
        Line(text, 160, 172, "1-4 CRAFT / WEAR  LEFT/RIGHT: HATS, TRAILS", hint, true);
        Line(text, 160, 181, Fit(string.IsNullOrEmpty(craftSaid) ? "ORE AND CRYSTAL COME FROM YOUR STASH" : craftSaid, 300), hint, true);
    }
}

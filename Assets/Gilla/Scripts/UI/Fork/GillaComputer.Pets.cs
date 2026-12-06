// Redux addition: the computer's PETS page (GillaPets). 1-6 buys a pet with coins (and puts it out), puts
// out one you own, or puts away the one that's out; OPTION 1 puts any pet away.
// (Wired into GillaComputer's pages by: "PETS" in PageNames, page == PetsPage -> PetsKey / DrawPets,
// and PetsState() in Redraw's state.)
using UnityEngine;

public partial class GillaComputer
{
    public const int PetsPage = 6;
    private static string petsSaid = "";

    private static void PetsKey(string id, bool digit)
    {
        if (digit)
        {
            int n = id[0] - '0';
            if (n >= 1 && n <= GillaPets.Count)
            {
                petsSaid = GillaPets.Choose(n);
            }
            return;
        }
        if (id == "OPTION 1")
        {
            GillaPets.PutOut(0);
            petsSaid = "PET PUT AWAY";
        }
    }

    // What the page shows, for Redraw's state (a change redraws it).
    private static string PetsState()
    {
        return Coins.Balance + "," + GillaPets.Out + "," + PlayerPrefs.GetInt("GillaPetsOwned", 0) + "," + petsSaid;
    }

    private void DrawPets(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style sel = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        Line(text, 198, 40, "PETS", head, true);
        Line(text, 198, 60, "COINS: " + Coins.Text, row, true);
        int y = 74;
        int on = GillaPets.Out;
        for (int i = 1; i <= GillaPets.Count; i++)
        {
            GillaPets.Pet p = GillaPets.Pets[i];
            string what = on == i ? "OUT" : GillaPets.Owns(i) ? "OWNED" : p.price.ToString("N0");
            Line(text, on == i ? 80 : 86, y, (on == i ? ">" : "") + i + " " + p.name, on == i ? sel : row, false);
            Line(text, 250, y, what, on == i ? sel : row, false);
            y += 12;
        }
        Line(text, 160, 172, "1-6 buy / put out / put away", hint, true);
        Line(text, 160, 181, "OPTION 1: put your pet away", hint, true);
        if (!string.IsNullOrEmpty(petsSaid)) Line(text, 160, 190, petsSaid, hint, true);
    }
}

// Redux addition: the computer's TRADE page (GillaTrade).
//  - Picking: the players near you (within GillaTrade.Reach), nearest first; 1-6 picks one to trade
//    with ("WANTS TO TRADE" marks one who's picked you: pick them back to open the trade).
//  - Waiting: until they pick you too. OPTION 1 calls it off.
//  - Open: what you give and what they give; your things (stash, pets) numbered: 1-7 puts one in,
//    BACK takes the last one out, ENTER agrees, OPTION 1 calls it off. When you both agree, it's done.
// (Wired into GillaComputer's pages by: "TRADE" in PageNames, page == TradePage -> TradeKey / DrawTrade,
// and TradeState() in Redraw's state.)
using System.Collections.Generic;
using UnityEngine;

public partial class GillaComputer
{
    public const int TradePage = 8;
    private const int TradeRows = 7;

    // GillaTrade: something on the page changed (the other player's side, say).
    public static void TradeChanged()
    {
        if (page == TradePage) Changed?.Invoke();
    }

    private static void TradeKey(string id, bool digit)
    {
        GillaTrade.Stage stage = GillaTrade.StageNow;
        if (id == "OPTION 1")
        {
            if (stage == GillaTrade.Stage.Waiting || stage == GillaTrade.Stage.Open) GillaTrade.CallOff();
            return;
        }
        switch (stage)
        {
            case GillaTrade.Stage.Picking:
            case GillaTrade.Stage.Waiting:
                if (digit)
                {
                    List<NetworkApe> near = GillaTrade.Nearby(6);
                    int n = id[0] - '1';
                    if (n >= 0 && n < near.Count) GillaTrade.Pick(near[n]);
                }
                break;
            case GillaTrade.Stage.Open:
                if (digit)
                {
                    List<KeyValuePair<string, string>> things = GillaTrade.Things();
                    int n = id[0] - '1';
                    if (n >= 0 && n < things.Count && n < TradeRows) GillaTrade.Put(things[n].Value);
                }
                else if (id == "BACK") GillaTrade.TakeBack();
                else if (id == "ENTER") GillaTrade.Agree();
                break;
        }
    }

    private static string TradeState()
    {
        return GillaTrade.State();
    }

    private void DrawTrade(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style sel = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        Line(text, 198, 40, "TRADE", head, true);
        string said = GillaTrade.Said;
        switch (GillaTrade.StageNow)
        {
            case GillaTrade.Stage.NoRoom:
                Line(text, 198, 80, "JOIN A ROOM TO TRADE", row, true);
                break;
            case GillaTrade.Stage.Picking:
            case GillaTrade.Stage.Waiting:
                {
                    NetworkApe partner = GillaTrade.Partner;
                    List<NetworkApe> near = GillaTrade.Nearby(6);
                    Line(text, 198, 60, partner != null ? "WAITING FOR " + GillaForkModes.Name(partner) : "PICK SOMEONE NEAR YOU", row, true);
                    int y = 74;
                    if (near.Count == 0) Line(text, 198, y, "NOBODY NEAR ENOUGH", row, true);
                    for (int i = 0; i < near.Count; i++)
                    {
                        bool picked = near[i] == partner;
                        string name = Fit((i + 1) + " " + GillaForkModes.Name(near[i]), 120);
                        Line(text, picked ? 80 : 86, y, (picked ? ">" : "") + name, picked ? sel : row, false);
                        if (GillaTrade.Asks(near[i])) Line(text, 214, y, "WANTS TO TRADE", sel, false);
                        y += 12;
                    }
                    Line(text, 160, 172, "1-6: TRADE WITH THEM", hint, true);
                    Line(text, 160, 181, partner != null ? "OPTION 1: CALL IT OFF" : "STASH THINGS AND PETS ONLY", hint, true);
                }
                break;
            case GillaTrade.Stage.Open:
                {
                    NetworkApe partner = GillaTrade.Partner;
                    Line(text, 198, 58, "WITH " + GillaForkModes.Name(partner), sel, true);
                    Line(text, 86, 70, Fit("YOU: " + GillaTrade.YourOffer(), 226) , GillaTrade.YouAgreed ? sel : row, false);
                    Line(text, 86, 81, Fit("THEM: " + GillaTrade.TheirOffer(), 226), GillaTrade.TheyAgreed ? sel : row, false);
                    List<KeyValuePair<string, string>> things = GillaTrade.Things();
                    int y = 95;
                    if (things.Count == 0) Line(text, 86, y, "NOTHING LEFT TO GIVE", row, false);
                    for (int i = 0; i < things.Count && i < TradeRows; i++)
                    {
                        Line(text, 86, y, Fit((i + 1) + " " + things[i].Key, 226), row, false);
                        y += 11;
                    }
                    Line(text, 160, 172, "1-7 GIVE  [<] TAKE BACK  ENTER AGREE", hint, true);
                    string who = GillaTrade.TheyAgreed ? "THEY AGREED" : (GillaTrade.YouAgreed ? "YOU AGREED" : "OPTION 1: CALL IT OFF");
                    Line(text, 160, 181, who, hint, true);
                }
                break;
            case GillaTrade.Stage.Done:
                Line(text, 198, 80, "TRADE DONE!", sel, true);
                break;
        }
        if (!string.IsNullOrEmpty(said)) Line(text, 160, 190, Fit(said, 300), hint, true);
    }
}

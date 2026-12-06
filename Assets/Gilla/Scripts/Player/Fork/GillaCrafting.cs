// Redux addition: cosmetic crafting, on the computer's CRAFT page (GillaComputer.Craft.cs). Ore and
// crystal you've kept in your stash (GillaStashSave), and some bolts, are made into a cosmetic of the
// fork's own: a hat (on your head) or a trail (behind your hands), drawn by GillaWearables and seen by
// everyone (NetworkApe.Wear.cs). One hat and one trail at a time, worn over whatever else you wear.
// Ore counts by size: a SMALL one is 1, a plain one 2, a BIG one 3 (a CRYSTAL is 2); the smallest pieces
// are used first. What you've crafted and what you wear are kept with the fork's progress (GillaForkSave).
using System;
using System.Collections.Generic;
using UnityEngine;

public static class GillaCrafting
{
    public enum Kind
    {
        Hat,
        Trail
    }

    public struct Need
    {
        public string metal;    // COPPER, SILVER, GOLD, CYANITE, EMERALD or CRYSTAL
        public int units;
    }

    public struct Recipe
    {
        public string name;
        public Kind kind;
        public Need[] needs;
        public int bolts;
        public Color colour;
    }

    // Numbered from 1 (0: none), in this order: new ones go on the end only (at most 31).
    public static readonly Recipe[] All =
    {
        new Recipe { name = "COPPER HELMET", kind = Kind.Hat, bolts = 150, colour = new Color(0.85f, 0.5f, 0.25f), needs = new[] { new Need { metal = "COPPER", units = 8 } } },
        new Recipe { name = "CRYSTAL CROWN", kind = Kind.Hat, bolts = 300, colour = new Color(0.7f, 0.35f, 1f), needs = new[] { new Need { metal = "CRYSTAL", units = 6 } } },
        new Recipe { name = "GOLD CROWN", kind = Kind.Hat, bolts = 500, colour = new Color(1f, 0.8f, 0.15f), needs = new[] { new Need { metal = "GOLD", units = 10 } } },
        new Recipe { name = "EMERALD HALO", kind = Kind.Hat, bolts = 800, colour = new Color(0.2f, 1f, 0.45f), needs = new[] { new Need { metal = "EMERALD", units = 8 }, new Need { metal = "CYANITE", units = 4 } } },
        new Recipe { name = "SILVER SPARKS", kind = Kind.Trail, bolts = 200, colour = new Color(0.85f, 0.9f, 1f), needs = new[] { new Need { metal = "SILVER", units = 8 } } },
        new Recipe { name = "AMETHYST TRAIL", kind = Kind.Trail, bolts = 300, colour = new Color(0.65f, 0.3f, 1f), needs = new[] { new Need { metal = "CRYSTAL", units = 8 } } },
        new Recipe { name = "CYANITE TRAIL", kind = Kind.Trail, bolts = 600, colour = new Color(0.2f, 0.9f, 1f), needs = new[] { new Need { metal = "CYANITE", units = 8 } } },
        new Recipe { name = "GOLDEN TRAIL", kind = Kind.Trail, bolts = 1000, colour = new Color(1f, 0.75f, 0.1f), needs = new[] { new Need { metal = "GOLD", units = 8 }, new Need { metal = "EMERALD", units = 4 } } },
    };

    public static int Count
    {
        get { return All.Length; }
    }

    public static bool Valid(int id)
    {
        return id >= 1 && id <= All.Length;
    }

    public static bool Owns(int id)
    {
        return Valid(id) && (GillaForkSave.Get(GillaForkSave.Crafted) & (1 << id)) != 0;
    }

    public static int WornHat
    {
        get
        {
            int id = GillaForkSave.Get(GillaForkSave.WornHat);
            return Owns(id) && All[id - 1].kind == Kind.Hat ? id : 0;
        }
    }

    public static int WornTrail
    {
        get
        {
            int id = GillaForkSave.Get(GillaForkSave.WornTrail);
            return Owns(id) && All[id - 1].kind == Kind.Trail ? id : 0;
        }
    }

    // Press a recipe's number: craft it if you can (and wear it), wear it if you have it, off if it's on.
    public static string Choose(int id)
    {
        if (!Valid(id)) return "";
        Recipe r = All[id - 1];
        string key = r.kind == Kind.Hat ? GillaForkSave.WornHat : GillaForkSave.WornTrail;
        if (Owns(id))
        {
            bool on = GillaForkSave.Get(key) == id;
            GillaForkSave.Set(key, on ? 0 : id);
            return on ? r.name + " TAKEN OFF" : "WEARING " + r.name;
        }
        string why = Missing(r, GillaStashSave.CountOf, Coins.Bolts);
        if (why.Length > 0) return why;
        List<KeyValuePair<string, int>> take = new List<KeyValuePair<string, int>>();
        for (int i = 0; i < r.needs.Length; i++)
        {
            take.AddRange(Plan(GillaStashSave.CountOf, r.needs[i].metal, r.needs[i].units));
        }
        for (int i = 0; i < take.Count; i++)
        {
            for (int n = 0; n < take[i].Value; n++) GillaStashSave.Take(take[i].Key);
        }
        if (r.bolts > 0) Coins.SpendBolts(r.bolts, "CRAFT_" + r.name.Replace(' ', '_'));
        GillaForkSave.Set(GillaForkSave.Crafted, GillaForkSave.Get(GillaForkSave.Crafted) | (1 << id));
        GillaForkSave.Set(key, id);
        GillaAchievements.Report(GillaAchievements.Stat.Crafts);
        return "CRAFTED " + r.name + "!";
    }

    // ---- Pure (tested) ----

    // The labels of a metal's pieces, smallest first, and what each counts for.
    public static void Pieces(string metal, List<KeyValuePair<string, int>> into)
    {
        into.Clear();
        if (metal == "CRYSTAL")
        {
            into.Add(new KeyValuePair<string, int>("CRYSTAL", 2));
            return;
        }
        into.Add(new KeyValuePair<string, int>("SMALL " + metal, 1));
        into.Add(new KeyValuePair<string, int>(metal, 2));
        into.Add(new KeyValuePair<string, int>("BIG " + metal, 3));
    }

    // How many units of a metal you have.
    public static int Units(Func<string, int> countOf, string metal)
    {
        List<KeyValuePair<string, int>> pieces = new List<KeyValuePair<string, int>>();
        Pieces(metal, pieces);
        int total = 0;
        for (int i = 0; i < pieces.Count; i++) total += countOf(pieces[i].Key) * pieces[i].Value;
        return total;
    }

    // What to take for `need` units, smallest pieces first (a piece or two over is fine), or an empty
    // list if there isn't enough.
    public static List<KeyValuePair<string, int>> Plan(Func<string, int> countOf, string metal, int need)
    {
        List<KeyValuePair<string, int>> take = new List<KeyValuePair<string, int>>();
        if (need <= 0) return take;
        List<KeyValuePair<string, int>> pieces = new List<KeyValuePair<string, int>>();
        Pieces(metal, pieces);
        int got = 0;
        for (int i = 0; i < pieces.Count && got < need; i++)
        {
            int have = countOf(pieces[i].Key);
            int want = Mathf.Min(have, Mathf.CeilToInt((need - got) / (float)pieces[i].Value));
            if (want > 0)
            {
                take.Add(new KeyValuePair<string, int>(pieces[i].Key, want));
                got += want * pieces[i].Value;
            }
        }
        if (got < need) take.Clear();
        return take;
    }

    // "" if you can craft it, else what's missing.
    public static string Missing(Recipe r, Func<string, int> countOf, int bolts)
    {
        for (int i = 0; i < r.needs.Length; i++)
        {
            int have = Units(countOf, r.needs[i].metal);
            if (have < r.needs[i].units) return "NEED " + (r.needs[i].units - have) + " MORE " + r.needs[i].metal;
        }
        if (bolts < r.bolts) return "NEED " + r.bolts.ToString("N0") + " BOLTS";
        return "";
    }

    public static string Describe(Recipe r)
    {
        string s = "";
        for (int i = 0; i < r.needs.Length; i++)
        {
            if (s.Length > 0) s += " + ";
            s += r.needs[i].units + " " + r.needs[i].metal;
        }
        return s + " + " + r.bolts + " BOLTS";
    }
}

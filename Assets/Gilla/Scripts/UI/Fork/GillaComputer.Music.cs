// Redux addition: the computer's MUSIC page (GillaMusic, the room's music): what's playing and how far
// in, the eight songs with the room's votes for each, 1-8 votes for the next song (again: takes the vote
// back), OPTION 1 votes to skip this one (more than half the room skips it), LEFT / RIGHT turn the room
// music down / up for you (0: off).
// (Wired into GillaComputer's pages by: "MUSIC" in PageNames, page == MusicPage -> MusicKey / DrawMusic,
// and MusicState() in Redraw's state.)
using UnityEngine;

public partial class GillaComputer
{
    public const int MusicPage = 11;

    private static void MusicKey(string id, bool digit)
    {
        switch (id)
        {
            case "LEFT": GillaMusic.Percent = GillaMusic.Percent - 10; return;
            case "RIGHT": GillaMusic.Percent = GillaMusic.Percent + 10; return;
            case "OPTION 1": GillaMusic.VoteSkip(); return;
        }
        if (!digit) return;
        int n = id[0] - '0';
        if (n >= 1 && n <= GillaMusic.Count) GillaMusic.Vote(n);
    }

    private static string MusicState()
    {
        if (page != MusicPage) return "";
        string s = GillaMusic.NowTrack + "," + Mathf.FloorToInt(GillaMusic.NowAt) + "," + GillaMusic.Percent + ","
            + GillaMusic.MyVote + "," + GillaMusic.SkipVoted + "," + GillaMusic.Skips + "," + GillaMusic.Listeners;
        for (int i = 1; i <= GillaMusic.Count; i++) s += "," + GillaMusic.VotesFor(i);
        return s;
    }

    private static string Clock(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    private void DrawMusic(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style sel = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style dim = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Dim };
        Line(text, 198, 40, "MUSIC", head, true);
        int now = GillaMusic.NowTrack;
        string playing = now >= 1 && now <= GillaMusic.Count
            ? GillaMusic.Songs[now - 1].name + " " + Clock(GillaMusic.NowAt) + "/" + Clock(GillaMusic.SecondsOf(now))
            : "-";
        Line(text, 198, 56, GillaMusic.Percent > 0 ? Fit("NOW: " + playing, 230) : "ROOM MUSIC OFF (RIGHT TURNS IT ON)", row, true);
        int y = 68;
        for (int i = 1; i <= GillaMusic.Count; i++)
        {
            bool on = i == now;
            bool mine = i == GillaMusic.MyVote;
            int votes = GillaMusic.VotesFor(i);
            Line(text, on ? 80 : 86, y, (on ? ">" : "") + i + " " + GillaMusic.Songs[i - 1].name, on || mine ? sel : row, false);
            if (votes > 0 || mine) Line(text, 262, y, votes + (votes == 1 ? " VOTE" : " VOTES"), mine ? sel : dim, false);
            y += 10;
        }
        Line(text, 160, 172, "1-8 VOTE NEXT  OPTION 1 SKIP (" + GillaMusic.Skips + "/" + GillaMusic.Listeners + ")", hint, true);
        Line(text, 160, 181, "LEFT/RIGHT VOLUME: " + GillaMusic.Percent + "%" + (GillaMusic.SkipVoted ? "  YOU VOTED SKIP" : ""), hint, true);
    }
}

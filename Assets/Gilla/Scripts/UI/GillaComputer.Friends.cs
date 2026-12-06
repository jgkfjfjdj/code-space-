// Redux addition: the FRIENDS and MODES pages (GillaFriends; Hot Potato, Infection, Hide and Seek).
//
// FRIENDS: your friends and where they are. 1-6 picks one, ENTER joins their room, OPTION 2
// follows them as a party (you go wherever they go), OPTION 3 removes them. OPTION 1 switches to
// the players in your room: 1-6 adds one as a friend.
//
// MODES: 1-4 joins a public room of that lobby (the modes that need no lobby of their own in the
// map; BE THE MONSTER and DON'T SPLASH have their buttons).
using System.Collections.Generic;
using UnityEngine;

public partial class GillaComputer
{
    public const int FriendsPage = 4;
    public const int ModesPage = 5;
    private const int FriendRows = 6;

    private static bool friendsAdding;
    private static int friendPick = -1;
    private static bool wasWatching;
    private static readonly List<NetworkApe> roomApes = new List<NetworkApe>();

    private static readonly NetworkBootstrap.Lobby[] ModeKinds =
    {
        NetworkBootstrap.Lobby.Regular,
        NetworkBootstrap.Lobby.Potato,
        NetworkBootstrap.Lobby.Infection,
        NetworkBootstrap.Lobby.HideSeek
    };

    // What the pages show, for Redraw to know when to draw again; and the friends list is only
    // looked up while the page is open.
    private static string FriendsState()
    {
        bool watching = page == FriendsPage;
        GillaFriends.Watching = watching;
        if (watching && !wasWatching)
        {
            GillaFriends.Refresh();
        }
        wasWatching = watching;
        if (!watching && page != ModesPage)
        {
            return "";
        }
        RoomApes();
        return GillaFriends.Version + "|" + friendsAdding + friendPick + "|" + roomApes.Count + "|" + GillaFriends.Following;
    }

    // The players in your room you could add.
    private static void RoomApes()
    {
        roomApes.Clear();
        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe ape = all[i];
            if (ape == null || ape.IsLocal || string.IsNullOrEmpty(ape.AccountId) || GillaFriends.IsFriend(ape.AccountId))
            {
                continue;
            }
            roomApes.Add(ape);
        }
    }

    private static void FriendsKey(string id, bool digit)
    {
        if (id == "OPTION 1")
        {
            friendsAdding = !friendsAdding;
            friendPick = -1;
            return;
        }
        if (friendsAdding)
        {
            if (digit)
            {
                int n = id[0] - '1';
                RoomApes();
                if (n >= 0 && n < roomApes.Count && n < FriendRows)
                {
                    GillaFriends.Add(roomApes[n]);
                }
            }
            return;
        }
        if (digit)
        {
            int n = id[0] - '1';
            friendPick = n >= 0 && n < GillaFriends.List.Count && n < FriendRows ? n : -1;
            return;
        }
        GillaFriends.Friend picked = friendPick >= 0 && friendPick < GillaFriends.List.Count ? GillaFriends.List[friendPick] : null;
        if (id == "ENTER" && picked != null)
        {
            if (!GillaFriends.Join(picked))
            {
                GillaToast.Show(0, "FRIENDS", picked.hidden ? "THEIR ROOM IS PRIVATE" : "THEY'RE NOT IN A ROOM", false);
            }
        }
        else if (id == "OPTION 2" && picked != null)
        {
            GillaFriends.ToggleFollow(picked);
        }
        else if (id == "OPTION 3" && picked != null)
        {
            GillaFriends.Remove(picked);
            friendPick = -1;
        }
        else if (id == "BACK")
        {
            friendPick = -1;
            GillaFriends.Refresh();
        }
    }

    private static void ModesKey(string id, bool digit)
    {
        if (!digit)
        {
            return;
        }
        int n = id[0] - '1';
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (n < 0 || n >= ModeKinds.Length || boot == null)
        {
            return;
        }
        NetworkBootstrap.Lobby kind = ModeKinds[n];
        if (boot.Kind == kind && boot.Runner != null && boot.Runner.IsRunning && boot.IsPublicRoom)
        {
            return;     // already in one of its public rooms
        }
        boot.JoinLobby(kind, "");
    }

    private void DrawFriends(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style sel = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style dim = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Dim };
        Line(text, 198, 40, friendsAdding ? "ADD FRIENDS" : "FRIENDS", head, true);
        int y = 58;
        if (friendsAdding)
        {
            if (roomApes.Count == 0)
            {
                Line(text, 86, y, "NOBODY HERE TO ADD", dim, false);
            }
            for (int i = 0; i < roomApes.Count && i < FriendRows; i++)
            {
                string name = roomApes[i].PlayerName;
                Line(text, 86, y, Fit((i + 1) + " " + (string.IsNullOrEmpty(name) ? "SOMEONE" : name.ToUpperInvariant()), 32), row, false);
                y += 11;
            }
            if (GillaFriends.Status.Length > 0)
            {
                Line(text, 86, 128, Fit(GillaFriends.Status, 32), dim, false);
            }
            Line(text, 160, 172, "1-6 add them as a friend", hint, true);
            Line(text, 160, 181, "OPTION 1 back to your friends", hint, true);
            return;
        }
        List<GillaFriends.Friend> list = GillaFriends.List;
        for (int i = 0; i < list.Count && i < FriendRows; i++)
        {
            GillaFriends.Friend f = list[i];
            string mark = f.id == GillaFriends.Following ? "*" : " ";
            string line = (i + 1) + mark + Fit(string.IsNullOrEmpty(f.name) ? "SOMEONE" : f.name.ToUpperInvariant(), 10).PadRight(10) + " " + Where(f);
            Line(text, i == friendPick ? 80 : 86, y, (i == friendPick ? ">" : "") + Fit(line, 32), i == friendPick ? sel : (f.online ? row : dim), false);
            y += 11;
        }
        if (GillaFriends.Status.Length > 0)
        {
            Line(text, 86, 128, Fit(GillaFriends.Status, 32), dim, false);
        }
        Line(text, 160, 172, "1-6 pick, ENTER join, OPTION 2 follow", hint, true);
        Line(text, 160, 181, "OPTION 3 remove, OPTION 1 add people", hint, true);
        Line(text, 160, 190, "* = following: you go where they go", hint, true);
    }

    private static string Where(GillaFriends.Friend f)
    {
        if (f.room.Length > 0)
        {
            return f.room + " " + GillaFriends.KindLabel(f.kind);
        }
        if (f.hidden)
        {
            return "PRIVATE ROOM";
        }
        return f.online ? "ONLINE" : "OFFLINE";
    }

    private void DrawModes(ScreenFont.Style hint)
    {
        ScreenFont.Style head = new ScreenFont.Style { scale = 2, slant = 0f, colours = Heading, along = true };
        ScreenFont.Style row = new ScreenFont.Style { bold = false, scale = 1, slant = 0f, colours = Milk };
        ScreenFont.Style sel = new ScreenFont.Style { bold = true, scale = 1, slant = 0f, colours = Milk };
        Line(text, 198, 40, "MODES", head, true);
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        int y = 62;
        for (int i = 0; i < ModeKinds.Length; i++)
        {
            bool here = boot != null && boot.Kind == ModeKinds[i];
            Line(text, here ? 80 : 86, y, (here ? ">" : "") + (i + 1) + " " + NetworkBootstrap.LabelOf(ModeKinds[i]), here ? sel : row, false);
            y += 13;
        }
        Line(text, 160, 172, "1-4 join a public room of it", hint, true);
        Line(text, 160, 181, "BE THE MONSTER, DON'T SPLASH:", hint, true);
        Line(text, 160, 190, "use their buttons in the map", hint, true);
    }

    private static string Fit(string s, int most)
    {
        if (s == null) return "";
        return s.Length > most ? s.Substring(0, most) : s;
    }
}

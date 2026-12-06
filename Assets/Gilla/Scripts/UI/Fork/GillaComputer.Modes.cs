// Redux addition: the computer's MODES page. 1-7 joins a public room of a lobby played in the base
// (the regular game, HOT POTATO, HIDE AND SEEK, FREEZE TAG, MINING RUSH, GUN PVP, LAVA RISE). BE THE MONSTER, DON'T SPLASH and THE SANDBOX
// have places of their own: their pods take you there.
// (Wired into GillaComputer's pages by: "MODES" in PageNames, page == ModesPage -> ModesKey / DrawModes.)
using UnityEngine;

public partial class GillaComputer
{
    public const int ModesPage = 5;

    private static readonly NetworkBootstrap.Lobby[] ModeKinds =
    {
        NetworkBootstrap.Lobby.Regular,
        NetworkBootstrap.Lobby.Potato,
        NetworkBootstrap.Lobby.HideSeek,
        NetworkBootstrap.Lobby.Freeze,
        NetworkBootstrap.Lobby.Rush,
        NetworkBootstrap.Lobby.Pvp,
        NetworkBootstrap.Lobby.Lava
    };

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
            y += 12;
        }
        Line(text, 160, 172, "1-7 join a public room of it", hint, true);
        Line(text, 160, 181, "MONSTER, SPLASH, SANDBOX:", hint, true);
        Line(text, 160, 190, "use their pods in the base", hint, true);
    }
}

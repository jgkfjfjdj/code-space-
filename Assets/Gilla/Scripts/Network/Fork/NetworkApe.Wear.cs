// Redux addition: what this ape wears of the fork's own (GillaWearables draws them for everyone): the
// achievement badge over its head (GillaAchievements), and a crafted hat and hand trail (GillaCrafting).
// Only its own player changes them.
using Fusion;

public partial class NetworkApe
{
    [Networked] private byte BadgeNet { get; set; }
    [Networked] private byte HatNet { get; set; }
    [Networked] private byte TrailNet { get; set; }

    public byte BadgeWorn
    {
        get { return Live ? BadgeNet : (byte)0; }
    }

    public byte HatWorn
    {
        get { return Live ? HatNet : (byte)0; }
    }

    public byte TrailWorn
    {
        get { return Live ? TrailNet : (byte)0; }
    }

    // Your own game: what you wear (0: none).
    public void SetWear(byte badge, byte hat, byte trail)
    {
        if (Object == null || !Object.HasStateAuthority)
        {
            return;
        }
        if (BadgeNet != badge) BadgeNet = badge;
        if (HatNet != hat) HatNet = hat;
        if (TrailNet != trail) TrailNet = trail;
    }
}

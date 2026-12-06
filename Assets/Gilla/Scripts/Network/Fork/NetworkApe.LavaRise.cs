// Redux addition: this ape's part in LAVA RISE (GillaLavaRise).
//  - Every player: whether it's in this round and still out of the lava (LavaState). Only its own
//    player changes it: its own game sees itself go under.
//  - The referee (the room's master client) also keeps the round on its own ape: the part of the
//    round, which round it is, how high the lava is and the seconds on the clock. They're networked
//    so anyone who joins mid-round sees the same lava.
using Fusion;

public partial class NetworkApe
{
    public const byte LavaNotIn = 0;   // not in this round (between rounds, or came in late)
    public const byte LavaAlive = 1;
    public const byte LavaOut = 2;     // fell in

    [Networked] private byte LavaStateNet { get; set; }
    [Networked] private byte LavaRoundNet { get; set; }
    [Networked] private byte LavaPhaseNet { get; set; }
    [Networked] private float LavaLevelNet { get; set; }
    [Networked] private ushort LavaClockNet { get; set; }

    public byte LavaState
    {
        get { return Live ? LavaStateNet : LavaNotIn; }
    }

    // The round as this ape's player keeps it (only the referee's ape has one: phase not 0).
    public byte LavaPhase
    {
        get { return Live ? LavaPhaseNet : (byte)0; }
    }

    public byte LavaRound
    {
        get { return Live ? LavaRoundNet : (byte)0; }
    }

    public float LavaLevel
    {
        get { return Live ? LavaLevelNet : 0f; }
    }

    public int LavaClock
    {
        get { return Live ? LavaClockNet : 0; }
    }

    private bool OwnLava
    {
        get { return Object != null && Object.HasStateAuthority; }
    }

    // Your own game: in, out or not playing.
    public void SetLavaState(byte state)
    {
        if (OwnLava && LavaStateNet != state) LavaStateNet = state;
    }

    // The referee's game: the round on its own ape.
    public void SetLavaRound(byte phase, byte round, float level, int clock)
    {
        if (!OwnLava)
        {
            return;
        }
        if (LavaPhaseNet != phase) LavaPhaseNet = phase;
        if (LavaRoundNet != round) LavaRoundNet = round;
        if (LavaLevelNet != level) LavaLevelNet = level;
        ushort c = (ushort)System.Math.Max(0, System.Math.Min(clock, ushort.MaxValue));
        if (LavaClockNet != c) LavaClockNet = c;
    }

    // To everyone: this player fell in.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_LavaFell()
    {
        GillaLavaRise.Fell(this);
    }

    // From the referee: the round's over; who won (none: nobody, or time ran out with several left).
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_LavaOver(PlayerRef winner, byte survivors)
    {
        GillaLavaRise.RoundOver(winner, survivors);
    }
}

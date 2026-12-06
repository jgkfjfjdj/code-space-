// Redux addition: this ape's part in Mining Rush (GillaMiningRush): its team and the points it's
// mined this round. Only its own player changes them; the referee asks it to join a team, and
// whoever owns the cave's ore tells it what it broke.
using Fusion;

public partial class NetworkApe
{
    public const byte NoTeam = 0;
    public const byte TeamRed = 1;
    public const byte TeamBlue = 2;

    [Networked] private byte RushTeamNet { get; set; }
    [Networked] private ushort RushPointsNet { get; set; }

    public byte RushTeam
    {
        get { return Live ? RushTeamNet : NoTeam; }
    }

    public int RushPoints
    {
        get { return Live ? RushPointsNet : 0; }
    }

    // From the referee: a team (its points start again at nothing), or none (between rounds).
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_SetRushTeam(byte team)
    {
        RushTeamNet = team;
        RushPointsNet = 0;
        GillaMiningRush.YourTeam(team);
    }

    // From whoever owns the cave's ore: an ore this player broke, worth this many points.
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_RushMined(byte points, byte kind)
    {
        if (RushTeamNet == NoTeam || points == 0)
        {
            return;
        }
        RushPointsNet = (ushort)System.Math.Min(RushPointsNet + points, ushort.MaxValue);
        GillaMiningRush.YouMined(points, kind);
    }

    // From the referee: what part of the round it is, and for how many more seconds.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_RushPhase(byte phase, float seconds)
    {
        GillaMiningRush.PhaseFromReferee(phase, seconds);
    }

    // From the referee: the round's over; the winning team (none: a draw) and the score.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_RushOver(byte winner, int red, int blue)
    {
        GillaMiningRush.RoundOver(winner, red, blue);
    }
}

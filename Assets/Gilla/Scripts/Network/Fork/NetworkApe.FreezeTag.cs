// Redux addition: this ape's part in Freeze Tag (GillaFreezeTag). Only its own player changes its
// role; anyone may ask it to (the referee to start a round, a tagger who touched it), and its own
// game thaws it when a runner high-fives it.
using Fusion;

public partial class NetworkApe
{
    public const byte NotFreezing = 0;
    public const byte Running = 1;
    public const byte FrozenStiff = 2;
    public const byte Tagging = 3;

    [Networked] private byte FreezeRoleNet { get; set; }

    public byte FreezeRole
    {
        get { return Live ? FreezeRoleNet : NotFreezing; }
    }

    // From the referee: runner, tagger, or out of it (between rounds).
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_SetFreezeRole(byte role)
    {
        FreezeRoleNet = role;
        GillaFreezeTag.YourRole(role);
    }

    // From a tagger who touched this runner: frozen where they stand.
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Freeze(PlayerRef by)
    {
        if (FreezeRoleNet != Running || GillaFreezeTag.JustThawed)
        {
            return;
        }
        FreezeRoleNet = FrozenStiff;
        GillaFreezeTag.YouWereFrozen(by);
    }

    // Your own game: a runner's high five thawed you.
    public bool ThawSelf()
    {
        if (Object == null || !Object.HasStateAuthority || FreezeRoleNet != FrozenStiff)
        {
            return false;
        }
        FreezeRoleNet = Running;
        return true;
    }

    // From the referee: what part of the round it is, and for how many more seconds.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_FreezePhase(byte phase, float seconds)
    {
        GillaFreezeTag.PhaseFromReferee(phase, seconds);
    }
}

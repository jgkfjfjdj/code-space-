// Redux addition: this ape's part in Hide and Seek (GillaHideSeek), and the referees' words for the HUD.
// Only its own player changes its flags; anyone may ask it to (the referee to start a round, a
// seeker who touched it).
using Fusion;
using UnityEngine;

public partial class NetworkApe
{
    public const byte NotSeeking = 0;
    public const byte Hider = 1;
    public const byte Seeker = 2;

    [Networked] private byte SeekRole { get; set; }

    public byte HideSeekRole
    {
        get { return Live ? SeekRole : NotSeeking; }
    }

    // ---- Words from a referee, for everyone's HUD ----

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_ModeSay(string top, string bottom)
    {
        GillaForkModes.Say(top, bottom);
        GillaAchievements.HeardModeEnd(top);   // Redux: a round won on your side counts
    }

    // ---- Hide and Seek ----

    // From the referee: hider, seeker, or out of it (between rounds).
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_SetSeekRole(byte role)
    {
        SeekRole = role;
        GillaHideSeek.YourRole(role);
    }

    // From a seeker who touched this hider: found, and seeking now too.
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Found(PlayerRef by)
    {
        if (SeekRole != Hider)
        {
            return;
        }
        SeekRole = Seeker;
        GillaHideSeek.YouWereFound(by);
    }

    // From the referee: what part of the round it is, and for how many more seconds.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_HideSeekPhase(byte phase, float seconds)
    {
        GillaHideSeek.PhaseFromReferee(phase, seconds);
    }

    // From a hider's own game, now and then: a glimmer and a sound where they are.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_HideSeekPing(Vector3 at)
    {
        GillaHideSeek.Pinged(this, at);
    }
}

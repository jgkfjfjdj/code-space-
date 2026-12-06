// Redux addition: this ape's fishing rod (GillaFishing). Only its own player changes it: whether the rod
// is out, where the bobber is, and (to everyone) what it just caught and where its bobber splashed down.
using Fusion;
using UnityEngine;

public partial class NetworkApe
{
    public const byte RodAway = 0;
    public const byte RodHeld = 1;      // out, the bobber at its tip
    public const byte RodCast = 2;      // the bobber out at Bobber
    public const byte RodReeling = 3;   // the bobber coming back in (with a catch, maybe)

    [Networked] private byte RodNet { get; set; }
    [Networked] private Vector3 BobberNet { get; set; }

    public byte RodState
    {
        get { return Live ? RodNet : RodAway; }
    }

    public Vector3 Bobber
    {
        get { return Live ? BobberNet : Vector3.zero; }
    }

    // Your own game: the rod and the bobber, as they are now.
    public void SetRod(byte state, Vector3 bobber)
    {
        if (Object == null || !Object.HasStateAuthority)
        {
            return;
        }
        if (RodNet != state) RodNet = state;
        if ((BobberNet - bobber).sqrMagnitude > 1e-6f) BobberNet = bobber;
    }

    // To everyone: this ape landed a catch (GillaFishing.Catches[kind], size in centimetres).
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_FishCaught(byte kind, byte size)
    {
        GillaFishing.Caught(this, kind, size);
    }

    // To everyone: this ape's bobber hit the water here.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BobberSplash(Vector3 at)
    {
        GillaFishing.Splashed(at);
    }
}

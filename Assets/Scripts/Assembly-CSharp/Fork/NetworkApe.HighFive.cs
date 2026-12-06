// Redux addition: high fives (GillaHighFive). Only an ape's own player can send one for it.
using Fusion;
using UnityEngine;

public partial class NetworkApe
{
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_HighFive(PlayerRef with, Vector3 at)
    {
        GillaHighFive.Received(this, with, at);
    }
}

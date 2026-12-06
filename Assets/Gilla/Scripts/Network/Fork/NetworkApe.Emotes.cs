// Redux addition: emotes (GillaEmotes). Only an ape's own player can send one for it.
using Fusion;

public partial class NetworkApe
{
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_Emote(byte id)
    {
        GillaEmotes.Received(this, id);
    }
}

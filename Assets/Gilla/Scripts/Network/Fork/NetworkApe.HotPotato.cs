// Redux addition: Hot Potato (GillaHotPotato). Each ape carries its own part of the game: whether
// it has the potato and whether it's out of this game. Only its own player changes those; anyone
// may hand it the potato (the referee to start a round, a holder by touching it).
using Fusion;
using UnityEngine;

public partial class NetworkApe
{
    [Networked] private NetworkBool HotPotato { get; set; }
    [Networked] private NetworkBool PotatoOut { get; set; }

    // The holder's own game only: its own clock, as the players' clocks aren't the same.
    private float potatoBlowsAt;
    private float potatoReadyAt;
    private PlayerRef potatoFrom;
    private float potatoNoBackUntil;

    public bool HasPotato
    {
        get { return Live && HotPotato; }
    }

    public bool OutOfPotato
    {
        get { return Live && PotatoOut; }
    }

    // Seconds until it goes off (the holder's own game).
    public float PotatoLeft
    {
        get { return potatoBlowsAt - Time.time; }
    }

    // Just caught it: a moment before it can go on, so it isn't passed straight through.
    public bool PotatoReady
    {
        get { return Time.time >= potatoReadyAt; }
    }

    // No passing it straight back to whoever just gave it to you.
    public bool MayPassPotatoTo(NetworkApe other)
    {
        return !(other.ownerRef == potatoFrom && Time.time < potatoNoBackUntil);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TakePotato(float fuseLeft, PlayerRef from)
    {
        if (PotatoOut || HotPotato)
        {
            return;
        }
        HotPotato = true;
        potatoBlowsAt = Time.time + Mathf.Clamp(fuseLeft, 0.5f, 60f);
        potatoReadyAt = Time.time + GillaHotPotato.Grace;
        potatoFrom = from;
        potatoNoBackUntil = Time.time + GillaHotPotato.NoPassBack;
        GillaHotPotato.YouGotIt(from != PlayerRef.None);
    }

    // The holder's own game, as it hands the potato on.
    public void LetGoOfPotato()
    {
        HotPotato = false;
    }

    // The holder's own game, when the fuse runs out: out of this game, and BOOM for everyone.
    public void BlowPotato()
    {
        HotPotato = false;
        PotatoOut = true;
        Vector3 at = rightHand != null ? rightHand.position : (head != null ? head.position : transform.position);
        RPC_PotatoBoom(at);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_PotatoBoom(Vector3 at)
    {
        GillaHotPotato.Boom(this, at);
    }

    // From the referee: everyone's back in for a new game.
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_PotatoNewGame()
    {
        HotPotato = false;
        PotatoOut = false;
    }

    // From the referee's own ape: words for everyone's HUD.
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_PotatoSay(string top, string bottom)
    {
        GillaHotPotato.Say(top, bottom);
        if (bottom == "HOT POTATO") GillaAchievements.HeardModeEnd(top);   // Redux: "<NAME> WINS!"
    }
}

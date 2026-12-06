// Redux addition: a stash takes other players' things too (GillaStash, GillaStashOthers). Whoever lets go
// of a thing over a stash's hopper gets it, whoever's it was: if their game isn't the thing's network
// owner (its state authority), it asks the owner's game to put it in a stash for them (RPC_StashFor). The
// owner's game checks the ask (the asker, that nobody's holding it, that it hasn't been eaten since, that
// it's at a stash's hopper), marks it as a stash's, kept for the asker (as its own game would: EatenBy,
// PaidTo, Eats, which the asker's stash watches for: StashedFor), hides it and takes it off the room a
// moment later (so the mark reaches everyone first).
using System.Collections;
using Fusion;
using UnityEngine;

public partial class GillaItemNet
{
    private const float StashForDespawnAfter = 1.5f;

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_StashFor(PlayerRef who, int eats, RpcInfo info = default)
    {
        if (!Live || Object == null || !Object.HasStateAuthority || item == null) return;
        if (who.IsNone || (!info.Source.IsNone && info.Source != who)) return;   // only for the one asking
        if (Gone || Holder != PlayerRef.None || item.Hand >= 0 || item.Gone || item.Swallowed) return;
        if (Eats != eats) return;                                                 // eaten since: not again
        if (!GillaStash.NearAHopper(transform.position)) return;
        EatenBy = StashMark;
        PaidTo = who;
        Eats = Eats + 1;
        seenEats = Eats;
        item.Stashed();
        StartCoroutine(DespawnSoon());
    }

    private IEnumerator DespawnSoon()
    {
        yield return new WaitForSecondsRealtime(StashForDespawnAfter);
        if (Live && Object != null && Object.HasStateAuthority)
        {
            Runner.Despawn(Object);
        }
    }
}

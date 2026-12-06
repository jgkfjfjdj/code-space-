// Redux addition: a stash takes anyone's things, not only your own (GillaStash.Take). Whoever puts a thing
// in gets it: the one who last let go of it over the hopper.
//   - Something you let go of (in the last few seconds) that lands in a stash's hopper: yours, whoever's it
//     was. If your game is its network owner it goes in as before; if not, your game asks the owner's
//     (GillaItemNet.RPC_StashFor) and keeps it once the room has it as a stash's, kept for you.
//   - Something of yours (your game owns it) that someone else let go of in a hopper: left a moment
//     (GiveWay) for their game to ask for it; still there after that (it rolled in, say): yours, as before.
// This side only knows its own hands, so it remembers when each thing was last in one of them.
using System.Collections.Generic;
using UnityEngine;

public static class GillaStashOthers
{
    public const float PutInFor = 8f;     // s after you let go of it that it's still "put in by you"
    public const float GiveWay = 1.5f;    // s a thing of yours waits in a hopper for whoever put it in

    private static readonly Dictionary<GillaItem, float> heldAt = new Dictionary<GillaItem, float>();
    private static readonly Dictionary<GillaItem, float> inHopperSince = new Dictionary<GillaItem, float>();
    private static readonly List<GillaItem> stale = new List<GillaItem>();
    private static int lookedAt = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        heldAt.Clear();
        inHopperSince.Clear();
        lookedAt = -1;
    }

    // Once a frame (any stash may ask first): note what's in your hands, and forget what's gone.
    public static void Look()
    {
        if (lookedAt == Time.frameCount) return;
        lookedAt = Time.frameCount;
        float now = Time.unscaledTime;
        List<GillaItem> all = GillaItem.All;
        for (int i = 0; i < all.Count; i++)
        {
            GillaItem it = all[i];
            if (it != null && it.Hand >= 0) heldAt[it] = now;
        }
        stale.Clear();
        foreach (KeyValuePair<GillaItem, float> kv in heldAt)
        {
            if (kv.Key == null || now - kv.Value > PutInFor * 4f) stale.Add(kv.Key);
        }
        for (int i = 0; i < stale.Count; i++) heldAt.Remove(stale[i]);
        stale.Clear();
        foreach (KeyValuePair<GillaItem, float> kv in inHopperSince)
        {
            if (kv.Key == null || now - kv.Value > 60f) stale.Add(kv.Key);
        }
        for (int i = 0; i < stale.Count; i++) inHopperSince.Remove(stale[i]);
    }

    // You let go of it a moment ago (and nobody's holding it now).
    public static bool PutInByMe(GillaItem item)
    {
        float at;
        return item != null && item.Hand < 0 && heldAt.TryGetValue(item, out at) && Time.unscaledTime - at <= PutInFor;
    }

    // How long it's been in a hopper (noted when a stash sees it there; 0 the first time).
    public static float InHopperFor(GillaItem item)
    {
        float since;
        if (item == null) return 0f;
        if (!inHopperSince.TryGetValue(item, out since))
        {
            inHopperSince[item] = Time.unscaledTime;
            return 0f;
        }
        return Time.unscaledTime - since;
    }

    // What a stash does with a thing in its hopper (pure, tested).
    public enum Choice
    {
        Skip,       // not for this game to take (yet)
        Take,       // this game owns it: in it goes, as before
        Ask         // someone else's: ask its owner's game to put it in for you
    }

    public static Choice Decide(bool mine, bool putByMe, bool heldByAnyone, float inHopperFor)
    {
        if (heldByAnyone) return Choice.Skip;
        if (putByMe) return mine ? Choice.Take : Choice.Ask;
        if (mine) return inHopperFor >= GiveWay ? Choice.Take : Choice.Skip;
        return Choice.Skip;
    }
}

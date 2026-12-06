// What this fork's game modes (Hot Potato, Hide and Seek, Freeze Tag, Mining Rush) share: the lobby's runner, words on
// everyone's HUD, a buzz in both hands, a player's name, and a hand touching another player.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using Fusion;

public static class GillaForkModes
{
    // The room's runner while you're in a room of this lobby, else null.
    public static NetworkRunner Runner(NetworkBootstrap.Lobby kind)
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (boot == null || boot.Kind != kind || boot.Joining)
        {
            return null;
        }
        NetworkRunner runner = boot.Runner;
        return runner != null && runner.IsRunning ? runner : null;
    }

    // The players in the room (apes that are spawned and valid).
    public static void Players(List<NetworkApe> into)
    {
        into.Clear();
        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe ape = all[i];
            if (ape != null && ape.Object != null && ape.Object.IsValid)
            {
                into.Add(ape);
            }
        }
    }

    public static void Say(string top, string bottom)
    {
        GillaHud hud = GillaHud.Instance;
        if (hud != null)
        {
            hud.Show(top, bottom);
        }
    }

    // From the referee: on everyone's HUD (through its own ape), or only its own if it has none.
    public static void Announce(string top, string bottom)
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null && me.IsLocal)
        {
            me.RPC_ModeSay(top, bottom);
        }
        else
        {
            Say(top, bottom);
        }
    }

    public static void Buzz(float amplitude, float seconds)
    {
        InputDevice l = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        InputDevice r = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (l.isValid) l.SendHapticImpulse(0, amplitude, seconds);
        if (r.isValid) r.SendHapticImpulse(0, amplitude, seconds);
    }

    public static string Name(NetworkApe ape)
    {
        if (ape == null || string.IsNullOrEmpty(ape.PlayerName))
        {
            return "SOMEONE";
        }
        return ape.PlayerName.ToUpperInvariant();
    }

    // Your hand on another player's head or hands.
    public static bool Touches(Transform hand, NetworkApe other, float reach)
    {
        if (hand == null || other == null)
        {
            return false;
        }
        Vector3 p = hand.position;
        float near = reach * reach;
        return Near(p, other.head, near * 1.5f) || Near(p, other.leftHand, near) || Near(p, other.rightHand, near);
    }

    private static bool Near(Vector3 p, Transform t, float sqr)
    {
        return t != null && (t.position - p).sqrMagnitude <= sqr;
    }
}

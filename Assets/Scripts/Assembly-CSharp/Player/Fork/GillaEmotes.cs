// Emotes. Click the left thumbstick in for HI!, or hold it in and push it a way:
//   up GG, right LOL, left HELP!, down DANCE!
// Everyone in the room sees the word in a bubble over your head for a few seconds, and DANCE!
// sways your ape to a beat too (GillaEmoteBubble). On PC with no headset: keys 1-5.
//
// Sets itself up: when a scene loads (and when the monster rig swaps back) it adds itself to the
// object with GorillaLocomotion.Player on it, like GillaBackflip. It's sent to the room through
// NetworkApe.RPC_Emote (NetworkApe.Emotes.cs), which only the ape's own player can send.
// The left thumbstick's click is otherwise unused (the stick itself only moves the monster).
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using GorillaLocomotion;

[DisallowMultipleComponent]
public class GillaEmotes : MonoBehaviour
{
    public const byte None = 0;
    public const byte Hi = 1;
    public const byte Gg = 2;
    public const byte Lol = 3;
    public const byte Help = 4;
    public const byte Dance = 5;

    // What each one says, by number (the bubble draws it in PixelFont).
    public static readonly string[] Words = new string[] { "", "HI!", "GG", "LOL", "HELP!", "DANCE!" };

    [Tooltip("How far the stick has to go (0-1) while held in to pick an emote.")]
    public float pushAt = 0.6f;
    [Tooltip("Seconds between your emotes, so nobody can flood the room with them.")]
    public float again = 1.5f;

    private static bool hooked;
    private bool clickWas;
    private bool chose;
    private float nextEmote;

    public static bool Valid(byte id)
    {
        return id > None && id < Words.Length;
    }

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        MonsterPlayer.RigChanged -= Attach;
        hooked = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!hooked)
        {
            SceneManager.sceneLoaded += Loaded;
            MonsterPlayer.RigChanged += Attach;
            hooked = true;
        }
        Attach();
    }

    private static void Loaded(Scene scene, LoadSceneMode mode)
    {
        Attach();
    }

    private static void Attach()
    {
        Player p = Player.Instance;
        if (p == null || p.GetComponent<GillaEmotes>() != null)
        {
            return;
        }
        p.gameObject.AddComponent<GillaEmotes>();
        Debug.Log("[GillaEmotes] added to '" + p.name + "': click the left stick (keys 1-5 on desktop) to emote");
    }

    // ---- Picking one ----

    private void Update()
    {
        byte pick = Read();
        if (pick == None || Time.time < nextEmote)
        {
            return;
        }
        if (MonsterPlayer.IsMonster || GillaFreecam.On)
        {
            return;
        }
        nextEmote = Time.time + again;
        Send(pick);
    }

    private byte Read()
    {
        if (!XRSettings.isDeviceActive)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return None;
            if (keyboard.digit1Key.wasPressedThisFrame) return Hi;
            if (keyboard.digit2Key.wasPressedThisFrame) return Gg;
            if (keyboard.digit3Key.wasPressedThisFrame) return Lol;
            if (keyboard.digit4Key.wasPressedThisFrame) return Help;
            if (keyboard.digit5Key.wasPressedThisFrame) return Dance;
            return None;
        }
        return Pick(StickClicked(), GillaSticks.Read(XRNode.LeftHand, 0f));
    }

    // One emote per click: the first way the stick is pushed while it's held in, or HI! if it's
    // let go without being pushed anywhere.
    private byte Pick(bool click, Vector2 stick)
    {
        if (!click)
        {
            bool released = clickWas && !chose;
            clickWas = false;
            chose = false;
            return released ? Hi : None;
        }
        clickWas = true;
        if (chose || stick.magnitude < pushAt)
        {
            return None;
        }
        chose = true;
        if (Mathf.Abs(stick.y) >= Mathf.Abs(stick.x))
        {
            return stick.y > 0f ? Gg : Dance;
        }
        return stick.x > 0f ? Lol : Help;
    }

    private static bool StickClicked()
    {
        bool pressed;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (device.isValid && device.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out pressed) && pressed)
        {
            return true;
        }
        XRController controller = XRController.leftHand;
        if (controller != null)
        {
            ButtonControl click = controller.TryGetChildControl<ButtonControl>("thumbstickClicked");
            if (click == null)
            {
                click = controller.TryGetChildControl<ButtonControl>("primary2DAxisClick");
            }
            if (click != null && click.isPressed)
            {
                return true;
            }
        }
        return false;
    }

    // ---- Sending and showing ----

    private static void Send(byte id)
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null && me.IsLocal)
        {
            me.RPC_Emote(id);
        }
        // You don't see your own ape's head, so say it by your hand instead.
        GillaToast.Show(0, "EMOTE", Words[id], false);
        GillaQuests.Report(GillaQuests.Stat.Emotes, 1);
    }

    // Every player's game, for every emote sent in the room (NetworkApe.RPC_Emote).
    public static void Received(NetworkApe ape, byte id)
    {
        if (ape == null || !Valid(id) || ape.IsLocal)
        {
            return;
        }
        GillaEmoteBubble bubble = GillaEmoteBubble.For(ape);
        if (bubble != null)
        {
            bubble.Play(id);
        }
    }
}

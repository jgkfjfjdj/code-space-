// Emotes. Hold the left thumbstick in and the emote wheel opens by your left hand (GillaEmoteWheel):
// push the stick towards one of its eight and let the click go to send it; let go without pushing
// anywhere for HI! (the middle). Round the wheel from the top:
//   GG, YES!, LOL, CHEER!, DANCE!, NO!, HELP!, WOW!
// Everyone in the room sees the word in a bubble over your head for a few seconds; DANCE! sways
// your ape to a beat and CHEER! bounces it (GillaEmoteBubble). On PC with no headset: keys 1-9.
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
    public const byte Yes = 6;
    public const byte No = 7;
    public const byte Wow = 8;
    public const byte Cheer = 9;

    // What each one says, by number (the bubble draws it in PixelFont).
    public static readonly string[] Words = new string[] { "", "HI!", "GG", "LOL", "HELP!", "DANCE!", "YES!", "NO!", "WOW!", "CHEER!" };

    // The wheel's eight, clockwise from the top (the middle is HI!).
    public static readonly byte[] Wheel = new byte[] { Gg, Yes, Lol, Cheer, Dance, No, Help, Wow };

    [Tooltip("How far the stick has to go (0-1) while held in to pick an emote.")]
    public float pushAt = 0.6f;
    [Tooltip("Seconds between your emotes, so nobody can flood the room with them.")]
    public float again = 1.5f;

    private static bool hooked;
    private bool clickWas;
    private int slot = -1;              // the wheel's slot picked while the click's held (-1: the middle)
    private float nextEmote;
    private GillaEmoteWheel wheel;

    // The wheel is open (the left stick's held in).
    public bool WheelOpen
    {
        get { return clickWas; }
    }

    // The slot picked so far (-1: the middle, HI!).
    public int WheelSlot
    {
        get { return slot; }
    }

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
        Debug.Log("[GillaEmotes] added to '" + p.name + "': hold the left stick in for the emote wheel (keys 1-9 on desktop)");
    }

    // ---- Picking one ----

    private void Update()
    {
        byte pick = Read();
        bool show = clickWas && !MonsterPlayer.IsMonster && !GillaFreecam.On;
        if (show && wheel == null)
        {
            wheel = GillaEmoteWheel.Make(this);
        }
        if (wheel != null)
        {
            wheel.Shown(show);
        }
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
            if (keyboard.digit6Key.wasPressedThisFrame) return Yes;
            if (keyboard.digit7Key.wasPressedThisFrame) return No;
            if (keyboard.digit8Key.wasPressedThisFrame) return Wow;
            if (keyboard.digit9Key.wasPressedThisFrame) return Cheer;
            return None;
        }
        return Pick(StickClicked(), GillaSticks.Read(XRNode.LeftHand, 0f));
    }

    // One emote per click: while the stick's held in, the way it's pushed picks a slot of the wheel
    // (the last one picked stays picked if the stick springs back); letting the click go sends it,
    // or HI! if none was picked.
    private byte Pick(bool click, Vector2 stick)
    {
        if (!click)
        {
            byte sent = None;
            if (clickWas)
            {
                sent = slot >= 0 ? Wheel[slot] : Hi;
            }
            clickWas = false;
            slot = -1;
            return sent;
        }
        clickWas = true;
        int now = Slot(stick, pushAt);
        if (now >= 0)
        {
            slot = now;
        }
        return None;
    }

    // Which of the wheel's eight the stick points at (0 the top, clockwise), or -1 if it isn't
    // pushed far enough.
    public static int Slot(Vector2 stick, float pushAt)
    {
        if (stick.magnitude < pushAt)
        {
            return -1;
        }
        float a = Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg;     // 0 up, 90 right
        if (a < 0f)
        {
            a += 360f;
        }
        return Mathf.FloorToInt((a + 22.5f) / 45f) % 8;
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

    private void OnDestroy()
    {
        if (wheel != null)
        {
            Destroy(wheel.gameObject);
        }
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

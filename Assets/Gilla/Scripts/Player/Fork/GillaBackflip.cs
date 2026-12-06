// Joystick backflip. Flick the right thumbstick straight down and the whole player rig hops and
// turns one full backflip around your head, then lands upright facing the way you started.
//
// Sets itself up: when a scene loads (and when the monster rig swaps back) it adds itself to the
// object with GorillaLocomotion.Player on it, so nothing has to be placed in a scene or prefab.
//
// How it fits the rig:
//   - GorillaLocomotion.Player.Launch gives the hop and stops the hands catching on things for
//     the length of the flip (the same call KillCam uses to throw you).
//   - The rig is turned around the head (like Player.Turn), and Player.InitializeValues is called
//     after each step so the arm-swing code doesn't read the hands' sweep as a push off a wall.
//   - SnapTurn is held still while you flip (through SnapTurn.TestStick), so a turn can't tip the
//     flip sideways. The right stick's up/down is otherwise unused (SnapTurn reads only its x).
//   - The others see it through your synced head and hands (NetworkBootstrap's rig).
//
// On PC with no headset press B. With the desktop controls (GorillaSim) the real rig moves you, so
// the flip is the same as in VR; with the older DesktopTestRig only the camera flips (same hop).
//
// Each whole flip counts toward the "DO 10 BACKFLIPS" daily quest (GillaQuests.Stat.Backflips),
// at most one every countEvery seconds (3 by default).
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using GorillaLocomotion;

[DefaultExecutionOrder(95)]
[DisallowMultipleComponent]
public class GillaBackflip : MonoBehaviour
{
    [Tooltip("The stick that flips you. The right one is free for it: SnapTurn only reads its left-right.")]
    public XRNode stick = XRNode.RightHand;
    [Tooltip("How far down the stick has to go to flip you (0-1).")]
    public float flickAt = 0.8f;
    [Tooltip("The stick has to come back above this much down before it can flip you again.")]
    public float rearmAt = 0.3f;
    [Tooltip("The most sideways stick a flick can have, so a turn never flips you.")]
    public float mostSideways = 0.5f;
    [Tooltip("How long one flip takes, seconds.")]
    public float seconds = 0.65f;
    [Tooltip("The hop up as the flip starts, metres per second at normal size (grows with the square root of your size).")]
    public float hop = 5f;
    [Tooltip("How much of your speed along the ground you carry into the flip (0 = straight up, 1 = all of it).")]
    public float keepSpeed = 1f;
    [Tooltip("Seconds after a flip before the next can start.")]
    public float cooldown = 0.35f;
    [Tooltip("Only flip while a hand is on something, pushing off it.")]
    public bool fromSurfaceOnly;
    [Tooltip("How hard both controllers buzz as the flip starts (0 = not at all).")]
    public float buzz = 0.35f;
    [Tooltip("Played at your head as the flip starts (one of them). Optional.")]
    public AudioClip[] whooshes;
    [Tooltip("Seconds after a flip counts toward the daily quest before another can: flips in between still happen, they just don't count.")]
    public float countEvery = 3f;

    private const Key DeskKey = Key.B;
    private const float FullTurn = 360f;

    private static bool hooked;

    private Player player;
    private DesktopTestRig desk;
    private Rigidbody body;
    private bool flipping;
    private bool flipDesk;
    private bool armed = true;
    private bool heldTurn;
    private float startedAt;
    private float nextFlip;
    private float turned;
    private float nextCounted;
    private Vector3 axis;
    private Quaternion upright;

    public bool Flipping
    {
        get { return flipping; }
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
        if (p == null || p.GetComponent<GillaBackflip>() != null)
        {
            return;
        }
        p.gameObject.AddComponent<GillaBackflip>();
        Debug.Log("[GillaBackflip] added to '" + p.name + "': flick the right stick down (B on desktop) to backflip");
    }

    // ---- The flip ----

    private void Awake()
    {
        player = GetComponent<Player>();
        desk = GetComponent<DesktopTestRig>();
        body = GetComponent<Rigidbody>();
        if (player == null)
        {
            Debug.LogWarning("[GillaBackflip] no GorillaLocomotion.Player on '" + name + "': removing");
            Destroy(this);
        }
    }

    private void OnDisable()
    {
        if (flipping)
        {
            End();
        }
    }

    // The desktop rig is on (no headset): it turns itself off in Start when a headset is in use.
    private bool OnDesk
    {
        get { return desk != null && desk.isActiveAndEnabled && desk.head != null; }
    }

    // Times the game has hold of you, or you aren't the ape: no flipping then.
    private static bool Blocked
    {
        get
        {
            if (GillaFreecam.On || MonsterPlayer.IsMonster)
            {
                return true;
            }
            KillCam cam = KillCam.Local;
            return cam != null && cam.Busy;
        }
    }

    private void LateUpdate()
    {
        if (flipping)
        {
            if (Blocked || (!flipDesk && !player.isActiveAndEnabled))
            {
                End();
                return;
            }
            Step();
            return;
        }
        bool onDesk = OnDesk;
        if (!Asked(onDesk || GorillaSim.DesktopOn) || Blocked || Time.time < nextFlip)
        {
            return;
        }
        if (fromSurfaceOnly && !onDesk && !player.IsHandTouching(true) && !player.IsHandTouching(false))
        {
            return;
        }
        Begin(onDesk);
    }

    // A fresh flick down (one per push: the stick has to come back up before the next), or B.
    private bool Asked(bool keys)
    {
        if (keys)
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard[DeskKey].wasPressedThisFrame;
        }
        Vector2 v = GillaSticks.Read(stick, 0f);
        if (v.y > -rearmAt)
        {
            armed = true;
        }
        if (!armed || v.y > -flickAt || Mathf.Abs(v.x) > mostSideways)
        {
            return false;
        }
        armed = false;
        return true;
    }

    private Transform Head
    {
        get { return flipDesk ? desk.head : player.headCollider.transform; }
    }

    private void Begin(bool onDesk)
    {
        flipDesk = onDesk;
        Transform head = Head;

        // Flip over the way you're facing (flattened, so looking up or down doesn't tilt it).
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        }
        forward.Normalize();
        axis = Vector3.Cross(Vector3.up, forward);
        upright = transform.rotation;
        turned = 0f;
        startedAt = Time.time;
        flipping = true;

        float size = Mathf.Sqrt(Mathf.Max(transform.lossyScale.y, 0.01f));
        Vector3 moving = body != null ? body.linearVelocity : Vector3.zero;
        Vector3 along = Vector3.ProjectOnPlane(moving, Vector3.up) * keepSpeed;
        Vector3 launch = along + Vector3.up * hop * size;
        if (flipDesk)
        {
            // The desktop rig keeps the body's up-down speed itself (DesktopTestRig.FixedUpdate).
            if (body != null && !body.isKinematic)
            {
                body.linearVelocity = launch;
            }
        }
        else
        {
            player.Launch(launch, seconds);
            if (!SnapTurn.TestStick.HasValue)
            {
                SnapTurn.TestStick = Vector2.zero;
                heldTurn = true;
            }
            Buzz(XRNode.LeftHand);
            Buzz(XRNode.RightHand);
        }
        Sfx.Play(whooshes, head.position, 0.6f, 0.95f, 1.05f);
    }

    private void Step()
    {
        float t = Mathf.Clamp01((Time.time - startedAt) / Mathf.Max(seconds, 0.05f));
        float target = FullTurn * Ease(t);
        if (flipDesk)
        {
            // DesktopTestRig sets the head's turn fresh every Update, so add the whole flip on top.
            desk.head.rotation = Quaternion.AngleAxis(-target, axis) * desk.head.rotation;
        }
        else
        {
            TurnRig(Quaternion.AngleAxis(-(target - turned), axis));
        }
        turned = target;
        if (t >= 1f)
        {
            End();
            // Only a whole flip counts (one cut short by a grab or the monster doesn't), and at
            // most one every countEvery seconds, so the quest can't be spammed through.
            if (Time.time >= nextCounted)
            {
                nextCounted = Time.time + countEvery;
                GillaQuests.Report(GillaQuests.Stat.Backflips, 1);
            }
        }
    }

    // Puts you back upright (exactly as you started, so no drift builds up) and lets go of SnapTurn.
    private void End()
    {
        flipping = false;
        nextFlip = Time.time + cooldown;
        if (!flipDesk && player != null)
        {
            TurnRig(upright * Quaternion.Inverse(transform.rotation));
        }
        if (heldTurn)
        {
            if (SnapTurn.TestStick == Vector2.zero)
            {
                SnapTurn.TestStick = null;
            }
            heldTurn = false;
        }
    }

    // Turns the rig around the head (as Player.Turn does for a snap turn), then tells the
    // arm-swing code the hands are where they now are, so it doesn't count the sweep as a push.
    private void TurnRig(Quaternion turn)
    {
        Vector3 pivot = player.headCollider.transform.position;
        transform.position = pivot + turn * (transform.position - pivot);
        transform.rotation = turn * transform.rotation;
        player.InitializeValues();
    }

    // Starts and ends slowly, fastest at the top of the flip.
    private static float Ease(float t)
    {
        return t - Mathf.Sin(2f * Mathf.PI * t) / (2f * Mathf.PI);
    }

    private void Buzz(XRNode hand)
    {
        if (buzz <= 0f)
        {
            return;
        }
        InputDevice device = InputDevices.GetDeviceAtXRNode(hand);
        if (device.isValid)
        {
            device.SendHapticImpulse(0, buzz, 0.08f);
        }
    }
}

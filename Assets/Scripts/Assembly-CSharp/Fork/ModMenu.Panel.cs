// Redux addition: the owner's menu as a panel in front of you instead of a board held in your left
// hand. Press Y (left controller; M in the editor) to bring it up in front of you, and press Y again
// to put it away. It stays where it was put relative to your rig, so it comes with you as you move
// and turn, and comes back in front of you if you get too far from it.
//
// Point at it with your right hand: a pointer comes out of the controller, the row it's on lights
// up, and the right trigger presses it (holding the trigger repeats a row that repeats, as touching
// it did). While the panel is up the right trigger doesn't fly.
//
// The owner's side boards (Size, OP, Punch, when you have them) stand in a row beside it, as they
// did beside the held board, and are pointed at the same way. Shop stands, the staff menu and the
// menus other players buy are as they were. On PC with the desktop controls (GorillaSim) the menu
// is ModMenu.Desk.cs's, in front of the camera and used with the mouse.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

public partial class ModMenu
{
    private const float PanelDistance = 0.7f;   // m in front of your eyes
    private const float PanelDrop = 0.12f;      // m below eye height (and the menu's UP / DOWN on top)
    private const float PanelSize = 2f;         // the panel's tallest side is the menu's SIZE times this
    private const float PanelRefollow = 1.5f;   // m from your head before it comes back in front of you
    private const float PointerReach = 4f;      // m the pointer reaches
    private const float PointerStub = 0.25f;    // m of pointer shown when it's on nothing
    private const float PointerWidth = 0.004f;  // m
    private const float TriggerDown = 0.6f;

    private static readonly List<ModMenu> panelBoards = new List<ModMenu>();

    private bool panelOpen;
    private bool menuButtonWas;
    private Vector3 panelLocalPos;              // where it was put, in the rig's space
    private Quaternion panelLocalRot = Quaternion.identity;
    private float pointerDist = -1f;            // how far along the pointer it's on this board (-1: not)
    private Vector3 pointerAt;
    private bool triggerWas;
    private Hit pointerHeld;
    private LineRenderer laser;
    private Material laserMat;
    private Color laserColour = Color.white;

    // The owner's menu and the owner's side boards; never a shop stand.
    private bool Panel
    {
        get { return stand == null && (kind == Kind.Owner || OwnersSide) && !GorillaSim.DesktopOn; }
    }

    // Y toggles the panel (the side boards follow the owner's menu).
    private bool PanelWanted()
    {
        if (extra)
        {
            return host != null && host.panelOpen;
        }
        bool down = MenuButton();
        if (down && !menuButtonWas)
        {
            panelOpen = !panelOpen;
            if (panelOpen)
            {
                PutPanelInFront();
            }
        }
        menuButtonWas = down;
        if (panelOpen && gt != null)
        {
            Vector3 at = gt.transform.TransformPoint(panelLocalPos);
            float far = PanelRefollow * RigScale;
            if ((Head().position - at).sqrMagnitude > far * far)
            {
                PutPanelInFront();
            }
        }
        return panelOpen;
    }

    // In front of your eyes, level, facing you; kept in the rig's space so it moves with you.
    private void PutPanelInFront()
    {
        Transform head = Head();
        float rig = RigScale;
        Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
        {
            flat = Vector3.ProjectOnPlane(head.up, Vector3.up);   // looking straight up or down
        }
        if (flat.sqrMagnitude < 0.0001f)
        {
            flat = gt.transform.forward;
        }
        flat.Normalize();
        Vector3 pos = head.position + flat * (PanelDistance * rig) + Vector3.up * ((upM - PanelDrop) * rig);
        Quaternion rot = Quaternion.LookRotation(flat, Vector3.up);   // the board's face looks back at you along -forward
        panelLocalPos = gt.transform.InverseTransformPoint(pos);
        panelLocalRot = Quaternion.Inverse(gt.transform.rotation) * rot;
    }

    private void PlacePanel3D()
    {
        ModMenu owner = extra && host != null ? host : this;
        if (owner != this)
        {
            sizeM = owner.sizeM;
            upM = owner.upM;
        }
        float rig = RigScale;
        float scale = rig * sizeM * PanelSize * (opLook ? 1.15f : 1f) / Mathf.Max(W, H);
        root.SetPositionAndRotation(gt.transform.TransformPoint(owner.panelLocalPos), gt.transform.rotation * owner.panelLocalRot);
        float e = closing ? anim * anim : EaseOutBack(anim);
        root.localScale = Vector3.one * scale * Mathf.Max(e, 0.0001f);
        if (owner != this)
        {
            root.position = root.position + (root.rotation * Vector3.right) * RowOffset(rig);
        }
    }

    private float PanelFactor
    {
        get { return Panel ? PanelSize : 1f; }
    }

    private static float RightTrigger()
    {
        float trigger = 0f;
        UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out trigger))
        {
            return trigger;
        }
        return 0f;
    }

    private void PointerRay(out Vector3 from, out Vector3 dir)
    {
        from = RightHand();
        dir = (gt.rightHandTransform.rotation * AimFromGrip) * Vector3.forward;
    }

    // Which row (or arrow) the right-hand pointer is on, on this board.
    private Hit PointerHit()
    {
        pointerDist = -1f;
        Hit best = null;
        foreach (Hit h in Pressable())
        {
            h.hovered = false;
        }
        if (root == null || !shown || closing || gt == null)
        {
            return null;
        }
        Vector3 from;
        Vector3 dir;
        PointerRay(out from, out dir);
        Plane plane = new Plane(-root.forward, root.position);
        Ray ray = new Ray(from, dir);
        float enter;
        if (!plane.Raycast(ray, out enter) || enter > PointerReach * RigScale)
        {
            return null;
        }
        Vector3 at = ray.GetPoint(enter);
        Vector3 local = root.InverseTransformPoint(at);
        if (Mathf.Abs(local.x) > W * 0.5f || Mathf.Abs(local.y) > H * 0.5f)
        {
            return null;
        }
        pointerDist = enter;
        pointerAt = at;
        foreach (Hit h in Pressable())
        {
            if (Mathf.Abs(local.x - h.basePos.x) < h.size.x * 0.5f
                && Mathf.Abs(local.y - h.basePos.y) < h.size.y * 0.5f)
            {
                best = h;
            }
        }
        if (best != null)
        {
            best.hovered = true;
        }
        return best;
    }

    // The right trigger presses what the pointer is on; held, it repeats a row that repeats.
    private void PanelPresses()
    {
        Hit h = PointerHit();
        bool trig = RightTrigger() > TriggerDown;
        bool down = trig && !triggerWas;
        triggerWas = trig;
        if (h != null && h != lastTouched)
        {
            UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (device.isValid)
            {
                device.SendHapticImpulse(0, 0.08f, 0.015f);
            }
        }
        if (h != null && down && nextPress <= Time.unscaledTime)
        {
            Press(h, true);
            pointerHeld = h;
            nextRepeat = Time.unscaledTime + RepeatAfter;
        }
        else if (h != null && trig && h == pointerHeld)
        {
            Repeats(h);
        }
        if (!trig)
        {
            pointerHeld = null;
        }
        lastTouched = h;
    }

    // Opening: a trigger already held doesn't press whatever the pointer lands on first.
    private void PanelOpened()
    {
        triggerWas = RightTrigger() > TriggerDown;
        pointerHeld = null;
        lastTouched = null;
    }

    // After the board has moved this frame: the dot where the pointer meets it, and (from the
    // owner's menu) the pointer itself, out to the nearest board it's on.
    private void PanelLate()
    {
        if (shown && !closing)
        {
            PointerHit();
        }
        if (extra)
        {
            return;
        }
        bool on = shown && !closing && gt != null;
        if (!on)
        {
            if (laser != null && laser.enabled)
            {
                laser.enabled = false;
            }
            return;
        }
        if (laser == null)
        {
            MakeLaser();
        }
        float best = pointerDist;
        GetComponents(panelBoards);
        foreach (ModMenu b in panelBoards)
        {
            if (b != this && b.extra && b.host == this && !b.leaving && b.pointerDist >= 0f && (best < 0f || b.pointerDist < best))
            {
                best = b.pointerDist;
            }
        }
        panelBoards.Clear();
        Vector3 from;
        Vector3 dir;
        PointerRay(out from, out dir);
        float rig = RigScale;
        float len = best >= 0f ? best : PointerStub * rig;
        laser.enabled = true;
        laser.widthMultiplier = PointerWidth * rig;
        laser.SetPosition(0, from);
        laser.SetPosition(1, from + dir * len);
        // URP's Unlit shader ignores a line's own colours, so the material carries it: bright when
        // it's on a board, dimmer when it isn't.
        Color c = best >= 0f ? AccentHot : AccentHot * 0.55f;
        c.a = 1f;
        if (laserMat != null && laserColour != c)
        {
            laserColour = c;
            laserMat.SetColor("_BaseColor", c);
        }
    }

    private void MakeLaser()
    {
        GameObject go = new GameObject("ModMenu Pointer");
        laser = go.AddComponent<LineRenderer>();
        laser.useWorldSpace = true;
        laser.positionCount = 2;
        laser.numCapVertices = 2;
        laser.shadowCastingMode = ShadowCastingMode.Off;
        laser.receiveShadows = false;
        if (unlitMat != null)
        {
            laserMat = new Material(unlitMat);
            laserMat.name = "ModMenu Pointer";
            laserMat.SetColor("_BaseColor", laserColour);
            laser.sharedMaterial = laserMat;
        }
        laser.enabled = false;
    }

    private void PanelGone()
    {
        if (laser != null)
        {
            Destroy(laser.gameObject);
        }
        if (laserMat != null)
        {
            Destroy(laserMat);
        }
    }
}

// Redux addition: the sandbox's spawn tablet. In the SANDBOX lobby, click the right thumbstick in
// (as an ape; Tab on PC with no headset) and a tablet appears in your left hand with a list of what
// you can make: every sandbox prop in the build (GillaSpawnables.sandboxProps), a dummy, and rows to
// clear your dummies and your props. Poke a row with your right hand (click it with the mouse on PC)
// and it's made in front of you, through the same calls as the sandbox room's buttons
// (GillaSandbox.SpawnProp / SpawnDummy / ClearMine / Use), so the same limits apply (4 dummies and 6
// extra props of yours at once). PREV / NEXT turn the page when there are more props than fit.
// Click the stick again (or Tab) to put it away. Sets itself up on its own object.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;
using GorillaLocomotion;

public class GillaSpawnTablet : MonoBehaviour
{
    private const int W = 100;
    private const int RowH = 10;
    private const int Rows = 10;                // the title, 8 rows, and PREV / NEXT
    private const int PerPage = 8;
    private const int H = RowH * Rows + 2;
    private const float Width = 0.24f;          // m across
    private const float PokeDepth = 0.035f;     // m in front of (or behind) the screen a finger still presses it
    private const float Again = 0.35f;
    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly Color32 Back = new Color32(14, 18, 24, 235);
    private static readonly Color32 Title = new Color32(255, 210, 60, 255);
    private static readonly Color32 Ink = new Color32(230, 230, 230, 255);
    private static readonly Color32 Dim = new Color32(120, 130, 140, 255);
    private static readonly Color32 Hot = new Color32(60, 46, 10, 240);
    private static readonly Color32 Line = new Color32(40, 48, 58, 255);

    public enum Does { Prop, Dummy, ClearDummies, ClearProps, Prev, Next, None }

    public struct Entry
    {
        public string label;
        public Does does;
        public string kind;
    }

    private static GillaSpawnTablet here;
    private bool open;
    private bool clickWas;
    private int page;
    private int hot = -1;                       // the row a finger or the mouse is on
    private int drawn = -2;
    private int drawnPage = -1;
    private float nextPress;
    private bool pokingWas;
    private readonly List<Entry> entries = new List<Entry>();
    private Renderer quad;
    private Material ownMat;
    private Texture2D tex;
    private Color32[] px;
    private MaterialPropertyBlock block;
    private Transform drop;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null)
        {
            return;
        }
        GameObject go = new GameObject("GillaSpawnTablet");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaSpawnTablet>();
    }

    private void OnDestroy()
    {
        if (tex != null) Destroy(tex);
        if (ownMat != null) Destroy(ownMat);
        if (here == this) here = null;
    }

    // ---- What's on it ----

    // The rows: every prop by its kind, then a dummy and the clears.
    public static void Fill(List<Entry> into, GameObject[] props)
    {
        into.Clear();
        if (props != null)
        {
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i] == null) continue;
                string kind = KindOf(props[i].name);
                bool seen = false;
                for (int j = 0; j < into.Count; j++)
                {
                    if (into[j].kind == kind) { seen = true; break; }
                }
                if (!seen)
                {
                    into.Add(new Entry { label = kind.ToUpperInvariant(), does = Does.Prop, kind = kind });
                }
            }
        }
        into.Add(new Entry { label = "DUMMY", does = Does.Dummy, kind = "" });
        into.Add(new Entry { label = "CLEAR DUMMIES", does = Does.ClearDummies, kind = "" });
        into.Add(new Entry { label = "CLEAR PROPS", does = Does.ClearProps, kind = "" });
    }

    // A prop's kind from its prefab's name (as GillaSpawnables.SandboxProp reads it).
    public static string KindOf(string prefabName)
    {
        string n = prefabName ?? "";
        if (n.StartsWith("Gilla_Prop_", System.StringComparison.OrdinalIgnoreCase)) return n.Substring(11);
        if (n.StartsWith("Gilla_Sandbox", System.StringComparison.OrdinalIgnoreCase)) return n.Substring(13);
        if (n.StartsWith("Prop_", System.StringComparison.OrdinalIgnoreCase)) return n.Substring(5);
        return n;
    }

    public static int Pages(int entryCount)
    {
        return Mathf.Max(1, (entryCount + PerPage - 1) / PerPage);
    }

    // What row `row` (0 the first under the title, PerPage the PREV / NEXT one) does on `page`.
    public static Entry At(List<Entry> entries, int page, int row, bool rightHalf)
    {
        if (row == PerPage)
        {
            return new Entry { does = rightHalf ? Does.Next : Does.Prev };
        }
        int i = page * PerPage + row;
        if (row < 0 || row > PerPage || i < 0 || i >= entries.Count)
        {
            return new Entry { does = Does.None };
        }
        return entries[i];
    }

    // ---- Every frame ----

    private void Update()
    {
        bool can = GillaSandbox.InSandboxRoom && !MonsterPlayer.IsMonster && !GillaFreecam.On && Camera.main != null;
        bool toggle = Toggled();
        if (!can)
        {
            Show(false);
            return;
        }
        if (toggle)
        {
            Show(!open);
        }
        if (!open)
        {
            return;
        }
        Place();
        int row;
        bool rightHalf;
        bool pressing = Pointer(out row, out rightHalf);
        hot = row;
        if (pressing && Time.time >= nextPress)
        {
            nextPress = Time.time + Again;
            Do(At(entries, page, row, rightHalf));
        }
        if (hot != drawn || page != drawnPage)
        {
            Draw();
        }
    }

    // The right stick's click (as an ape it does nothing else), or Tab on PC.
    private bool Toggled()
    {
        if (!XRSettings.isDeviceActive)
        {
            Keyboard k = Keyboard.current;
            return k != null && k.tabKey.wasPressedThisFrame;
        }
        bool click = GillaSticks.Click(XRNode.RightHand);
        bool down = click && !clickWas;
        clickWas = click;
        return down;
    }

    private void Show(bool on)
    {
        if (on == open && (quad == null || quad.enabled == on))
        {
            return;
        }
        open = on;
        if (on)
        {
            if (quad == null) Make();
            GillaSpawnables s = GillaSpawnables.Get();
            Fill(entries, s != null ? s.sandboxProps : null);
            page = Mathf.Clamp(page, 0, Pages(entries.Count) - 1);
            drawn = -2;
            Draw();
            Place();
        }
        if (quad != null)
        {
            quad.enabled = on;
        }
    }

    private void Make()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "Spawn Tablet";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        quad = go.GetComponent<Renderer>();
        quad.shadowCastingMode = ShadowCastingMode.Off;
        quad.receiveShadows = false;
        NetworkApe me = NetworkApe.Local;
        if (me != null && me.tagMaterial != null)
        {
            quad.sharedMaterial = me.tagMaterial;
        }
        else
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                ownMat = new Material(unlit);
                quad.sharedMaterial = ownMat;
            }
        }
        quad.enabled = false;
        GameObject d = new GameObject("Spawn Tablet Drop");
        d.transform.SetParent(transform, false);
        drop = d.transform;
    }

    // In your left hand, facing you (on PC: in front of you, low and to the left).
    private void Place()
    {
        Camera cam = Camera.main;
        Player gt = Player.Instance;
        if (quad == null || cam == null)
        {
            return;
        }
        float size = Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        Transform q = quad.transform;
        q.localScale = new Vector3(Width, Width * H / W, 1f) * size;
        Vector3 at;
        if (XRSettings.isDeviceActive && gt != null && gt.leftHandFollower != null)
        {
            at = gt.leftHandFollower.position + Vector3.up * (0.12f * size);
        }
        else
        {
            at = cam.transform.position + cam.transform.forward * (0.45f * size) - cam.transform.right * (0.12f * size) - Vector3.up * (0.08f * size);
        }
        q.position = at;
        Vector3 d = at - cam.transform.position;
        if (d.sqrMagnitude > 1e-6f)
        {
            q.rotation = Quaternion.LookRotation(d, Vector3.up);
        }
    }

    // The row the right hand (or the mouse) is on, and whether it's pressing it now.
    private bool Pointer(out int row, out bool rightHalf)
    {
        row = -1;
        rightHalf = false;
        Transform q = quad.transform;
        Vector3 local;
        bool press;
        if (XRSettings.isDeviceActive)
        {
            Player gt = Player.Instance;
            if (gt == null || gt.rightHandFollower == null)
            {
                return false;
            }
            Vector3 world = gt.rightHandFollower.position;
            local = q.InverseTransformPoint(world);
            float depth = Vector3.Dot(world - q.position, q.forward);
            bool poking = Mathf.Abs(depth) <= PokeDepth * Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
            press = poking && !pokingWas;
            pokingWas = poking;
            if (!poking && Mathf.Abs(depth) > PokeDepth * 3f)
            {
                return false;
            }
        }
        else
        {
            Mouse mouse = Mouse.current;
            Camera cam = Camera.main;
            if (mouse == null || cam == null)
            {
                return false;
            }
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Plane plane = new Plane(q.forward, q.position);
            float enter;
            if (!plane.Raycast(ray, out enter))
            {
                return false;
            }
            local = q.InverseTransformPoint(ray.GetPoint(enter));
            press = mouse.leftButton.wasPressedThisFrame;
        }
        // The quad's local space: -0.5..0.5 each way, +x to your right and +y up as you see it (its
        // forward points away from you, as the emote bubbles' do).
        float u = 0.5f + local.x;
        float v = 0.5f - local.y;
        if (u < 0f || u > 1f || v < 0f || v > 1f)
        {
            return false;
        }
        int r = Mathf.FloorToInt(v * H - 1) / RowH - 1;      // -1: the title
        if (r < 0 || r > PerPage)
        {
            return false;
        }
        row = r;
        rightHalf = u >= 0.5f;
        return press;
    }

    private void Do(Entry e)
    {
        Camera cam = Camera.main;
        if (e.does == Does.None || cam == null)
        {
            return;
        }
        Buzz();
        int pages = Pages(entries.Count);
        switch (e.does)
        {
            case Does.Prev:
                page = (page + pages - 1) % pages;
                return;
            case Does.Next:
                page = (page + 1) % pages;
                return;
            case Does.ClearDummies:
                GillaSandbox.ClearMine();
                GillaToast.Show(1, "CLEARED", "YOUR DUMMIES ARE GONE", false);
                return;
            case Does.ClearProps:
                GillaSandbox.Use((byte)GillaSandboxButton.Does.ClearProps);
                GillaToast.Show(1, "CLEARED", "YOUR PROPS ARE GONE", false);
                return;
        }
        PlaceDrop(cam);
        if (e.does == Does.Dummy)
        {
            GillaSandbox.SpawnDummy(drop, 0.4f);
        }
        else
        {
            GillaSandbox.SpawnProp(e.kind, drop);
        }
    }

    // A metre and a half in front of you, on the floor there if there is one.
    private void PlaceDrop(Camera cam)
    {
        float size = Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        Vector3 flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
        flat.Normalize();
        Vector3 at = cam.transform.position + flat * (1.5f * size);
        RaycastHit hit;
        if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            at = hit.point;
        }
        drop.position = at;
        drop.rotation = Quaternion.LookRotation(-flat, Vector3.up);     // a dummy faces you
    }

    private static void Buzz()
    {
        UnityEngine.XR.InputDevice d = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (d.isValid) d.SendHapticImpulse(0, 0.4f, 0.04f);
    }

    // ---- Drawing ----

    private void Draw()
    {
        if (tex == null)
        {
            tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = "SpawnTablet";
            px = new Color32[W * H];
        }
        for (int i = 0; i < px.Length; i++) px[i] = Back;
        int pages = Pages(entries.Count);
        string title = pages > 1 ? "SPAWN " + (page + 1) + "/" + pages : "SPAWN";
        PixelFont.Draw(px, W, H, (W - PixelFont.Measure(title, 1)) / 2, 2, title, Title, 1);
        PixelFont.Fill(px, W, H, 2, RowH, W - 4, 1, Line);
        for (int r = 0; r < PerPage; r++)
        {
            Entry e = At(entries, page, r, false);
            if (e.does == Does.None) continue;
            int y = 1 + (r + 1) * RowH;
            if (hot == r) PixelFont.Fill(px, W, H, 1, y, W - 2, RowH, Hot);
            string label = e.label.Length > 15 ? e.label.Substring(0, 15) : e.label;
            Color32 ink = e.does == Does.Prop || e.does == Does.Dummy ? Ink : Dim;
            PixelFont.Draw(px, W, H, 4, y + 2, label, ink, 1);
        }
        int ny = 1 + (PerPage + 1) * RowH;
        PixelFont.Fill(px, W, H, 2, ny - 1, W - 4, 1, Line);
        if (hot == PerPage) PixelFont.Fill(px, W, H, 1, ny, W - 2, RowH, Hot);
        PixelFont.Draw(px, W, H, 6, ny + 2, "< PREV", pages > 1 ? Ink : Dim, 1);
        PixelFont.Draw(px, W, H, W - 6 - PixelFont.Measure("NEXT >", 1), ny + 2, "NEXT >", pages > 1 ? Ink : Dim, 1);
        tex.SetPixels32(px);
        tex.Apply(false);
        if (block == null) block = new MaterialPropertyBlock();
        quad.GetPropertyBlock(block);
        block.SetTexture(BaseMap, tex);
        block.SetTexture(MainTex, tex);
        quad.SetPropertyBlock(block);
        drawn = hot;
        drawnPage = page;
    }
}

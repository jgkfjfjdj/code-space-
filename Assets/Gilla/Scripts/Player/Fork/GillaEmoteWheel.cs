// The emote wheel (GillaEmotes): while the left stick's held in, a little pixel board floats over
// your left hand with the nine emotes in a 3x3 square, laid out the way the stick points: GG at the
// top, HI! in the middle, DANCE! at the bottom. The one the stick's on is lit; let the click go to
// send it. Drawn in the game's pixel font on a quad, like the emote bubbles, and only you see it.
using UnityEngine;
using UnityEngine.Rendering;
using GorillaLocomotion;

public class GillaEmoteWheel : MonoBehaviour
{
    private const int Cell = 38;                // a cell's width in pixels ("CHEER!" is 35)
    private const int Row = 12;
    private const int Pad = 2;
    private const int W = Cell * 3 + Pad * 2;
    private const int H = Row * 3 + Pad * 2;
    private const float Width = 0.22f;          // m across
    private const float Over = 0.12f;           // m over your hand
    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly Color32 Back = new Color32(10, 12, 16, 210);
    private static readonly Color32 Ink = new Color32(235, 235, 235, 255);
    private static readonly Color32 Lit = new Color32(255, 210, 60, 255);
    private static readonly Color32 LitBack = new Color32(70, 52, 10, 235);

    // Where each slot of the wheel sits in the 3x3 (column, row from the top); the middle is HI!.
    private static readonly int[] SlotCol = { 1, 2, 2, 2, 1, 0, 0, 0 };
    private static readonly int[] SlotRow = { 0, 0, 1, 2, 2, 2, 1, 0 };

    private GillaEmotes emotes;
    private Renderer quad;
    private Material ownMat;
    private Texture2D tex;
    private Color32[] px;
    private MaterialPropertyBlock block;
    private int drawn = -2;

    public static GillaEmoteWheel Make(GillaEmotes emotes)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "EmoteWheel";
        Destroy(go.GetComponent<Collider>());
        go.transform.localScale = new Vector3(Width, Width * H / W, 1f);
        GillaEmoteWheel wheel = go.AddComponent<GillaEmoteWheel>();
        wheel.emotes = emotes;
        wheel.quad = go.GetComponent<Renderer>();
        wheel.quad.shadowCastingMode = ShadowCastingMode.Off;
        wheel.quad.receiveShadows = false;
        NetworkApe me = NetworkApe.Local;
        if (me != null && me.tagMaterial != null)
        {
            wheel.quad.sharedMaterial = me.tagMaterial;     // the name tags' (unlit, see-through)
        }
        else
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                wheel.ownMat = new Material(unlit);
                wheel.ownMat.SetFloat("_Surface", 1f);
                wheel.quad.sharedMaterial = wheel.ownMat;
            }
        }
        wheel.quad.enabled = false;
        return wheel;
    }

    public void Shown(bool on)
    {
        if (quad == null)
        {
            return;
        }
        if (quad.enabled != on)
        {
            quad.enabled = on;
            drawn = -2;
        }
        if (!on)
        {
            return;
        }
        int slot = emotes != null ? emotes.WheelSlot : -1;
        if (slot != drawn)
        {
            Draw(slot);
            drawn = slot;
        }
        Place();
    }

    private void Place()
    {
        Player gt = Player.Instance;
        Camera cam = Camera.main;
        if (gt == null || gt.leftHandTransform == null || cam == null)
        {
            return;
        }
        float size = Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        transform.localScale = new Vector3(Width, Width * H / W, 1f) * size;
        transform.position = gt.leftHandTransform.position + Vector3.up * (Over * size);
        Vector3 d = transform.position - cam.transform.position;
        if (d.sqrMagnitude > 1e-6f)
        {
            transform.rotation = Quaternion.LookRotation(d, Vector3.up);
        }
    }

    private void Draw(int slot)
    {
        if (tex == null)
        {
            tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = "EmoteWheel";
            px = new Color32[W * H];
        }
        for (int i = 0; i < px.Length; i++)
        {
            px[i] = Back;
        }
        DrawCell(1, 1, GillaEmotes.Words[GillaEmotes.Hi], slot < 0);
        for (int i = 0; i < GillaEmotes.Wheel.Length; i++)
        {
            DrawCell(SlotCol[i], SlotRow[i], GillaEmotes.Words[GillaEmotes.Wheel[i]], slot == i);
        }
        tex.SetPixels32(px);
        tex.Apply(false);
        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }
        quad.GetPropertyBlock(block);
        block.SetTexture(BaseMap, tex);
        block.SetTexture(MainTex, tex);
        quad.SetPropertyBlock(block);
    }

    private void DrawCell(int col, int row, string word, bool lit)
    {
        int x = Pad + col * Cell;
        int y = Pad + row * Row;
        if (lit)
        {
            PixelFont.Fill(px, W, H, x, y, Cell, Row, LitBack);
        }
        int tx = x + (Cell - PixelFont.Measure(word, 1)) / 2;
        int ty = y + (Row - PixelFont.H) / 2;
        PixelFont.Draw(px, W, H, tx, ty, word, lit ? Lit : Ink, 1);
    }

    private void OnDestroy()
    {
        if (tex != null)
        {
            Destroy(tex);
        }
        if (ownMat != null)
        {
            Destroy(ownMat);
        }
    }
}

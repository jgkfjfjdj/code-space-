// The bubble over another player's head that shows their emote (GillaEmotes), drawn in the
// game's pixel font on a quad the way NameTag is, with the ape's own tag material. It pops in,
// bobs, faces your camera and goes after a few seconds. DANCE! also sways their ape to a beat, and
// CHEER! bounces it.
//
// Runs after ApeAvatarDriver (order 100), which sets the body's turn and the head bone fresh
// every frame, so the dance's sway is laid on top and never builds up.
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(150)]
public class GillaEmoteBubble : MonoBehaviour
{
    private const int W = 48;
    private const int H = 12;
    private const float Width = 0.42f;
    private const float Above = 0.62f;       // over the name tag (NameTag.above 0.34 and its height)
    private const float ShowFor = 3f;
    private const float DanceFor = 4f;
    private const float PopFor = 0.15f;
    private const float Bpm = 120f;
    private const float Sway = 7f;           // degrees side to side, over two beats
    private const float Nod = 14f;           // degrees down on the beat
    private const float Hop = 0.06f;         // m a cheer's bounce goes up (times the ape's size)
    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly Color32 Ink = new Color32(255, 255, 255, 255);
    private static readonly Color32 InkLow = new Color32(255, 210, 60, 255);
    private static readonly Color32 Back = new Color32(10, 12, 16, 220);

    private NetworkApe owner;
    private Renderer quad;
    private Texture2D tex;
    private Color32[] px;
    private MaterialPropertyBlock block;
    private float startedAt = -10f;
    private float until = -10f;
    private float danceUntil = -10f;
    private float cheerUntil = -10f;
    private string held;

    public static GillaEmoteBubble For(NetworkApe ape)
    {
        GillaEmoteBubble bubble = ape.GetComponentInChildren<GillaEmoteBubble>(true);
        if (bubble != null)
        {
            return bubble;
        }
        if (ape.tagMaterial == null || ape.head == null)
        {
            return null;
        }
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "EmoteBubble";
        go.layer = ape.ape != null ? ape.ape.layer : 0;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(ape.transform, false);
        go.transform.localScale = new Vector3(Width, Width * H / W, 1f);
        bubble = go.AddComponent<GillaEmoteBubble>();
        bubble.owner = ape;
        bubble.quad = go.GetComponent<Renderer>();
        bubble.quad.sharedMaterial = ape.tagMaterial;
        bubble.quad.shadowCastingMode = ShadowCastingMode.Off;
        bubble.quad.receiveShadows = false;
        bubble.quad.enabled = false;
        return bubble;
    }

    public void Play(byte id)
    {
        Draw(GillaEmotes.Words[id]);
        held = null;
        startedAt = Time.time;
        until = Time.time + ShowFor;
        if (id == GillaEmotes.Dance)
        {
            danceUntil = Time.time + DanceFor;
        }
        if (id == GillaEmotes.Cheer)
        {
            cheerUntil = Time.time + DanceFor * 0.75f;
        }
        quad.enabled = true;
    }

    // A word held over their head (a mode's TAGGER, FROZEN, a team): kept up while it's asked for
    // again before it runs out, drawn again only if it changes, and with no pop once it's up.
    public void Hold(string word, float seconds)
    {
        if (string.IsNullOrEmpty(word))
        {
            return;
        }
        bool up = quad.enabled && Time.time < until;
        if (!up || word != held)
        {
            Draw(word);
            held = word;
            if (!up)
            {
                startedAt = Time.time;
            }
        }
        until = Mathf.Max(until, Time.time + seconds);
        quad.enabled = true;
    }

    private void Draw(string word)
    {
        if (tex == null)
        {
            tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = "EmoteBubble";
            px = new Color32[W * H];
        }
        for (int i = 0; i < px.Length; i++)
        {
            px[i] = Back;
        }
        int x = (W - PixelFont.Measure(word, 1)) / 2;
        PixelFont.Draw(px, W, H, x, (H - PixelFont.H) / 2, word, Ink, InkLow);
        tex.SetPixels32(px);
        tex.Apply(false);
        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }
        quad.GetPropertyBlock(block);
        block.SetTexture(BaseMap, tex);
        quad.SetPropertyBlock(block);
    }

    private void LateUpdate()
    {
        if (owner == null || owner.head == null)
        {
            return;
        }
        float now = Time.time;
        if (now < danceUntil)
        {
            DanceStep(now);
        }
        if (now < cheerUntil)
        {
            CheerStep(now);
        }
        if (!quad.enabled)
        {
            return;
        }
        if (now >= until)
        {
            quad.enabled = false;
            return;
        }
        float since = now - startedAt;
        float pop = since < PopFor ? Mathf.Lerp(0.4f, 1.2f, since / PopFor) : Mathf.Lerp(1.2f, 1f, Mathf.Clamp01((since - PopFor) / PopFor));
        transform.localScale = new Vector3(Width, Width * H / W, 1f) * pop;
        transform.position = owner.head.position + Vector3.up * (Above + Mathf.Sin(since * 4f) * 0.015f);
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 d = transform.position - cam.transform.position;
            if (d.sqrMagnitude > 1e-6f)
            {
                transform.rotation = Quaternion.LookRotation(d, Vector3.up);
            }
        }
    }

    // A bump on every beat and a sway over two (the same bump as GillaMonkeyDance's).
    private void DanceStep(float now)
    {
        ApeAvatarDriver driver = owner.Driver;
        if (driver == null)
        {
            return;
        }
        float beat = now * Bpm / 60f;
        float bump = GillaMonkeyDance.Bump(beat);
        Transform body = driver.transform;
        body.rotation = Quaternion.AngleAxis(Mathf.Sin(beat * Mathf.PI) * Sway, body.forward) * body.rotation;
        if (driver.headBone != null)
        {
            driver.headBone.rotation = Quaternion.AngleAxis(bump * Nod, body.right) * driver.headBone.rotation;
        }
    }

    // Bouncing on the spot, twice a beat, head thrown back at the top.
    private void CheerStep(float now)
    {
        ApeAvatarDriver driver = owner.Driver;
        if (driver == null)
        {
            return;
        }
        float beat = now * Bpm / 60f * 2f;
        float up = Mathf.Abs(Mathf.Sin(beat * Mathf.PI));
        Transform body = driver.transform;
        body.position += Vector3.up * (up * Hop * Mathf.Max(body.lossyScale.y, 0.1f));
        if (driver.headBone != null)
        {
            driver.headBone.rotation = Quaternion.AngleAxis(-up * Nod, body.right) * driver.headBone.rotation;
        }
    }

    private void OnDestroy()
    {
        if (tex != null)
        {
            Destroy(tex);
        }
    }
}

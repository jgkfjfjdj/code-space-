// Redux addition: draws what apes wear of the fork's own, on everyone's game (NetworkApe.Wear.cs):
//   - the achievement badge (GillaAchievements): a small glowing shape that spins over the head, under the
//     name tag;
//   - a crafted hat (GillaCrafting): built from Unity's primitives on the head;
//   - a crafted trail (GillaCrafting): a short glowing trail behind each hand.
// Your own badge and hat aren't drawn for you (they'd sit in your eyes); your trails are.
// It also tells your game's ape what you wear, says when an achievement's unlocked, and counts the ore
// you break (GillaOreField.Broke) for the MINER achievement.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class GillaWearables : MonoBehaviour
{
    private const float BadgeAbove = 0.5f;    // m over the head (the name tag's at 0.34, emotes at 0.62)
    private const float HatAbove = 0.13f;

    private class Worn
    {
        public int badge, hat, trail;
        public GameObject badgeGo, hatGo;
        public TrailRenderer left, right;
    }

    private static GillaWearables here;
    private static Material glow;
    private static bool glowTried;
    private readonly Dictionary<NetworkApe, Worn> worn = new Dictionary<NetworkApe, Worn>();
    private readonly List<NetworkApe> gone = new List<NetworkApe>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
        glow = null;
        glowTried = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null) return;
        GameObject go = new GameObject("GillaWearables");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaWearables>();
        GillaAchievements.Unlocked += Unlocked;
        GillaOreField.Broke += OreBroke;
    }

    private void OnDestroy()
    {
        GillaAchievements.Unlocked -= Unlocked;
        GillaOreField.Broke -= OreBroke;
    }

    private static void Unlocked(int badge)
    {
        GillaAchievements.Achievement a = GillaAchievements.All[badge - 1];
        GillaToast.Show(1, "ACHIEVEMENT: " + a.name, "BADGE UNLOCKED - WEAR IT ON THE BADGES PAGE", false);
        GillaForkModes.Buzz(0.6f, 0.15f);
    }

    private static void OreBroke(Fusion.PlayerRef by, GillaOre.Kind kind)
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null && !by.IsNone && me.ownerRef == by) GillaAchievements.Report(GillaAchievements.Stat.OreMined);
    }

    private void Update()
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null)
        {
            bool monster = MonsterPlayer.IsMonster;
            me.SetWear((byte)(monster ? 0 : GillaAchievements.Worn), (byte)(monster ? 0 : GillaCrafting.WornHat), (byte)GillaCrafting.WornTrail);
        }
        gone.Clear();
        foreach (KeyValuePair<NetworkApe, Worn> kv in worn)
        {
            if (kv.Key == null || kv.Key.head == null) gone.Add(kv.Key);
        }
        for (int i = 0; i < gone.Count; i++)
        {
            Clear(worn[gone[i]]);
            worn.Remove(gone[i]);
        }
        List<NetworkApe> all = NetworkApe.All;
        for (int i = 0; i < all.Count; i++)
        {
            NetworkApe ape = all[i];
            if (ape == null || ape.head == null) continue;
            int badge = GillaAchievements.All.Length >= ape.BadgeWorn ? ape.BadgeWorn : 0;
            int hat = GillaCrafting.Valid(ape.HatWorn) && GillaCrafting.All[ape.HatWorn - 1].kind == GillaCrafting.Kind.Hat ? ape.HatWorn : 0;
            int trail = GillaCrafting.Valid(ape.TrailWorn) && GillaCrafting.All[ape.TrailWorn - 1].kind == GillaCrafting.Kind.Trail ? ape.TrailWorn : 0;
            if (ape.IsLocal)
            {
                badge = 0;
                hat = 0;
            }
            Worn w;
            if (!worn.TryGetValue(ape, out w))
            {
                if (badge == 0 && hat == 0 && trail == 0) continue;
                w = new Worn();
                worn[ape] = w;
            }
            Place(ape, w, badge, hat, trail);
        }
    }

    private void Place(NetworkApe ape, Worn w, int badge, int hat, int trail)
    {
        float size = Mathf.Max(ape.SizeNow, 0.1f);
        if (w.badge != badge)
        {
            if (w.badgeGo != null) Destroy(w.badgeGo);
            w.badgeGo = badge > 0 ? BuildBadge(badge) : null;
            w.badge = badge;
        }
        if (w.badgeGo != null)
        {
            Transform t = w.badgeGo.transform;
            t.position = ape.head.position + Vector3.up * (BadgeAbove * size + Mathf.Sin(Time.time * 2f + ape.GetInstanceID()) * 0.01f);
            t.rotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
            t.localScale = Vector3.one * size;
        }
        if (w.hat != hat)
        {
            if (w.hatGo != null) Destroy(w.hatGo);
            w.hatGo = hat > 0 ? BuildHat(hat) : null;
            w.hat = hat;
        }
        if (w.hatGo != null)
        {
            Transform t = w.hatGo.transform;
            t.SetPositionAndRotation(ape.head.position + ape.head.up * (HatAbove * size), ape.head.rotation);
            t.localScale = Vector3.one * size;
            if (hat == 4)
            {
                // the halo turns slowly
                Transform ring = t.childCount > 0 ? t.GetChild(0) : null;
                if (ring != null) ring.localRotation = Quaternion.Euler(0f, Time.time * 40f, 0f);
            }
        }
        if (w.trail != trail)
        {
            if (w.left != null) Destroy(w.left.gameObject);
            if (w.right != null) Destroy(w.right.gameObject);
            w.left = trail > 0 ? BuildTrail(trail) : null;
            w.right = trail > 0 ? BuildTrail(trail) : null;
            w.trail = trail;
        }
        if (w.left != null && ape.leftHand != null)
        {
            w.left.transform.position = ape.leftHand.position;
            w.left.widthMultiplier = 0.04f * size;
        }
        if (w.right != null && ape.rightHand != null)
        {
            w.right.transform.position = ape.rightHand.position;
            w.right.widthMultiplier = 0.04f * size;
        }
    }

    private static void Clear(Worn w)
    {
        if (w.badgeGo != null) Destroy(w.badgeGo);
        if (w.hatGo != null) Destroy(w.hatGo);
        if (w.left != null) Destroy(w.left.gameObject);
        if (w.right != null) Destroy(w.right.gameObject);
    }

    // ---- Building them ----

    private static Material Glow()
    {
        if (!glowTried)
        {
            glowTried = true;
            Shader s = Shader.Find("Gilla/GlowUnlit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s != null)
            {
                glow = new Material(s) { name = "GillaWearGlow" };
                if (glow.HasProperty("_Glow")) glow.SetFloat("_Glow", 1.6f);
            }
        }
        return glow;
    }

    private GameObject BuildBadge(int badge)
    {
        GillaAchievements.Achievement a = GillaAchievements.All[badge - 1];
        GameObject root = new GameObject("Badge " + a.name);
        root.transform.SetParent(transform, false);
        Color c = a.colour;
        const float s = 0.06f;
        switch (a.shape)
        {
            case GillaAchievements.Shape.Gem:
                Part(PrimitiveType.Cube, root.transform, c, Vector3.zero, Vector3.one * s, Quaternion.Euler(45f, 0f, 45f), true);
                break;
            case GillaAchievements.Shape.Orb:
                Part(PrimitiveType.Sphere, root.transform, c, Vector3.zero, Vector3.one * s * 1.1f, Quaternion.identity, true);
                break;
            case GillaAchievements.Shape.Coin:
                Part(PrimitiveType.Cylinder, root.transform, c, Vector3.zero, new Vector3(s * 1.3f, s * 0.08f, s * 1.3f), Quaternion.Euler(90f, 0f, 0f), true);
                break;
            case GillaAchievements.Shape.Star:
                Part(PrimitiveType.Cube, root.transform, c, Vector3.zero, new Vector3(s, s, s * 0.3f), Quaternion.identity, true);
                Part(PrimitiveType.Cube, root.transform, c, Vector3.zero, new Vector3(s, s, s * 0.3f), Quaternion.Euler(0f, 0f, 45f), true);
                break;
            case GillaAchievements.Shape.Diamond:
                Part(PrimitiveType.Cube, root.transform, c, new Vector3(0f, s * 0.15f, 0f), new Vector3(s * 0.7f, s * 0.7f, s * 0.7f), Quaternion.Euler(45f, 0f, 45f), true);
                Part(PrimitiveType.Cube, root.transform, c * 0.8f, new Vector3(0f, -s * 0.3f, 0f), new Vector3(s * 0.5f, s * 0.5f, s * 0.5f), Quaternion.Euler(45f, 0f, 45f), true);
                break;
        }
        return root;
    }

    private GameObject BuildHat(int id)
    {
        GillaCrafting.Recipe r = GillaCrafting.All[id - 1];
        GameObject root = new GameObject("Hat " + r.name);
        root.transform.SetParent(transform, false);
        Transform t = root.transform;
        Color c = r.colour;
        switch (id)
        {
            case 1: // COPPER HELMET: a dome, a brim and a lamp
                Part(PrimitiveType.Sphere, t, c, new Vector3(0f, 0.01f, 0f), new Vector3(0.24f, 0.14f, 0.26f), Quaternion.identity, false);
                Part(PrimitiveType.Cylinder, t, c * 0.85f, new Vector3(0f, -0.02f, 0f), new Vector3(0.28f, 0.008f, 0.3f), Quaternion.identity, false);
                Part(PrimitiveType.Sphere, t, new Color(1f, 0.95f, 0.7f), new Vector3(0f, 0.03f, 0.13f), Vector3.one * 0.045f, Quaternion.identity, true);
                break;
            case 2: // CRYSTAL CROWN: a ring of crystal spikes
            case 3: // GOLD CROWN: a band and points
                {
                    int n = id == 2 ? 6 : 8;
                    Part(PrimitiveType.Cylinder, t, c * 0.9f, Vector3.zero, new Vector3(0.2f, 0.02f, 0.2f), Quaternion.identity, id == 2);
                    for (int i = 0; i < n; i++)
                    {
                        float a = i * Mathf.PI * 2f / n;
                        Vector3 at = new Vector3(Mathf.Cos(a) * 0.09f, id == 2 ? 0.045f : 0.035f, Mathf.Sin(a) * 0.09f);
                        Vector3 scale = id == 2 ? new Vector3(0.025f, 0.07f, 0.025f) : new Vector3(0.03f, 0.03f, 0.03f);
                        Part(PrimitiveType.Cube, t, c, at, scale, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, id == 2 ? 0f : 45f), id == 2);
                    }
                    break;
                }
            case 4: // EMERALD HALO: glowing beads in a ring, above the head
                {
                    GameObject ring = new GameObject("Ring");
                    ring.transform.SetParent(t, false);
                    ring.transform.localPosition = new Vector3(0f, 0.09f, 0f);
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI * 2f / 12f;
                        Part(PrimitiveType.Sphere, ring.transform, i % 2 == 0 ? c : new Color(0.2f, 0.9f, 1f), new Vector3(Mathf.Cos(a) * 0.1f, 0f, Mathf.Sin(a) * 0.1f), Vector3.one * 0.025f, Quaternion.identity, true);
                    }
                    break;
                }
            default:
                Part(PrimitiveType.Sphere, t, c, Vector3.zero, Vector3.one * 0.1f, Quaternion.identity, false);
                break;
        }
        return root;
    }

    private TrailRenderer BuildTrail(int id)
    {
        GillaCrafting.Recipe r = GillaCrafting.All[id - 1];
        GameObject go = new GameObject("Trail " + r.name);
        go.transform.SetParent(transform, false);
        TrailRenderer tr = go.AddComponent<TrailRenderer>();
        tr.time = id == 5 ? 0.18f : 0.3f;
        tr.minVertexDistance = 0.02f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.startColor = r.colour;
        tr.endColor = new Color(r.colour.r, r.colour.g, r.colour.b, 0f);
        Material m = Glow();
        if (m != null) tr.sharedMaterial = m;
        GillaFishing.Tint(tr, r.colour);
        return tr;
    }

    private static GameObject Part(PrimitiveType type, Transform under, Color c, Vector3 at, Vector3 scale, Quaternion turn, bool glows)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(under, false);
        go.transform.localPosition = at;
        go.transform.localRotation = turn;
        go.transform.localScale = scale;
        Renderer rend = go.GetComponent<Renderer>();
        rend.shadowCastingMode = ShadowCastingMode.Off;
        if (glows && Glow() != null) rend.sharedMaterial = Glow();
        GillaFishing.Tint(rend, c);
        return go;
    }
}

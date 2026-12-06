// Redux addition: pets. Buy one with coins on the computer's PETS page and it follows you about, at your
// shoulder (the fliers) or hopping along the ground beside you (the walkers); everyone sees it
// (NetworkApe.Pets.cs). Touch a pet with a hand and it's happy: a spin, a few sparks and a buzz.
// What you own and which one is out are kept on this device (PlayerPrefs "GillaPetsOwned", "GillaPet").
// Pets are built from Unity's primitives, tinted, so they need no art.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

public class GillaPets : MonoBehaviour
{
    public struct Pet
    {
        public string name;
        public int price;      // coins
        public bool flies;
        public Color body;
    }

    // Kinds 1.. (0 is none).
    public static readonly Pet[] Pets =
    {
        new Pet { name = "", price = 0, flies = false, body = Color.white },
        new Pet { name = "SLIME", price = 500, flies = false, body = new Color(0.35f, 0.9f, 0.3f) },
        new Pet { name = "BAT", price = 750, flies = true, body = new Color(0.28f, 0.18f, 0.36f) },
        new Pet { name = "DRONE", price = 1000, flies = true, body = new Color(0.55f, 0.58f, 0.62f) },
        new Pet { name = "GHOST", price = 1500, flies = true, body = new Color(0.92f, 0.95f, 1f) },
        new Pet { name = "ROCKY", price = 2000, flies = false, body = new Color(0.45f, 0.43f, 0.4f) },
        new Pet { name = "GLOWBUG", price = 3000, flies = true, body = new Color(1f, 0.9f, 0.25f) },
    };

    public static int Count
    {
        get { return Pets.Length - 1; }
    }

    // ---- Owning them (this device) ----

    private const string OwnedKey = "GillaPetsOwned";
    private const string WornKey = "GillaPet";

    public static bool Owns(int kind)
    {
        return kind > 0 && kind < Pets.Length && (PlayerPrefs.GetInt(OwnedKey, 0) & (1 << kind)) != 0;
    }

    public static int Out
    {
        get
        {
            int k = PlayerPrefs.GetInt(WornKey, 0);
            return Owns(k) ? k : 0;
        }
    }

    public static void PutOut(int kind)
    {
        PlayerPrefs.SetInt(WornKey, Owns(kind) ? kind : 0);
        PlayerPrefs.Save();
    }

    // Trading (GillaTrade): a pet given to you, or given away (put away first if it's out).
    public static bool Grant(int kind)
    {
        if (kind <= 0 || kind >= Pets.Length || Owns(kind)) return false;
        PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) | (1 << kind));
        PlayerPrefs.Save();
        return true;
    }

    public static bool Revoke(int kind)
    {
        if (!Owns(kind)) return false;
        if (Out == kind) PutOut(0);
        PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) & ~(1 << kind));
        PlayerPrefs.Save();
        return true;
    }

    // Press a pet's number: buy it if you can (and put it out), put it out if you own it, away if it's out.
    public static string Choose(int kind)
    {
        if (kind <= 0 || kind >= Pets.Length)
        {
            return "";
        }
        Pet p = Pets[kind];
        if (Owns(kind))
        {
            if (Out == kind)
            {
                PutOut(0);
                return p.name + " PUT AWAY";
            }
            PutOut(kind);
            return p.name + " IS OUT";
        }
        if (Coins.Balance < p.price)
        {
            return "NEED " + p.price.ToString("N0") + " COINS";
        }
        Coins.Add(-p.price);
        if (GillaEconomy.Active) GillaEconomy.SubtractCurrency(GillaEconomy.CoinCode, p.price);
        PlayerPrefs.SetInt(OwnedKey, PlayerPrefs.GetInt(OwnedKey, 0) | (1 << kind));
        PutOut(kind);
        return "BOUGHT " + p.name + "!";
    }

    // ---- Where a pet wants to be (static and pure, so they can be tested) ----

    // Beside the ape's head: to its right and a little behind, up at the shoulder for a flier.
    public static Vector3 Spot(Vector3 head, Vector3 facing, float size, bool flies)
    {
        facing.y = 0f;
        if (facing.sqrMagnitude < 1e-6f) facing = Vector3.forward;
        facing.Normalize();
        Vector3 right = new Vector3(facing.z, 0f, -facing.x);
        Vector3 at = head + (right * 0.4f - facing * 0.2f) * size;
        at.y += (flies ? 0.05f : -0.5f) * size;
        return at;
    }

    // A walker's hop: how high off the ground it is, given how fast it's going and the time.
    public static float Hop(float speed, float time)
    {
        float amount = Mathf.Clamp01(speed / 1.5f);
        return Mathf.Abs(Mathf.Sin(time * 9f)) * 0.08f * amount;
    }

    // ---- Every frame ----

    private class Body
    {
        public int kind;
        public GameObject root;
        public Transform look;
        public Transform[] spin = new Transform[0];   // wings / rotors
        public Vector3 vel;
        public float happyUntil;
        public float speed;
    }

    private static GillaPets here;
    private readonly Dictionary<NetworkApe, Body> bodies = new Dictionary<NetworkApe, Body>();
    private readonly List<NetworkApe> gone = new List<NetworkApe>();
    private float pettedAt;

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
        GameObject go = new GameObject("GillaPets");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaPets>();
    }

    private void Update()
    {
        NetworkApe me = NetworkApe.Local;
        if (me != null)
        {
            me.SetPet((byte)(MonsterPlayer.IsMonster ? 0 : Out));
        }
        gone.Clear();
        foreach (KeyValuePair<NetworkApe, Body> kv in bodies)
        {
            if (kv.Key == null || kv.Key.PetKind != kv.Value.kind || kv.Key.head == null)
            {
                gone.Add(kv.Key);
            }
        }
        for (int i = 0; i < gone.Count; i++)
        {
            Body b = bodies[gone[i]];
            if (b.root != null) Destroy(b.root);
            bodies.Remove(gone[i]);
        }
        float dt = Time.deltaTime;
        for (int i = 0; i < NetworkApe.All.Count; i++)
        {
            NetworkApe ape = NetworkApe.All[i];
            if (ape == null || ape.head == null)
            {
                continue;
            }
            int kind = ape.PetKind;
            if (kind <= 0 || kind >= Pets.Length)
            {
                continue;
            }
            Body b;
            if (!bodies.TryGetValue(ape, out b))
            {
                b = Build(kind);
                b.root.transform.position = Spot(ape.head.position, ape.head.forward, Mathf.Max(ape.SizeNow, 0.1f), Pets[kind].flies);
                bodies[ape] = b;
            }
            Follow(ape, b, dt);
            Petting(me, b);
        }
    }

    private void Follow(NetworkApe ape, Body b, float dt)
    {
        float size = Mathf.Max(ape.SizeNow, 0.1f);
        Pet p = Pets[b.kind];
        float t = Time.time + ape.GetInstanceID() * 0.37f;
        Vector3 want = Spot(ape.head.position, ape.head.forward, size, p.flies);
        if (b.kind == 6)
        {
            // the glowbug circles your head
            want = ape.head.position + new Vector3(Mathf.Cos(t * 1.6f), 0.12f + Mathf.Sin(t * 2.3f) * 0.05f, Mathf.Sin(t * 1.6f)) * (0.35f * size);
        }
        else if (p.flies)
        {
            want.y += Mathf.Sin(t * 2f) * 0.04f * size;
        }
        else
        {
            RaycastHit hit;
            if (Physics.Raycast(want + Vector3.up * 0.5f * size, Vector3.down, out hit, 3f * size, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<NetworkApe>() == null)
            {
                want = hit.point + Vector3.up * (0.08f * size + Hop(b.speed, t));
            }
        }
        Transform tr = b.root.transform;
        if ((tr.position - want).sqrMagnitude > 64f * size * size)
        {
            tr.position = want;      // left far behind (a teleport, a respawn): catch up at once
            b.vel = Vector3.zero;
        }
        tr.position = Vector3.SmoothDamp(tr.position, want, ref b.vel, p.flies ? 0.25f : 0.18f, 12f * size, dt);
        b.speed = b.vel.magnitude;
        tr.localScale = Vector3.one * size;
        Vector3 face = b.vel;
        face.y = 0f;
        if (face.sqrMagnitude < 0.01f)
        {
            face = ape.head.position - tr.position;
            face.y = 0f;
        }
        if (face.sqrMagnitude > 1e-6f)
        {
            tr.rotation = Quaternion.Slerp(tr.rotation, Quaternion.LookRotation(face.normalized, Vector3.up), 1f - Mathf.Exp(-dt * 8f));
        }
        // its own little moves
        float happy = Time.time < b.happyUntil ? 1f : 0f;
        if (b.look != null)
        {
            if (b.kind == 1)
            {
                float squash = 1f + Mathf.Sin(t * 9f) * 0.1f * Mathf.Clamp01(b.speed);
                b.look.localScale = new Vector3(0.18f / Mathf.Sqrt(squash), 0.13f * squash, 0.18f / Mathf.Sqrt(squash));
            }
            b.look.localRotation = Quaternion.Euler(0f, happy * Time.time * 720f, b.kind == 4 ? Mathf.Sin(t * 1.5f) * 8f : 0f);
        }
        for (int i = 0; i < b.spin.Length; i++)
        {
            Transform s = b.spin[i];
            if (b.kind == 2 || b.kind == 6)
            {
                float flap = Mathf.Sin(t * (b.kind == 6 ? 40f : 14f)) * 40f;
                s.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? flap : -flap);
            }
            else if (b.kind == 3)
            {
                s.localRotation = Quaternion.Euler(0f, Time.time * 1500f, 0f);
            }
        }
    }

    // A local hand on any pet makes it happy (only you see this one).
    private void Petting(NetworkApe me, Body b)
    {
        if (me == null || b.root == null || Time.time - pettedAt < 0.8f)
        {
            return;
        }
        float reach = 0.13f * Mathf.Max(MonsterPlayer.ApeSize, 0.1f);
        Vector3 at = b.root.transform.position;
        for (int h = 0; h < 2; h++)
        {
            Transform hand = h == 0 ? me.leftHand : me.rightHand;
            if (hand != null && (hand.position - at).sqrMagnitude <= reach * reach)
            {
                pettedAt = Time.time;
                b.happyUntil = Time.time + 0.5f;
                ModMenu.Burst(at + Vector3.up * 0.1f, 6, 0.5f, 0.02f, 0.7f, -0.2f);
                UnityEngine.XR.InputDevice d = InputDevices.GetDeviceAtXRNode(h == 0 ? XRNode.LeftHand : XRNode.RightHand);
                if (d.isValid) d.SendHapticImpulse(0, 0.35f, 0.08f);
                return;
            }
        }
    }

    // ---- Building one ----

    private Body Build(int kind)
    {
        Body b = new Body { kind = kind };
        b.root = new GameObject("Pet " + Pets[kind].name);
        b.root.transform.SetParent(transform, false);
        GameObject lookGo = new GameObject("Look");
        lookGo.transform.SetParent(b.root.transform, false);
        b.look = lookGo.transform;
        Transform l = b.look;
        Color c = Pets[kind].body;
        Color eye = new Color(0.05f, 0.05f, 0.05f);
        List<Transform> spin = new List<Transform>();
        switch (kind)
        {
            case 1: // SLIME: a squashy ball
                Part(PrimitiveType.Sphere, l, c, Vector3.zero, new Vector3(1f, 1f, 1f));
                Eyes(l, eye, 0.2f, 0.35f, 0.42f, 0.14f);
                b.look.localScale = new Vector3(0.18f, 0.13f, 0.18f);
                break;
            case 2: // BAT: a dark ball with flapping wings and big ears
                b.look.localScale = Vector3.one * 0.12f;
                Part(PrimitiveType.Sphere, l, c, Vector3.zero, Vector3.one);
                spin.Add(Wing(l, c, -1f));
                spin.Add(Wing(l, c, 1f));
                Part(PrimitiveType.Cube, l, c, new Vector3(-0.25f, 0.5f, 0f), new Vector3(0.18f, 0.35f, 0.08f));
                Part(PrimitiveType.Cube, l, c, new Vector3(0.25f, 0.5f, 0f), new Vector3(0.18f, 0.35f, 0.08f));
                Eyes(l, new Color(1f, 0.25f, 0.2f), 0.18f, 0.12f, 0.45f, 0.16f);
                break;
            case 3: // DRONE: a box with four spinning rotors and a red eye
                b.look.localScale = Vector3.one * 0.14f;
                Part(PrimitiveType.Cube, l, c, Vector3.zero, new Vector3(1f, 0.35f, 1f));
                for (int i = 0; i < 4; i++)
                {
                    float x = (i & 1) == 0 ? -0.6f : 0.6f;
                    float z = (i & 2) == 0 ? -0.6f : 0.6f;
                    GameObject hub = new GameObject("Rotor");
                    hub.transform.SetParent(l, false);
                    hub.transform.localPosition = new Vector3(x, 0.25f, z);
                    Part(PrimitiveType.Cube, hub.transform, new Color(0.15f, 0.15f, 0.15f), Vector3.zero, new Vector3(0.7f, 0.04f, 0.08f));
                    spin.Add(hub.transform);
                }
                Part(PrimitiveType.Sphere, l, new Color(1f, 0.1f, 0.1f), new Vector3(0f, 0f, 0.5f), Vector3.one * 0.22f);
                break;
            case 4: // GHOST: a pale capsule with dark eyes
                b.look.localScale = Vector3.one * 0.14f;
                Part(PrimitiveType.Capsule, l, c, Vector3.zero, new Vector3(1f, 0.8f, 1f));
                Eyes(l, eye, 0.22f, 0.3f, 0.45f, 0.2f);
                Part(PrimitiveType.Sphere, l, eye, new Vector3(0f, 0f, 0.47f), new Vector3(0.18f, 0.22f, 0.1f));
                break;
            case 5: // ROCKY: a lumpy stone with eyes
                b.look.localScale = Vector3.one * 0.16f;
                Part(PrimitiveType.Cube, l, c, Vector3.zero, new Vector3(1f, 0.8f, 0.9f)).transform.localRotation = Quaternion.Euler(8f, 20f, 5f);
                Part(PrimitiveType.Cube, l, c * 0.9f, new Vector3(0.2f, 0.35f, -0.1f), new Vector3(0.5f, 0.4f, 0.5f)).transform.localRotation = Quaternion.Euler(30f, 10f, 15f);
                Eyes(l, new Color(0.4f, 1f, 1f), 0.2f, 0.15f, 0.5f, 0.15f);
                break;
            case 6: // GLOWBUG: a little bright bug with buzzing wings
                b.look.localScale = Vector3.one * 0.06f;
                Part(PrimitiveType.Sphere, l, c, Vector3.zero, new Vector3(1f, 0.9f, 1.3f));
                spin.Add(Wing(l, new Color(1f, 1f, 1f), -1f));
                spin.Add(Wing(l, new Color(1f, 1f, 1f), 1f));
                Eyes(l, eye, 0.2f, 0.15f, 0.55f, 0.2f);
                break;
        }
        b.spin = spin.ToArray();
        return b;
    }

    private static GameObject Part(PrimitiveType type, Transform under, Color c, Vector3 at, Vector3 scale)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(under, false);
        go.transform.localPosition = at;
        go.transform.localScale = scale;
        Renderer r = go.GetComponent<Renderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        GillaFishing.Tint(r, c);
        return go;
    }

    private static void Eyes(Transform under, Color c, float apart, float up, float forward, float size)
    {
        Part(PrimitiveType.Sphere, under, c, new Vector3(-apart, up, forward), Vector3.one * size);
        Part(PrimitiveType.Sphere, under, c, new Vector3(apart, up, forward), Vector3.one * size);
    }

    // A wing on a hinge at the body's side (side -1 left, 1 right): the hinge is what flaps.
    private static Transform Wing(Transform under, Color c, float side)
    {
        GameObject hinge = new GameObject("Wing");
        hinge.transform.SetParent(under, false);
        hinge.transform.localPosition = new Vector3(0.4f * side, 0.1f, 0f);
        Part(PrimitiveType.Cube, hinge.transform, c, new Vector3(0.55f * side, 0f, 0f), new Vector3(1.1f, 0.05f, 0.6f));
        return hinge.transform;
    }
}

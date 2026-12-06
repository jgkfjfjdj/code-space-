// Redux addition: the game's own anti-cheat. It runs on the player's device, so a determined cheater can
// get past it; what it's for is catching the usual tools and telling you. Anything that pays out or
// punishes is still decided on the server (CloudScript), never here alone.
//
// What it looks for (only in builds: in the editor it does nothing but log):
//   modloader   a mod loader or cheat library loaded into the game (MelonLoader, BepInEx, Harmony,
//               UnityExplorer...), or its files next to the game (PC)                         [hard]
//   hooking     Frida, Xposed, LSPosed, Substrate, Riru... mapped into the game (Android/Quest) [hard]
//   debugger    a managed debugger attached, or another process tracing the game (TracerPid: how
//               GameGuardian and native debuggers attach on Android/Quest)                  [hard]
//   modified    an APK signed with another certificate than ExpectedCertificate (a patched or
//               re-signed copy, e.g. a modded APK), when that's set                         [hard]
//   tampered    Unity says the build was changed after it was made (Application.genuine)
//   memory      a protected number (GillaSecureInt: coins, bolts) changed in memory
//   speed       the game's clock running faster or slower than the real one (a speed hack), or
//               Time.timeScale changed (this game never changes it)
//   rooted      a rooted or test-keys device (only reported: honest players have them too)
// Each finding goes once per session to the server's "cheatReport" CloudScript (PlayFab/CloudScript/
// gilla_cloudscript.js): it posts it to your Discord through the same webhook as player reports, counts
// strikes on the account, and (if you switch it on there) bans after enough hard ones. Nothing paid.
// A hard finding also closes the game a few seconds later (CloseOnHard).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class GillaAntiCheat : MonoBehaviour
{
    // ---- Settings ----

    public static bool Enabled = true;

    // Close the game after a hard finding (once it's been reported, or after a few seconds).
    public static bool CloseOnHard = true;

    // The SHA-256 of the certificate your released APK is signed with ("AB:CD:..." or plain hex; empty:
    // not checked). Each Android build logs its own once ("[GillaAntiCheat] signed with ..."): copy that
    // from a build you signed yourself. A store that re-signs the APK has its own: use that one.
    public const string ExpectedCertificate = "";

    // Assembly names (their start) that mean a mod loader or a cheat tool. Remove one the game starts using.
    public static readonly string[] BlockedAssemblies =
    {
        "MelonLoader", "BepInEx", "0Harmony", "HarmonyLib", "UnityExplorer", "UniverseLib", "Il2CppInterop",
        "UnhollowerBaseLib", "UnhollowerRuntimeLib", "Il2CppAssemblyUnhollower", "Doorstop", "MonoMod",
        "SharpMonoInjector", "Il2CppDumper", "dnSpy", "CheatEngine",
    };

    // Files and folders next to a PC build that a mod loader leaves.
    public static readonly string[] LoaderFiles =
    {
        "winhttp.dll", "version.dll", "doorstop_config.ini", "BepInEx", "MelonLoader", "Mods", "UserLibs",
    };

    // Words in an Android library's path that mean a hooking tool is in the game.
    public static readonly string[] HookWords =
    {
        "frida", "gum-js", "xposed", "lsposed", "edxp", "substrate", "libriru", "zygisk-",
        "libsandhook", "libwhale", "pine-", "yahfa",
    };

    // Where a rooted Android keeps its su.
    public static readonly string[] RootPaths =
    {
        "/system/bin/su", "/system/xbin/su", "/sbin/su", "/system/sd/xbin/su", "/data/local/xbin/su",
        "/data/local/bin/su", "/data/local/su", "/su/bin/su", "/data/adb/magisk", "/system/app/Superuser.apk",
    };

    private const float FirstLook = 5f;
    private const float LookEvery = 30f;
    private const float TracerEvery = 5f;
    private const float SpeedWindow = 5f;
    private const int SpeedStrikes = 3;      // windows in a row before it's a speed hack
    private const float CloseAfter = 4f;

    // ---- What it found (static and pure parts, so they can be tested) ----

    public static bool IsHard(string check)
    {
        return check == "modloader" || check == "hooking" || check == "debugger" || check == "modified";
    }

    // The first blocked name an assembly name starts with, or null.
    public static string Blocked(string assemblyName)
    {
        if (string.IsNullOrEmpty(assemblyName)) return null;
        for (int i = 0; i < BlockedAssemblies.Length; i++)
        {
            if (assemblyName.StartsWith(BlockedAssemblies[i], StringComparison.OrdinalIgnoreCase)) return BlockedAssemblies[i];
        }
        return null;
    }

    // The first hooking word in one line of /proc/self/maps, or null.
    public static string HookIn(string mapsLine)
    {
        if (string.IsNullOrEmpty(mapsLine)) return null;
        string low = mapsLine.ToLowerInvariant();
        for (int i = 0; i < HookWords.Length; i++)
        {
            if (low.Contains(HookWords[i])) return HookWords[i];
        }
        return null;
    }

    // The tracer's process id from /proc/self/status ("TracerPid:\t1234"), 0 for none.
    public static int TracerPid(string status)
    {
        if (string.IsNullOrEmpty(status)) return 0;
        foreach (string line in status.Split('\n'))
        {
            if (!line.StartsWith("TracerPid:")) continue;
            int pid;
            return int.TryParse(line.Substring(10).Trim(), out pid) ? pid : 0;
        }
        return 0;
    }

    // A certificate fingerprint without colons, spaces or case, to compare.
    public static string Plain(string fingerprint)
    {
        if (string.IsNullOrEmpty(fingerprint)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char c in fingerprint)
        {
            if (Uri.IsHexDigit(c)) sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }

    // Whether the game's clock against the real one over a window says a speed hack: more than a third off
    // either way, over a window long enough to tell.
    public static bool SpeedOff(double gameSeconds, double realSeconds)
    {
        if (realSeconds < SpeedWindow * 0.8 || realSeconds > SpeedWindow * 4) return false;   // too short, or a pause
        double ratio = gameSeconds / realSeconds;
        return ratio > 1.33 || ratio < 0.75;
    }

    // ---- State ----

    private static GillaAntiCheat here;
    private static readonly HashSet<string> found = new HashSet<string>();
    private static readonly List<Finding> waiting = new List<Finding>();
    private static bool reportsRefused;

    public static event Action<string, string> Detected;

    public struct Finding
    {
        public string check;
        public string detail;
        public bool hard;
    }

    // What's been found this session (for the owner menu or tests).
    public static IEnumerable<string> Found
    {
        get { return found; }
    }

    private double windowGame;
    private double windowReal;
    private DateTime windowStart;
    private int speedStrikes;
    private bool closing;
    private float sendAt;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
        found.Clear();
        waiting.Clear();
        reportsRefused = false;
        Detected = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!Enabled || here != null)
        {
            return;
        }
        GameObject go = new GameObject("GillaAntiCheat");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaAntiCheat>();
    }

    private IEnumerator Start()
    {
#if UNITY_EDITOR
        yield break;
#else
        yield return new WaitForSecondsRealtime(FirstLook);
        LookOnce();
        float nextLook = Time.realtimeSinceStartup + LookEvery;
        float nextTracer = 0f;
        ResetSpeed();
        while (true)
        {
            yield return new WaitForSecondsRealtime(1f);
            float t = Time.realtimeSinceStartup;
            if (t >= nextLook)
            {
                nextLook = t + LookEvery;
                LookAgain();
            }
            if (t >= nextTracer)
            {
                nextTracer = t + TracerEvery;
                LookForDebuggers();
            }
            if (!Mathf.Approximately(Time.timeScale, 1f) && Time.timeScale > 0f)
            {
                Flag("speed", "Time.timeScale is " + Time.timeScale.ToString("0.##"));
            }
        }
#endif
    }

    // ---- Every frame: the speed check, and sending ----

    private void Update()
    {
#if !UNITY_EDITOR
        windowGame += Time.unscaledDeltaTime;
        windowReal = (DateTime.UtcNow - windowStart).TotalSeconds;
        if (windowReal >= SpeedWindow)
        {
            if (SpeedOff(windowGame, windowReal))
            {
                speedStrikes++;
                if (speedStrikes >= SpeedStrikes)
                {
                    Flag("speed", "the game's clock ran at " + (windowGame / windowReal).ToString("0.00") + "x the real one");
                }
            }
            else
            {
                speedStrikes = 0;
            }
            ResetSpeed();
        }
#endif
        if (waiting.Count > 0 && Time.unscaledTime >= sendAt)
        {
            SendNext();
        }
    }

    private void ResetSpeed()
    {
        windowGame = 0;
        windowReal = 0;
        windowStart = DateTime.UtcNow;
    }

    // Paused or in the background, the clocks drift apart honestly: start the window again.
    private void OnApplicationPause(bool paused)
    {
        ResetSpeed();
        speedStrikes = 0;
    }

    private void OnApplicationFocus(bool focused)
    {
        ResetSpeed();
    }

    // ---- The looks ----

    private void LookOnce()
    {
        LookAgain();
        if (Application.genuineCheckAvailable && !Application.genuine)
        {
            Flag("tampered", "Unity reports the build was changed after it was made");
        }
#if UNITY_STANDALONE
        LookForLoaderFiles();
#endif
#if UNITY_ANDROID
        LookForRoot();
        LookAtCertificate();
#endif
    }

    private void LookAgain()
    {
        try
        {
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = a.GetName().Name;
                string hit = Blocked(name);
                if (hit != null)
                {
                    Flag("modloader", "loaded: " + name);
                    break;
                }
            }
        }
        catch (Exception) { }
#if UNITY_ANDROID
        LookForHooks();
#endif
    }

    private void LookForDebuggers()
    {
        if (System.Diagnostics.Debugger.IsAttached && !Debug.isDebugBuild)
        {
            Flag("debugger", "a managed debugger is attached");
        }
#if UNITY_ANDROID
        try
        {
            int pid = TracerPid(File.ReadAllText("/proc/self/status"));
            if (pid != 0 && !Debug.isDebugBuild)
            {
                Flag("debugger", "another process is tracing the game (TracerPid " + pid + ")");
            }
        }
        catch (Exception) { }
#endif
    }

#if UNITY_STANDALONE
    private void LookForLoaderFiles()
    {
        try
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            foreach (string f in LoaderFiles)
            {
                string p = Path.Combine(root, f);
                if (File.Exists(p) || Directory.Exists(p))
                {
                    Flag("modloader", "found next to the game: " + f);
                    return;
                }
            }
        }
        catch (Exception) { }
    }
#endif

#if UNITY_ANDROID
    private void LookForHooks()
    {
        try
        {
            foreach (string line in File.ReadAllLines("/proc/self/maps"))
            {
                string hit = HookIn(line);
                if (hit != null)
                {
                    Flag("hooking", "loaded into the game: " + hit);
                    return;
                }
            }
        }
        catch (Exception) { }
    }

    private void LookForRoot()
    {
        try
        {
            foreach (string p in RootPaths)
            {
                if (File.Exists(p) || Directory.Exists(p))
                {
                    Flag("rooted", "found " + p);
                    return;
                }
            }
            using (var build = new AndroidJavaClass("android.os.Build"))
            {
                string tags = build.GetStatic<string>("TAGS") ?? "";
                if (tags.Contains("test-keys")) Flag("rooted", "a test-keys system build");
            }
        }
        catch (Exception) { }
    }

    // The APK's signing certificate, against ExpectedCertificate.
    private void LookAtCertificate()
    {
        string got = "";
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var pm = activity.Call<AndroidJavaObject>("getPackageManager"))
            {
                string package = activity.Call<string>("getPackageName");
                byte[] cert = null;
                try
                {
                    // API 28+: GET_SIGNING_CERTIFICATES
                    using (var info = pm.Call<AndroidJavaObject>("getPackageInfo", package, 0x08000000))
                    using (var signing = info.Get<AndroidJavaObject>("signingInfo"))
                    {
                        AndroidJavaObject[] signers = signing.Call<AndroidJavaObject[]>("getApkContentsSigners");
                        if (signers != null && signers.Length > 0) cert = signers[0].Call<byte[]>("toByteArray");
                    }
                }
                catch (Exception)
                {
                    using (var info = pm.Call<AndroidJavaObject>("getPackageInfo", package, 0x40))   // GET_SIGNATURES
                    {
                        AndroidJavaObject[] sigs = info.Get<AndroidJavaObject[]>("signatures");
                        if (sigs != null && sigs.Length > 0) cert = sigs[0].Call<byte[]>("toByteArray");
                    }
                }
                if (cert != null)
                {
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    {
                        got = BitConverter.ToString(sha.ComputeHash(cert)).Replace("-", ":");
                    }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GillaAntiCheat] couldn't read the APK's certificate: " + e.Message);
            return;
        }
        Debug.Log("[GillaAntiCheat] signed with " + got);
        if (Plain(ExpectedCertificate).Length > 0 && got.Length > 0 && Plain(got) != Plain(ExpectedCertificate))
        {
            Flag("modified", "signed with another certificate: " + got);
        }
    }
#endif

    // ---- Findings ----

    // From GillaSecureInt: a protected number changed under it.
    public static void MemoryTampered(string what)
    {
        Flag("memory", what + " was changed in memory");
    }

    // For your own checks (e.g. something the game knows can't happen).
    public static void Report(string check, string detail)
    {
        Flag(string.IsNullOrEmpty(check) ? "custom" : check, detail);
    }

    private static void Flag(string check, string detail)
    {
#if UNITY_EDITOR
        Debug.Log("[GillaAntiCheat] (editor: not reported) " + check + ": " + detail);
        return;
#else
        if (!Enabled || !found.Add(check))
        {
            return;     // once a session each
        }
        bool hard = IsHard(check);
        Debug.LogWarning("[GillaAntiCheat] " + check + ": " + detail);
        waiting.Add(new Finding { check = check, detail = detail ?? "", hard = hard });
        if (Detected != null)
        {
            try { Detected(check, detail); } catch (Exception) { }
        }
        if (hard && CloseOnHard && here != null && !here.closing)
        {
            here.closing = true;
            here.StartCoroutine(here.CloseSoon());
        }
#endif
    }

    private IEnumerator CloseSoon()
    {
        GillaForkModes.Say("ANTI-CHEAT", "A CHEAT TOOL WAS FOUND: THE GAME WILL CLOSE");
        float until = Time.realtimeSinceStartup + CloseAfter;
        while (Time.realtimeSinceStartup < until && waiting.Count > 0)
        {
            yield return null;      // give the report a moment to go
        }
        yield return new WaitForSecondsRealtime(1f);
        Application.Quit();
    }

    // One finding at a time to the server's cheatReport, once you're signed in.
    private void SendNext()
    {
        if (reportsRefused || !GillaCloud.SignedIn)
        {
            sendAt = Time.unscaledTime + 5f;
            if (reportsRefused) waiting.Clear();
            return;
        }
        Finding f = waiting[0];
        sendAt = Time.unscaledTime + 30f;   // until it answers
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        var args = new Dictionary<string, object>
        {
            { "check", f.check },
            { "detail", f.detail.Length > 200 ? f.detail.Substring(0, 200) : f.detail },
            { "hard", f.hard },
            { "platform", Application.platform.ToString() },
            { "version", Application.version },
            { "room", boot != null && boot.Runner != null && boot.Runner.IsRunning ? boot.KindLabel + " " + boot.RoomLabel : "" },
        };
        GillaCloud.Run("cheatReport", args,
            json =>
            {
                waiting.Remove(f);
                sendAt = Time.unscaledTime + 2f;
            },
            why =>
            {
                if (why == GillaScriptCall.Missing)
                {
                    Debug.LogWarning("[GillaAntiCheat] the server has no cheatReport: upload PlayFab/CloudScript/gilla_cloudscript.js");
                    reportsRefused = true;
                    return;
                }
                sendAt = Time.unscaledTime + 20f;     // try again later
            });
    }
}

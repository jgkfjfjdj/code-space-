// Copyright (c) 2026 EzAdmin. All rights reserved.
// Licensed under the EzAdmin Client License. See LICENSE-CLIENT.txt.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;

namespace EzAdmin.Client
{

#pragma warning disable 0067, 0414
    [DisallowMultipleComponent]
    public sealed class EzAdminAntiCheat : MonoBehaviour
    {
        public enum Response { ReportOnly, CloseGame, EventOnly }

        [EzAdminGroup("Checks")]
        [SerializeField] private bool _modLoaders = true;
        [SerializeField] private bool _injectedCode = true;
        [SerializeField] private bool _debuggers = true;
        [SerializeField] private bool _memoryEditing = true;
        [SerializeField] private bool _rootedDevices = true;
        [SerializeField] private bool _hookingTools = true;
        [Tooltip("Keep scanning for DLLs and libraries injected into the game, code mapped in without a file, " +
                 "and patches written into the game's own code.")]
        [SerializeField] private bool _deepScan = true;
        [Tooltip("Windows: report cheat and debugging tools that are open while the game runs, such as Cheat Engine.")]
        [SerializeField] private bool _cheatTools = true;
        [Tooltip("Watch Time.timeScale. Only for games that never change it themselves, or that set it " +
                 "through EzAdminAntiCheat.SetTimeScale.")]
        [SerializeField] private bool _timeScale = false;

        [EzAdminGroup("Assemblies and files")]
        [Tooltip("Assembly names that mean a mod loader or cheat tool is in the game. Remove one your " +
                 "own game uses (some games ship Harmony).")]
        [SerializeField] private List<string> _blockedAssemblies = new List<string>
        {
            "MelonLoader", "BepInEx", "UnityExplorer", "UniverseLib", "Il2CppInterop", "UnhollowerBaseLib",
            "UnhollowerRuntimeLib", "Il2CppAssemblyUnhollower", "Doorstop", "SharpMonoInjector",
            "MonoMod.RuntimeDetour", "0Harmony",
        };

        [EzAdminGroup("Android")]
        [Tooltip("The SHA-256 fingerprint of the certificate your released APK is signed with. With Google " +
                 "Play App Signing, copy \"App signing key certificate\" SHA-256 from Play Console. An APK " +
                 "signed with anything else is a modified copy. Colons and spaces are fine. Empty: not checked.")]
        [SerializeField] private string _expectedCertificate = "";
        [Tooltip("Report a copy that was not installed by one of the stores below (a sideloaded APK). " +
                 "Leave off while you test builds you install yourself.")]
        [SerializeField] private bool _requireStoreInstall = false;
        [SerializeField] private List<string> _allowedInstallers = new List<string>
        {
            "com.android.vending", "com.amazon.venezia", "com.sec.android.app.samsungapps",
            "com.huawei.appmarket", "com.oculus.horizon", "com.oculus.ocms",
        };
        [Tooltip("Report the game running in an Android emulator. Off by default: plenty of honest players use one.")]
        [SerializeField] private bool _emulators = false;

        [EzAdminGroup("When something is found")]
        [Tooltip("Close the game after reporting an injection tool: a mod loader, injected code, a hooking " +
                 "tool, a debugger or a modified copy. Rooted devices and speed are only reported.")]
        [SerializeField] private bool _closeOnInjection = true;
        [Tooltip("ReportOnly: tell your Discord and nothing else. CloseGame: also close the game. " +
                 "EventOnly: tell your Discord and fire On Detected for your own code.")]
        [SerializeField] private Response _response = Response.ReportOnly;
        [SerializeField] private DetectedEvent _onDetected = new DetectedEvent();

        [Serializable] public class DetectedEvent : UnityEvent<string, string> { }

        public static event Action<string, string> Detected;

        public static string Fingerprint { get; private set; } = "";
        public static bool FingerprintReady { get; private set; }
        public static bool Present { get; private set; }
        public static bool Quiet { get; internal set; }

        private static EzAdminAntiCheat _instance;
        private static readonly Dictionary<string, float> _reportedAt = new Dictionary<string, float>();
        private const float ReportCooldown = 60f;
        private static float _allowedTimeScale = 1f;

        public static void SetTimeScale(float scale)
        {
            _allowedTimeScale = scale;
            Time.timeScale = scale;
        }

        public static void Report(string detail)
        {
            Flag("custom", detail);
        }

        public static void ReportCheck(string check, string detail)
        {
            Flag(string.IsNullOrEmpty(check) ? "custom" : check, detail);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            Present = true;
            StartFingerprint();
            CollectDevice();
        }

        public static string DeviceSignals { get; private set; } = "";

        private void CollectDevice()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var found = new List<string>();
            try
            {
                foreach (string path in RootPaths)
                {
                    if (File.Exists(path) || Directory.Exists(path)) { found.Add("rooted"); break; }
                }
            }
            catch (Exception) { }
            try
            {
                using (var build = new AndroidJavaClass("android.os.Build"))
                {
                    if ((build.GetStatic<string>("TAGS") ?? "").Contains("test-keys")) found.Add("testkeys");
                }
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var resolver = activity.Call<AndroidJavaObject>("getContentResolver"))
                using (var global = new AndroidJavaClass("android.provider.Settings$Global"))
                using (var manager = activity.Call<AndroidJavaObject>("getPackageManager"))
                using (var appInfo = activity.Call<AndroidJavaObject>("getApplicationInfo"))
                {
                    if (global.CallStatic<int>("getInt", resolver, "development_settings_enabled", 0) == 1) found.Add("devmode");
                    if (global.CallStatic<int>("getInt", resolver, "adb_enabled", 0) == 1) found.Add("adb");
                    if (!Debug.isDebugBuild && (appInfo.Get<int>("flags") & 2) != 0) found.Add("debuggable");
                    string package = activity.Call<string>("getPackageName") ?? "";
                    if (!_allowedInstallers.Contains(Installer(manager, package))) found.Add("sideloaded");
                }
            }
            catch (Exception) { }
            try
            {
                if (IsEmulator()) found.Add("emulator");
                if (MapsHit() != null) found.Add("hooking");
            }
            catch (Exception) { }
            DeviceSignals = string.Join(",", found);
#endif
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
                Present = false;
            }
        }

        private IEnumerator Start()
        {
#if UNITY_EDITOR
            yield break;
#else

            yield return new WaitForSecondsRealtime(5f);
            if (_modLoaders) CheckAssemblies();
#if UNITY_STANDALONE_WIN
            if (_modLoaders) CheckLoaderFiles();
            if (_injectedCode) CheckNativeModules();
#endif
#if UNITY_ANDROID || UNITY_IOS
            if (_rootedDevices) CheckRooted();
#endif
#if UNITY_ANDROID
            CheckAndroidIntegrity();
            if (_hookingTools) ScanForHooks();
#endif
            StartCoroutine(Watch());
#endif
        }

        private IEnumerator Watch()
        {
            int rescan = 0;
            while (true)
            {
                yield return new WaitForSecondsRealtime(1f);
                if (_timeScale && !Mathf.Approximately(Time.timeScale, _allowedTimeScale) && Time.timeScale > 0f)
                    Flag("timescale", $"Time.timeScale is {Time.timeScale:0.##}, the game set {_allowedTimeScale:0.##}");
                if (_debuggers && !Debug.isDebugBuild && DebuggerAttached())
                    Flag("debugger", "a debugger is attached");
                if (++rescan >= 30)
                {
                    rescan = 0;
                    if (_modLoaders) CheckAssemblies();
#if UNITY_ANDROID
                    if (_hookingTools) ScanForHooks();
#endif
                }
            }
        }

        internal static void MemoryTampered(string what)
        {
            if (_instance == null || !_instance._memoryEditing) return;
            Flag("memory", $"a protected {what} was changed in memory");
        }

        private void CheckAssemblies()
        {
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name = assembly.GetName().Name ?? "";
                    foreach (string blocked in _blockedAssemblies)
                    {
                        if (!string.IsNullOrEmpty(blocked) && name.StartsWith(blocked, StringComparison.OrdinalIgnoreCase))
                        {
                            Flag("modloader", "loaded: " + name);
                            return;
                        }
                    }
                }
            }
            catch (Exception) {  }
        }

#if UNITY_STANDALONE_WIN
        private static readonly string[] LoaderFiles =
        {
            "winhttp.dll", "version.dll", "doorstop_config.ini", "dobby.dll", "BepInEx", "MelonLoader",
            "Il2CppDumper.exe", "Il2CppInspector.exe", "Cpp2IL.exe",
        };

        private static readonly string[] CheatModules =
        {
            "speedhack-x86_64", "speedhack-i386", "vehdebug-x86_64", "vehdebug-i386", "luaclient-x86_64",
            "luaclient-i386", "allochook-x86_64", "allochook-i386", "doorstop", "frida-agent",
        };

        private void CheckLoaderFiles()
        {
            try
            {
                string root = Directory.GetParent(Application.dataPath)?.FullName ?? "";
                foreach (string entry in LoaderFiles)
                {
                    string path = Path.Combine(root, entry);
                    if (File.Exists(path) || Directory.Exists(path))
                    {
                        Flag("modloader", "found next to the game: " + entry);
                        return;
                    }
                }
            }
            catch (Exception) { }
        }

        private void CheckNativeModules()
        {
            try
            {
                foreach (System.Diagnostics.ProcessModule module in System.Diagnostics.Process.GetCurrentProcess().Modules)
                {
                    string name = (module.ModuleName ?? "").ToLowerInvariant();
                    if (CheatModules.Any(c => name.StartsWith(c, StringComparison.Ordinal)))
                    {
                        Flag("injection", "loaded into the game: " + module.ModuleName);
                        return;
                    }
                }
            }
            catch (Exception) {  }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool IsDebuggerPresent();

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool CheckRemoteDebuggerPresent(IntPtr process, out bool present);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();
#endif

        private static bool DebuggerAttached()
        {
            if (System.Diagnostics.Debugger.IsAttached) return true;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try
            {
                if (IsDebuggerPresent()) return true;
                return CheckRemoteDebuggerPresent(GetCurrentProcess(), out bool remote) && remote;
            }
            catch (Exception) { }
#endif
            return false;
        }

#if UNITY_ANDROID || UNITY_IOS
        private static readonly string[] RootPaths =
        {
#if UNITY_ANDROID
            "/system/bin/su", "/system/xbin/su", "/sbin/su", "/su/bin/su", "/data/local/xbin/su",
            "/data/local/bin/su", "/system/app/Superuser.apk", "/sbin/.magisk", "/data/adb/magisk",
            "/system/bin/magisk", "/data/adb/ksu", "/data/adb/ksud", "/data/adb/ap", "/data/adb/apd",
            "/system/xbin/daemonsu", "/cache/magisk.log", "/data/adb/modules",
#else
            "/Applications/Cydia.app", "/Library/MobileSubstrate/MobileSubstrate.dylib", "/bin/bash",
            "/usr/sbin/sshd", "/etc/apt", "/private/var/lib/apt/", "/var/jb",
#endif
        };

        private void CheckRooted()
        {
            try
            {
                foreach (string path in RootPaths)
                {
                    if (File.Exists(path) || Directory.Exists(path))
                    {
                        Flag("rooted", "found: " + path);
                        return;
                    }
                }
#if UNITY_ANDROID
                using (var build = new AndroidJavaClass("android.os.Build"))
                {
                    string tags = build.GetStatic<string>("TAGS") ?? "";
                    if (tags.Contains("test-keys")) Flag("rooted", "the system is built with test keys");
                }
#endif
            }
            catch (Exception) { }
        }
#endif

#if UNITY_ANDROID

        private static readonly string[] HookMarkers =
        {
            "frida", "gum-js", "gadget", "linjector", "libgg", "xposed", "lspd", "lsposed", "edxp", "substrate",
            "riru", "zygisk", "libsandhook", "libpine", "libwhale", "dobby", "il2cppdumper", "zygote_injector",
            "il2cppinspector", "cpp2il", "kittymemory", "libdumper", "unitydumper", "memdumper",
        };

        private static readonly string[] FridaThreads = { "gum-js-loop", "pool-frida", "linjector", "frida-" };

        private static readonly string[] FridaFiles =
        {
            "/data/local/tmp/frida-server", "/data/local/tmp/re.frida.server", "/data/local/tmp/frida",
            "/system/bin/frida-server", "/system/xbin/frida-server",
        };

        private void ScanForHooks()
        {
            Task.Run(() =>
            {
                string found = MapsHit() ?? ThreadHit() ?? PipeHit() ?? FileHit() ?? TracerHit();
                if (found != null)
                    _pendingFlags.Enqueue((found.StartsWith("ptrace") ? "debugger" : "hooking", found));
                if (PortOpen(27042) || PortOpen(27043))
                    _pendingFlags.Enqueue(("hooking", "a Frida server is listening on the device"));
            });
        }

        private static string MapsHit()
        {
            try
            {
                foreach (string line in File.ReadLines("/proc/self/maps"))
                {
                    string lower = line.ToLowerInvariant();
                    string hit = HookMarkers.FirstOrDefault(m => lower.Contains(m));
                    if (hit != null) return "loaded into the game: " + hit;
                }
            }
            catch (Exception) { }
            return null;
        }

        private static string ThreadHit()
        {
            try
            {
                foreach (string task in Directory.GetDirectories("/proc/self/task"))
                {
                    string name;
                    try { name = File.ReadAllText(Path.Combine(task, "comm")).Trim().ToLowerInvariant(); }
                    catch (Exception) { continue; }
                    if (FridaThreads.Any(t => name.StartsWith(t, StringComparison.Ordinal)))
                        return "a Frida thread is running inside the game: " + name;
                }
            }
            catch (Exception) { }
            return null;
        }

        private static string PipeHit()
        {
            try
            {

                foreach (string fd in Directory.GetFiles("/proc/self/fd"))
                {
                    string target;
                    target = ReadLink(fd);
                    if (target.IndexOf("linjector", StringComparison.OrdinalIgnoreCase) >= 0)
                        return "a Frida injector pipe is open in the game";
                }
            }
            catch (Exception) { }
            return null;
        }

        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "readlink")]
        private static extern int NativeReadLink(string path, byte[] buffer, int size);

        private static string ReadLink(string path)
        {
            try
            {
                var buffer = new byte[256];
                int length = NativeReadLink(path, buffer, buffer.Length);
                return length > 0 ? System.Text.Encoding.UTF8.GetString(buffer, 0, length) : "";
            }
            catch (Exception) { return ""; }
        }

        private static string FileHit()
        {
            foreach (string path in FridaFiles)
            {
                try { if (File.Exists(path)) return "Frida found on the device: " + path; }
                catch (Exception) { }
            }
            return null;
        }

        private static string TracerHit()
        {
            try
            {
                foreach (string line in File.ReadLines("/proc/self/status"))
                {
                    if (!line.StartsWith("TracerPid:", StringComparison.Ordinal)) continue;
                    return int.TryParse(line.Substring(10).Trim(), out int tracer) && tracer != 0
                        ? "ptrace: another process (pid " + tracer + ") is attached to the game" : null;
                }
            }
            catch (Exception) { }
            return null;
        }

        private static bool PortOpen(int port)
        {
            try
            {
                using (var client = new System.Net.Sockets.TcpClient())
                {
                    var connecting = client.ConnectAsync("127.0.0.1", port);
                    return connecting.Wait(300) && client.Connected;
                }
            }
            catch (Exception) { return false; }
        }

        private void CheckAndroidIntegrity()
        {
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var manager = activity.Call<AndroidJavaObject>("getPackageManager"))
                using (var appInfo = activity.Call<AndroidJavaObject>("getApplicationInfo"))
                {
                    string package = activity.Call<string>("getPackageName") ?? "";

                    if (_injectedCode && !Debug.isDebugBuild && (appInfo.Get<int>("flags") & 2) != 0)
                        Flag("modified", "this copy was repacked as debuggable");

                    string expected = NormalizeCertificate(_expectedCertificate);
                    if (expected.Length > 0)
                    {
                        string actual = CertificateSha256(manager, package);
                        if (actual.Length > 0 && actual != expected)
                            Flag("modified", "this copy is signed with a different certificate");
                    }

                    using (var files = activity.Call<AndroidJavaObject>("getFilesDir"))
                    {
                        string dir = files.Call<string>("getAbsolutePath") ?? "";
                        if (dir.Length > 0 && package.Length > 0 && !OwnDataDir(dir, package))
                            Flag("hooking", "the game is running inside another app (an app cloner or virtual space)");
                    }

                    if (_hookingTools)
                    {
                        foreach (string name in new[] { "de.robv.android.xposed.XposedBridge", "org.lsposed.lspd.core.Main",
                                                        "com.elderdrivers.riru.edxp.config.EdXpConfigGlobal" })
                        {
                            if (ClassLoaded(activity, name)) { Flag("hooking", "a hooking framework is loaded: " + name); break; }
                        }
                    }

                    if (_requireStoreInstall)
                    {
                        string installer = Installer(manager, package);
                        if (!_allowedInstallers.Contains(installer))
                            Flag("modified", "installed from " + (installer.Length > 0 ? installer : "a file (sideloaded)"));
                    }
                }
                if (_emulators && IsEmulator())
                    Flag("rooted", "the game is running in an emulator");
            }
            catch (Exception) {  }
        }

        private static bool OwnDataDir(string dir, string package)
        {

            string marker = "/" + package + "/";
            int at = dir.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0) return false;
            string before = dir.Substring(0, at);
            return before.EndsWith("/data/data", StringComparison.Ordinal) ||
                   System.Text.RegularExpressions.Regex.IsMatch(before, @"/data/user(_de)?/\d+$");
        }

        private static bool ClassLoaded(AndroidJavaObject activity, string name)
        {
            try
            {
                using (var loader = activity.Call<AndroidJavaObject>("getClassLoader"))
                using (var found = loader.Call<AndroidJavaObject>("loadClass", name))
                    return found != null;
            }
            catch (Exception) { return false; }
        }

        private static string Installer(AndroidJavaObject manager, string package)
        {
            try { return manager.Call<string>("getInstallerPackageName", package) ?? ""; }
            catch (Exception) { return ""; }
        }

        private static bool IsEmulator()
        {
            try
            {
                using (var build = new AndroidJavaClass("android.os.Build"))
                {
                    string all = string.Join("|", new[]
                    {
                        build.GetStatic<string>("FINGERPRINT"), build.GetStatic<string>("HARDWARE"),
                        build.GetStatic<string>("PRODUCT"), build.GetStatic<string>("MODEL"),
                    }).ToLowerInvariant();
                    return all.Contains("generic") || all.Contains("goldfish") || all.Contains("ranchu") ||
                           all.Contains("vbox") || all.Contains("emulator") || all.Contains("sdk_gphone") ||
                           all.Contains("nox") || all.Contains("bluestacks");
                }
            }
            catch (Exception) { return false; }
        }

        private static string NormalizeCertificate(string text)
        {
            var hex = new System.Text.StringBuilder();
            foreach (char c in text ?? "")
                if (Uri.IsHexDigit(c)) hex.Append(char.ToLowerInvariant(c));
            return hex.Length == 64 ? hex.ToString() : "";
        }

        private static string CertificateSha256(AndroidJavaObject manager, string package)
        {
            try
            {
                using (var info = manager.Call<AndroidJavaObject>("getPackageInfo", package, 0x40))
                {
                    var signatures = info.Get<AndroidJavaObject[]>("signatures");
                    if (signatures == null || signatures.Length == 0) return "";
                    byte[] bytes = signatures[0].Call<byte[]>("toByteArray");
                    using (var sha = SHA256.Create())
                        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                }
            }
            catch (Exception) { return ""; }
        }
#endif

        private static readonly System.Collections.Concurrent.ConcurrentQueue<(string, string)> _pendingFlags =
            new System.Collections.Concurrent.ConcurrentQueue<(string, string)>();

        public static int Scans { get; private set; }
        private float _nextScan;
        private volatile bool _scanning;

        private static readonly SortedSet<string> _found = new SortedSet<string>(StringComparer.Ordinal);

        public static string Flags
        {
            get { lock (_found) { return string.Join(",", _found); } }
        }

        internal static string Proof(string nonce)
        {
            return Proof(nonce, "");
        }

        internal static string Proof(string nonce, string code)
        {
            if (_instance == null || !_instance.isActiveAndEnabled || string.IsNullOrEmpty(nonce)) return "";
            using (var hmac = new HMACSHA256(System.Text.Encoding.UTF8.GetBytes(nonce)))
            {
                string text = Fingerprint + "|" + Scans + "|" + Flags + "|" + (code ?? "");
                byte[] bytes = hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text));
                return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
        }

        private void Update()
        {
            while (_pendingFlags.TryDequeue(out var flag)) Flag(flag.Item1, flag.Item2);
            float now = Time.realtimeSinceStartup;
            if (now < _nextScan) return;
            _nextScan = now + 10f;
            Scans++;
#if !UNITY_EDITOR
            if (_scanning || now < 8f || !(_deepScan || _cheatTools)) return;
            _scanning = true;
            EzAdminIntegrity.Prepare();
            bool deep = _deepScan, tools = _cheatTools && _debuggers;
            Task.Run(() =>
            {
                try
                {
                    foreach (var finding in EzAdminIntegrity.Scan(deep, deep, tools))
                        _pendingFlags.Enqueue((finding.Check, finding.Detail));
                }
                catch (Exception) { }
                finally { _scanning = false; }
            });
#endif
        }

        private void StartFingerprint()
        {
#if UNITY_EDITOR
            FingerprintReady = true;
#elif UNITY_ANDROID
            Fingerprint = Hash(Application.version + "|" + SigningCertificate());
            FingerprintReady = true;
#elif UNITY_STANDALONE
            string data = Application.dataPath;
            string root = Directory.GetParent(data)?.FullName ?? "";
            string version = Application.version;
            Task.Run(() =>
            {
                var parts = new List<string> { version };
                foreach (string path in new[]
                {
                    Path.Combine(root, "GameAssembly.dll"), Path.Combine(root, "GameAssembly.so"),
                    Path.Combine(data, "il2cpp_data", "Metadata", "global-metadata.dat"),
                    Path.Combine(data, "Managed", "Assembly-CSharp.dll"),
                })
                {
                    try { if (File.Exists(path)) parts.Add(Path.GetFileName(path) + "=" + HashFile(path)); }
                    catch (Exception) { }
                }
                Fingerprint = Hash(string.Join("|", parts));
                FingerprintReady = true;
            });
#else

            Fingerprint = Hash(Application.platform + "|" + Application.version);
            FingerprintReady = true;
#endif
        }

        private static string Hash(string text)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text));
                return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
        }

        private static string HashFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR

        private static string SigningCertificate()
        {
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var manager = activity.Call<AndroidJavaObject>("getPackageManager"))
                {
                    string package = activity.Call<string>("getPackageName");
                    using (var info = manager.Call<AndroidJavaObject>("getPackageInfo", package, 0x40))
                    {
                        var signatures = info.Get<AndroidJavaObject[]>("signatures");
                        if (signatures == null || signatures.Length == 0) return "";
                        byte[] bytes = signatures[0].Call<byte[]>("toByteArray");
                        return Hash(Convert.ToBase64String(bytes));
                    }
                }
            }
            catch (Exception)
            {
                return "";
            }
        }
#else
        private static string SigningCertificate() => "";
#endif

        private static bool ShouldReport(string check, string detail)
        {
            string key = check + "|" + detail;
            float now = Time.realtimeSinceStartup;
            lock (_reportedAt)
            {
                if (_reportedAt.TryGetValue(key, out float last) && now - last < ReportCooldown) return false;
                if (_reportedAt.Count > 256) _reportedAt.Clear();
                _reportedAt[key] = now;
            }
            return true;
        }

        private static void Flag(string check, string detail)
        {
#if UNITY_EDITOR
            Debug.Log($"EzAdmin anti-cheat (editor, not reported): {check}: {detail}");
            return;
#else
            if (!string.IsNullOrEmpty(check) && check.Length <= 20)
                lock (_found) { _found.Add(check); }
            if (!ShouldReport(check, detail)) return;
            if (EzAdminClient.Instance != null) EzAdminClient.Instance.ReportCheat(check, detail);
            Detected?.Invoke(check, detail);
            if (_instance == null) return;
            _instance._onDetected.Invoke(check, detail);
            bool injection = check == "modloader" || check == "injection" || check == "hooking" ||
                             check == "debugger" || check == "modified";
            if (!Quiet && (_instance._response == Response.CloseGame || (_instance._closeOnInjection && injection)))
                _instance.StartCoroutine(CloseSoon());
#endif
        }

        private static IEnumerator CloseSoon()
        {
            yield return new WaitForSecondsRealtime(2f);
            Application.Quit();
        }
    }
#pragma warning restore 0067, 0414
}

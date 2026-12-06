// Copyright (c) 2026 EzAdmin. All rights reserved.
// Licensed under the EzAdmin Client License. See LICENSE-CLIENT.txt.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using UnityEngine;

namespace EzAdmin.Client
{
    internal static class EzAdminIntegrity
    {
        internal struct Finding
        {
            public string Check;
            public string Detail;
            public Finding(string check, string detail) { Check = check; Detail = detail; }
        }

        private static string _gameRoot = "";
        private static string _dataRoot = "";
        private static string _package = "";
        private static bool _prepared;

        private static readonly Dictionary<string, string> CodeBaseline = new Dictionary<string, string>();
        private static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int _round;
        internal static volatile string CodeReport = "";

        internal static void ClearCodeReport()
        {
            CodeReport = "";
        }

        internal static void Prepare()
        {
            if (_prepared) return;
            _prepared = true;
            _dataRoot = Application.dataPath ?? "";
            _gameRoot = Directory.GetParent(_dataRoot)?.FullName ?? "";
            _package = Application.identifier ?? "";
        }

        internal static List<Finding> Scan(bool injection, bool code, bool tools)
        {
            var found = new List<Finding>();
            _round++;
            try
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                if (injection) WindowsModules(found);
                if (injection && _round % 3 == 1) HiddenImages(found);
                if (code && _round % 4 == 1) WindowsCode(found);
                if (tools && _round % 2 == 1) CheatTools(found);
#endif
#if ENABLE_MONO && UNITY_STANDALONE && !UNITY_EDITOR
                if (injection) LoadedFromMemory(found);
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
                AndroidMaps(found, injection, code && _round % 6 == 1);
#endif
            }
            catch (Exception) { }
            return found;
        }

#if ENABLE_MONO && UNITY_STANDALONE && !UNITY_EDITOR
        private static void LoadedFromMemory(List<Finding> found)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (assembly.IsDynamic) continue;
                    string name = assembly.GetName().Name ?? "";
                    if (Seen.Contains("asm:" + name)) continue;
                    Seen.Add("asm:" + name);
                    string location = assembly.Location ?? "";
                    if (location.Length == 0)
                    {
                        found.Add(new Finding("injection", "code loaded straight into memory: " + name));
                        return;
                    }
                    string full = Path.GetFullPath(location);
                    if (!full.StartsWith(_gameRoot, StringComparison.OrdinalIgnoreCase) &&
                        !full.StartsWith(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), StringComparison.OrdinalIgnoreCase))
                    {
                        found.Add(new Finding("injection", "code loaded from outside the game: " + Path.GetFileName(full)));
                        return;
                    }
                }
                catch (Exception) { }
            }
        }
#endif

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private static readonly string[] KnownOverlays =
        {
            "gameoverlayrenderer", "discord_hook", "discordhook", "graphics-hook", "obs-vulkan", "rtsshooks",
            "nvspcap", "nvcamera", "nvd3dum", "nvoglv", "nvwgf", "nvldumd", "atiu", "amdxx", "amdihk", "aticfx",
            "igd", "igc", "overwolf", "medal", "igo64", "igo32", "eosovh", "uplay_r1", "steelseries", "lghub",
            "razer", "nahimic", "sonicstudio", "action_x64", "bdcam", "fraps", "playclaw", "xsplit", "gamebar",
            "msi", "evga", "rivatuner", "epicgames", "galaxy", "outplayed", "wallpaper", "vksteam", "steamclient",
        };

        private static readonly string[] CheatProcessPrefixes = { "cheatengine", "cheat engine", "reclass", "extreme injector" };

        private static readonly HashSet<string> CheatProcesses = new HashSet<string>
        {
            "x64dbg", "x32dbg", "x96dbg", "ollydbg", "ida", "ida64", "idaq", "idaq64", "xenos", "xenos64",
            "extremeinjector", "ghidrarun", "dnspy", "dnspy-x86", "il2cppdumper", "il2cppinspector", "cpp2il",
            "melonloader.installer", "artmoney", "wemod", "squalr", "kdmapper", "httpdebuggerui", "scylla_x64",
            "scylla_x86", "processinjector", "injector",
        };

        private const uint MemCommit = 0x1000;
        private const uint MemPrivate = 0x20000;
        private const uint PageGuard = 0x100;
        private const uint PageNoAccess = 0x01;
        private const uint TrustNoSignature = 0x800B0100;
        private const uint TrustBadDigest = 0x80096010;

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryInfo
        {
            public IntPtr BaseAddress;
            public IntPtr AllocationBase;
            public uint AllocationProtect;
            public IntPtr RegionSize;
            public uint State;
            public uint Protect;
            public uint Type;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TrustFileInfo
        {
            public uint cbStruct;
            public IntPtr pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr VirtualQuery(IntPtr address, out MemoryInfo info, IntPtr length);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        private static extern uint WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

        private static Guid _verifyAction = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        private static bool Read(long address, byte[] buffer, int length)
        {
            try
            {
                return ReadProcessMemory(GetCurrentProcess(), new IntPtr(address), buffer, new IntPtr(length), out IntPtr read)
                       && read.ToInt64() == length;
            }
            catch (Exception) { return false; }
        }

        private static uint Signature(string path)
        {
            IntPtr pathPtr = Marshal.StringToHGlobalUni(path);
            var file = new TrustFileInfo { cbStruct = (uint)Marshal.SizeOf(typeof(TrustFileInfo)), pcwszFilePath = pathPtr };
            IntPtr filePtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFileInfo)));
            try
            {
                Marshal.StructureToPtr(file, filePtr, false);
                var data = new TrustData
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(TrustData)),
                    dwUIChoice = 2,
                    fdwRevocationChecks = 0,
                    dwUnionChoice = 1,
                    pFile = filePtr,
                    dwStateAction = 1,
                    dwProvFlags = 0x10 | 0x1000,
                };
                uint result = WinVerifyTrust(new IntPtr(-1), ref _verifyAction, ref data);
                data.dwStateAction = 2;
                WinVerifyTrust(new IntPtr(-1), ref _verifyAction, ref data);
                return result;
            }
            catch (Exception) { return 0; }
            finally
            {
                Marshal.FreeHGlobal(filePtr);
                Marshal.FreeHGlobal(pathPtr);
            }
        }

        private static void WindowsModules(List<Finding> found)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
            {
                foreach (System.Diagnostics.ProcessModule module in process.Modules)
                {
                    string path;
                    try { path = Path.GetFullPath(module.FileName ?? ""); }
                    catch (Exception) { continue; }
                    if (path.Length == 0 || !Seen.Add(path)) continue;
                    if (windows.Length > 0 && path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) continue;
                    if (InProgramFiles(path)) continue;
                    string name = Path.GetFileName(path).ToLowerInvariant();
                    if (path.StartsWith(_gameRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        if (Signature(path) == TrustBadDigest)
                            found.Add(new Finding("modified", "a game file was changed after it was signed: " + name));
                        continue;
                    }
                    bool overlay = false;
                    foreach (string known in KnownOverlays)
                        if (name.StartsWith(known, StringComparison.Ordinal)) { overlay = true; break; }
                    if (overlay) continue;
                    uint trust = Signature(path);
                    if (trust == TrustNoSignature || trust == TrustBadDigest)
                    {
                        found.Add(new Finding("injection", "an unsigned DLL was injected into the game: " + name +
                                                           " (from " + Shorten(Path.GetDirectoryName(path)) + ")"));
                        return;
                    }
                }
            }
        }

        private static bool InProgramFiles(string path)
        {
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                string root = Environment.GetFolderPath(folder);
                if (root.Length > 0 && path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string Shorten(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return "?";
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (home.Length > 0 && folder.StartsWith(home, StringComparison.OrdinalIgnoreCase))
                folder = "%USERPROFILE%" + folder.Substring(home.Length);
            return folder.Length > 80 ? "…" + folder.Substring(folder.Length - 80) : folder;
        }

        private static void HiddenImages(List<Finding> found)
        {
            long address = 0x10000;
            long end = IntPtr.Size == 8 ? 0x7FFFFFFF0000L : 0x7FFF0000L;
            int infoSize = Marshal.SizeOf(typeof(MemoryInfo));
            var head = new byte[0x400];
            int regions = 0;
            while (address < end && regions++ < 200000)
            {
                if (VirtualQuery(new IntPtr(address), out MemoryInfo info, new IntPtr(infoSize)) == IntPtr.Zero) break;
                long size = info.RegionSize.ToInt64();
                if (size <= 0) break;
                bool executable = (info.Protect & 0xF0) != 0;
                bool readable = (info.Protect & (PageGuard | PageNoAccess)) == 0 && (info.Protect & 0xE0) != 0;
                if (info.State == MemCommit && info.Type == MemPrivate && executable && readable && size >= 0x1000 &&
                    Read(info.BaseAddress.ToInt64(), head, head.Length) && LooksLikeImage(head))
                {
                    found.Add(new Finding("injection", "hidden code was mapped into the game without a file " +
                                                       $"({size / 1024} KB at 0x{info.BaseAddress.ToInt64():X})"));
                    return;
                }
                address = info.BaseAddress.ToInt64() + size;
            }
        }

        private static bool LooksLikeImage(byte[] head)
        {
            if (head[0] != 0x4D || head[1] != 0x5A) return false;
            int peAt = BitConverter.ToInt32(head, 0x3C);
            return peAt > 0 && peAt < head.Length - 4 && head[peAt] == 0x50 && head[peAt + 1] == 0x45 &&
                   head[peAt + 2] == 0 && head[peAt + 3] == 0;
        }

        private static void WindowsCode(List<Finding> found)
        {
            string target = Path.Combine(_gameRoot, "GameAssembly.dll");
            if (!File.Exists(target)) return;
            long moduleBase = 0;
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
            {
                foreach (System.Diagnostics.ProcessModule module in process.Modules)
                {
                    if (string.Equals(module.ModuleName, "GameAssembly.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        moduleBase = module.BaseAddress.ToInt64();
                        break;
                    }
                }
            }
            if (moduleBase == 0) return;

            var head = new byte[0x1000];
            if (!Read(moduleBase, head, head.Length)) return;
            int pe = BitConverter.ToInt32(head, 0x3C);
            if (pe <= 0 || pe > 0xE00) return;
            int sections = BitConverter.ToUInt16(head, pe + 6);
            int optionalSize = BitConverter.ToUInt16(head, pe + 20);
            int optional = pe + 24;
            bool wide = BitConverter.ToUInt16(head, optional) == 0x20B;
            long imageBase = wide ? BitConverter.ToInt64(head, optional + 24) : BitConverter.ToUInt32(head, optional + 28);
            int dirs = optional + (wide ? 112 : 96);
            uint relocRva = BitConverter.ToUInt32(head, dirs + 5 * 8);
            uint relocSize = BitConverter.ToUInt32(head, dirs + 5 * 8 + 4);

            int table = optional + optionalSize;
            for (int i = 0; i < sections && table + (i + 1) * 40 <= head.Length; i++)
            {
                int s = table + i * 40;
                uint flags = BitConverter.ToUInt32(head, s + 36);
                if ((flags & 0x20000000) == 0) continue;
                string name = System.Text.Encoding.ASCII.GetString(head, s, 8).TrimEnd('\0');
                uint virtualSize = BitConverter.ToUInt32(head, s + 8);
                uint rva = BitConverter.ToUInt32(head, s + 12);
                uint rawSize = BitConverter.ToUInt32(head, s + 16);
                uint rawAt = BitConverter.ToUInt32(head, s + 20);
                int length = (int)Math.Min(virtualSize, rawSize);
                if (length <= 0) continue;

                string key = "win:" + name;
                bool firstLook = !CodeBaseline.TryGetValue(key, out string baseline);
                var relocated = firstLook && moduleBase != imageBase
                    ? Relocations(moduleBase, relocRva, relocSize, rva, (uint)length)
                    : new List<long>();
                const int Chunk = 1 << 20;
                var memory = new byte[Chunk];
                var disk = firstLook ? new byte[Chunk] : null;
                int changed = 0;
                long first = -1;
                bool complete = true;
                string hash;
                using (var sha = SHA256.Create())
                using (var stream = firstLook ? new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite) : null)
                {
                    if (stream != null) stream.Seek(rawAt, SeekOrigin.Begin);
                    for (int offset = 0; offset < length && complete; offset += Chunk)
                    {
                        int size = Math.Min(Chunk, length - offset);
                        if (!Read(moduleBase + rva + offset, memory, size)) { complete = false; break; }
                        sha.TransformBlock(memory, 0, size, null, 0);
                        if (stream == null) continue;
                        int got = 0;
                        while (got < size)
                        {
                            int n = stream.Read(disk, got, size - got);
                            if (n <= 0) break;
                            got += n;
                        }
                        if (got < size) { complete = false; break; }
                        for (int b = 0; b < size; b++)
                        {
                            if (memory[b] == disk[b] || Covered(relocated, offset + b)) continue;
                            changed++;
                            if (first < 0) first = offset + b;
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                }
                if (!complete) continue;

                if (firstLook)
                {
                    CodeBaseline[key] = hash;
                    if (changed > 0)
                    {
                        found.Add(new Finding("modified", $"the game's code was patched in memory ({changed} bytes in " +
                                                          $"{name}, first at +0x{rva + first:X})"));
                        return;
                    }
                }
                else if (hash != baseline)
                {
                    found.Add(new Finding("modified", "the game's code was changed while it was running (" + name + ")"));
                    CodeBaseline[key] = hash;
                    return;
                }
            }
        }

        private static List<long> Relocations(long moduleBase, uint relocRva, uint relocSize, uint start, uint length)
        {
            var spans = new List<long>();
            if (relocRva == 0 || relocSize == 0 || relocSize > 64 * 1024 * 1024) return spans;
            var table = new byte[relocSize];
            if (!Read(moduleBase + relocRva, table, (int)relocSize)) return spans;
            int at = 0;
            while (at + 8 <= table.Length)
            {
                uint page = BitConverter.ToUInt32(table, at);
                int block = (int)BitConverter.ToUInt32(table, at + 4);
                if (block < 8) break;
                for (int e = at + 8; e + 2 <= at + block && e + 2 <= table.Length; e += 2)
                {
                    int entry = BitConverter.ToUInt16(table, e);
                    int type = entry >> 12;
                    if (type == 0) continue;
                    long rva = page + (entry & 0xFFF);
                    int width = type == 10 ? 8 : 4;
                    if (rva + width > start && rva < start + length)
                        spans.Add(((rva - start) << 4) | (long)width);
                }
                at += block;
            }
            spans.Sort();
            return spans;
        }

        private static bool Covered(List<long> spans, long offset)
        {
            int lo = 0, hi = spans.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                long spanStart = spans[mid] >> 4;
                if (spanStart > offset) hi = mid - 1;
                else
                {
                    if (offset < spanStart + (spans[mid] & 0xF)) return true;
                    lo = mid + 1;
                }
            }
            return hi >= 0 && offset < (spans[hi] >> 4) + (spans[hi] & 0xF);
        }

        private static void CheatTools(List<Finding> found)
        {
            foreach (var process in System.Diagnostics.Process.GetProcesses())
            {
                try
                {
                    string name = (process.ProcessName ?? "").ToLowerInvariant();
                    bool hit = CheatProcesses.Contains(name);
                    foreach (string prefix in CheatProcessPrefixes)
                        hit |= name.StartsWith(prefix, StringComparison.Ordinal);
                    if (hit)
                    {
                        found.Add(new Finding("debugger", "a cheat or debugging tool is open: " + process.ProcessName));
                        return;
                    }
                }
                catch (Exception) { }
                finally { process.Dispose(); }
            }
        }
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        private static readonly string[] SystemPrefixes =
        {
            "/system/", "/apex/", "/vendor/", "/product/", "/system_ext/", "/odm/", "/data/dalvik-cache/",
            "/dev/", "/data/misc/apexdata/", "/data/apex/",
        };

        private static readonly string[] TrustedPackages =
        {
            "com.google.android.webview", "com.google.android.trichromelibrary", "com.android.chrome",
            "com.google.android.gms", "com.oculus.", "com.meta.", "com.android.", "com.google.android.",
            "com.samsung.", "com.sec.",
        };

        private static bool TrustedPath(string path)
        {
            foreach (string prefix in SystemPrefixes)
                if (path.StartsWith(prefix, StringComparison.Ordinal)) return true;
            if (_package.Length > 0 && (path.Contains("/" + _package + "-") || path.Contains("/" + _package + "/")))
                return true;
            if (path.StartsWith("/data/app/", StringComparison.Ordinal) ||
                path.StartsWith("/data/user_de/", StringComparison.Ordinal) ||
                path.StartsWith("/data/user/", StringComparison.Ordinal) ||
                path.StartsWith("/data/data/", StringComparison.Ordinal))
            {
                foreach (string trusted in TrustedPackages)
                    if (path.Contains("/" + trusted)) return true;
            }
            return false;
        }

        private static void AndroidMaps(List<Finding> found, bool injection, bool code)
        {
            var own = new List<Segment>();
            foreach (string line in File.ReadLines("/proc/self/maps"))
            {
                string[] parts = line.Split(new[] { ' ' }, 6, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5 || parts[1].Length < 3 || parts[1][2] != 'x') continue;
                string path = parts.Length >= 6 ? parts[5].Trim() : "";
                if (path.Length == 0 || path.StartsWith("[", StringComparison.Ordinal)) continue;
                string lower = path.ToLowerInvariant();

                if (lower.StartsWith("/memfd:", StringComparison.Ordinal) || lower.StartsWith("/dev/ashmem", StringComparison.Ordinal))
                {
                    if (injection && !lower.Contains("jit") && !lower.Contains("dalvik") && Seen.Add("map:" + lower))
                    {
                        found.Add(new Finding("injection", "code was loaded into the game from memory: " + path));
                        return;
                    }
                    continue;
                }
                bool nativeCode = lower.Contains(".so") || lower.Contains(".apk") || lower.EndsWith(" (deleted)");
                if (_package.Length > 0 && path.Contains(_package) && nativeCode && !lower.Contains(" (deleted)"))
                {
                    string[] range = parts[0].Split('-');
                    try
                    {
                        own.Add(new Segment
                        {
                            Start = Convert.ToInt64(range[0], 16),
                            End = Convert.ToInt64(range[1], 16),
                            Name = Path.GetFileName(path) + "@" + Convert.ToInt64(parts[2], 16).ToString("x"),
                        });
                    }
                    catch (Exception) { }
                }
                if (!injection || !nativeCode || TrustedPath(path)) continue;
                if (!Seen.Add("map:" + path)) continue;
                found.Add(new Finding("injection", "a library from outside the game was injected: " + Path.GetFileName(path) +
                                                   " (from " + Path.GetDirectoryName(path) + ")"));
                return;
            }
            if (code && own.Count > 0) AndroidCode(found, own);
        }

        private struct Segment
        {
            public long Start;
            public long End;
            public string Name;
        }

        private static void AndroidCode(List<Finding> found, List<Segment> segments)
        {
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
            using (var memory = new FileStream("/proc/self/mem", FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var buffer = new byte[1 << 20];
                foreach (var segment in segments)
                {
                    long length = segment.End - segment.Start;
                    if (length <= 0 || length > 512L * 1024 * 1024 || hashes.ContainsKey(segment.Name)) continue;
                    using (var sha = SHA256.Create())
                    {
                        memory.Seek(segment.Start, SeekOrigin.Begin);
                        long left = length;
                        while (left > 0)
                        {
                            int want = (int)Math.Min(buffer.Length, left);
                            int got = memory.Read(buffer, 0, want);
                            if (got <= 0) break;
                            sha.TransformBlock(buffer, 0, got, null, 0);
                            left -= got;
                            System.Threading.Thread.Sleep(1);
                        }
                        if (left > 0) continue;
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        hashes[segment.Name] = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant().Substring(0, 32);
                    }
                }
            }
            string changed = null;
            foreach (var pair in hashes)
            {
                string key = "android:" + pair.Key;
                if (CodeBaseline.TryGetValue(key, out string baseline) && baseline != pair.Value) changed = pair.Key;
                CodeBaseline[key] = pair.Value;
            }
            if (CodeReport.Length == 0 && hashes.Count > 0)
            {
                var parts = new List<string>();
                foreach (var pair in hashes)
                {
                    if (parts.Count >= 32) break;
                    string name = pair.Key.Length > 73 ? pair.Key.Substring(pair.Key.Length - 73) : pair.Key;
                    parts.Add(name + "=" + pair.Value);
                }
                CodeReport = string.Join(";", parts);
            }
            if (changed != null)
                found.Add(new Finding("modified", "the game's code was changed while it was running (" + changed + ")"));
        }
#endif
    }
}

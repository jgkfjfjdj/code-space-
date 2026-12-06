// Copyright (c) 2026 EzAdmin. All rights reserved.
// Licensed under the EzAdmin Client License. See LICENSE-CLIENT.txt.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EzAdmin.Client;
using UnityEditor;
using UnityEngine;

namespace EzAdmin.EditorTools
{

    public abstract class EzAdminInspector : Editor
    {
        protected abstract string Title { get; }
        protected abstract string Blurb { get; }

        protected virtual string Status(out Color colour)
        {
            colour = EzAdminBrand.Green;
            return "Ready";
        }

        protected virtual string Hint(out MessageType type)
        {
            type = MessageType.None;
            return null;
        }

        protected virtual void Extras() { }

        protected virtual bool DrawField(SerializedProperty prop) { return false; }

        protected virtual bool ShowGroup(string title) { return true; }

        protected virtual bool OpenByDefault(string title)
        {
            return !title.StartsWith("Events", StringComparison.OrdinalIgnoreCase);
        }

        protected static readonly Color Amber = new Color32(0xFB, 0xBF, 0x24, 0xFF);
        protected static readonly Color Red = new Color32(0xF8, 0x71, 0x71, 0xFF);
        protected static readonly Color Grey = new Color32(0x9C, 0xA3, 0xAF, 0xFF);

        private static GUIStyle _title, _blurb, _pill, _section, _link;
        private static readonly Color Card = new Color32(0x1A, 0x1E, 0x27, 0xFF);
        private static readonly Color CardLight = new Color32(0xEE, 0xF0, 0xF3, 0xFF);
        private static readonly Color Line = new Color32(0x2A, 0x30, 0x3C, 0xFF);

        private List<Group> _groups;

        private sealed class Group
        {
            public string Title;
            public readonly List<string> Fields = new List<string>();
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            Styles();
            serializedObject.Update();
            DrawBrandHeader();

            MessageType type;
            string hint = Hint(out type);
            if (!string.IsNullOrEmpty(hint))
            {
                GUILayout.Space(2);
                EditorGUILayout.HelpBox(hint, type);
            }
            Extras();
            GUILayout.Space(6);

            if (_groups == null) _groups = BuildGroups(target.GetType(), serializedObject);
            foreach (var group in _groups)
                if (ShowGroup(group.Title)) DrawGroup(group);

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawBrandHeader()
        {
            Rect band = GUILayoutUtility.GetRect(EditorGUIUtility.currentViewWidth, 74);
            band.x -= 18;
            band.width += 22;
            band.y -= 4;
            EditorGUI.DrawRect(band, EzAdminBrand.Panel);
            EditorGUI.DrawRect(new Rect(band.x, band.yMax - 2, band.width, 2), EzAdminBrand.Green);

            var logo = new Rect(band.x + 18, band.y + 14, 44, 44);
            GUI.DrawTexture(logo, EzAdminBrand.Logo(128), ScaleMode.ScaleToFit);
            EditorGUIUtility.AddCursorRect(logo, MouseCursor.Link);
            if (Event.current.type == EventType.MouseDown && logo.Contains(Event.current.mousePosition))
            {
                EzAdminMenu.Show(logo);
                Event.current.Use();
            }

            Color colour;
            string status = Status(out colour);
            Vector2 pillSize = _pill.CalcSize(new GUIContent(status));
            var pill = new Rect(band.xMax - pillSize.x - 30, band.y + 15, pillSize.x + 18, 20);
            DrawPill(pill, status, colour);

            float textWidth = pill.x - (band.x + 74) - 8;
            GUI.Label(new Rect(band.x + 74, band.y + 12, textWidth, 22), Title, _title);
            GUI.Label(new Rect(band.x + 74, band.y + 34, band.width - 74 - 18, 34), Blurb, _blurb);

            Rect row = GUILayoutUtility.GetRect(EditorGUIUtility.currentViewWidth, 18);
            float x = row.xMax;
            HeaderLink(ref x, row.y + 2, "Docs", () =>
            {
                string address = EzAdminUpdater.Address();
                if (string.IsNullOrEmpty(address)) EzAdminSetupWizard.Open();
                else Application.OpenURL(address + "/developers.html");
            });
            HeaderLink(ref x, row.y + 2, "Updates", () => EditorApplication.ExecuteMenuItem("Tools/EzAdmin/Check for Updates"));
            HeaderLink(ref x, row.y + 2, "Setup Wizard", EzAdminSetupWizard.Open);
        }

        private static void HeaderLink(ref float right, float y, string label, Action click)
        {
            Vector2 size = _link.CalcSize(new GUIContent(label));
            var rect = new Rect(right - size.x, y, size.x, 16);
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            if (GUI.Button(rect, label, _link)) click();
            right = rect.x - 12;
        }

        private static void DrawPill(Rect rect, string text, Color colour)
        {
            var fill = colour;
            fill.a = 0.16f;
            EditorGUI.DrawRect(rect, fill);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3, rect.height), colour);
            var style = new GUIStyle(_pill);
            style.normal.textColor = colour;
            GUI.Label(new Rect(rect.x + 3, rect.y, rect.width - 3, rect.height), text, style);
        }

        private static List<Group> BuildGroups(Type type, SerializedObject so)
        {
            var titles = new Dictionary<string, string>();
            for (Type t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var group = field.GetCustomAttribute<EzAdminGroupAttribute>();
                    if (group != null) titles[field.Name] = group.Title;
                }
            }

            var groups = new List<Group>();
            Group current = new Group { Title = "Settings" };
            var it = so.GetIterator();
            bool enter = true;
            while (it.NextVisible(enter))
            {
                enter = false;
                if (it.name == "m_Script") continue;
                string title;
                if (titles.TryGetValue(it.name, out title))
                {
                    if (current.Fields.Count > 0) groups.Add(current);
                    current = new Group { Title = title };
                }
                current.Fields.Add(it.propertyPath);
            }
            if (current.Fields.Count > 0) groups.Add(current);
            return groups;
        }

        private void DrawGroup(Group group)
        {
            string key = "EzAdmin.Fold." + target.GetType().Name + "." + group.Title;
            bool open = SessionState.GetBool(key, OpenByDefault(group.Title));

            var card = EditorGUILayout.BeginVertical();
            EditorGUI.DrawRect(card, EditorGUIUtility.isProSkin ? Card : CardLight);
            EditorGUI.DrawRect(new Rect(card.x, card.y, 3, card.height), open ? EzAdminBrand.Green : Line);

            Rect head = GUILayoutUtility.GetRect(10, 24);
            var arrow = open ? "▾  " : "▸  ";
            if (GUI.Button(new Rect(head.x + 10, head.y + 3, head.width - 12, 20), arrow + group.Title, _section))
            {
                open = !open;
                SessionState.SetBool(key, open);
            }

            if (open)
            {
                GUILayout.Space(2);
                EditorGUI.indentLevel++;
                float labels = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = Mathf.Max(150, EditorGUIUtility.currentViewWidth * 0.42f);
                foreach (var path in group.Fields)
                {
                    var prop = serializedObject.FindProperty(path);
                    if (prop != null && !DrawField(prop)) EditorGUILayout.PropertyField(prop, true);
                }
                EditorGUIUtility.labelWidth = labels;
                EditorGUI.indentLevel--;
                GUILayout.Space(6);
            }
            EditorGUILayout.EndVertical();
            GUILayout.Space(4);
        }

        protected string Text(string field)
        {
            var prop = serializedObject.FindProperty(field);
            return prop != null && prop.propertyType == SerializedPropertyType.String ? prop.stringValue : "";
        }

        protected bool Flag(string field)
        {
            var prop = serializedObject.FindProperty(field);
            return prop != null && prop.propertyType == SerializedPropertyType.Boolean && prop.boolValue;
        }

        protected static string TitleId()
        {
            try { return PlayFab.PlayFabSettings.staticSettings.TitleId ?? ""; }
            catch { return ""; }
        }

        private static void Styles()
        {
            if (_title != null) return;
            _title = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
            _title.normal.textColor = new Color32(0xF5, 0xF7, 0xFA, 0xFF);
            _blurb = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { fontSize = 11 };
            _blurb.normal.textColor = new Color32(0xA3, 0xA9, 0xB7, 0xFF);
            _pill = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 10 };
            _section = new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 };
            _section.normal.textColor = EditorGUIUtility.isProSkin ? new Color32(0xE5, 0xE7, 0xEB, 0xFF) : new Color32(0x1F, 0x29, 0x37, 0xFF);
            _link = new GUIStyle(EditorStyles.miniLabel) { fontSize = 10 };
            _link.normal.textColor = EzAdminBrand.GreenSoft;
            _link.hover.textColor = Color.white;
        }
    }

    [CustomEditor(typeof(EzAdminClient))]
    public sealed class EzAdminClientInspector : EzAdminInspector
    {
        protected override string Title => "EzAdmin";
        protected override string Blurb => "Connects this game to your EzAdmin: linking, items, kicks, mutes and the Staff Panel.";

        protected override string Status(out Color colour)
        {
            if (string.IsNullOrEmpty(EzAdminClient.SiteAddress)) { colour = Amber; return "Not set up"; }
            if (string.IsNullOrEmpty(TitleId())) { colour = Amber; return "No Title ID"; }
            if (!Application.isPlaying) { colour = EzAdminBrand.Green; return "Ready"; }
            var client = (EzAdminClient)target;
            if (client.IsConnected) { colour = EzAdminBrand.Green; return "Connected"; }
            if (client.IsSignedIn) { colour = Amber; return "Connecting"; }
            colour = Grey;
            return "Waiting for sign-in";
        }

        protected override string Hint(out MessageType type)
        {
            type = MessageType.Warning;
            if (string.IsNullOrEmpty(EzAdminClient.SiteAddress))
                return "No EzAdmin address. Download the package again from your EzAdmin.";
            if (string.IsNullOrEmpty(TitleId()))
                return "PlayFab has no Title ID. Search the Project window for PlayFabSharedSettings and type it in.";
            if (Application.isPlaying)
            {
                var client = (EzAdminClient)target;
                if (!client.IsConnected && !string.IsNullOrEmpty(client.ConnectionProblem) && !client.ConnectionProblem.EndsWith("…"))
                {
                    type = MessageType.Error;
                    return client.ConnectionProblem;
                }
            }
            return null;
        }
    }

    [CustomEditor(typeof(EzAdminAuth))]
    public sealed class EzAdminAuthInspector : EzAdminInspector
    {
        protected override string Title => "Sign-in";
        protected override string Blurb => "Signs players in to PlayFab: Meta Quest, Steam, Xbox, PlayStation, or a saved id on phones and PC.";

        protected override string Status(out Color colour)
        {
            if (Application.isPlaying)
            {
                if (PlayFab.PlayFabClientAPI.IsClientLoggedIn()) { colour = EzAdminBrand.Green; return "Signed in: " + EzAdminAuth.SignedInWith; }
                if (!string.IsNullOrEmpty(EzAdminAuth.LastError)) { colour = Red; return "Failed"; }
                colour = Amber;
                return "Signing in";
            }
            colour = EzAdminBrand.Green;
            return EzAdminSetupWizard.MetaSdkOn() ? "Meta Quest ready" : "Ready";
        }

        protected override string Hint(out MessageType type)
        {
            if (Application.isPlaying && !string.IsNullOrEmpty(EzAdminAuth.LastError))
            {
                type = MessageType.Error;
                return EzAdminAuth.LastError;
            }
            type = MessageType.Info;
            if (EzAdminSetupWizard.MetaSdkFound() && !EzAdminSetupWizard.MetaSdkOn())
                return "The Meta Platform SDK is in this project but Meta sign-in is off. Turn it on in the Setup Wizard.";
            return null;
        }
    }

    [CustomEditor(typeof(EzAdminLinkScreen))]
    public sealed class EzAdminLinkScreenInspector : EzAdminInspector
    {
        protected override string Title => "Link Discord button";
        protected override string Blurb => "Opens the EzAdmin website so players link Discord. A button on screen, or a board in VR.";

        protected override string Status(out Color colour)
        {
            if (Application.isPlaying && EzAdminLink.IsLinked) { colour = EzAdminBrand.Green; return "Linked"; }
            if (FindObjectOfType<EzAdminClient>() == null) { colour = Amber; return "No EzAdmin in scene"; }
            colour = EzAdminBrand.Green;
            return "Ready";
        }
    }

    [CustomEditor(typeof(EzAdminAntiCheat))]
    public sealed class EzAdminAntiCheatInspector : EzAdminInspector
    {
        protected override string Title => "Anti-cheat";
        protected override string Blurb => "Mod loaders, injected code, debuggers, memory editing, rooted devices " +
                                           "and modified copies, reported to your Discord.";

        protected override string Status(out Color colour)
        {
            if (FindObjectOfType<EzAdminClient>() == null) { colour = Amber; return "No EzAdmin in scene"; }
            colour = EzAdminBrand.Green;
            return Application.isPlaying ? "Watching (not in the Editor)" : "Ready";
        }

        protected override string Hint(out MessageType type)
        {
            type = MessageType.Info;
            return "Nothing is reported from the Editor. Switch on Anti-cheat for Unity in Labs on the dashboard, and " +
                   "automatic kicks and bans there too. Keep important numbers in EzSecureInt / EzSecureFloat.";
        }
    }

    [CustomEditor(typeof(EzAdminItemUnlock))]
    public sealed class EzAdminItemUnlockInspector : EzAdminInspector
    {
        protected override string Title => "Item unlock";
        protected override string Blurb => "Shows Purchase: item before they own it and Owned: item after, and turns objects on or off. Type the item id or name.";
    }

    [CustomEditor(typeof(EzAdminProfileView))]
    public sealed class EzAdminProfileViewInspector : EzAdminInspector
    {
        protected override string Title => "Discord profile";
        protected override string Blurb => "Shows a player's Discord name, id and picture, for leaderboards. Call Show(playFabId).";
    }

    [CustomEditor(typeof(EzAdminLinkPanel))]
    public sealed class EzAdminLinkPanelInspector : EzAdminInspector
    {
        protected override string Title => "Link code panel";
        protected override string Blurb => "Typing a link code in your own UI. Most games use the Link Discord button instead.";
    }

    [CustomEditor(typeof(EzAdminTouchButton))]
    public sealed class EzAdminTouchButtonInspector : EzAdminInspector
    {
        protected override string Title => "Touch button";
        protected override string Blurb => "A button players press with a finger or a click, in VR or flat.";
    }

    [CustomEditor(typeof(EzAdminKeyboardInput))]
    public sealed class EzAdminKeyboardInputInspector : EzAdminInspector
    {
        protected override string Title => "Keyboard input";
        protected override string Blurb => "Sends typed keys to a link code panel: the Quest keyboard, a keypad, or your own.";
    }

#if EZADMIN_DISCORD_SDK
    [CustomEditor(typeof(EzAdminDiscord))]
    public sealed class EzAdminDiscordInspector : EzAdminInspector
    {
        protected override string Title => "Discord";
        protected override string Blurb => "Discord sign-in for your own UI.";
    }
#endif

    [CustomEditor(typeof(EzAdminAutoLogin))]
    public sealed class EzAdminAutoLoginInspector : EzAdminInspector
    {
        protected override string Title => "Auto login (old)";
        protected override string Blurb => "A simple device login. Use the Sign-in component (EzAdminAuth) instead: it does every platform.";

        protected override string Status(out Color colour)
        {
            colour = Grey;
            return "Replaced";
        }
    }

    [InitializeOnLoad]
    internal static class EzAdminScriptIcons
    {
        static EzAdminScriptIcons()
        {
            EditorApplication.delayCall += Apply;
        }

        [MenuItem("Tools/EzAdmin/Refresh Script Icons", priority = 200)]
        private static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            var icon = IconAsset();
            if (icon == null) return;

            foreach (var guid in AssetDatabase.FindAssets("t:MonoScript EzAdmin"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Replace('\\', '/').Contains("/EzAdmin/Runtime/")) continue;
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                var type = script != null ? script.GetClass() : null;
                if (type == null || !typeof(MonoBehaviour).IsAssignableFrom(type)) continue;
                if (EditorGUIUtility.GetIconForObject(script) == icon) continue;
                EditorGUIUtility.SetIconForObject(script, icon);
            }
        }

        private static Texture2D IconAsset()
        {
            var self = AssetDatabase.FindAssets("EzAdminInspectors t:MonoScript");
            if (self.Length == 0) return null;
            string folder = Path.GetDirectoryName(AssetDatabase.GUIDToAssetPath(self[0])).Replace('\\', '/');
            string path = folder + "/EzAdmin Icon.png";

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (icon != null) return icon;

            File.WriteAllBytes(path, EzAdminBrand.Logo(128).EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.GUI;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }

    public static class EzAdminMenu
    {
        private static string Site => EzAdmin.Client.EzAdminClient.SiteAddress;

        public static void Show(Rect at)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Setup Wizard"), false, OpenWizard);
            menu.AddItem(new GUIContent("Dashboard"), false, Dashboard);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Setup guide"), false, Guide);
            menu.AddItem(new GUIContent("Troubleshooting"), false, Troubleshooting);
            menu.AddItem(new GUIContent("Support"), false, Support);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Check for updates"), false, Updates);
            menu.DropDown(at);
        }

        [MenuItem("EzAdmin/Setup Wizard", false, 0)]
        private static void OpenWizard() => EditorApplication.ExecuteMenuItem("Tools/EzAdmin/Setup Wizard");

        [MenuItem("EzAdmin/Dashboard", false, 20)]
        private static void Dashboard() => Application.OpenURL(Site + "/dashboard");

        [MenuItem("EzAdmin/Setup guide", false, 40)]
        private static void Guide() => Application.OpenURL(Site + "/setup-unity.html");

        [MenuItem("EzAdmin/Troubleshooting", false, 41)]
        private static void Troubleshooting() => Application.OpenURL(Site + "/troubleshooting.html");

        [MenuItem("EzAdmin/Support", false, 42)]
        private static void Support() => Application.OpenURL(Site + "/support.html");

        [MenuItem("EzAdmin/Check for updates", false, 60)]
        private static void Updates() => EditorApplication.ExecuteMenuItem("Tools/EzAdmin/Check for Updates");
    }
}

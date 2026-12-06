// Redux addition: puts the EzAdmin SDK (Assets/EzAdmin, https://ezadmin.online) into the game at runtime,
// so no scene has to be edited: one "EzAdmin" object that lives across scenes, with
//   - EzAdminClient: connects to EzAdmin as the player GillaCloud signed in to PlayFab, so EzAdmin's
//     dashboard and Discord bot can see players, rooms and anti-cheat reports, and kick, mute and freeze;
//   - EzAdminAntiCheat: mod loaders, injected code, debuggers, memory editing, hooking tools (Frida,
//     Xposed, LSPosed), rooted devices and Time.timeScale speed hacks, reported to EzAdmin (your Discord).
//     As the SDK ships it, it also closes the game two seconds after it finds an injection tool.
// What's set here, differently from the SDK's own defaults (the fields are private, so by reflection, before
// the components wake up):
//   - EzAdminClient "Sign In If Needed" OFF: GillaCloud signs players in itself (CustomId "meta-<id>" or
//     "device-<id>"); the SDK's own sign-in would use a different id and make players a second account.
//   - EzAdminAntiCheat "Time Scale" ON: this game never changes Time.timeScale, so any change is a speed hack.
// Nothing reaches EzAdmin until this game's PlayFab title is added to an EzAdmin account (on ezadmin.online)
// and it's switched on there; until then the client only logs warnings.
// Turn it all off with Enabled = false (before the first scene loads) or the GILLA_NO_EZADMIN define.
using System.Reflection;
using EzAdmin.Client;
using UnityEngine;

public static class GillaEzAdmin
{
    public static bool Enabled = true;

    private static GameObject made;
    private static float roomCheckAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        made = null;
        roomCheckAt = 0f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
#if GILLA_NO_EZADMIN
        return;
#else
        if (!Enabled || made != null || EzAdminClient.Instance != null)
        {
            return;     // off, already made, or someone placed EzAdmin in a scene themselves
        }
        GameObject go = new GameObject("EzAdmin");
        go.SetActive(false);    // so the settings below are in before Awake and Start
        Object.DontDestroyOnLoad(go);
        EzAdminClient client = go.AddComponent<EzAdminClient>();
        Set(client, "_signInIfNeeded", false);
        EzAdminAntiCheat guard = go.AddComponent<EzAdminAntiCheat>();
        Set(guard, "_timeScale", true);
        go.AddComponent<Room>();
        go.SetActive(true);
        made = go;
#endif
    }

    // A private serialized field of the SDK's, by name; a warning (not an error) if an update renamed it.
    private static void Set(object target, string field, object value)
    {
        FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null || f.FieldType != value.GetType())
        {
            Debug.LogWarning("[GillaEzAdmin] " + target.GetType().Name + " has no " + field + " (an EzAdmin update?): left as the SDK sets it");
            return;
        }
        f.SetValue(target, value);
    }

    // What EzAdmin shows as the player's room: the lobby and its code, kept up to date.
    public static string RoomOf(string kindLabel, string roomLabel, bool inRoom)
    {
        if (!inRoom || string.IsNullOrEmpty(roomLabel))
        {
            return "";
        }
        return string.IsNullOrEmpty(kindLabel) ? roomLabel : kindLabel + " " + roomLabel;
    }

    private class Room : MonoBehaviour
    {
        private string told;

        private void Update()
        {
            if (Time.unscaledTime < roomCheckAt)
            {
                return;
            }
            roomCheckAt = Time.unscaledTime + 2f;
            EzAdminClient client = EzAdminClient.Instance;
            NetworkBootstrap boot = NetworkBootstrap.Instance;
            if (client == null)
            {
                return;
            }
            bool inRoom = boot != null && boot.Runner != null && boot.Runner.IsRunning && !boot.Joining;
            string room = RoomOf(boot != null ? boot.KindLabel : "", boot != null ? boot.RoomLabel : "", inRoom);
            if (room != told)
            {
                told = room;
                client.SetRoom(room);
            }
        }
    }
}

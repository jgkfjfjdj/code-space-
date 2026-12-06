// Friends and parties. Add the players you meet (the computer's FRIENDS page lists who's in your
// room), see which room each friend is in and join them, or FOLLOW a friend: you then go wherever
// they go, as a party, until you stop following or join somewhere else yourself.
//
// The server side is in CloudScript/gilla-cloudscript.js (SetWhere, GetFriends, AddFriend,
// RemoveFriend). Your game tells the server which room you're in when it changes (and every two
// minutes, so friends can tell you're still there); a private room's code is only shown to
// friends who've added each other. Sets itself up on NetworkBootstrap's object.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using PlayFab;
using PlayFab.ClientModels;

[DisallowMultipleComponent]
public class GillaFriends : MonoBehaviour
{
    [Serializable]
    public class Friend
    {
        public string id;
        public string name;
        public string room;     // "" when not in a room, offline, or in a private room you can't see
        public int kind;        // NetworkBootstrap.Lobby
        public bool pub;
        public bool hidden;     // in a private room only mutual friends can see
        public bool online;     // said where they were in the last few minutes
        public bool mutual;
        public int ago;         // minutes since they said (-1: never)
    }

    [Serializable]
    private class Reply
    {
        public string refused;
        public Friend[] friends;
    }

    private const float SayWhereEvery = 120f;   // the server counts you there for 5 minutes
    private const float LookEvery = 15f;        // while the FRIENDS page is open, or following
    private const float FollowWait = 30f;       // after following someone into a room, before trying again
    private const string FollowKey = "Gilla.Follow";

    public static readonly List<Friend> List = new List<Friend>();
    public static int Version { get; private set; }
    public static string Status { get; private set; } = "";
    public static string Following { get; private set; } = "";
    public static bool Watching;                // the computer's FRIENDS page is open

    private static bool hooked;
    private static GillaFriends here;
    private string saidWhere;
    private float nextSay;
    private float nextLook;
    private float followQuietUntil;
    private bool looking;

    // ---- Setting itself up ----

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        SceneManager.sceneLoaded -= Loaded;
        hooked = false;
        here = null;
        List.Clear();
        Version = 0;
        Status = "";
        Following = "";
        Watching = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!hooked)
        {
            SceneManager.sceneLoaded += Loaded;
            hooked = true;
        }
        Following = PlayerPrefs.GetString(FollowKey, "");
        Attach();
    }

    private static void Loaded(Scene scene, LoadSceneMode mode)
    {
        Attach();
    }

    private static void Attach()
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (boot == null || boot.GetComponent<GillaFriends>() != null)
        {
            return;
        }
        boot.gameObject.AddComponent<GillaFriends>();
    }

    private void Awake()
    {
        here = this;
    }

    private void OnDestroy()
    {
        if (here == this) here = null;
    }

    // ---- Every frame ----

    private void Update()
    {
        if (!GillaCloud.SignedIn)
        {
            return;
        }
        SayWhere();
        if ((Watching || Following.Length > 0) && Time.unscaledTime >= nextLook && !looking)
        {
            Refresh();
        }
    }

    // Where you are, to the server: when it changes, and now and then.
    private void SayWhere()
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (boot == null || boot.Joining)
        {
            return;
        }
        bool inRoom = boot.Runner != null && boot.Runner.IsRunning;
        string room = inRoom ? boot.RoomLabel : "";
        int kind = (int)boot.Kind;
        bool pub = inRoom && boot.IsPublicRoom;
        string where = room + "|" + kind + "|" + pub;
        if (where == saidWhere && Time.unscaledTime < nextSay)
        {
            return;
        }
        saidWhere = where;
        nextSay = Time.unscaledTime + SayWhereEvery;
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["room"] = room;
        args["kind"] = kind;
        args["pub"] = pub;
        Call("SetWhere", args, null);
    }

    // ---- Asking the server ----

    public static void Refresh()
    {
        if (here == null || !GillaCloud.SignedIn)
        {
            Status = "SIGN IN TO SEE FRIENDS";
            Version++;
            return;
        }
        here.looking = true;
        here.nextLook = Time.unscaledTime + LookEvery;
        if (List.Count == 0) Status = "LOOKING...";
        Call("GetFriends", new Dictionary<string, object>(), reply =>
        {
            if (here != null) here.looking = false;
            if (reply == null)
            {
                Status = "COULDN'T REACH THE SERVER";
                Version++;
                return;
            }
            List.Clear();
            if (reply.friends != null) List.AddRange(reply.friends);
            List.Sort(Order);
            Status = List.Count == 0 ? "NO FRIENDS YET: ADD SOMEONE" : "";
            Version++;
            if (here != null) here.Follow();
        });
    }

    // Online first, then by name.
    private static int Order(Friend a, Friend b)
    {
        int ra = a.room.Length > 0 ? 0 : (a.online ? 1 : 2);
        int rb = b.room.Length > 0 ? 0 : (b.online ? 1 : 2);
        if (ra != rb) return ra - rb;
        return string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
    }

    public static void Add(NetworkApe ape)
    {
        if (ape == null || string.IsNullOrEmpty(ape.AccountId))
        {
            return;
        }
        string name = ape.PlayerName;
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["id"] = ape.AccountId;
        Status = "ADDING " + Upper(name) + "...";
        Version++;
        Call("AddFriend", args, reply =>
        {
            if (reply == null)
            {
                Status = "COULDN'T REACH THE SERVER";
            }
            else if (!string.IsNullOrEmpty(reply.refused))
            {
                Status = reply.refused.ToUpperInvariant();
            }
            else
            {
                Status = "ADDED " + Upper(name) + "!";
                GillaToast.Show(0, "FRIENDS", "ADDED " + Upper(name), false);
            }
            Version++;
            Refresh();
        });
    }

    public static void Remove(Friend friend)
    {
        if (friend == null)
        {
            return;
        }
        if (Following == friend.id)
        {
            SetFollowing("");
        }
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["id"] = friend.id;
        Call("RemoveFriend", args, reply =>
        {
            Status = reply != null && string.IsNullOrEmpty(reply.refused) ? "REMOVED " + Upper(friend.name) : "COULDN'T REMOVE THEM";
            Version++;
            Refresh();
        });
    }

    public static bool IsFriend(string id)
    {
        for (int i = 0; i < List.Count; i++)
        {
            if (string.Equals(List[i].id, id, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // ---- Joining and following ----

    // Off to a friend's room (in their lobby). False if there's no room of theirs to join.
    public static bool Join(Friend friend)
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (friend == null || boot == null || friend.room.Length == 0)
        {
            return false;
        }
        if (InSameRoom(friend))
        {
            return true;
        }
        boot.JoinLobby((NetworkBootstrap.Lobby)friend.kind, friend.room);
        Status = "JOINING " + Upper(friend.name) + "...";
        Version++;
        return true;
    }

    // Follow a friend (as a party) or, with their own id again, stop.
    public static void ToggleFollow(Friend friend)
    {
        if (friend == null)
        {
            return;
        }
        if (Following == friend.id)
        {
            SetFollowing("");
            Status = "STOPPED FOLLOWING " + Upper(friend.name);
        }
        else
        {
            SetFollowing(friend.id);
            Status = "FOLLOWING " + Upper(friend.name);
            if (here != null) here.followQuietUntil = 0f;
            if (here != null) here.Follow();
        }
        Version++;
    }

    private static void SetFollowing(string id)
    {
        Following = id ?? "";
        PlayerPrefs.SetString(FollowKey, Following);
        PlayerPrefs.Save();
    }

    // Following someone who's in another room: go there.
    private void Follow()
    {
        if (Following.Length == 0 || Time.unscaledTime < followQuietUntil)
        {
            return;
        }
        Friend leader = null;
        for (int i = 0; i < List.Count; i++)
        {
            if (List[i].id == Following) leader = List[i];
        }
        if (leader == null)
        {
            SetFollowing("");     // not a friend any more
            return;
        }
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        if (leader.room.Length == 0 || boot == null || boot.Joining || InSameRoom(leader))
        {
            return;
        }
        followQuietUntil = Time.unscaledTime + FollowWait;
        GillaToast.Show(0, "PARTY", "FOLLOWING " + Upper(leader.name), false);
        Join(leader);
    }

    private static bool InSameRoom(Friend friend)
    {
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        return boot != null && boot.Runner != null && boot.Runner.IsRunning
            && (int)boot.Kind == friend.kind && string.Equals(boot.RoomLabel, friend.room, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Helpers ----

    public static string KindLabel(int kind)
    {
        return NetworkBootstrap.LabelOf((NetworkBootstrap.Lobby)kind);
    }

    private static string Upper(string s)
    {
        return string.IsNullOrEmpty(s) ? "SOMEONE" : s.ToUpperInvariant();
    }

    private static void Call(string function, Dictionary<string, object> args, Action<Reply> done)
    {
        if (!PlayFabSettings.staticPlayer.IsClientLoggedIn())
        {
            if (done != null) done(null);
            return;
        }
        ExecuteCloudScriptRequest request = new ExecuteCloudScriptRequest();
        request.FunctionName = function;
        request.FunctionParameter = args;
        PlayFabClientAPI.ExecuteCloudScript(request,
            result =>
            {
                if (done == null) return;
                if (result.Error != null)
                {
                    Debug.LogWarning("[GillaFriends] " + function + ": " + result.Error.Error + " " + result.Error.Message
                        + (result.Error.Error == "CloudScriptNotFound" ? " (upload CloudScript/gilla-cloudscript.js to PlayFab)" : ""));
                    done(null);
                    return;
                }
                ISerializerPlugin serializer = PluginManager.GetPlugin<ISerializerPlugin>(PluginContract.PlayFab_Serializer, "");
                done(JsonUtility.FromJson<Reply>(serializer.SerializeObject(result.FunctionResult)));
            },
            error =>
            {
                Debug.LogWarning("[GillaFriends] " + function + ": " + error.GenerateErrorReport());
                if (done != null) done(null);
            },
            null, null);
    }
}

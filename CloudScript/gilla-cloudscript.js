// Gilla CloudScript (PlayFab legacy CloudScript, "Automation > Revisions (Legacy)").
//
// The game's GillaCloud.cs calls these handlers with ExecuteCloudScript and reads every answer
// as a GillaCloud.Reply:
//   { ticket, player, refused, coins, bolts, xp, day, dailyGiven, nextDaily, owned[], claimed[], banned }
// "day" must never be 0: the game ignores an answer without it (GillaCloud.Adopt).
//
// Handlers (the client's names, exactly):
//   GetState, Sync, Ping                - your account (and today's daily coins)
//   Earn {amount}                       - bolts from the recycler
//   Buy {names[]}                       - cosmetics for coins
//   BuyBundle {bundle}                  - a coin bundle (no coin bundles exist today; both are add-ons)
//   SpendBolts {item}                   - the bolt shop (Dynamite, BearTrap, Egg)
//   BuyAddon {sku}                      - a former real-money add-on, for coins
//   RedeemPurchases {skus?}             - Meta store purchases: not checked here (see RedeemPurchases)
//   ClaimQuest {day, quest}             - a daily quest's XP and coins
//   OwnerGive {coins, bolts, xp}        - an owner's gift to themselves (owners only)
//   Admin {action, target, ...}         - info, give, ban, unban, role (owners only)
//
// Where things are kept:
//   Player internal data "Gilla"  - the account: coins, bolts, xp, owned, quests, daily (players can't edit it)
//   Player internal data "Seen"   - the last Ping: name, room, time (for an "online now" list)
//   Player read-only data "Shown" - "v1:" + what you own, Public, so other players' games can
//                                   check the cosmetics you wear (GillaOwned.cs reads it)
//   Title internal data "GillaOwners" - comma-separated PlayFab IDs that are always owners
//
// Written to match the game at stripesvr/Gilla-Open-Source (prices from CosmeticCatalog.asset,
// GillaPurchases.CoinPrice, GillaBoltShop.Catalog and GillaQuests.Pool). Keep the tables in step
// with the game when those change.

// ---------------------------------------------------------------- tables

var STARTING_COINS = 500;            // Coins.Starting
var DAILY_COINS = 100;               // CosmeticCatalog.Bundle.dailyCoins: "in place of the usual 100"
var QUEST_COINS = 50;                // GillaQuests.CoinsEach
var QUESTS_PER_DAY = 3;              // GillaQuests.Count
var MOST_BOLTS_A_DAY = 20000;        // a cap on Earn, against a hacked client; raise it if players hit it
var DAY_ZERO = Date.UTC(2026, 0, 1); // GillaQuests.Day counts days from here (UTC)

// Cosmetics for coins: name -> price. Retired ones (not for sale) are left out, as are ones that
// only come with something else (VIPTie: worn with VIPSuit; VIPEyes: comes with VIPSuit).
var COSMETIC_PRICES = {
    PropellerCap: 750, PartyHat: 500, TopHat: 750, Crown: 1000, CowboyHat: 750, BaseballCap: 500,
    VikingHelmet: 750, ChefHat: 500, Beanie: 500, Shades: 500, BunnyEars: 750, WizardHat: 1000,
    BowTie: 500, Necktie: 500, GoldChain: 1000, Scarf: 750, Bandana: 500, Backpack: 750,
    AngelWings: 1000, BatWings: 1000, Cape: 1000, Jetpack: 1000, TurtleShell: 750,
    BoxingGloves: 1000, FoamFinger: 750, SpikedBracelet: 750, Sweatband: 500, GoldBangles: 750,
    TinyPupils: 500, BigPupils: 500, BlueEyes: 500, GreenEyes: 500, GoldEyes: 750, RedEyes: 750,
    BigBlueEyes: 750, PugEyes: 750, OGBadge: 1000, OGGlasses: 1000, OGPuppets: 1000,
    VIPSuit: 1000, VIPFedora: 1000, VIPCuffs: 750, OGMonkey: 1000, CoconutHat: 750,
    Pacifier: 500, HardHat: 750, DerpEyes: 500
};

// Bundles (CosmeticCatalog.bundles). Both are add-ons today, bought with BuyAddon.
var BUNDLES = {
    OGPack: { items: ["OGBadge", "OGGlasses", "OGMonkey"], price: 0, coins: 2500, realMoney: true,
              sku: "gilla_bundle_og", tag: "", xpBoost: false, dailyCoins: 0 },
    VIP:    { items: ["VIPSuit", "VIPFedora", "VIPEyes"], price: 0, coins: 5000, realMoney: true,
              sku: "gilla_bundle_vip", tag: "VipTag", xpBoost: true, dailyCoins: 150 }
};

// Add-ons for coins (GillaPurchases.CoinPrice) and what each one gives.
var ADDONS = {
    gilla_size_menu:  { price: 2500,  gives: ["SizeMenu"] },
    gilla_punch_menu: { price: 2500,  gives: ["PunchMenu"] },
    gilla_op_menu:    { price: 5000,  gives: ["OPMenu"] },
    gilla_bundle_og:  { price: 5000,  bundle: "OGPack" },
    gilla_bundle_vip: { price: 10000, bundle: "VIP" }
};

// The bolt shop (GillaBoltShop.Catalog): item -> bolts.
var BOLT_SHOP = { Dynamite: 50, BearTrap: 35, Egg: 5 };

// Daily quests (GillaQuests.Pool, by index): the XP each pays. 12: DO 10 BACKFLIPS, 13: SEND 5 EMOTES,
// 14: HIT SOMEONE WITH AN EGG, 15: LIGHT 3 DYNAMITE, 16: BUY FROM THE BOLT SHOP, 17: GIVE 3 HIGH FIVES.
var QUEST_XP = [200, 150, 300, 200, 125, 125, 150, 125, 175, 200, 100, 100, 150, 100, 125, 150, 125, 100];

// Admin roles (ModMenu.Admin.cs) -> the marker in "owned" the game looks for (ModMenuAccess.Adopt).
var ROLES = { owner: "ModMenu", op: "OPMenu", size: "SizeMenu", punch: "PunchMenu" };
var OWNER_MARKER = "ModMenu";

// ---------------------------------------------------------------- handlers

handlers.GetState = function (args, context) {
    return answer(currentPlayerId, true, null);
};

handlers.Sync = function (args, context) {
    return answer(currentPlayerId, true, null);
};

handlers.Ping = function (args, context) {
    var name = clip(args && args.name, 32);
    var room = clip(args && args.room, 32);
    server.UpdateUserInternalData({
        PlayFabId: currentPlayerId,
        Data: { Seen: JSON.stringify({ at: Date.now(), name: name, room: room }) }
    });
    return answer(currentPlayerId, true, null);
};

handlers.Earn = function (args, context) {
    var acc = load(currentPlayerId);
    var amount = whole(args && args.amount);
    if (amount < 1) return reply(acc, "nothing to earn");
    var today = dayNow();
    if (acc.earnedDay !== today) { acc.earnedDay = today; acc.earnedToday = 0; }
    var room = Math.max(MOST_BOLTS_A_DAY - acc.earnedToday, 0);
    var given = Math.min(amount, room);
    acc.bolts += given;
    acc.earnedToday += given;
    save(currentPlayerId, acc);
    return reply(acc, given < amount ? "that's the most bolts for today" : null);
};

handlers.Buy = function (args, context) {
    var acc = load(currentPlayerId);
    var names = (args && args.names) || [];
    var wanted = [];
    var total = 0;
    for (var i = 0; i < names.length; i++) {
        var name = String(names[i]);
        if (!COSMETIC_PRICES.hasOwnProperty(name)) return reply(acc, name + " isn't for sale");
        if (owns(acc, name) || wanted.indexOf(name) >= 0) continue;
        wanted.push(name);
        total += COSMETIC_PRICES[name];
    }
    if (wanted.length === 0) return reply(acc, null);
    if (acc.coins < total) return reply(acc, "not enough coins");
    acc.coins -= total;
    give(acc, wanted);
    save(currentPlayerId, acc);
    return reply(acc, null);
};

handlers.BuyBundle = function (args, context) {
    var acc = load(currentPlayerId);
    var b = BUNDLES[args && args.bundle];
    if (!b) return reply(acc, "no such bundle");
    if (b.realMoney) return reply(acc, "that bundle is an add-on: BuyAddon");
    var price = bundlePrice(acc, b);
    if (price < 1) return reply(acc, null);
    if (acc.coins < price) return reply(acc, "not enough coins");
    acc.coins -= price;
    give(acc, b.items);
    save(currentPlayerId, acc);
    return reply(acc, null);
};

handlers.SpendBolts = function (args, context) {
    var acc = load(currentPlayerId);
    var item = String(args && args.item);
    if (!BOLT_SHOP.hasOwnProperty(item)) return reply(acc, item + " isn't in the bolt shop");
    var price = BOLT_SHOP[item];
    if (acc.bolts < price) return reply(acc, "not enough bolts");
    acc.bolts -= price;
    save(currentPlayerId, acc);
    return reply(acc, null);
};

handlers.BuyAddon = function (args, context) {
    var acc = load(currentPlayerId);
    var sku = String(args && args.sku);
    var addon = ADDONS[sku];
    if (!addon) return reply(acc, "no such add-on");
    if (owns(acc, sku)) return reply(acc, "you already have it");
    if (acc.coins < addon.price) return reply(acc, "not enough coins");
    acc.coins -= addon.price;
    grantAddon(acc, sku);
    save(currentPlayerId, acc);
    return reply(acc, null);
};

// The Meta store's purchases. Checking them needs your Meta app's ID and secret and a call to
// Meta's server API, which this script doesn't make: a purchase can't be proven here, so it is
// refused (the game drops the request and shows your account as it is). Without Meta's store
// (PC, the editor, Redux builds) the game buys add-ons with coins through BuyAddon instead.
handlers.RedeemPurchases = function (args, context) {
    return answer(currentPlayerId, true, "store purchases aren't checked on this server");
};

handlers.ClaimQuest = function (args, context) {
    var acc = load(currentPlayerId);
    var day = whole(args && args.day);
    var quest = whole(args && args.quest);
    var today = dayNow();
    if (day !== today) return reply(acc, "that quest was for another day");
    if (quest < 0 || quest >= QUEST_XP.length) return reply(acc, "no such quest");
    if (acc.questDay !== today) { acc.questDay = today; acc.claimed = []; }
    if (acc.claimed.indexOf(quest) >= 0) return reply(acc, "already claimed");
    if (acc.claimed.length >= QUESTS_PER_DAY) return reply(acc, "all of today's quests are claimed");
    acc.claimed.push(quest);
    acc.xp += boosted(acc, QUEST_XP[quest]);
    acc.coins += QUEST_COINS;
    save(currentPlayerId, acc);
    return reply(acc, null);
};

handlers.OwnerGive = function (args, context) {
    var acc = load(currentPlayerId);
    if (!isOwner(currentPlayerId, acc)) return reply(acc, "owners only");
    acc.coins = Math.max(acc.coins + whole(args && args.coins), 0);
    acc.bolts = Math.max(acc.bolts + whole(args && args.bolts), 0);
    var xp = whole(args && args.xp);
    if (xp > 0) acc.xp += boosted(acc, xp);
    save(currentPlayerId, acc);
    return reply(acc, null);
};

// The owner menu's admin pages. Every answer is the TARGET's account, as the menu shows it.
handlers.Admin = function (args, context) {
    var mine = load(currentPlayerId);
    if (!isOwner(currentPlayerId, mine)) {
        var no = reply(mine, "owners only");
        return no;
    }
    var target = String(args && args.target || "");
    if (!/^[0-9A-F]{8,20}$/i.test(target)) return reply(mine, "no such player");
    var action = String(args && args.action || "");
    var acc;
    try {
        acc = load(target);
    } catch (e) {
        return reply(mine, "no such player");
    }

    if (action === "give") {
        if (args.coins !== undefined) acc.coins = Math.max(acc.coins + whole(args.coins), 0);
        if (args.bolts !== undefined) acc.bolts = Math.max(acc.bolts + whole(args.bolts), 0);
        if (args.xp !== undefined) acc.xp = Math.max(acc.xp + whole(args.xp), 0);
        save(target, acc);
    } else if (action === "ban") {
        if (target === currentPlayerId) return adminReply(target, acc, "you can't ban yourself");
        var hours = whole(args.hours);
        var ban = { PlayFabId: target, Reason: clip(args.reason, 140) || "Banned by an owner" };
        if (hours > 0) ban.DurationInHours = hours;
        server.BanUsers({ Bans: [ban] });
        log.info("ban " + target + " for " + (hours > 0 ? hours + " h" : "good") + " by " + currentPlayerId);
    } else if (action === "unban") {
        server.RevokeAllBansForUser({ PlayFabId: target });
        log.info("unban " + target + " by " + currentPlayerId);
    } else if (action === "role") {
        var marker = ROLES[args.role];
        if (!marker) return adminReply(target, acc, "no such role");
        if (args.on) {
            give(acc, [marker]);
        } else {
            if (marker === OWNER_MARKER && listedOwner(target)) {
                return adminReply(target, acc, "listed in GillaOwners: take them out there");
            }
            acc.owned = acc.owned.filter(function (n) { return n !== marker; });
        }
        save(target, acc);
    } else if (action !== "info") {
        return adminReply(target, acc, "no such action");
    }
    return adminReply(target, acc, null);
};

// ---------------------------------------------------------------- the account

function blank() {
    return {
        coins: STARTING_COINS, bolts: 0, xp: 0, owned: [],
        dailyDay: -1, questDay: -1, claimed: [], earnedDay: -1, earnedToday: 0, shown: null
    };
}

function load(playFabId) {
    var got = server.GetUserInternalData({ PlayFabId: playFabId, Keys: ["Gilla"] });
    var acc = blank();
    var rec = got && got.Data && got.Data.Gilla;
    if (rec && rec.Value) {
        var saved = JSON.parse(rec.Value);
        for (var k in saved) if (saved.hasOwnProperty(k)) acc[k] = saved[k];
    } else {
        acc.isNew = true;
    }
    return acc;
}

function save(playFabId, acc) {
    var keep = {};
    for (var k in acc) if (acc.hasOwnProperty(k) && k !== "isNew" && k !== "dailyGiven") keep[k] = acc[k];
    var shown = "v1:" + acc.owned.join(",");
    if (shown !== acc.shown) {
        // Public, so other players' games can read what you may wear (GillaOwned.cs).
        server.UpdateUserReadOnlyData({ PlayFabId: playFabId, Data: { Shown: shown }, Permission: "Public" });
        keep.shown = shown;
        acc.shown = shown;
    }
    server.UpdateUserInternalData({ PlayFabId: playFabId, Data: { Gilla: JSON.stringify(keep) } });
    acc.isNew = false;
}

// Loads your account, gives today's daily coins if they're due, saves if anything changed.
function answer(playFabId, daily, refused) {
    var acc = load(playFabId);
    var changed = acc.isNew || acc.shown === null;
    if (isOwner(playFabId, acc) && !owns(acc, OWNER_MARKER)) {
        give(acc, [OWNER_MARKER, "OwnerTag"]);
        changed = true;
    }
    if (daily && acc.dailyDay !== dayNow()) {
        acc.dailyDay = dayNow();
        acc.dailyGiven = dailyCoins(acc);
        acc.coins += acc.dailyGiven;
        changed = true;
    }
    if (changed) save(playFabId, acc);
    return reply(acc, refused);
}

function reply(acc, refused) {
    var today = dayNow();
    return {
        ticket: "",
        player: currentPlayerId,
        refused: refused || "",
        coins: acc.coins,
        bolts: acc.bolts,
        xp: acc.xp,
        day: today,
        dailyGiven: acc.dailyGiven || 0,
        nextDaily: Math.floor((DAY_ZERO + (today + 1) * 86400000) / 1000),
        owned: acc.owned.slice(),
        claimed: acc.questDay === today ? acc.claimed.slice() : [],
        banned: false
    };
}

function adminReply(target, acc, refused) {
    var r = reply(acc, refused);
    r.player = target;
    r.claimed = [];
    var bans = server.GetUserBans({ PlayFabId: target });
    var list = (bans && bans.BanData) || [];
    for (var i = 0; i < list.length; i++) {
        if (list[i].Active) r.banned = true;
    }
    return r;
}

// ---------------------------------------------------------------- rules

function dayNow() {
    return Math.floor((Date.now() - DAY_ZERO) / 86400000);
}

function owns(acc, name) {
    return acc.owned.indexOf(name) >= 0;
}

function give(acc, names) {
    for (var i = 0; i < names.length; i++) {
        if (names[i] && !owns(acc, names[i])) acc.owned.push(names[i]);
    }
}

function grantAddon(acc, sku) {
    var addon = ADDONS[sku];
    give(acc, [sku]);
    if (addon.gives) give(acc, addon.gives);
    if (addon.bundle) {
        var b = BUNDLES[addon.bundle];
        give(acc, b.items);
        if (b.tag) give(acc, [b.tag]);
        acc.coins += b.coins;
    }
}

// A bundle costs its price in proportion to the part you don't own yet (Coins.PriceOf).
function bundlePrice(acc, b) {
    var total = 0, left = 0;
    for (var i = 0; i < b.items.length; i++) {
        var p = COSMETIC_PRICES[b.items[i]] || 0;
        total += p;
        if (!owns(acc, b.items[i])) left += p;
    }
    if (total < 1 || left < 1) return 0;
    return Math.max(Math.round(left * b.price / total), 1);
}

// VIP's "1.5x permanent xp boost": halves rounded up (GillaLevel.ForYou).
function boosted(acc, xp) {
    for (var name in BUNDLES) {
        var b = BUNDLES[name];
        if (b.xpBoost && owns(acc, b.sku)) return Math.floor((xp * 3 + 1) / 2);
    }
    return xp;
}

function dailyCoins(acc) {
    var most = DAILY_COINS;
    for (var name in BUNDLES) {
        var b = BUNDLES[name];
        if (b.dailyCoins > most && owns(acc, b.sku)) most = b.dailyCoins;
    }
    return most;
}

// Read each time (not kept between calls), so a change to GillaOwners counts at once.
function listedOwner(playFabId) {
    var got = server.GetTitleInternalData({ Keys: ["GillaOwners"] });
    var raw = (got && got.Data && got.Data.GillaOwners) || "";
    var ids = raw.split(",").map(function (s) { return s.trim().toUpperCase(); });
    return ids.indexOf(String(playFabId).toUpperCase()) >= 0 && String(playFabId).length > 0;
}

function isOwner(playFabId, acc) {
    return owns(acc, OWNER_MARKER) || listedOwner(playFabId);
}

function whole(v) {
    var n = parseInt(v, 10);
    return isFinite(n) ? n : 0;
}

function clip(v, most) {
    return v === undefined || v === null ? "" : String(v).substring(0, most);
}

// ---------------------------------------------------------------- friends and parties (GillaFriends)
//
// Friends are PlayFab friends, added from the players in your room. Where each player is (their
// room's code, its lobby, whether it's public, and when they said so) is kept in three player
// statistics, written here, so one GetFriendsList call can say where all of your friends are.
// A private room's code is only shown to friends who've added each other ("mutual" tag on both).

var WHERE_CHARS = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";   // a room code's letters, 1-36 (0: none)
var MOST_FRIENDS = 50;
var FRESH_MINUTES = 5;               // where a player said they were counts for this long

function isPlayerId(id) {
    return /^[0-9A-F]{8,20}$/i.test(String(id || ""));
}

function minutesNow() {
    return Math.floor((Date.now() - DAY_ZERO) / 60000);
}

// Four letters of a code to a number (base 37) and back.
function packCode(code, from) {
    var n = 0;
    for (var i = 0; i < 4; i++) {
        var c = code.charAt(from + i);
        var v = c ? WHERE_CHARS.indexOf(c) + 1 : 0;
        n = n * 37 + (v > 0 ? v : 0);
    }
    return n;
}

function unpackCode(n) {
    var out = "";
    for (var i = 0; i < 4; i++) {
        var v = n % 37;
        n = Math.floor(n / 37);
        out = (v > 0 ? WHERE_CHARS.charAt(v - 1) : "") + out;
    }
    return out;
}

function friendsOf(playFabId) {
    var got = server.GetFriendsList({
        PlayFabId: playFabId,
        ProfileConstraints: { ShowDisplayName: true, ShowStatistics: true }
    });
    return (got && got.Friends) || [];
}

function hasFriend(list, id) {
    for (var i = 0; i < list.length; i++) {
        if (String(list[i].FriendPlayFabId).toUpperCase() === String(id).toUpperCase()) return list[i];
    }
    return null;
}

// Where you are now: { room: "ABCD", kind: 0-7, pub: true/false } (room "" for no room).
handlers.SetWhere = function (args, context) {
    var room = String(args && args.room || "").toUpperCase().replace(/[^0-9A-Z]/g, "").substring(0, 8);
    var kind = Math.max(0, Math.min(7, whole(args && args.kind)));
    var pub = !!(args && args.pub);
    server.UpdatePlayerStatistics({
        PlayFabId: currentPlayerId,
        Statistics: [
            { StatisticName: "WhereA", Value: packCode(room, 0) },
            { StatisticName: "WhereB", Value: packCode(room, 4) },
            { StatisticName: "WhereAt", Value: minutesNow() * 16 + kind * 2 + (pub ? 1 : 0) }
        ]
    });
    return { refused: "" };
};

// Your friends, and where each one is.
handlers.GetFriends = function (args, context) {
    var list = friendsOf(currentPlayerId);
    var now = minutesNow();
    var out = [];
    for (var i = 0; i < list.length && out.length < MOST_FRIENDS; i++) {
        var f = list[i];
        var stats = {};
        var all = (f.Profile && f.Profile.Statistics) || [];
        for (var j = 0; j < all.length; j++) stats[all[j].Name] = all[j].Value;
        var at = stats.WhereAt || 0;
        var minutes = Math.floor(at / 16);
        var kind = Math.floor(at / 2) % 8;
        var pub = at % 2 === 1;
        var mutual = (f.Tags || []).indexOf("mutual") >= 0;
        var fresh = at > 0 && now - minutes <= FRESH_MINUTES;
        var room = fresh ? unpackCode(stats.WhereA || 0) + unpackCode(stats.WhereB || 0) : "";
        var hidden = room.length > 0 && !pub && !mutual;
        out.push({
            id: f.FriendPlayFabId,
            name: clip(f.TitleDisplayName || (f.Profile && f.Profile.DisplayName) || "", 16),
            room: hidden ? "" : room,
            kind: room.length > 0 ? kind : 0,
            pub: pub,
            hidden: hidden,
            online: fresh,
            mutual: mutual,
            ago: at > 0 ? Math.max(0, now - minutes) : -1
        });
    }
    return { refused: "", friends: out };
};

handlers.AddFriend = function (args, context) {
    var id = String(args && args.id || "").toUpperCase();
    if (!isPlayerId(id) || id === String(currentPlayerId).toUpperCase()) return { refused: "no such player" };
    var mine = friendsOf(currentPlayerId);
    if (hasFriend(mine, id)) return { refused: "already friends" };
    if (mine.length >= MOST_FRIENDS) return { refused: "too many friends" };
    try {
        server.AddFriend({ PlayFabId: currentPlayerId, FriendPlayFabId: id });
    } catch (e) {
        return { refused: "no such player" };
    }
    // Added each other: both see each other's private rooms.
    if (hasFriend(friendsOf(id), currentPlayerId)) {
        server.SetFriendTags({ PlayFabId: currentPlayerId, FriendPlayFabId: id, Tags: ["mutual"] });
        server.SetFriendTags({ PlayFabId: id, FriendPlayFabId: currentPlayerId, Tags: ["mutual"] });
    }
    return { refused: "" };
};

handlers.RemoveFriend = function (args, context) {
    var id = String(args && args.id || "").toUpperCase();
    if (!isPlayerId(id)) return { refused: "no such player" };
    var f = hasFriend(friendsOf(currentPlayerId), id);
    if (!f) return { refused: "not friends" };
    server.RemoveFriend({ PlayFabId: currentPlayerId, FriendPlayFabId: id });
    if ((f.Tags || []).indexOf("mutual") >= 0) {
        server.SetFriendTags({ PlayFabId: id, FriendPlayFabId: currentPlayerId, Tags: [] });
    }
    return { refused: "" };
};

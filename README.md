![Gilla Open Source banner](docs/gilla-banner.png)

# Gilla (fork of Gilla Project Open Source)

This project is built on **[Tdiz's Gilla Project Open Source](https://github.com/Tdiz-1/Gilla-Project-Open-Source)**:
Gilla build 481502 (v70) turned into a working Unity project. Everything in [What's in it](#whats-in-it)
is Tdiz's work; this fork adds the features in [Added in this fork](#added-in-this-fork) on top. Go
star [Tdiz's repository](https://github.com/Tdiz-1/Gilla-Project-Open-Source) and follow
[Tdiz](https://github.com/Tdiz-1) for updates to the base game.

- **Not tested on a headset yet.** It should work on Quest, but there may be issues in VR.
- **This fork's additions haven't been run in Unity yet** (see [Added in this fork](#added-in-this-fork)).

## Added in this fork

| Feature | What it does | Scripts (in `Assets/Gilla/Scripts/`) |
|---------|--------------|---------|
| Backflips | Flick the right stick down (B on PC) to backflip | `Player/Fork/GillaBackflip.cs` |
| Emotes and emote wheel | Nine emotes (HI!, GG, YES!, LOL, CHEER!, DANCE!, NO!, HELP!, WOW!) picked from a wheel by your left hand, shown in a bubble over your head; DANCE! sways your ape and CHEER! bounces it | `Player/Fork/GillaEmotes.cs`, `Player/Fork/GillaEmoteWheel.cs`, `Player/Fork/GillaEmoteBubble.cs`, `Network/Fork/NetworkApe.Emotes.cs` |
| High fives | Slap hands with another player for a burst, a sound and a buzz | `Player/Fork/GillaHighFive.cs`, `Network/Fork/NetworkApe.HighFive.cs` |
| Hot Potato | A lobby of its own (room `POTATO`), played in the base: pass the fused potato by touch, last one standing wins | `Modes/Fork/GillaHotPotato.cs`, `Network/Fork/NetworkApe.HotPotato.cs` |
| Hide and Seek in the dark | A lobby of its own (room `HIDESEEK`), played in the base with the lights out: hiders get 30 s, seekers tag them with a hand and they join the seekers | `Modes/Fork/GillaHideSeek.cs`, `Modes/Fork/GillaForkModes.cs`, `Network/Fork/NetworkApe.Modes.cs` |
| Freeze Tag | A lobby of its own (room `FREEZE`), played in the base: taggers (one in four) freeze runners by touch; a runner's high five thaws a frozen player. Taggers win if everyone's frozen at once, runners if anyone's still running after 3 minutes | `Modes/Fork/GillaFreezeTag.cs`, `Network/Fork/NetworkApe.FreezeTag.cs` |
| Mining Rush | A lobby of its own (room `RUSH`), played in the base's cave: RED vs BLUE for 5 minutes, every ore you break scores for your team (copper 1, silver 2, amethyst 3, gold 4, cyanite 6, emerald 8). Everyone gets a metal pickaxe; the winners get 100 coins each (a draw, 50) | `Modes/Fork/GillaMiningRush.cs`, `Network/Fork/NetworkApe.MiningRush.cs` (and a `Broke` event in `Mining/GillaOreField.cs`) |
| Weather and day/night | A 24-minute day and night, and weather that changes every 6 minutes (clear, cloudy, fog, rain, storms with lightning and thunder), the same for everyone (it runs off the clock). Only outside: under a roof the rain stops. In the base's lobbies and offline | `World/Fork/GillaWeather.cs` (hooked into `World/GillaAtmosphere.cs`) |
| Sandbox spawn tablet | In the SANDBOX lobby: a tablet in your left hand listing every prop, a dummy, and clear rows; poke a row to make it in front of you | `Sandbox/Fork/GillaSpawnTablet.cs` |
| Fishing | Click the right stick (G on PC) for a rod everyone can see; hold the trigger, swing and let go to cast (C on PC). In the cave's water the bobber floats until a bite (4-15 s, sooner in the rain): yank within the bite to hook it. Eight catches from an OLD BOOT to a GOLDEN GILLAFISH, paid in bolts (bigger ones more); not in the Sandbox or as a monster | `Player/Fork/GillaFishing.cs`, `Network/Fork/NetworkApe.Fishing.cs` |
| Pets | Six pets (SLIME, BAT, DRONE, GHOST, ROCKY, GLOWBUG) bought with coins on the computer's PETS page; yours follows you (fliers at your shoulder, walkers hopping beside you), everyone sees it, and touching a pet makes it happy | `Player/Fork/GillaPets.cs`, `Network/Fork/NetworkApe.Pets.cs`, `UI/Fork/GillaComputer.Pets.cs` |
| Mining upgrades | Bought with bolts on the computer's UPGRADE page, five levels each: POWER (+25% pick damage a level, capped at the ore field's 24 a hit), FORTUNE (+10% bolts a level for ore and crystal you recycle), HASTE (-10% wait between strikes a level) | `Mining/Fork/GillaMiningUpgrades.cs`, `UI/Fork/GillaComputer.Upgrades.cs` (hooked into `Mining/GillaMinePick.cs` and `Items/GillaRecycler.Tally.cs`) |
| Gun PvP | A lobby of its own (room `PVP`), played in the base, ported from Keo's "GunPVP Minimal" v1.3 (a PUN package) to Fusion: everyone holds a gun; the right trigger fires a hitscan shot (walls stop it). 100 health, 25 a body hit, 40 a head shot; at none you're sent back to the spawn. Health bars over heads and on your left hand, a kill feed, kills and deaths per player, health back after 5 s out of the fight, 3 s of protection after respawning, and a safe zone round the spawn where nobody can shoot or be shot. The shot player's own game checks each hit | `Modes/Fork/GillaGunPvp.cs`, `Network/Fork/NetworkApe.GunPvp.cs`, `Camera/Fork/KillCam.Home.cs` |
| Anti-cheat | The game's own (no paid service): mod loaders (MelonLoader, BepInEx, Harmony...), hooking tools (Frida, Xposed, LSPosed...), debuggers and GameGuardian-style tracing, re-signed / modded APKs, builds changed after they were made, memory editing of coins and bolts (kept masked: `GillaSecureInt`), speed hacks and rooted devices. Each finding goes to the `cheatReport` CloudScript, which posts it to your Discord webhook and counts strikes; a mod loader, hooking tool, debugger or re-signed APK also closes the game. Banning is off until you turn it on (below) | `Backend/Fork/GillaAntiCheat.cs`, `Backend/Fork/GillaSecureInt.cs`, `PlayFab/CloudScript/gilla_cloudscript.js` (`cheatReport`) |
| Lava Rise | A lobby of its own (room `LAVA`), played in the base: after a 10 s countdown, glowing lava starts below everyone, stays still for 10 s, then rises faster and faster. Head under the lava and you're out (you watch the rest). Last one up wins 150 coins; if the 5 minutes run out first, everyone still up gets 75. Players who join after the first few seconds watch until the next round | `Modes/Fork/GillaLavaRise.cs`, `Network/Fork/NetworkApe.LavaRise.cs` |
| Proximity voice effects | What you hear of others' voices changes with where they are: muffled when they or you are under water, a little muffled through walls and round corners, and an echo when they're closed in by rock (a short slap in a tunnel, a longer echo in a big cave). How strong: the computer's AUDIO page, VOICE FX (0-100%, kept on the device) | `Voice/Fork/GillaVoiceFx.cs` (put on each voice by `Voice/GillaVoiceClient.cs`) |
| Player trading | The computer's TRADE page: pick a player within 6 m (1-6); when they pick you too the trade opens. Put in stash things and pets (1-7, BACK takes the last one out), ENTER agrees; when both agree to the same offers, each game hands over its own side. Changing an offer drops both agreements; walking away or leaving calls it off. Coins and bolts can't be traded | `Items/Fork/GillaTrade.cs`, `Network/Fork/NetworkApe.Trade.cs`, `UI/Fork/GillaComputer.Trade.cs` (and `Grant` / `Revoke` in `Player/Fork/GillaPets.cs`) |
| MODES page | A new page on the computer: 1-7 joins a public Regular, Hot Potato, Hide and Seek, Freeze Tag, Mining Rush, Gun PvP or Lava Rise room | `UI/Fork/GillaComputer.Modes.cs` |
| Owner menu panel | On a headset, the owner menu floats in front of you and is used with a right-hand pointer | `ModMenu/Fork/ModMenu.Panel.cs` |
| More daily quests | Six new quests (below) | `GillaQuests.cs` |

They set themselves up at runtime: no scene changes are needed. Pets owned and mining upgrade levels are kept on the device (PlayerPrefs), not in the PlayFab catalog; their prices are taken from your coins / bolts like other purchases. Hot Potato, Hide and Seek, Freeze
Tag, Mining Rush, Gun PvP and Lava Rise are joined from the computer's MODES page (or a mode button whose Room is
`POTATO`, `HIDESEEK`, `FREEZE`, `RUSH`, `PVP` or `LAVA`). `NetworkBootstrap.NetVersion` is 75, so these builds
don't share rooms with builds without the additions. Infection, friends and parties aren't in this list: the base game has its own.
Trades aren't checked by a server: each game hands over its own side once both have agreed to the same
offers (the stash is saved to the device and the PlayFab account, pets to the device), so a modded game
could keep its side.

### Controls added

| Action | Quest | PC |
|--------|-------|----|
| Backflip | Right stick down | B |
| Emote wheel | Hold the left stick in, push it towards an emote, let go (let go without pushing: HI!) | 1-9 (HI!, GG, LOL, HELP!, DANCE!, YES!, NO!, WOW!, CHEER!) |
| High five | Swing a hand into another player's hand | - |
| Pass the hot potato / tag a hider / freeze a runner | Touch another player with your hand | - |
| Thaw a frozen player (Freeze Tag) | High-five them while you're running | - |
| Sandbox spawn tablet | Click the right stick (as an ape, in the SANDBOX); poke a row with your right hand | Tab; click a row |
| Owner menu (panel) | Y opens or closes it; point with your right hand, pull the right trigger | M (as before) |
| Change mode | Computer: MODES page, 1-7 | Same |
| Fire (Gun PvP) | Right trigger, aiming with your right hand | V, aiming where you look |
| Fishing rod out / away | Click the right stick (outside the SANDBOX and GUN PVP) | G |
| Cast | Hold the right trigger, swing the rod, let go | C |
| Hook a bite / reel in | Yank the rod, or pull the right trigger | C |
| Buy / put out a pet | Computer: PETS page, 1-6 (OPTION 1 puts it away) | Same |
| Buy a mining upgrade | Computer: UPGRADE page, 1-3 | Same |
| Trade | Computer: TRADE page: 1-6 picks a player; then 1-7 puts a thing in, BACK takes it out, ENTER agrees, OPTION 1 calls it off | Same |
| Voice effects strength | Computer: AUDIO page, VOICE FX row | Same |

### New daily quests

DO 10 BACKFLIPS (150 XP), SEND 5 EMOTES (100), HIT SOMEONE WITH AN EGG (125), LIGHT 3 DYNAMITE
(150), BUY FROM THE BOLT SHOP (125) and GIVE 3 HIGH FIVES (100). They join the 12 quests the game
already had (a day's quests are still picked 3 at a time, and saved quests from before the update
are kept). With the PlayFab economy on (the default, `GillaEconomySettings.asset`), coins for
quests go straight to PlayFab, so the CloudScript needs no change for them.

### Anti-cheat setup

It runs by itself in builds (in the editor it only logs). To get its reports:

1. Upload `PlayFab/CloudScript/gilla_cloudscript.js` (it has the new `cheatReport` function) and set its
   `DISCORD_WEBHOOK_URL` (or `ANTICHEAT_WEBHOOK_URL` for a channel of its own).
2. Optional, Android/Quest: put your release certificate's SHA-256 in `GillaAntiCheat.ExpectedCertificate`
   (each build logs its own: `[GillaAntiCheat] signed with ...`), so modded, re-signed APKs are caught.
3. Optional: `ANTICHEAT_BAN_AFTER_HARD` in the CloudScript (0 = only report) bans after that many hard
   findings, for `ANTICHEAT_BAN_HOURS`. Staff are never banned by it. Watch the reports for a while first.

It runs on the player's device, so a determined cheater can get past it, and it can't see cheats that
only change what a player sends (that's the server's job: CloudScript checks, and each player's game
checking hits on itself, as Gun PvP does). `GillaAntiCheat.Enabled = false` turns it off;
`GillaAntiCheat.CloseOnHard = false` makes it report without closing the game.

## What's in it

**Game modes and maps**
- **Be The Monster:** play as a monster and hunt the other players. Four maps (The Plant, Backrooms, The Caves and Halls) and four modes: 1 Monster, Infection (2+ players), Shapeshifter (3+) and 2 Monsters (4+).
- **Server Panel** (Be The Monster lobby, private rooms only): a VIP takes control and picks the map, the mode, the game length (1 to 30 minutes), who the monsters are and whether the announcer is on. With nobody in control, rounds go back to voting.
- **Sandbox:**
  - A warehouse full of dummies, explosives, crates, drums and a hydraulic press, with a separate room for the dummy pads.
  - A PvP zone past the red line.
  - The **Shredder**: throw in props, dummies or bodies, or climb in yourself, and the pieces ride its conveyor belt out.
  - **Water balloons** from the splash bucket.
- **Don't Splash.**

**Monsters**
- Grinner, Robot, Pickaxe, Rot, Crush, Mako, Angel and more, with gore: torn-off limbs and heads, wounds and bodies left behind.
- The Robot's saw cuts on contact, and Crush's fist breaks bodies into chunks.
- As a monster you can **climb walls**, crouch (right stick click) and jump (left stick click). The Pickaxe monster's pick sticks into walls and can hold and pry apes.
- **Monster skins** from a daily crate, worn from the Gilla Lab's MONSTERS tab.

**Mining**
- The caves and the **Deep Mines** (down the lift), with copper, silver, gold, cyanite, emerald and giant ore growths.
- Sell ore in the recycler for **Bolts** and spend them in the bolt shop: the Obsidian Pickaxe, the Tactical Backpack and the Tablet.

**Shop and cosmetics**
- Cosmetics, skins, toys and bundles bought with **Coins**, including the Cowboy, Nerd, Boss and VIP bundles. The mouth (tongue, teeth, pacifier and more) and hand cosmetics can be worn.
- Mod menu add-ons: Size, Punch, OP and Teleport menus.

**Everything else**
- Doors that cut players in two and tear off arms.
- An in-game computer: rooms by code, colour, settings, parties and audio.
- Friends and parties.
- A LIV camera that follows you between lobbies.
- Staff roles and name tags checked by the server.
- Desktop controls for playing without a headset.
- Tuned to run on Quest.

## Project layout

Everything the game made is under `Assets/Gilla/`:

```
Assets/
├── Gilla/
│   ├── Animation/    Clips, Controllers, Avatars (each with a Restored/ folder from the shipped build)
│   ├── Audio/        sound clips (+ Restored/)
│   ├── Data/         ScriptableObjects/, Text/
│   ├── Editor/       the Gilla editor tools (build, bake, PlayFab catalog export, XR setup...)
│   ├── Fonts/
│   ├── Materials/    (+ Physics/, Restored/)
│   ├── Meshes/       (+ Restored/)
│   ├── Prefabs/      (+ Restored/, Restored/Cosmetics/)
│   ├── Resources/    the game's Resources.Load assets (catalogs, gore, sounds, economy settings...)
│   ├── Restored/Resources/  the shipped build's own Resources (kept apart: its monstergore shares names)
│   ├── Scenes/       Loading.unity, Main.unity, Main/ (lighting, navmesh, occlusion data)
│   ├── Scripts/      by system: Audio, Backend, Camera, Core, Gore, GorillaLocomotion, Items, Mining,
│   │                 ModMenu, Moderation, Modes, Monsters, Network, Player, Progression, Sandbox,
│   │                 Shop, UI, Voice, World (this fork's additions are in each one's Fork/ folder)
│   ├── Shaders/      (+ Compute/)
│   └── Textures/     (+ Arrays/, Cubemaps/, Sprites/, Restored/)
├── Resources/        third-party settings their packages look for here (Photon, LIV, Oculus)
├── Bakery/, Settings/  the Bakery lightmapper and its settings (it uses these paths)
└── Photon/, PlayFabSDK/, XR/, LCKBuildLinker/
```

## Getting started

1. Install Unity **6000.3.21f1**. Add **Android Build Support** if you want to build for Quest.
2. Clone this repository (it's big, about 5 GB) and add the folder to Unity Hub. The first import takes a while.
3. Open `Assets/Gilla/Scenes/Loading.unity` and press **Play**.

This copy is set up for **this fork's** servers (its own Photon apps and PlayFab title, see [Use your own servers](#use-your-own-servers)).

### Desktop controls

| Key | Action |
| --- | --- |
| W A S D | Walk |
| Shift | Sprint |
| Space | Jump |
| Left Ctrl | Crouch |
| Hold right mouse | Look around |
| F | Fly (Space / Ctrl to go up and down) |
| N | Noclip while flying |
| Z | Click mode: left click presses what's under the cursor |
| Left mouse | Grip with both hands |
| Q / E | Grip with the left / right hand |
| R | Light the dynamite you're holding |
| M | Open or close the mod menu |
| B | Backflip |
| 1-5 | Emotes: HI!, GG, LOL, HELP!, DANCE! |

### Building for Quest

1. Switch the build target to **Android** (**File → Build Profiles**). The project is already set up for Quest.
2. Plug in the headset and use **Build And Run**, or **Gilla → Build Quest APK**.

## Use your own servers

This fork's IDs are already in these files. To use your own, replace them:

| Setting | File | Field |
| --- | --- | --- |
| Photon Fusion app ID | `Assets/Resources/PhotonAppSettings.asset` | `AppIdFusion` |
| Photon Voice app ID | `Assets/Resources/PhotonAppSettings.asset` | `AppIdVoice` |
| PlayFab title ID | `Assets/PlayFabSDK/Shared/Public/Resources/PlayFabSharedSettings.asset` | `TitleId` |
| LIV tracking ID (optional, for the LIV camera) | `Assets/Resources/LckSettings.asset` | `TrackingId` |

Create the Photon apps (one **Fusion**, one **Voice**) at [photonengine.com](https://www.photonengine.com/) and the PlayFab title at [playfab.com](https://playfab.com/). Then set up the PlayFab title:

1. **Currencies:** in Game Manager, under **Economy (Legacy) → Currencies**, create these two currencies before importing the catalog:

   | Code | Display name | Initial deposit |
   | --- | --- | ---: |
   | `CO` | Coins | 500 |
   | `BO` | Bolts | 0 |

2. **Catalog:** under **Economy (Legacy) → Catalogs**, create a catalog named **`Cosmetics`** and upload `PlayFab/GillaCatalog_Cosmetics.json`.
3. **API features:** under **Title settings → API Features**:
   - **Uncheck Disable player creation using Client/LoginWithCustomId** (under DISABLE PLAYER CREATIONS). New titles have it checked, and then the game can't sign anyone in, so no players show up in your title.
   - Turn on **Allow client to add virtual currency** and **Allow client to subtract virtual currency**.
4. **CloudScript:** this runs staff, ownership checks, admin tools and reports.
   - Open `PlayFab/CloudScript/gilla_cloudscript.js` and put your PlayFab ID in place of `YOUR_PLAYFAB_ID` in the `STAFF` block. Your PlayFab ID is in Game Manager under **Players** after you've pressed Play once.
   - Optionally, paste a Discord webhook URL into `DISCORD_WEBHOOK_URL` for player reports.
   - Under **Automation → CloudScript (Legacy) → Revisions**, upload the file and **deploy** it. More details are in `PlayFab/CloudScript/README.md`.
5. **Your menu:** press **Play** again. Hold **Y** on the left controller (or press **M** in the editor) to open the owner menu.

Staff roles go in the same `STAFF` block. Owners and devs get the owner menu; admins and moderators get the staff menu. The CONTENT CREATOR, BETA and VIP tags are items: grant `CreatorTag`, `BetaTag` or `VipTag` in the player's inventory.

### PlayFab titles made after November 1, 2026

PlayFab doesn't let titles created after November 1, 2026 use the legacy economy: every call answers *"This request is not allowed due to API usage limits for the title"*, so cosmetics and coins never load. The game notices this and switches to PlayFab's **Economy v2** on its own. On a new title, skip steps 1 and 2 above and do this instead:

1. In Unity, open **Gilla → PlayFab → Upload Economy v2 Catalog**. Enter your title ID and secret key (Game Manager → **Title settings → Secret Keys**), then press **Upload**. The key is only used for the upload and isn't saved. This turns Economy v2 on and adds Coins (`CO`), Bolts (`BO`) and every cosmetic, add-on, monster, skin and bundle. Each item's Friendly ID is its item id.
2. Still uncheck **Disable player creation using Client/LoginWithCustomId** (step 3). You don't need the virtual currency settings.
3. Deploy the CloudScript (step 4). In Economy v2 it gives new players their 500 starting Coins and adds the Coins and Bolts they earn.
4. To give items by hand, go to **Players → the player → Inventory (V2)** and add them by Friendly ID, for example `PartyHat`, `CO` or a bundle like `Cowboy`.

In Economy v2, skin crates are rolled by the game and only give skins you don't have yet. More details are in `PlayFab/README.md`. To try Economy v2 on an older title, set **Economy** to **V2Only** in `Assets/Gilla/Resources/GillaEconomySettings.asset`.

## Notes

- **Bakery isn't included.** It's a paid Asset Store package. The baked lighting is included and works without it; you only need your own copy of Bakery to rebake the lighting.
- A few scripts started from code in [stripesvr/Gilla-Open-Source](https://github.com/stripesvr/Gilla-Open-Source).
- Fan-made and not affiliated with Gilla's developers.

The base project is made by **Tdiz**: ⭐ star [Gilla Project Open Source](https://github.com/Tdiz-1/Gilla-Project-Open-Source) and [follow Tdiz](https://github.com/Tdiz-1) for updates.

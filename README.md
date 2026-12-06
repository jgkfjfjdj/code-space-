<p align="center">
  <img src=".github/stripes-banner-v2.png" alt="Gilla" width="100%">
</p>

<p align="center">
  <a href="https://github.com/stripesvr/Gilla-Open-Source/stargazers"><img src="https://gilla-stat-tiles.wannabeweirdguy.workers.dev/repo/Gilla-Open-Source/stars.svg" alt="Stars" height="68"></a>
  <a href="https://github.com/stripesvr/Gilla-Open-Source/forks"><img src="https://gilla-stat-tiles.wannabeweirdguy.workers.dev/repo/Gilla-Open-Source/forks.svg" alt="Forks" height="68"></a>
  <img src="https://gilla-stat-tiles.wannabeweirdguy.workers.dev/repo/Gilla-Open-Source/views.svg" alt="Views" height="68">
</p>

A VR ape game for Quest, built in Unity with Photon Fusion and PlayFab. This is a fork of
[stripesvr/Gilla-Open-Source](https://github.com/stripesvr/Gilla-Open-Source) with extra features on top.

## $\color{#FF6A1C}{\textsf{Features}}$

- **Monsters** that hunt, grab and tear players apart, and you can play as one
- **Game modes**: Be The Monster, Don't Splash, Hot Potato, Infection and Hide and Seek in the dark
- **Friends and parties**: add players, see where your friends are, join or follow them
- **Gold, bolts and torn-off body parts** you can grab and throw
- **Doors** that crush your arms off
- **A shop** with colours, cosmetics, a size menu and a bolt shop
- **An in-game computer** to join codes, change your colour and more
- **A jukebox** you can carry around that plays songs for the whole room
- **Daily quests** that pay XP and coins

## $\color{#FF6A1C}{\textsf{Added in this fork}}$

| Feature | What it does | Scripts (in `Assets/Gilla/Scripts/`) |
|---------|--------------|---------|
| Backflips | Flick the right stick down to backflip | `Player/Fork/GillaBackflip.cs` |
| Emotes | HI!, GG, LOL, HELP! and DANCE! bubbles over your head, seen by the room | `Player/Fork/GillaEmotes.cs`, `GillaEmoteBubble.cs`, `Network/NetworkApe.Emotes.cs` |
| Hot Potato | A lobby of its own (room `POTATO`): pass the fused potato by touch, last one standing wins | `Modes/Fork/GillaHotPotato.cs`, `Network/NetworkApe.HotPotato.cs` |
| High fives | Slap hands with another player for a burst, a sound and a buzz | `Player/Fork/GillaHighFive.cs`, `Network/NetworkApe.HighFive.cs` |
| Infection | A lobby of its own (room `INFECTION`): whoever a monster catches turns into one; survive 3 minutes to win | `Modes/Fork/GillaInfection.cs`, `GillaForkModes.cs`, `Network/NetworkApe.Modes.cs` |
| Hide and Seek | A lobby of its own (room `HIDESEEK`), played in the dark: hiders get 30 s, seekers tag them with a hand and they join the seekers | `Modes/Fork/GillaHideSeek.cs`, `Network/NetworkApe.Modes.cs` |
| Friends and parties | Computer FRIENDS page: add people in your room, see which room each friend is in, join them, or follow one as a party | `Backend/GillaFriends.cs`, `UI/GillaComputer.Friends.cs` |
| Modes page | Computer MODES page: join a public Regular, Hot Potato, Infection or Hide and Seek room | `UI/GillaComputer.Friends.cs` |
| Owner menu panel | The owner menu floats in front of you and is used with a right-hand pointer | `ModMenu/ModMenu.Panel.cs` |
| More daily quests | Six new quests (see below) | `Progression/GillaQuests.cs` |
| PlayFab CloudScript | The server side: coins, shop, quests, add-ons and admin | `CloudScript/gilla-cloudscript.js` |
| Fixes | Bolt shop items spawn for everyone, banned players are kicked, fur texture set on URP | `Shop/GillaBoltShop.cs`, `Backend/GillaCloud.cs`, `Player/ApeColor.cs` |

All of these set themselves up at runtime, with no scene changes, except the Hot Potato button:
duplicate a mode button (`GillaModeButton`) in `Main.unity` and set its Room to `POTATO`.
Infection, Hide and Seek and the Hot Potato lobby can also be joined from the computer's MODES page.
`NetVersion` is 41, so these builds don't share rooms with older ones.

## $\color{#FF6A1C}{\textsf{Controls}}$

| Action | Quest | Desktop |
|--------|-------|---------|
| Backflip | Right stick down | B |
| Emote: HI! | Click the left stick | 1 |
| Emote: GG / LOL / HELP! / DANCE! | Hold the left stick and push up / right / left / down | 2 / 3 / 4 / 5 |
| Owner menu: open or close | Y | M (editor) |
| Owner menu: press a row | Point with your right hand, pull the right trigger | Click it (editor) |
| Pass the hot potato | Touch another player with the hand holding it | - |
| High five | Swing a hand into another player's hand | - |
| Tag a hider (Hide and Seek) | Touch them with either hand | - |
| Friends / party | Computer: FRIENDS page. 1-6 pick, ENTER join, OPTION 2 follow, OPTION 3 remove, OPTION 1 add people in your room | - |
| Change mode | Computer: MODES page, 1-4 | - |

## $\color{#FF6A1C}{\textsf{Daily quests}}$

Three quests a day, picked from the list below. Each pays the XP shown plus 50 coins.

| Quest | XP | Quest | XP |
|-------|----|-------|----|
| Recycle 5 things | 200 | Travel 1000 metres | 175 |
| Recycle a gold bar | 150 | Play Be The Monster | 200 |
| Recycle a diamond | 300 | Get caught by a monster | 100 |
| Recycle for 50 bolts | 200 | Play Don't Splash | 100 |
| Open 10 hazard doors | 125 | **Do 10 backflips** | 150 |
| Smash 3 windows | 125 | **Send 5 emotes** | 100 |
| Use your flashlight 3 min | 150 | **Hit someone with an egg** | 125 |
| | | **Light 3 dynamite** | 150 |
| **Give 3 high fives** | 100 | **Buy from the bolt shop** | 125 |

New quests are in **bold**. To add one, add it to the end of `GillaQuests.Pool` and add its XP to
the end of `QUEST_XP` in the CloudScript: the server pays by position in the list.

## $\color{#FF6A1C}{\textsf{Getting started}}$

1. Install Unity **6000.3.27f1**, with Android Build Support if you want to build for Quest.
2. Clone this repo and add the folder in Unity Hub. The first import takes a while.
3. Open `Assets/Gilla/Scenes/Loading.unity` and press Play.

## $\color{#FF6A1C}{\textsf{Online setup}}$

This fork already has its Photon and PlayFab IDs set. To use your own, change them here:

| Setting | File |
|---------|------|
| Photon Fusion app ID | `Assets/Gilla/Resources/PhotonAppSettings.asset` (`AppIdFusion`) |
| Photon Voice app ID | `Assets/Gilla/Resources/PhotonAppSettings.asset` (`AppIdVoice`) |
| PlayFab title ID | `Assets/Gilla/Resources/PlayFabSharedSettings.asset` (`TitleId`), and the copy in `Assets/PlayFabSDK/Shared/Public/Resources/` |

Then, in PlayFab:

1. Upload `CloudScript/gilla-cloudscript.js` under **Automation > CloudScript > Revisions (Legacy)** and deploy it (again whenever it changes: friends and the new quests need the latest one).
2. To be an owner, put your PlayFab ID in the Title Internal Data key `GillaOwners`.

## $\color{#FF6A1C}{\textsf{Project structure}}$

```
Assets/
├── Gilla/                      Everything that's the game's own
│   ├── Scenes/                 Loading.unity (start here), Main.unity and Main's baked data
│   ├── Scripts/                All the game's code, by system:
│   │   ├── Network/            Photon Fusion: joining rooms, each player's networked ape
│   │   ├── Backend/            PlayFab sign-in, purchases, names and titles, friends
│   │   ├── Progression/        Daily quests, XP and levels, coins and bolts, leaderboard
│   │   ├── Player/             The VR rig, hands, avatar, turning, kill cam, name tags
│   │   │   └── Fork/           Backflips, emotes and high fives
│   │   ├── Monsters/           Monster AI, playing as a monster, monster gore and wounds
│   │   ├── Gore/               Blood, wounds, tearing off limbs, corpses, stains
│   │   ├── Modes/              Be The Monster, Don't Splash, map votes, rounds
│   │   │   └── Fork/           Hot Potato, Infection, Hide and Seek
│   │   ├── Items/              Grabbable items: dynamite, eggs, pickaxe, bear trap, boombox
│   │   ├── Shop/               Cosmetics, the cosmetic terminal, shop stands, bolt shop
│   │   ├── ModMenu/            The owner/OP/size menus and who gets them
│   │   ├── UI/                 HUD, toasts, pixel font, in-game computer, boards
│   │   ├── World/              Doors, glass, lighting, surfaces, map areas, test dummies
│   │   ├── Audio/              Music, sound effects, voice
│   │   └── GorillaLocomotion/  Arm-based movement (the Player class)
│   ├── Editor/                 Editor-only tools: build, checks, play tests, XR and Fusion setup
│   ├── Prefabs/                Players, monsters, items and props
│   ├── Meshes/                 Models
│   ├── Materials/              Materials (Physics/ holds the physic material)
│   ├── Textures/               Textures, with Cubemaps/ and Sprites/
│   ├── Shaders/                Ape fur, gore and effects shaders (Compute/ for compute shaders)
│   ├── Animation/              Clips/, Controllers/ and Avatars/
│   ├── Audio/                  Sound effects and music
│   ├── Fonts/                  Pixel fonts
│   ├── Data/                   ScriptableObjects/ (catalogs, settings) and Text/ (font maps, update notes)
│   ├── Resources/              Loaded by name at runtime: Photon and PlayFab settings, catalogs, gore
│   └── Settings/               The URP volume profile
├── Photon/                     Photon Fusion and Voice SDKs
├── PlayFabSDK/                 PlayFab SDK
└── XR/                         OpenXR settings (kept here, where XR setup expects them)
CloudScript/                    PlayFab server script
```

Most scripts are reconstructed from a built game, so many have `/* ? */` marks where the
reconstruction wasn't sure, and big classes are split across `.part2`, `.part3`... files.
Scripts that start with `// Redux` were added or fixed by hand.

## $\color{#FF6A1C}{\textsf{Notes}}$

This is a hobby project, so it's not perfect. Some textures and shaders are approximations of the
original, and some systems are still rough. Bug reports, fixes and ideas are welcome.

<p align="center">
  <img src=".github/stripes-banner-v2.png" alt="Claudes Plan" width="100%">
</p>

<p align="center">
  <a href="https://github.com/stripesvr/Gilla-Open-Source/stargazers"><img src="https://gilla-stat-tiles.wannabeweirdguy.workers.dev/repo/Gilla-Open-Source/stars.svg" alt="Stars" height="68"></a>
  <a href="https://github.com/stripesvr/Gilla-Open-Source/forks"><img src="https://gilla-stat-tiles.wannabeweirdguy.workers.dev/repo/Gilla-Open-Source/forks.svg" alt="Forks" height="68"></a>
  <img src="https://gilla-stat-tiles.wannabeweirdguy.workers.dev/repo/Gilla-Open-Source/views.svg" alt="Views" height="68">
</p>

## $\color{#FF6A1C}{\textsf{Project Summary}}$

- $\color{#FF6A1C}{\textsf{Monsters}}$ that hunt, grab and tear players apart, and you can play as one
- $\color{#FF6A1C}{\textsf{Game modes}}$, including Be The Monster and Don't Splash
- $\color{#FF6A1C}{\textsf{Gold{,} bolts and torn-off body parts}}$ you can grab and throw
- $\color{#FF6A1C}{\textsf{Doors}}$ that crush your arms off
- $\color{#FF6A1C}{\textsf{A shop}}$ with colours, cosmetics and a size menu
- $\color{#FF6A1C}{\textsf{An in-game computer}}$ join codes, change your color, and more!
- $\color{#FF6A1C}{\textsf{A jukebox}}$ you can carry around that plays songs for the whole room

## $\color{#FF6A1C}{\textsf{Getting started}}$

1. Install Unity **6000.3.27f1**, with Android Build Support if you want to build for Quest.
2. Clone this repo and add the folder in Unity Hub. The first import takes a while.
3. Open `Assets/Scenes/Loading.unity` and press Play.

## $\color{#FF6A1C}{\textsf{Online setup}}$

The private keys and backend aren't included. To play online, add your own free IDs:

| Setting | File |
|---------|------|
| Photon Fusion app ID | `Assets/Resources/PhotonAppSettings.asset` (`AppIdFusion`) |
| Photon Voice app ID | `Assets/Resources/PhotonAppSettings.asset` (`AppIdVoice`) |
| PlayFab title ID | `Assets/Resources/PlayFabSharedSettings.asset` (`TitleId`) |

## $\color{#FF6A1C}{\textsf{Notes}}$

This is a hobby project, so it's not perfect. Some textures and shaders are approximations of the original, and some systems are still rough. Bug reports, fixes and ideas are welcome.

## $\color{#FF6A1C}{\textsf{Added in this fork}}$

- $\color{#FF6A1C}{\textsf{Backflips}}$: flick the right stick down (B on desktop). `GillaBackflip.cs`
- $\color{#FF6A1C}{\textsf{DO 10 BACKFLIPS}}$, a new daily quest (one flip counted every 3 s). `GillaQuests.cs`
- $\color{#FF6A1C}{\textsf{Emotes}}$: click the left stick for HI!, or hold it and push for GG, LOL, HELP! or DANCE! (keys 1-5 on desktop). `GillaEmotes.cs`, `GillaEmoteBubble.cs`, `NetworkApe.Emotes.cs`
- $\color{#FF6A1C}{\textsf{Hot Potato}}$, a lobby of its own (room code `POTATO`): pass the fused potato by touch, last one standing wins. `GillaHotPotato.cs`, `NetworkApe.HotPotato.cs`, `NetworkBootstrap.cs`
- $\color{#FF6A1C}{\textsf{PlayFab CloudScript}}$ for the game's server calls (coins, shop, quests, add-ons, admin). `CloudScript/gilla-cloudscript.js`
- $\color{#FF6A1C}{\textsf{Owner menu panel}}$: press Y to bring the owner menu up in front of you (Y again puts it away); point with your right hand and pull the trigger to press. `ModMenu.Panel.cs`

These set themselves up at runtime. To reach Hot Potato, duplicate a mode button (`GillaModeButton`) in `Main.unity` and set its Room to `POTATO`. `NetVersion` is 40, so these builds don't share rooms with older ones.

To use the CloudScript, upload `CloudScript/gilla-cloudscript.js` in PlayFab under Automation > Revisions (Legacy) and deploy it. Put your PlayFab ID in Title Internal Data `GillaOwners` to be an owner.

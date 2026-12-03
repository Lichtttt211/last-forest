# LAST FOREST

![Unity](https://img.shields.io/badge/Unity-6.3%20LTS%20(6000.3.27f1)-black?logo=unity)
![Render Pipeline](https://img.shields.io/badge/Render%20Pipeline-URP%2017.3-blue)
![Platform](https://img.shields.io/badge/Platform-Windows%20%7C%20macOS%20%7C%20Linux-lightgrey)
![Git LFS](https://img.shields.io/badge/Git%20LFS-Enabled-orange)

**Last Forest** is a 3D atmospheric survival-adventure game built with **Unity 6.3 LTS (URP)**. Follow **Aru** through a dark, moonlit wilderness filled with forest traps, climbing zones, hunters, wildlife encounters, and treacherous river crossings across multiple maps.

---

## Features

- **Atmospheric 3D Environments (Map 1 & Map 2)**
  - **Map 1 (`Map1_Showcase`)**: Moonlit forest wilderness featuring custom URP Renderer Features (`FogOpaqueDepthFeature`, `WildernessColorGradeFeature`), GPU-instanced foliage (`MapInstanceRenderer`), Rumah Aru, climbing zones, and forest pathways.
  - **Map 2 (`Map2_Showcase`)**: Deep riverbed canyon featuring real-time heightfield water simulation (`Map2WaterHeightfieldSim`), river currents, floating debris, splash VFX, misty canopy rendering (`Map2MistyCanopyFeature`), bridge hazards, and ending sequence.
- **Interactive Gameplay & Physics Hazards**
  - Hanging cage drop & tripwire traps powered by Verlet rope physics (`VerletRopeMesh`, `HangingCageDropTrap`).
  - Rolling log traps (`BatangGelindingController`), pushable objects, sliding shoji doors, shatterable wooden crates, and climbing mechanics (`ZonaPanjat`).
  - Ragdoll death physics (`AruRagdollDeath`) and checkpoint-based progression (`ZonaCheckpoint`).
- **Characters, AI & Cutscenes**
  - Hunter enemies with patrol/spawn zones and shotgun encounters (`HunterController`, `ShotgunWeapon`).
  - Captive NPC rescue (`PrisonerNpcController`) and animated wildlife (`ElkDoorAnimation`).
  - Subtitled intro cutscene (`IntroCutscene.unity`) and animated 3D main menu backdrop (`MainMenuBackdropDirector`).
- **Full UI, Audio & Save System**
  - Main Menu, Pause Menu, Game Over screen, Guide system, Load Game slots (`SaveSystem`), Graphics/Audio Settings, and live remappable controls (`KeybindManager`).
  - Dynamic forest ambience, footstep audio per surface (dirt, grass, stone, water), and adaptive in-game music.

---

## Default Controls

> All movement and action bindings can be customized in the in-game **Controls** menu.

| Action | Default Key |
| :--- | :--- |
| Move | `W` `A` `S` `D` |
| Jump | `Space` |
| Run | `Shift` |
| Crouch | `Left Ctrl` |
| Pick Up | `Left Click` |
| Interact / Open | `E` |
| Pause / Cancel | `Esc` |

---

## Tech Stack & Key Packages

- **Engine:** Unity `6000.3.27f1` (Unity 6.3 LTS)
- **Render Pipeline:** Universal Render Pipeline (`com.unity.render-pipelines.universal` 17.3.0)
- **Camera:** Cinemachine (`com.unity.cinemachine` 3.1.8)
- **Input:** Unity Input System (`com.unity.inputsystem` 1.20.1)
- **AI & Navigation:** AI Navigation (`com.unity.ai.navigation` 2.0.16)
- **Cinematics & UI:** Timeline (`1.8.13`), uGUI (`2.0.0`), TextMeshPro

---

## Project Structure

```text
last-forest/
├── Assets/
│   ├── Audio/              # Forest ambience, footsteps, music, and SFX
│   ├── Characters/         # Aru, Hunter (AI + weapons), NPCs, Elk
│   ├── GameplayProps/      # Cages, HangingCageTrap, RollingLog, RumahAru
│   ├── Map1Environment/    # Map 1 scene, meshes, textures, custom URP features
│   ├── Map2Environment/    # Map 2 scene, deep riverbed terrain, water sim, VFX
│   ├── Prefabs/            # Reusable UI and gameplay prefabs
│   ├── Scenes/             # MainMenu.unity, IntroCutscene.unity
│   ├── Scripts/            # Core gameplay, audio, camera, player, UI, save system
│   ├── Shaders/            # Custom shaders and shader graphs
│   ├── Textures/ & UI/     # Game textures, HUD prompts, menu artwork
│   └── Video/              # Intro cutscene video (tracked via Git LFS)
├── Packages/               # Unity Package Manager manifest & lockfile
├── ProjectSettings/        # Project, URP, input, and build settings
├── .gitattributes          # Git LFS rules for large terrain meshes & video
└── .gitignore              # Unity 6 .gitignore
```

---

## Getting Started

### Prerequisites
- **[Unity Hub](https://unity.com/download)** with **Unity 6.3 LTS (`6000.3.27f1`)** installed.
- **[Git](https://git-scm.com/)** and **[Git LFS](https://git-lfs.com/)** *(required to download large terrain assets and the intro cutscene video)*.

### Clone & Open in Unity
1. Make sure Git LFS is initialized once on your machine:
   ```bash
   git lfs install
   ```
2. Clone this repository:
   ```bash
   git clone https://github.com/Lichtttt211/last-forest.git
   ```
3. Open **Unity Hub** → click **Add** → **Add project from disk** → select the cloned `last-forest` folder.
4. Wait for Unity to import packages and rebuild the `Library/` cache on first launch.
5. Open `Assets/Scenes/MainMenu.unity` and press **Play**!

---

## Scenes

| Scene | Description |
| :--- | :--- |
| `Assets/Scenes/MainMenu.unity` | Entry point with 3D forest backdrop, settings, load game, and controls |
| `Assets/Scenes/IntroCutscene.unity` | Subtitled opening cutscene leading into gameplay |
| `Assets/Map1Environment/Map1_Showcase.unity` | Main forest map with traps, climbing zones, cages, and hunter encounters |
| `Assets/Map2Environment/Map2_Showcase.unity` | Riverbed canyon map with water simulation, bridges, and game ending |

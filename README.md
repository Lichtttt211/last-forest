<div align="center">

# LAST FOREST

**A 3D Atmospheric Survival-Adventure Game Built with Unity 6.3 LTS (URP)**

[![Unity](https://img.shields.io/badge/Unity-6.3%20LTS%20(6000.3.27f1)-000000?style=flat-square&logo=unity&logoColor=white)](https://unity.com/)
[![Render Pipeline](https://img.shields.io/badge/Render%20Pipeline-URP%2017.3-2E6BFF?style=flat-square)](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@latest)
[![C#](https://img.shields.io/badge/Language-C%23-512BD4?style=flat-square&logo=csharp&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![Platform](https://img.shields.io/badge/Platform-Windows%20%7C%20macOS%20%7C%20Linux-4B5563?style=flat-square)](#getting-started)
[![Git LFS](https://img.shields.io/badge/Git%20LFS-Enabled-F05032?style=flat-square&logo=git&logoColor=white)](https://git-lfs.com/)

[Overview](#overview) • [Gameplay Showcase](#gameplay-showcase) • [Features](#features) • [Controls](#default-controls) • [Tech Stack](#tech-stack--packages) • [Getting Started](#getting-started)

<br />

<img src="docs/media/hero-forest-path.jpg" alt="Last Forest — Aru exploring the moonlit misty forest outside Rumah Aru" width="100%" />

*Aru venturing into the moonlit forest beyond Rumah Aru in Map 1.*

</div>

---

## Overview

**Last Forest** is a 3D atmospheric survival-adventure game built with **Unity 6.3 LTS** and the **Universal Render Pipeline (URP)**. Follow **Aru** through a dark, fog-drenched wilderness across two distinct handcrafted maps filled with physics-driven traps, climbing zones, patrolling hunters, wildlife & companion rescues, and treacherous river crossings.

---

## Gameplay Showcase

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/media/map1-broken-bridge.jpg" alt="Broken Bridge — Map 1" width="100%" />
      <br />
      <strong>Broken Bridge (Map 1)</strong>
      <br />
      <sub>Leaping across a collapsed wooden bridge suspended over a misty canyon chasm.</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/media/map2-rolling-log-trap.jpg" alt="Rolling Log Trap — Map 2" width="100%" />
      <br />
      <strong>Rolling Log Trap (Map 2)</strong>
      <br />
      <sub>Outrunning physics-driven rolling log hazards along dark woodland trails.</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="docs/media/map2-wildlife-rescue.jpg" alt="Wildlife Rescue — Map 2" width="100%" />
      <br />
      <strong>Wildlife Rescue (Map 2)</strong>
      <br />
      <sub>Freeing trapped forest wildlife from cages and shattering wooden barriers.</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/media/map2-river-parkour.jpg" alt="River Crossing Parkour — Map 2" width="100%" />
      <br />
      <strong>River Crossing &amp; Parkour (Map 2)</strong>
      <br />
      <sub>Navigating floating debris across a real-time heightfield-simulated river.</sub>
    </td>
  </tr>
</table>

---

## Features

### Atmospheric 3D Environments & Custom URP Rendering
- **Map 1 (`Map1_Showcase`)**: Moonlit forest wilderness enhanced with custom URP Renderer Features (`FogOpaqueDepthFeature`, `WildernessColorGradeFeature`), GPU-instanced foliage (`MapInstanceRenderer`), Rumah Aru, climbing zones, and winding forest paths.
- **Map 2 (`Map2_Showcase`)**: Deep riverbed canyon featuring real-time heightfield water simulation (`Map2WaterHeightfieldSim`), river currents, floating debris, splash VFX, misty canopy rendering (`Map2MistyCanopyFeature`), bridge hazards, and the ending sequence.

### Interactive Gameplay & Physics Hazards
- **Verlet Rope Traps**: Hanging cage drop and tripwire traps powered by custom Verlet rope physics (`VerletRopeMesh`, `HangingCageDropTrap`).
- **Environmental Obstacles**: Rolling log traps (`BatangGelindingController`), pushable objects, sliding shoji doors, shatterable wooden crates, and climbing mechanics (`ZonaPanjat`).
- **Survival & Progression**: Ragdoll death physics (`AruRagdollDeath`) paired with checkpoint-based progression (`ZonaCheckpoint`).

### Characters, AI & Cutscenes
- **Hunter AI**: Patrolling hunters with dedicated spawn/patrol zones and shotgun encounters (`HunterController`, `ShotgunWeapon`).
- **Companions & Wildlife**: Captive NPC rescue mechanics (`PrisonerNpcController`) and animated wildlife encounters (`ElkDoorAnimation`).
- **Cinematics**: Subtitled opening cutscene (`IntroCutscene.unity`) and an animated 3D main menu backdrop (`MainMenuBackdropDirector`).

### UI, Audio & Save System
- **Complete Menu Suite**: Main Menu, Pause Menu, Game Over screen, in-game Guide, multi-slot Save/Load (`SaveSystem`), Graphics/Audio Settings, and live remappable controls (`KeybindManager`).
- **Dynamic Audio**: Surface-aware footsteps (dirt, grass, stone, water), layered forest ambience, and adaptive background music.

---

## Default Controls

> All movement and action bindings can be customized live via the in-game **Controls** menu.

| Action | Default Key |
| :--- | :--- |
| Move | <kbd>W</kbd> <kbd>A</kbd> <kbd>S</kbd> <kbd>D</kbd> |
| Jump | <kbd>Space</kbd> |
| Run | <kbd>Shift</kbd> |
| Crouch | <kbd>Left Ctrl</kbd> |
| Pick Up | <kbd>Left Click</kbd> |
| Interact / Open | <kbd>E</kbd> |
| Pause / Cancel | <kbd>Esc</kbd> |

---

## Tech Stack & Packages

| Category | Technology / Package |
| :--- | :--- |
| **Game Engine** | Unity `6000.3.27f1` (Unity 6.3 LTS) |
| **Render Pipeline** | Universal Render Pipeline (`com.unity.render-pipelines.universal` `17.3.0`) |
| **Camera** | Cinemachine (`com.unity.cinemachine` `3.1.8`) |
| **Input** | Unity Input System (`com.unity.inputsystem` `1.20.1`) |
| **AI & Navigation** | AI Navigation (`com.unity.ai.navigation` `2.0.16`) |
| **Cinematics & UI** | Timeline (`1.8.13`), uGUI (`2.0.0`), TextMeshPro |
| **Asset Storage** | Git LFS *(large terrain meshes & intro cutscene video)* |

---

## Scenes

| Scene | Description |
| :--- | :--- |
| `Assets/Scenes/MainMenu.unity` | Entry point with animated 3D forest backdrop, settings, load game, and controls |
| `Assets/Scenes/IntroCutscene.unity` | Subtitled opening cutscene leading into gameplay |
| `Assets/Map1Environment/Map1_Showcase.unity` | Forest wilderness map with traps, broken bridge, climbing zones, and hunter encounters |
| `Assets/Map2Environment/Map2_Showcase.unity` | Riverbed canyon map with rolling traps, wildlife rescue, water simulation, and ending |

---

## Project Structure

<details>
<summary><strong>Click to expand repository layout</strong></summary>

```text
last-forest/
├── Assets/
│   ├── Audio/              # Forest ambience, footsteps, music, and SFX
│   ├── Characters/         # Aru, Hunter (AI + weapons), NPCs, wildlife
│   ├── GameplayProps/      # Cages, HangingCageTrap, RollingLog, RumahAru
│   ├── Map1Environment/    # Map 1 scene, meshes, textures, custom URP features
│   ├── Map2Environment/    # Map 2 scene, deep riverbed terrain, water sim, VFX
│   ├── Prefabs/            # Reusable UI and gameplay prefabs
│   ├── Scenes/             # MainMenu.unity, IntroCutscene.unity
│   ├── Scripts/            # Core gameplay, audio, camera, player, UI, save system
│   ├── Shaders/            # Custom shaders and shader graphs
│   ├── Textures/ & UI/     # Game textures, HUD prompts, menu artwork
│   └── Video/              # Intro cutscene video (tracked via Git LFS)
├── docs/
│   └── media/              # README showcase screenshots
├── Packages/               # Unity Package Manager manifest & lockfile
├── ProjectSettings/        # Project, URP, input, and build settings
├── .gitattributes          # Git LFS rules for large terrain meshes & video
└── .gitignore              # Unity 6 .gitignore
```

</details>

---

## Getting Started

### Prerequisites
- **[Unity Hub](https://unity.com/download)** with **Unity 6.3 LTS (`6000.3.27f1`)** installed.
- **[Git](https://git-scm.com/)** and **[Git LFS](https://git-lfs.com/)** *(required to pull large terrain meshes and the intro cutscene video)*.

### Clone & Open in Unity
1. Initialize Git LFS once on your machine:
   ```bash
   git lfs install
   ```
2. Clone the repository:
   ```bash
   git clone https://github.com/Lichtttt211/last-forest.git
   ```
3. Open **Unity Hub** → click **Add** → **Add project from disk** → select the cloned `last-forest` folder.
4. Wait for Unity to import packages and generate the `Library/` cache on first launch.
5. Open `Assets/Scenes/MainMenu.unity` and press **Play**.

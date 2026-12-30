# Indian Bus Simulator

A source-only, procedural **Unity** bus-driving prototype inspired by Indian roads and public transport.

## Status

Playable prototype foundation, not a finished commercial simulator.

The project uses fictional buses and runtime-generated geometry. It does not include licensed vehicle models, commercial assets, recorded engine samples, or music.

> **Note about GitHub Pages:** This repository contains **Unity C# source code** (`Assets/IndianBusSimulator/Scripts/`). It cannot run directly as a plain HTML page until exported as a **Unity WebGL** build. The `index.html` landing page documents the project and controls for the GitHub Pages deployment.

## Requirements

- Unity 2022.3 LTS
- Built-in Render Pipeline (3D Core template)
- Desktop keyboard
- Active Input Handling: **Input Manager (Old)** or **Both**

## Installation

1. Clone the repository:
   ```bash
   git clone https://github.com/gamehubbg/indian-bus-simulator.git
   ```
2. Open the project through **Unity Hub** using Unity **2022.3 LTS**.
   - If creating a fresh project first, copy the `Assets/IndianBusSimulator/` folder into your project's `Assets/` folder.
3. Open **Edit → Project Settings → Player → Other Settings** and set **Active Input Handling** to **Input Manager (Old)** or **Both**.
4. Open (or save) a default empty scene as `Assets/Scenes/Main.unity`.
5. Press **Play**.

The game bootstraps itself automatically at runtime via `RuntimeInitializeOnLoadMethod`. No Inspector references, downloaded assets, or manually assembled prefabs are required.

## Repository Structure

```text
indian-bus-simulator/
├── .github/workflows/static.yml
├── Assets/
│   └── IndianBusSimulator/
│       └── Scripts/
│           ├── IBSGame.cs
│           ├── IBSBus.cs
│           ├── IBSWorld.cs
│           └── IBSAudio.cs
├── Screenshots/
│   └── .gitkeep
├── .gitignore
├── index.html
├── LICENSE
└── README.md
```

When you open this repository in Unity, commit Unity's generated `Assets/**/*.meta` files, `Packages/`, `ProjectSettings/`, and `Assets/Scenes/Main.unity`.

## Features

- Procedural Indian-inspired town and perimeter road
- Three fictional bus configurations: **Deccan Luxury**, **Konkan Sleeper**, **Bharat City**
- `WheelCollider` driving, suspension, braking, reverse, and manual/automatic transmission
- Cockpit and chase cameras
- Opening passenger door
- Headlights, indicators, brake lights, and synthesized engine/horn/rain audio
- Bus stops, animated passengers, boarding, fares, and satisfaction
- Basic AI traffic and traffic signals
- Collision and red-light fines
- Day/night lighting and Sunny, Cloudy, Rain, and Fog weather settings
- Main menu, garage selection, HUD, fuel, minimap, and settings

## Modes

- **Career**: repeat passenger services and earn fares
- **Free Roam**: explore without a transport objective
- **Highway Distance**: complete a 1.5 km driving contract
- **City Service**: repeat local passenger services
- **Parking Challenge**: park in the depot target bay facing north
- **Passenger Transport**: complete a longer passenger contract

Modes share one procedural map. Career and City Service currently share the same service mechanics. Money and progress are session-local and are not saved to disk.

## Controls

| Action | Key |
|---|---|
| Accelerate | `W` |
| Brake | `S` |
| Steer | `A` / `D` |
| Handbrake | `Space` |
| Reverse / forward selection (while stopped) | `R` |
| Clutch (manual mode) | `Left Shift` |
| Manual gear down / up (with clutch held) | `Q` / `E` |
| Open / close passenger door | `O` (below 2 km/h) |
| Passenger service | `F` (stopped near target stop, door open) |
| Camera toggle (cockpit / chase) | `C` |
| Headlights | `L` |
| Left / right indicators | `Z` / `X` |
| Horn | Hold `H` |
| Recovery to depot | `Backspace` |
| Pause / settings | `Escape` |

### Passenger Mission Loop

1. Drive to the named stop shown in the HUD.
2. Stop within approximately 13 metres of its road marker.
3. Open the door with `O`.
4. Press `F`.
5. Remain stopped with the door open for 4 seconds.
6. Close the door.
7. Drive to the next destination and repeat.

## Build

1. Open **File → Build Settings**.
2. Add `Assets/Scenes/Main.unity`.
3. Select Windows, macOS, Linux (or WebGL for GitHub Pages).
4. Choose **Build**.

Use a development build first and inspect the player log before publishing a release. Attach zipped standalone builds to **GitHub Releases** rather than committing binaries to the repository.

## Recommended Project Settings

- **Time → Fixed Timestep:** `0.02`
- **Physics → Default Solver Iterations:** `12`
- **Physics → Default Solver Velocity Iterations:** `4`

## Architecture

- `IBSGame`: bootstrap, session state, objectives, menus, HUD, cameras, lighting, and weather
- `IBSBus`: bus construction, driving, suspension, transmission, vehicle lights, and collisions
- `IBSWorld`: roads, buildings, stops, pedestrians, traffic, signals, and signage
- `IBSAudio`: procedural non-musical vehicle/environment audio

## Known Limitations

- Procedural stylized graphics, not photorealistic assets
- Mostly flat driving environment; decorative hills, not mountain driving
- Simplified bus body and interiors
- Simplified AI loop with sharp road corners; no overtaking or rerouting
- AI vehicles are kinematic and can push the player
- Simplified passenger counts and animations
- No save system, damage model, repair shop, or refuelling station
- No controller or touch input implementation
- No localization
- Not yet tested/certified inside Unity on target hardware

## Screenshots

Add screenshots captured from your own running build:

- `Screenshots/main-menu.png`
- `Screenshots/cockpit.png`
- `Screenshots/passenger-stop.png`
- `Screenshots/night-rain.png`

## Assets and Licensing

Code is provided under the MIT License (see [LICENSE](LICENSE)). All visible geometry and synthesized audio are generated locally with no paid or downloaded assets required.

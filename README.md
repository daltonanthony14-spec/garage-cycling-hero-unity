# Garage Cycling Hero (Unity)

Unity 6 (6000.6.11f1, URP) port of the browser ride. Private repo. Personal GPX files and ride videos are never committed (`.gitignore` blocks them).

## Ride it in the editor
1. Open the project in Unity Hub.
2. In the Project window open `Assets/GarageCyclingHero/Scenes/RagingRiver.unity`.
3. Press Play. The simulated rider climbs the gravel forest road; the summit (km 5.18, 1,533 ft) puts you back at the bottom (climb reps).

Keys: Up/Down or - / + shift (or change target power), A auto rider, Space pause, U units, M climb reps / full loop,
R back to the bottom, J jump to the clearcut, S sound, T fake trainer, H fake heart rate, `[` fake Click code 40 (easier), `]` fake Click code 10 (harder).

## What is where
| Path | What it is |
| --- | --- |
| `Assets/GarageCyclingHero/Resources/Trails/raging-river.json` | Trail line + USGS lidar height grids (from the public browser repo) |
| `Scripts/Core` | Track, surfaces, physics (line-for-line port of the browser app) |
| `Scripts/World` | Terrain, gravel road, singletrack, forest, powerline, light |
| `Scripts/Ride` | Ride controller, cockpit (bars + gloves), sound |
| `Scripts/Sensors` | FTMS trainer, heart rate, Zwift Click protocols and the Bluetooth bridge |
| `Plugins/Android/*.java` | Android Bluetooth LE bridge (bytes only; protocol logic is in C#) |
| `Scripts/Editor` | Menu: Garage Cycling Hero > Create Ride Scene / Check physics against browser |
| `Tools/physics_reference.js` | Browser physics reference numbers (`node Tools/physics_reference.js`) |

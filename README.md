# Package Animation

A Timberborn mod that moves parts of buildings: a lid, a shutter, a flag or a door. Modders write what moves, how far and why in a normal blueprint file. On its own it changes nothing in the game.

[Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3865283032) · [All my Timberborn mods](https://github.com/IsaacMujica/timberborn-mods)

**This is a tool pack, not the mod that changes your game.** It was made from [Better Animations](https://github.com/IsaacMujica/timberborn-better-animations), which needs it, and other mods can build on it too. Better Animations is the mod that gives buildings their doors.

![Doors that open on their own, half open](pictures/01-doors-half-open.jpg)

*These doors come from the sample mod in [example/mod](example/mod). The package brings no doors of its own.*

## What it does for players

Nothing by itself. Get it when another mod asks for it.

## Requirements

- Timberborn 1.1.2.9 or newer
- No other mod
- Optional: [Mod Settings](https://steamcommunity.com/sharedfiles/filedetails/?id=3283831040) 1.1.1 or newer, for the switches

It saves nothing, so it can be removed when no other mod needs it.

## For modders

![The sample door shut and open](pictures/02-door-shut-and-open.jpg)

Start with [docs/MODDERS.md](docs/MODDERS.md). A full mod without code is in `example/mod`: a plain door for homes, and a moving part in the explosives factory.

A lid that opens while the building works:

```json
"PackageAnimationPartsSpec": {
  "Parts": [ { "Node": "Lid", "When": "Working", "Turn": { "X": -70.0, "Y": 0.0, "Z": 0.0 } } ]
}
```

| You want to | Write |
|---|---|
| Move parts of a building, yours or one of the game's | `PackageAnimationPartsSpec` in that building's blueprint |
| The same, but your mod should also work without this one | `PackageAnimationBuildingsSpec` in a file of its own |
| Put a door into buildings that have a dark doorway | `PackageAnimationDoorSpec` in a file of its own |

A part can turn, slide and shrink, also all at once. It moves for one of these reasons: a beaver goes in or out, someone is inside, the workshop works, the building has power, or it is night.

Please don't copy the package into your mod. Ask for the Id `LocalAI.PackageAnimation` in your manifest.

## How it works

- **Finding the doorway.** Most buildings of the game have a dark opening and no door. The mod reads the building's model, finds that opening near the entrance, and measures where it is, how large, and which way it looks. A door is stretched to fit. This runs only when a mod brings a door file.
- **One door for each building.** A building with a door of its own gets no second one. When two mods bring a door, the more exact file wins: first the one that names the building, then the one with `WithSpec`, then the higher `Priority`.
- **Moving.** A part moves only while it is on the screen and at least 1% of the screen's height tall. Otherwise it stands still, and it is in the right place when it comes back into view. Added doors that are too small to see aren't drawn.
- **Beavers and bots never wait** for a part, and paths don't change.
- **Sounds** play within 10 tiles, and not at high game speed. The mod brings a wooden hinge and a steel roller, each in two kinds that the game picks from by chance.
- **Faults.** A wrong node, model, sound or reason is named in `Player.log` with `[PackageAnimation]`, and that file alone is left out.
- **No patches.** The mod uses the game's own places for mods, without Harmony. Nothing is written to your save.

Not measured: the cost in FPS.

## Settings

With Mod Settings installed:

| Setting | Default | What it does |
|---|---|---|
| Added parts | on | Shows parts that mods add to other buildings, such as doors |
| Movement | on | Moves parts of buildings |
| Sounds | on | Sounds of moving parts |
| Smallest size | 10 | How small a part may be and still move, in thousandths of the screen's height |

## Build

`./build.sh <the game's Managed folder> <output folder>`. No game files are in this repository. `example/build_sample.py` draws the sample mod with `tools/doorkit.py` (needs Python and NumPy). `tests/` runs the built mod beside the game's own DLLs, outside the game.

Licence: MIT. Made with the help of AI: AI tools were used to write, test and document this mod.

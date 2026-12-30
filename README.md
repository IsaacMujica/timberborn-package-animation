# Package Animation

A Timberborn mod that moves parts of buildings: a lid, a shutter, a flag, a gauge or a door. Modders write what moves, how far and why in a normal blueprint file. On its own it changes nothing in the game.

[Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3865283032) · [mod.io page](https://mod.io/g/timberborn/m/package-animation) · [All my Timberborn mods](https://github.com/IsaacMujica/timberborn-mods)

**This is a tool pack, not the mod that changes your game.** It was made from [Better Animations](https://github.com/IsaacMujica/timberborn-better-animations), which needs it, and other mods can build on it too. Better Animations is the mod that gives buildings their doors and tanks their gauges.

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
| Put a new moving part on buildings that already exist, at a place you choose | `PackageAnimationAddedPartsSpec` in a file of its own |
| Put a door into buildings that have a dark doorway | `PackageAnimationDoorSpec` in a file of its own |

A part can turn, slide and shrink, also all at once. It can move once and stay, swing again and again, or go round. There are 19 reasons to move:

| Kind | Reasons |
|---|---|
| Beavers and work | a beaver goes in or out, someone is inside, the workshop works, the building was just finished |
| Power and automation | the building has power, its automation signal is on |
| Time and weather | night, drought, badtide, bad weather starts the next day, always |
| A level, with every step in between | goods in store, charge of a battery, power made or received, residents, workers, growth of a kit in a breeding pod, how far a valve is open, strength of the wind |

A new part for an existing building is a small model of your own. It can also ride on a part that the game turns, such as a wheel. A pinwheel on every lodge:

```json
"PackageAnimationAddedPartsSpec": {
  "Id": "MyMod.Pinwheel", "Buildings": [ "Lodge.Folktails" ], "Model": "MyMod/MyMod.Pinwheel",
  "Places": [ { "At": { "X": 0.5, "Y": 1.2, "Z": 0.0 } } ],
  "When": "Wind",
  "Parts": [ { "Node": "Wheel", "Turn": { "X": 0.0, "Y": 0.0, "Z": 360.0 }, "Repeats": "Round", "Every": 2.0 } ]
}
```

Files made for version 0.1 work as before.

Please don't copy the package into your mod. Ask for the Id `LocalAI.PackageAnimation` in your manifest, with version 0.2.0.0 or newer if you use the new reasons or parts, and 0.2.0.2 or newer for a door in a wall.

A door in a wall is a building without an entrance and without an inside. With `"When": "Passing"` it opens for beavers who walk over its ground tiles, also along the wall. Your building must let them walk there; the package never opens or closes the way.

## How it works

- **Finding the doorway.** Most buildings of the game have a dark opening and no door. The mod reads the building's model, finds that opening near the entrance, and measures where it is, how large, and which way it looks. A door is stretched to fit. This runs only when a mod brings a door file.
- **Who is at a door.** The mod reads only where a beaver starts, ends and passes a station or a door in a wall on its new path. A beaver on its way to a door that is off the screen is looked at in one of eight frames, and at once when the door comes into view.
- **One door for each building.** A building with a door of its own gets no second one. When two mods bring a door, the more exact file wins: first the one that names the building, then the one with `WithSpec`, then the higher `Priority`.
- **Moving.** A part moves only while it is on the screen and at least 1% of the screen's height tall. Otherwise it stands still, and it is in the right place when it comes back into view. Added doors that are too small to see aren't drawn.
- **High game speed.** Above x3, parts that beavers use keep up with the game: a door is open or shut at once. Parts that go with a working building follow the slower clock of the game's own workshops. All others keep their normal pace. Repeating decorations then move in half of the buildings, with 15 steps a second. When the mod's own work takes more than 2% of a frame, decorations rest first and gauges after them. A line in the part's file (`Pace`) changes its clock.
- **Beavers and bots never wait** for a part, and paths don't change.
- **Sounds** play within 10 tiles, and not at high game speed. The mod brings a wooden hinge and a steel roller, each in two kinds that the game picks from by chance.
- **Faults.** A wrong node, model, sound or reason is named in `Player.log` with `[PackageAnimation]`, and that file alone is left out.
- **No patches.** The mod uses the game's own places for mods, without Harmony. Nothing is written to your save.

Not measured: the cost in FPS, and what the rule for high game speed gains. Its numbers (2%, half, 15 steps) are guesses so far.

## Settings

With Mod Settings installed:

| Setting | Default | What it does |
|---|---|---|
| Added parts | on | Shows parts that mods add to other buildings, such as doors |
| Movement | on | Moves parts of buildings. When it is off, a gauge still shows the right level |
| Sounds | on | Sounds of moving parts |
| Calm at high speed | on | At high game speed, only parts that beavers use move faster. When it is off, every part follows the game's speed |
| Smallest size | 10 | How small a part may be and still move, in thousandths of the screen's height |

## Build

`./build.sh <the game's Managed folder> <output folder>`. No game files are in this repository. `example/build_sample.py` draws the sample mod with `tools/doorkit.py` (needs Python and NumPy). `tests/` runs the built mod beside the game's own DLLs, outside the game.

Licence: MIT. Made with the help of AI: AI tools were used to write, test and document this mod.

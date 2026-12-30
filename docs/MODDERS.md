# Package Animation for modders

Package Animation moves parts of buildings. You write what moves, how far and why in normal blueprint files. There is no code to write and nothing to copy into your mod. On its own the package changes nothing in the game.

You can use each of these alone:

| You want to | Write |
|---|---|
| Move parts of a building, yours or one of the game's: a shutter, a lid, a flag, a lever | a `PackageAnimationPartsSpec` in that building's blueprint |
| The same, but your mod should also work without this package | a `PackageAnimationBuildingsSpec` in a file of its own |
| Add a new moving part to buildings that already exist, at a place you choose | a `PackageAnimationAddedPartsSpec` in a file of its own |
| Put a door into buildings that already have a dark doorway | a `PackageAnimationDoorSpec` in a file of its own |

Add this to your `manifest.json`:

```json
"RequiredMods": [ { "Id": "LocalAI.PackageAnimation", "MinimumVersion": "0.2.0.0" } ]
```

That is all your players need. No other mod comes with it.

# Moving parts of a building

Draw the part as a node of its own in your `.timbermesh`, with its origin where it turns or where it shrinks to. Then add this to the building's blueprint:

```json
"PackageAnimationPartsSpec": {
  "Parts": [
    { "Node": "Lid", "When": "Working", "Turn": { "X": -70.0, "Y": 0.0, "Z": 0.0 } },
    { "Node": "Lantern", "When": "Night", "Slide": { "X": 0.0, "Y": 0.3, "Z": 0.0 } }
  ],
  "Opens": 0.6,
  "Closes": 1.2
}
```

| Line | Meaning | When left out |
|---|---|---|
| `Node` | The name of the node in the model | needed |
| `When` | The reason to move, see below | `Passing` |
| `Turn` | Degrees around X, Y and Z of the part | no turn |
| `Slide` | Tiles along X, Y and Z of the part | no slide |
| `Shrink` | How much of the part is gone at the end, 0 to 1 for X, Y and Z, towards its origin. A curtain that rolls up has Y at 0.94 | no change |
| `Opens`, `Closes` | Seconds for the way there and back, on the clock of `Pace` | 0.25 and 0.5 |
| `Waits` | Seconds of real time before the way back | 1 |
| `OpenSound`, `CloseSound` | See below | silent |
| `From`, `To` | The part starts at the first level and is fully moved at the second, 0 to 1. Both the same: it moves all the way once that level is reached | 0 and 1 |
| `Not` | `true`: it moves while the reason is not there. Not for `Passing` | false |
| `Repeats` | `Swing` goes there and back over and over. `Round` always goes the same way, so give it a turn of 360 | moves once and stays |
| `Every` | Seconds for one swing or one round | 1 |
| `Pace` | What happens at high game speed. `Game`: as fast as the game, for what a beaver uses. `Calm`: the slower clock of the game's own workshops, for a part that goes with one that the game turns. `Normal`: never faster | `Game` for `Passing` and `Inside`, `Calm` for `Working`, `Normal` for all others |

A part can turn, slide and shrink at the same time.

| `When` | The part is moved while |
|---|---|
| `Passing` | a beaver or bot goes in or out, or a worker without work sits in the doorway. A building without an entrance, such as a wall with a door in it: a beaver or bot walks over its ground tiles |
| `Inside` | someone is inside |
| `Working` | the workshop is working |
| `Powered` | the building has power and isn't paused |
| `Night` | it is night |
| `Always` | always. For parts that repeat |
| `Finished` | the building was finished less than 8 seconds ago, while someone played |
| `Signal` | its automation signal is on, the one it gets or the one it gives |
| `Drought`, `Badtide` | that weather is there |
| `Warning` | bad weather starts the next day |

A door in a wall works this way since version 0.2.0.2, in your own blueprint or in a `PackageAnimationBuildingsSpec`. Your building must let beavers walk over its tiles; the package moves the door and never opens or closes the way. The door opens for everyone who comes onto the tile, also along the wall.

These have every level in between, from 0 to 1. The part goes as far as the level:

| `When` | The level |
|---|---|
| `Stock` | goods in the building, against its room |
| `Charge` | charge of a battery |
| `Output` | a generator: how much of its power it makes. Any other building: how much of the power its network needs is there |
| `Residents` | residents, against beds |
| `Workers` | workers, against the most it can have |
| `Growth` | how far the kit in a breeding pod has grown |
| `Flow` | how far a throttling valve is open. A fill valve is open or shut |
| `Wind` | strength of the wind |

A lid that shuts when a basket is full: `"When": "Stock", "From": 1.0, "To": 1.0`. A pinwheel: `"When": "Wind", "Repeats": "Round", "Every": 2.0, "Turn": { "X": 0.0, "Y": 0.0, "Z": 360.0 }`. It turns slower in a weak wind.

To change a building of the game, make a file with the same path and name as the game's own, and write only this spec in it. The sample does that with the explosives factory.

## When your mod should also work without this package

The spec above stops the game when the package is missing, because the game doesn't know it then. If you don't want to require the package, write the parts in a file of their own instead, with a `PackageAnimationBuildingsSpec`. It has the same lines, plus the buildings it is for:

```json
{
  "PackageAnimationBuildingsSpec": {
    "Buildings": [ "MyMod.Cottage.Folktails" ],
    "Parts": [ { "Node": "Leaf", "Turn": { "X": 0.0, "Y": 95.0, "Z": 0.0 } } ]
  }
}
```

- Nothing else may be in that file, and no other file may point to it. Start its name with your mod's name.
- `Buildings` takes `Lodge.Folktails`, or `Lodge` for every faction.
- Write the package in `OptionalMods` of your manifest, not in `RequiredMods`.
- Without the package the game skips the file and writes one warning, "No type found for key", in `Player.log`. The part then stands as you drew it.
- An ending of `.optional.blueprint.json` doesn't help here: the game still reads such a file when it is for one of your own buildings.
- If both name the same node, the line in the building's own blueprint wins.

Don't use this for a node that already has an animation of its own. Two animations on one node fight each other.

# New parts for buildings that already exist

Most buildings of the game are one fixed piece, so you can't lift a lid that is drawn into it. Draw a new part and put it there:

```json
{
  "PackageAnimationAddedPartsSpec": {
    "Id": "MyMod.Pinwheel",
    "Buildings": [ "Lodge.Folktails" ],
    "Model": "MyMod/MyMod.Pinwheel",
    "Places": [
      { "At": { "X": 0.5, "Y": 1.2, "Z": 0.0 } },
      { "At": { "X": 1.5, "Y": 1.2, "Z": 0.0 }, "Turned": { "X": 0.0, "Y": 90.0, "Z": 0.0 }, "Size": 0.8 }
    ],
    "When": "Wind",
    "Parts": [ { "Node": "Wheel", "Turn": { "X": 0.0, "Y": 0.0, "Z": 360.0 }, "Repeats": "Round", "Every": 2.0 } ]
  }
}
```

| Line | Meaning |
|---|---|
| `Id` | Start it, and the file's name, with your mod's name |
| `Buildings` | Needed. `Lodge.Folktails`, or `Lodge` for every faction |
| `Model` | The path of the `.timbermesh`, without the ending. A node that `Parts` doesn't name stands still. Don't scale a node in the file |
| `Places` | One or more. `At` is in tiles from the corner of the building: X to the right, Y up from its floor, Z to the back. `Turned` is in degrees, `Size` is 1 when left out |
| `On`, in a place | The name of a part of the building's own model that this one rides on, such as a wheel. `At` then counts from that part's origin |
| `When`, `Opens`, `Closes`, `Waits`, sounds | As above, for all parts of the file |

Any number of mods can add parts to the same building. The part turns and mirrors with it.

# Doors for buildings that already exist

Most buildings of the game have a dark doorway and no door. The package finds that doorway in the model: where it is, how large, and which way it looks. It does that only when a mod brings a door file.

```json
{
  "PackageAnimationDoorSpec": {
    "Id": "MyMod.OakDoor.Folktails",
    "Doorway": "WindowsAtlas.Folktails",
    "WithSpec": "DwellingSpec",
    "Model": "MyMod/MyMod.OakDoor.Folktails",
    "Width": 0.52,
    "Height": 0.68,
    "Parts": [ { "Node": "Leaf", "Turn": { "X": 0.0, "Y": 100.0, "Z": 0.0 } } ],
    "OpenSound": "Environment.PackageAnimation.WoodOpen",
    "CloseSound": "Environment.PackageAnimation.WoodClose"
  }
}
```

| Line | Meaning |
|---|---|
| `Id` | Start it with your mod's name. Start the file's name with it too: two mods with a file of the same name can stop the game |
| `Doorway` | The material of the dark opening: `WindowsAtlas.Folktails` or `WindowsAtlas.IronTeeth`. One file for each faction |
| `Buildings` | Only these, as `Lodge.Folktails` or `Lodge` for every faction |
| `Except` | Never these |
| `WithSpec` | Only buildings with this spec in their blueprint, such as `DwellingSpec` for homes. This also reaches homes from other mods |
| `Model` | The path of the `.timbermesh`, without the ending |
| `Width`, `Height` | The doorway you drew the door for. The door is stretched to each real one. Common sizes: 0.52 by 0.68 for Folktails, 0.60 by 0.68 for Iron Teeth |
| `Parts`, `When`, `Opens`, `Closes`, `Waits`, sounds | As above. A node that `Parts` doesn't name stands still |
| `Priority` | See below |

**How to draw it.** The origin is on the floor in the middle of the doorway. X goes right, Y up, and the door looks to -Z. The dark wall is at Z 0, so keep the door in front of it, from about -0.007 on. The frame stands 0.03 to 0.07 in front of the wall and covers the edges by about a tenth. A leaf that hangs on the left side opens outward with a turn of Y 90 to 100, one on the right with -90 to -100. Don't scale or turn a node in the file.

**When two mods bring a door for the same building,** the one that names the building wins, then the one with `WithSpec`, then the one for all. After that the higher `Priority` wins. The order of the mod list doesn't matter. A building never gets two doors: one that has a part of its own with `Passing`, in its blueprint or in a file that names it, keeps its own door and gets none from anyone.

A building gets a door only when it has an entrance and the dark opening is there, upright, 0.35 to 1 tile wide and 0.5 to 1 tile high. Your own buildings get one too when they use the same dark part of the same material. If you don't want that, draw the opening another way.

# Sounds

The package brings four: `Environment.PackageAnimation.WoodOpen`, `WoodClose`, `RollerOpen` and `RollerClose`, all with the same beginning. Each comes in two kinds, a dry and a singing hinge or light and heavy steel, and the game picks one by chance. You can also name any sound the game or another mod has. A name that doesn't exist is silent and gets a line in the log.

Sounds play only within 10 tiles of the camera's listener, and not at high game speed.

# What it costs, and what you get for free

- A part moves only while it is on the screen and at least 1% of the screen's height tall. Anything else stands still, and is in the right place when it comes back into view. Added doors that are too small to see aren't drawn at all.
- A gauge that has reached its level sleeps. A part that repeats works in every frame while it is on the screen, so use `Repeats` with care.
- Above speed 3, a part with the pace `Game` that moves once is at its end at once. Parts that only decorate (they repeat, at the pace `Normal`, and show no level) get 15 new positions a second, and only half of the buildings move them.
- If the package's own work takes more than 2% of a frame, decorations stand still for a while, the farthest first, then gauges. What beavers use always moves.
- With movement switched off, a gauge still stands at its level. It goes there without moving.
- The player can let everything follow the game's speed again, and can change that size, or switch off movement, sounds or added parts.
- Beavers and bots never wait for a part. The package only reads where they walk.
- Nothing is saved. A town opens as before when the player removes the mod, as long as your own mod allows it.
- Mirrored buildings work.
- Keep doors small: each node is one more object to draw. Two or three nodes are fine.

# When something doesn't move

Open `Player.log` and look for `[PackageAnimation]`. It names a missing node, model or sound, a wrong `When`, and it lists the kinds of buildings that had a door when the town was loaded. With a mod that loads buildings later, such as Speed Load, a kind that isn't in the town yet gets its door when you first pick it, and isn't in that line.

# The sample

`PackageAnimationSample` is a full mod without code. It gives homes a plain door of one leaf and moves a part of the explosives factory. It uses nothing but this package.

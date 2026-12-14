# Wrecca

*Wrecca* (also spelled *wræcca*) is Old English for a rogue: an exile or wandering outcast, and the root of the modern word "wretch."

Wrecca is a custom, grid-based dungeon crawler engine. All visuals are ASCII art, and ASCII is the main focus: there is no other art.

- **View:** top-down, roguelike style.
- **Dungeons:** both procedurally generated and handmade. Handmade maps are written as ASCII text files, and a game can use either kind or both.
- **Combat:** turn-based, classic JRPG style, told in text.
- **Story:** scenes written as plain text scripts, with speech, choices, flags and commands, played by events (game start, a floor, a battle, the ending) or by markers on the map (people, signs, chests, hidden triggers).
- **Items and currency:** consumables, equipment and key items; enemy gold and drops; shops. The currency can be given any name.
- **Progression:** skill trees, set up per game in data files rather than fixed by the engine. Supported options include: a tree per class or per character, trees shared by the party, several trees per character, nodes that can be ranked up, and a choice of how points are earned.
- **Saving and exporting:** one save slot per game, saving anywhere or at save points. One command packages a game for Windows, Linux or macOS so players need nothing installed.
- **Language:** C# on .NET 10. It draws to the terminal with ANSI true color and loads game data with System.Text.Json, so it needs no outside packages.

## Running

Requires the .NET 10 SDK and a terminal with true color (Windows Terminal works).

```
dotnet run                     # play the demo game in game/
dotnet run -- path/to/game     # play another game folder
dotnet run -- --test           # engine self-checks
```

Controls: arrows or WASD to move and pick, Enter to confirm, Esc to go back (on the map, Esc opens the menu to save or quit), I for items, T for skill trees.

## Making a game

A game is a folder of data and the engine reads all of it. Copy `game/` to start a new one; the comments in its JSON files explain each field.

| File | What it holds |
|---|---|
| `game.json` | Title, party and their starting gear, floor list, shared party trees, how skill points are earned, currency and starting items |
| `tiles.json` | Map glyphs: color, whether they can be walked on, whether they are stairs |
| `classes.json` | Base stats, growth per level, starting skills, the class's skill trees |
| `skills.json` | Damage and heal skills: MP cost, power, stat used, target |
| `trees.json` | Skill trees: nodes with cost, ranks, requirements, stat bonuses and skills taught |
| `enemies.json` | Enemy names, colors, stats, skills, XP, gold and item drops |
| `items.json` | Consumables, equipment and key items (optional) |
| `story.json` | Speaker colors, story events, map markers and shops (optional) |
| `story/*.txt` | Story scenes; the comment at the top of `story/main.txt` explains the script format |
| `encounters.json` | Groups of enemies, and the glyph that marks them on a map |
| `maps/*.txt` | Handmade floors, drawn in tile glyphs with `@` for the start, plus encounter and marker glyphs |

A floor in `game.json` is either `{ "map": "maps/x.txt" }` (handmade) or `{ "gen": { ... } }` (generated). The engine checks every file at startup and lists anything broken.

## Saving

Each game has one save slot, kept in the player's app-data folder under the game's name, so games never share saves. By default the player can save anywhere from the Esc menu. To use save points instead, set `"saveAnywhere": false` in `game.json` and put `@save` in a story scene, for example one played by a marker on the map. A save made before the game's data changed is refused, not half-loaded.

## Exporting a game

```
dotnet run -- export path/to/game                   # for this computer
dotnet run -- export path/to/game linux-x64         # or win-x64, osx-x64, osx-arm64, several with commas
dotnet run -- export path/to/game all               # every platform
```

The game is checked first, and a game with problems isn't exported. Each export goes in `exports/` as a folder and an archive ready to share: a `.zip` for Windows, and a `.tar.gz` for Linux and macOS so the program stays marked as executable. Inside are the program, named after the game's title, and the game's folder. Players need nothing installed.

Exports are trimmed and compressed: the parts of .NET the engine never uses are removed, which brings the demo to about 12 MB, or 6 MB zipped.

| Option | Effect |
|---|---|
| `--single` | Packs the game's data inside the program, so players get one file. They can no longer open or mod the data. |
| `--needs-dotnet` | A program under 1 MB that only runs on computers with .NET 10 installed |

macOS may block an unsigned program downloaded from the internet. Players can right-click it and choose Open, or run `xattr -d com.apple.quarantine <program>`.

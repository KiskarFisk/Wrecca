# Wrecca

*Wrecca* (also spelled *wræcca*) is Old English for a rogue: an exile or wandering outcast, and the root of the modern word "wretch."

Wrecca is a custom, grid-based dungeon crawler engine. All visuals are ASCII art, and ASCII is the main focus: there is no other art.

- **View:** top-down, roguelike style.
- **Dungeons:** both procedurally generated and handmade. Handmade maps are written as ASCII text files, and a game can use either kind or both.
- **Combat:** turn-based, classic JRPG style.
- **Progression:** skill trees, set up per game in data files rather than fixed by the engine. Supported options include: a tree per class or per character, trees shared by the party, several trees per character, nodes that can be ranked up, and a choice of how points are earned.
- **Language:** C# on .NET 10. It draws to the terminal with ANSI true color and loads game data with System.Text.Json, so it needs no outside packages.

## Running

Requires the .NET 10 SDK and a terminal with true color (Windows Terminal works).

```
dotnet run                     # play the demo game in game/
dotnet run -- path/to/game     # play another game folder
dotnet run -- --test           # engine self-checks
```

Controls: arrows or WASD to move and pick, Enter to confirm, Esc to go back, T for skill trees.

## Making a game

A game is a folder of data and the engine reads all of it. Copy `game/` to start a new one; the comments in its JSON files explain each field.

| File | What it holds |
|---|---|
| `game.json` | Title, party, floor list, shared party trees, how skill points are earned |
| `tiles.json` | Map glyphs: color, whether they can be walked on, whether they are stairs |
| `classes.json` | Base stats, growth per level, starting skills, the class's skill trees |
| `skills.json` | Damage and heal skills: MP cost, power, stat used, target |
| `trees.json` | Skill trees: nodes with cost, ranks, requirements, stat bonuses and skills taught |
| `enemies.json` | Enemy stats, skills, XP, and the text file holding their ASCII art |
| `encounters.json` | Groups of enemies, and the glyph that marks them on a map |
| `maps/*.txt` | Handmade floors, drawn in tile glyphs with `@` for the start |
| `art/*.txt` | Enemy ASCII art |

A floor in `game.json` is either `{ "map": "maps/x.txt" }` (handmade) or `{ "gen": { ... } }` (generated). The engine checks every file at startup and lists anything broken.

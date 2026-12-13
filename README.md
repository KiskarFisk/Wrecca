# Wrecca

*Wrecca* (also spelled *wræcca*) is Old English for a rogue: an exile or wandering outcast, and the root of the modern word "wretch."

Wrecca is a custom, grid-based dungeon crawler engine. All visuals are ASCII art, and ASCII is the main focus: there is no other art.

- **View:** top-down, roguelike style.
- **Dungeons:** both procedurally generated and handmade. Handmade maps are written as ASCII text files, and a game can use either kind or both.
- **Combat:** turn-based, classic JRPG style.
- **Progression:** skill trees, set up per game in data files rather than fixed by the engine. Supported options include: a tree per class or per character, trees shared by the party, several trees per character, nodes that can be ranked up, and a choice of how points are earned.
- **Language:** C# on .NET 10. It draws to the terminal with ANSI true color and loads game data with System.Text.Json, so it needs no outside packages.

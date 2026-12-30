# C# style guide (Phase 4)

The C# port should read like a classic, plain C++-style game codebase: simple, explicit, boring in a good
way. MonoGame is the target, but the game code must stay easy to move to another engine later (Godot,
Unity, SDL bindings, raylib...). We won't do that port here; we just don't close the door.

## Simple C#

Use:
- Classes and structs with plain fields; methods that do one thing; `static` classes for global systems.
- `enum` (and `[Flags] enum`) instead of magic numbers; `const` for constants.
- Plain arrays and `List<T>`; `Dictionary<K,V>` only where the original uses a lookup.
- `for` / `foreach` / `while` / `switch` / `if`. Early returns.
- Explicit integer types and casts that mirror the original (`int`, `uint`, `short`, `byte`); explicit
  truncation (`(int)x`) where C truncated. Wrap intentional overflow in `unchecked` with a comment.
- One class per file, file name = class name; namespaces per module (`Soulbringer.Fx`, `Soulbringer.Map` ...).
- Comments that say what the code is for (carry over the study's summaries), not how C# works.

Avoid:
- LINQ, lambdas-as-logic, extension-method chains, expression-bodied cleverness.
- `async`/`await`, tasks, events/delegates as control flow (simple callbacks are fine where the original
  used function pointers).
- Generics beyond standard collections; reflection; attributes for behaviour; dependency-injection frameworks.
- Records, pattern-matching tricks, tuples as data types, `dynamic`, nullable-reference ceremony, properties
  with logic (plain fields or simple get/set only).
- `unsafe` and pointers in game logic. Spans/Memory only inside the platform layer if needed.
- Recent-language-only features: target a conservative C# version (C# 9-10 level is plenty).

## Engine independence

- **Game code never references MonoGame.** All MonoGame types (`Texture2D`, `SpriteBatch`, `GraphicsDevice`,
  `SoundEffect`, `Keyboard`, `Vector3` ...) live only in a thin **platform layer** (`Soulbringer.Platform.MonoGame`).
- Game code talks to small interfaces we own: `IRenderer`, `IAudio`, `IInput`, `IFileSystem`, `IVideo`,
  `IClock`. Porting to Godot later = writing a new platform layer, not touching game code.
- Our own math types (`Vec2`, `Vec3`, `Mat4`, `Color32`, `Rect`) as plain structs in the game code; the
  platform layer converts. Keep the original's units and coordinate conventions.
- Game logic is a plain loop: `Game.Update(dt)` / `Game.Render(renderer)` called by the host. No reliance on
  an engine's scene graph, node lifecycle or component system.
- No engine-specific serialization; load the original data files with our own readers.
- The game logic project builds as a plain .NET class library with no MonoGame reference; the MonoGame
  host is a separate small executable project.

## Fidelity

- Keep the original's structure where it helps verification: function names map to method names (keep a
  `// was: fx_spawn_lightning_strike_at_point (0x4f4644)` line above each ported method).
- Behaviour first, then tidy: a port is "done" when it matches the C build on the scenarios, within the
  float tolerances of docs/design.md.

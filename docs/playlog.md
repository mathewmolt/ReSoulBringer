# Play log

While someone plays the rebuild interactively, the game appends a small JSON-lines log of what happened. It
stays on the player's computer: nothing is ever sent. It helps to find out what went wrong. Nothing here exists in the
original game.

## Where it lives

- Default: `<LocalApplicationData>/ReSoulBringer/playlog.jsonl`, next to `options.ini` and the `save`
  directory. On Linux that is `~/.local/share/ReSoulBringer/playlog.jsonl` (or `$XDG_DATA_HOME/...`).
  If `SB_OPTIONS_FILE` is set, the log goes in that file's directory instead.
- `SB_PLAYLOG_FILE=/path/x.jsonl` overrides the path.
- When the file passes 4 MB it is rotated to `playlog.jsonl.1`; the older `.1` moves to `playlog-archive/playlog-<time>.jsonl`
  beside it, so nothing is deleted. Read every rotation, oldest first: `playlog-archive/*.jsonl`
  (by the time in the name), `.1`, then the current file. A whole playtest spans all of them.
- A crash (an unhandled exception in an interactive run) logs one `crash` line and writes the full exception to
  `crash-<time>.txt` beside the log.

## Archive

`scripts/playtest-archive.sh` copies the logs, crash reports, `options.ini` and every save slot changed since its last
run into `<user data>/ReSoulBringer/playtests/<time>/`, with the rebuild commit. The archive holds original-derived saves, so it stays
outside the repo.

## Switches

- On by default in interactive runs (`Soulbringer.Host` without `--script`). Scripted or test runs never log,
  and the test suite has no sink (`PlayEvents.Sink` is null).
- Off: `SB_PLAYLOG=0` (also `off`/`false`/`no`), or `playlog=0` in `options.ini`. The environment variable wins.

## Cost and safety

`Soulbringer.Play.PlayLogWriter` buffers events in memory. It writes when the oldest buffered event is 20 s old,
when 500 events are buffered, or on exit, so a session makes only a few appends per minute. Identical
consecutive events within 5 s become one line with `"n"`. The game thread only formats a chunk. A background
thread does all the disk work through a bounded queue of 32 chunks, and a chunk that does not fit is dropped.
At exit the game waits at most 1 s for the writer. I/O errors are swallowed; after 5 failures the writer
stops for the session. `PlayEvents.Emit` catches everything, so a broken sink never reaches gameplay.

## Line format

`{"t":"2026-10-27T21:00:00","s":"20261027-205812","e":"flag","k":"f_ANDRUS_DEAD","d":"...","n":2}`:
`t` local time, `s` session id (the game's start time), `e` kind, `k` key, `d` detail (optional), `n` repeat
count (optional).

| e | k | d | emitted by |
|---|---|---|---|
| session | start / end | first screen | Host |
| level | level dir | start / travel / load | PlaySession.EnterLevel |
| flag | flag name | | PlayWatch (state diff, 1 s) |
| quest | quest id | added / done | PlayWatch |
| quest_done | quest id | | PlayWatch |
| item | obj.dat template newly carried | | PlayWatch |
| equip | template newly equipped | | PlayWatch |
| vig / vig_end | vignette name | script file | ScriptEngine push / normal end |
| spell | action id | school (actions.dat group) | CombatMagic release, hero |
| npc_spell | action id | caster | CombatMagic release, NPC |
| wand | action id | wand template | CombatWands use, hero |
| recollection | target | dead / living | Death's Recollection release |
| move | weapon template | move set | CombatSystem.StartAttack, hero |
| ranged | launcher template | ammo | StartRanged, hero |
| combo | row count | loop (when it has a loop row) | HeroCombo |
| combo_loop | | | combo loop refill |
| kill | person name | level | CombatSystem.Die |
| death | level | | CombatSystem.Die (hero) |
| speech | line id | speaker | DialogueSystem.Say |
| menu | screen (inventory, combo, credits, options, save, load, journal, map, spellbook, character, shop, title) | | UiFlow.Show |
| retro | 0 / 1 / 2 | | options row, F4 |
| save | slot | quick | SaveService.Save / QuickSave |
| load | slot | provenance or source | SaveService.Load |
| ending | | | GameOver script command |
| hero | level dir | `x,y hp a/b mana a/b lvl n weapon w` | PlayWatch, every 10 s when something changed (moved 100 u, level, stats, weapon) |
| crash | exception type | message | Host (unhandled exception; full text in crash-<time>.txt) |

PlayWatch takes a replaced flag table, quest log or inventory (a loaded save, a new game) as a new baseline
without events. Loading a late save does not mark earlier content as played. Level and load events are
still logged. A flag is logged when it is created (`Add`, or `Set`/`AddTo` of a missing flag); a later value
change is not, nor a flag created and removed within one poll. Items and equipment are compared with the previous poll, so a drop and pick-up again, or an
unequip and re-equip, is reported again. The sink is installed before the session starts, so the first level
and a `--load` are logged.

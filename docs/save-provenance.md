# Save provenance: original, decompile, rebuild

The save library has three sources. They are kept apart because only one of them is a trustworthy reference.

| Class | Written by | Trust | Rebuild rule |
|---|---|---|---|
| `original` | the unmodified original `SoulbringeVCnoeax.exe` (no hook DLL) | the reference | must load, play and round-trip in the rebuild; failures are rebuild bugs |
| `decompile` | the original exe with the study's hook `patch.dll` (functions replaced by reimplementations), saved during the study's playtests | untrusted | useful test material; a problem that only shows with these saves may be a bug of the study's hook |
| `rebuild` | this rebuild (`SaveService.Save`, F6 quicksave) | untrusted until checked in the original | must load in the rebuild; compatibility with the original is a goal still to be tested (below) |

The class is stored per slot in `entry.json` as `Provenance` (`SaveEntry.Provenance`, `SaveProvenance`), shown in the
Save/Load list (NF-022/NF-023: an **Original** / **Decompile** / **Rebuild** tag and tint on each row's second line)
and documented in [formats/savegame.md](formats/savegame.md) section 9 "Provenance".

## The `incomplete` tag (NF-032)

A rebuild save the writer cannot make complete for the original carries `"Incomplete": [reasons]` in its entry.json
(`SaveEntry.Incomplete`, in addition to `Provenance` = `rebuild`; absent on complete saves, and never written with
`SB_AI_WRITER=0`). Reasons (`OriginalSave.Apply`, `SaveGameFiles.Incomplete`):

- `<level>/<name>: no record in the files (s_rebuild.sav only)`, with the reason: a person first placed in the rebuild
  for whom no record could be made (savegame.md 5.9; none in the 34 test saves of 2026-12-30);
- `<level>/<name>: its orders are not in the files (s_rebuild.sav only)`, with the reason: the person is there, but
  without what it was told to do last (5.10; none either);
- `s_ai.sav not rebuilt (aistale): ...`, `s_ai.sav: no data files of level X ...`, `s_ai.sav: the persons' records are
  not known (aistale) ...`: a level change the s_ai.sav writer could not follow (savegame.md 5.7);
- `<level>/<name>: dead, but its s_ai.sav record is a living actor (no original dead body of character type N)`;
- `<level>/<name>: no free spot at x, y` / `no position known`.

The load menu shows it after the class: **Rebuild (incomplete)**. `sbtool savelib classify` prints the reasons and drops
the tag from a slot whose files equal a library save (`--apply`). Every save recomputes the reasons from the files it writes (`OriginalSave.Revalidate`:
dead persons in s_main whose actor is not a dead body, or still has a task on another level; persons without a record),
so a reason disappears only when its condition is gone. Saves from before 2026-12-30 can also show
`level change: not yet loadable in the original`; the next save of the slot drops it (savegame.md 5.8).

## Who sets it

- `SaveService.Save` and the quicksave write `rebuild`. Saving over a library slot makes it `rebuild` (its bytes are
  now the rebuild's, even if most were inherited from the library save it was loaded from).
- `sbtool savelib import` writes the library save's class (`SaveProvenance.FromLibraryMeta`).
- Entries written before the field: `decompile` if `Library`, else `rebuild` (`SaveProvenance.Infer`), i.e. untrusted.
- `sbtool savelib classify [--apply]` re-derives every slot in `SB_SAVE_DIR` (dry run by default; `--apply`
  backs up each entry.json it changes to `build/entry-backup/<stamp>/` and never touches the save files).

## Templates: what a new game is saved over

A game begun with New Game has no files of its own; its first save is written over a copy of another slot (the
template), and every part the rebuild does not rewrite (other levels' persons, world objects, the hero's armour and
resistances, ai.dll state in s_ai.sav, ...) goes into the new save as the template had it. So the template decides
whether the new save is a complete original-format save. `SaveService.TemplateDir` (2026-12-10):

1. **An original save**, never anything else while one exists: `OriginalSaveDirs` (the install's `data/save` slots,
   read only, and slots whose entry.json says `original`). The save level's first, and of those the least advanced
   (lowest `g_game_time`): for a new game on eriv that is the install's own `save-1`, the autosave the unmodified
   original writes at the eriv jetty when a new game starts. Its s_ai.sav is ai.dll's state for exactly that level and
   person order, so the rebuild writes the persons' positions into it (5.6) and the new save is complete (no reasons,
   no aistale, no sidecar needed for positions).
2. Only when there is **no original save at all**: another slot of the save folder whose files are complete on their
   own (`SaveService.TemplateComplete`: no `Incomplete` reasons, no sidecar `aistale` / `pstart` line, and
   `OriginalSave.AiHoldsPersons`: its s_ai.sav gives its PSTART persons back).
3. A slot marked incomplete, or whose s_ai.sav belongs to another level, is **never** a template.

An original save of another level (no original of the save level) still gives a correct save, but not a complete
one: the persons are moved as for a level change and s_ai.sav is rebuilt from the level's data files, or stays
aistale with the positions in the sidecar (`OriginalSave.AiHoldsPersons`, body lines), and the save is marked
incomplete. Without any usable slot (a fresh install that never saved in the original, nothing in the save folder) a
new game cannot be saved; the menu says so.

Before 2026-12-10 the template was the first slot found in the save folder, broken or not: an
aistale rebuild save of eriv whose s_ai.sav was another level's, became the template of two new saves, whose eriv
persons (ER_BRIG_2, ALLIS, ER_SPIDER_2) have no position anywhere and are lost on load.

## Broken saves are removed, not worked around

Test and playtest saves only matter as tests; the goal is parity with the original game's saves. A rebuild save found
broken (persons or the hero lose their position on load, it does not load, its files contradict each other) is
**removed**, not handled: no load-time fallbacks or heuristics for it, no template or test
fixture built on it. A test that needs a broken slot builds it itself (from the install's original saves or in memory,
e.g. `ReloadKeepsSavedPersonsTests`). `sbtool saves audit [dir]` lists the save folder's broken and incomplete slots;
it only reads (audit a copy of a shared folder).

## Tests

`OriginalSaveFixtureTests` enumerates the ORIGINAL saves only (library entries classified `original`, plus the
install's `data/save` slots, deduplicated by `s_main.sav` hash; skipped without them) and checks each one: it loads
through `SaveService.Load`, its level is entered (`PlaySession.LoadWorld` + `EnterLevel`), the hero (HP, gold, level),
the inventory (item count) and the file's persons are restored, and an unchanged load -> save writes `s_main.sav`,
`s_ai.sav` and `s_script.sav` byte-identical with no `s_rebuild.sav`. Decompile and rebuild saves are never a test
oracle; other tests may use them as scenery but must not assume they are correct.

Result 2026-10-27: all 6 distinct original saves pass (`start`, `firstday`, `cave`, `nextday`, `ravenscar`, and the
install's `save-1`).

## Verified in original

- 2026-10-27, NF-031 (same-level person move): the original `start` slot 0 (faith) loaded through `OriginalSave.Load`,
  MG_PATA moved 200 units east of the hero, written by `OriginalSave.Apply` with `AiWriter` on and, as a control, off
  (old snapshot patch; s_main identical in both). Loaded in the unmodified original: no crash; with the writer MG_PATA is gone from his post (upper left in the reference) and stands
  at the hero; with the old patch the shot equals the reference (the original ignores the snapshots). Exact spot not
  measured (screenshot only).

Known incompatible or untested today:

- **Level changes** (NF-032, savegame.md 5.7, 5.8): `s_ai.sav` is rebuilt from the new level's data files and the
  persons' own records. Saves made before 2026-12-30 can have a wrong file and keep it (tagged incomplete); they are not repaired.
  Persons killed in the rebuild are
  written as original dead bodies (verified loading: nextday, V1_SKEL_3).
- **`s_rebuild.sav` is ignored by the original.** Controllers, poses, persons first spawned in the rebuild (`body`
  lines) and the `aistale` positions live only there; in the original those persons fall back to their file/level
  defaults.
- Slots `save5`+ and `entry.json` are rebuild-only; the original menu shows only the five `save.dat` slots.
- Saves started with New Game in the rebuild are built over a template (an original save, see "Templates" above);
  their unchanged parts come from that template.

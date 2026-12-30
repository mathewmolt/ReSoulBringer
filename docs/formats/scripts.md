# Level scripts: `data/script/*.s`

The game's story, cutscenes and level setup are plain-text scripts, one per level (`eriv.s`, `faith.s` ...) plus shared
files loaded from them (`setup.s`, `common.s`, `chars.s`, `macros.s`, `doors.s`, `shops.s`, `demo.s`, `xp.s` ...).
The `.ser` files beside them are a binary dump of the same blocks written by the dev tools (not read by the game).
Interpreter semantics, scheduling and the command list: docs/mechanics/scripting.md.
Reader: `Soulbringer.Scripting.ScriptFile` (`// was: script_load_file 0x603840`, `script_split_line_args 0x604650`).

## Counts (shipped files, ScriptTests.EveryShippedScriptParses)

69 `.s` files, 1093 blocks (58 SETUP, 1035 VIG, every VIG has a condition word), 27084 command lines, 0 parse
errors. 268 distinct command words are used; 262 are keywords of the original (6 are not: `StartRecord`, `StopRecord`,
`<<` and three that are sub-keywords elsewhere — the original ignores unknown lines).

## Lines and words

- A line ends at **CR**; the LF of CRLF is leading white space of the next line. The text after the last CR is never
  read (the reader stops at EOF before parsing it).
- Words are separated by any byte below `!` (0x21) **and any byte >= 0x80** (signed char compare). A double quote
  starts/ends a word that keeps its spaces: `AwardOb ER_BRIG_2 brignote "comoro-letter"`.
- Comments: a word starting with `//` (only as the first word counts: `Say x // y` is a 4-word `Say` that matches no
  argc and is ignored) and `REM`. Inside a block they are kept and execute as no-ops.
- Keywords and names compare case-insensitively (`stricmp`), except the condition prefixes (`MSG-`, `INAREA-` ...),
  which are matched with `strstr` and so are case-sensitive.

## Blocks

```
SETUP                      // the level's entry block (at most one is used: the first in the interpreter's list)
    ...
END
VIG <name> <condition...>  // a vignette; the condition is every word after the name
    ...
END
```

- A command outside a block, END without a block, SETUP/VIG inside a block, or a header with the wrong word count
  **stops loading the file** (the blocks before it stay).
- `VIG name FALSE` never triggers by itself: it is a subroutine for `RunS name`. `VIG name TRUE` fires every pass.
- Control lines inside blocks: `IF cond` / `ELSE` / `ENDIF`, `WHILE cond` / `ENDWHILE`,
  `SWITCH value` / `CASE n` / `DEFAULT` / `ENDSWITCH` (value: `RAND-n`, `CHOICE`, `FLAG-name`). Cases do not fall
  through: reaching the next `CASE`/`DEFAULT` jumps past `ENDSWITCH`. A `DEFAULT` before the matching `CASE` wins.

## Conditions

Words after `VIG name` / `IF` / `WHILE`, split further at `! && || ( )`. `!` > `&&` > `||`, short-circuit left to right
(this matters: `MSG-` consumes its message). A single `&` or `|` is an error. Terms:

| Term | Meaning |
|---|---|
| `TRUE`, `FALSE` | constants |
| `name` | flag exists (any value, `Add gd_X` gives 0 and is true) |
| `name=n`, `name>n`, `name<n` | flag exists and its 16-bit value compares (missing flag: false) |
| `ONESEC` `HALFSEC` `TENTHSEC` `FIVESEC` `TENSEC` `ONEMIN` | the timer pulse of this trigger pass |
| `MSG-x` | message x (or x minus its first letter) is queued: removes it |
| `THISLEVEL-dir` | the current level |
| `INAREA-who-area`, `ISDEAD-who`, `CC-who`, `DISTFROM-a-b-n`, `DAMAGED-who`, `DOOROPEN-d`, `DOORCLOSED-d`, `DOORSTILL-d`, `SPEAKING`, `AFFORD-`, `ONMAP-`, `GOTORE-`, `OBJINAREA-`, `CART*`, `LANG-`, `INCOMBAT-`, `EPCHANGED`, `HPLESSTHAN-`, `HSACTIVE-`, `ISINSHOP-`, `ISPLAYING-`, `ISINVISIBLE-`, `ISEQUIPED-`, `ISEXAMINED-`, `POS-`, `FLYING-`, `MENUEXIT`, `CREDITSPAUSED`, `CREDITSSKIP`, `HASCRUCIBUSREPAIREDSOMETHING` | world queries (registration list of `script_register_builtin_commands 0x5f3fc0`, `script_register_item_query_commands 0x5c3984`) |

## Flag naming (convention only)

All flags live in one global table (max 2000), survive level changes and are saved with the game. Prefixes seen:
`gt_` 1954 uses, `gd_` 764, `mj_` 413 (main quest), `gg_` 386, `xp_` 279, `f_` 228, `co_`, `ptn_`, `ar_`, `ce_` ...
The prefix carries no behaviour in code (`RemoveMany prefix` and `ClearFlags` are the only bulk operations).

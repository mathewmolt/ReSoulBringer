# Death's Recollection narrative catalogue

Source audit 2026-10-26. Spell 301 / `0x12d`.
Read alongside [spell-fx.md](spell-fx.md#deaths-recollection-301--0x12d).
Original files were read without modification; no original executable was run.

The complete shipped `cinfo.dat` scan finds **13 profiles, 12 distinct reaction strings**.
Scanning every `data/script/*.s` finds **11 matching body-specific handlers**, the Elsbeth
handler unmatched by raw data (corrected at runtime by OB-004), and the two common failure handlers. No additional reaction-name table or DR handler was found in ai.dll.
The located dispatch functions are in the executable. ai.dll supplies corpse/death motion
selection (`0x10055440`) and saved actor playback restoration (`0x10051a60`).

The table lists script person ids; these are the stable identities used in saves and `chars.s`,
not translated display names. “Verified” means headless rebuild command/dialogue/state tests,
not an audiovisual comparison to a running original. Every reachable narrative handler below
has a kill/authored-corpse → save/load → mouse-target spell → dialogue → flag → save/load →
repeat regression. The two Gargos profiles additionally share a handler test.

| Body / cinfo profile | Level containing handler; vignette (`MSG-` suffix) | What plays / changes | Repeat; status |
|---|---|---|---|
| GARGOS / Erev_Gargos1; GARGOS_DEMON / Erev_Gargos2 | barrowin; DRGargos (`DR_GARGOS`) | QuickSay Hx225a; no played flag | Same line every time; verified shared handler. Demon is actually placed in talen, which has no matching handler. |
| HORATH / Rcitizen_Horath | barrowin; DRHorath (`DR_HORATH`) | Letterbox; ho0001, Hx219n, ho0003, ho0004, Hx219p, ho0005; identify profile; `gt_DR_HORATH` | QuickSay hxdr01; verified, including authored zero-HP corpse persistence fix. |
| ANDRUS / Mcitizen_Andrus | nforest; DRAndrus (`DR_ANDRUS`) | An0064; menu: an064b (Harbinger), an064a (Seekers), an0065 (leave); `gt_PLAYED_DR_ANDRUS`; `xp_ANDRUS_FAREWELL` | Silent missing-vignette call A below; verified. |
| NF_HEX_SEEKER / Mdemon_Tamaran | nforest; DRHexSeeker (`DR_NF_HEX_SEEKER`) | Engage; hs0001; menu hs0002/hs0003/hs003a; choice 2 identifies Tamaran; hs0004; `gt_PLAYED_DR_NF_HEX_SEEKER`; with stake: capture, `f_TAMARAN_DEAD`, FX, `xp_TAMARAN_DEAD`, consume stake; without: hs0005 | A; both stake/no-stake paths verified. |
| BARTH / Mcitizen_Bart | faith; DRBart (`DR_BART`) | bad401; menu bad402/403/404; `gt_PLAYED_DR_BART`; with stake: hxs405, capture, bad405, FX, `f_BART_DEAD`, `xp_BART_DEAD`, consume stake; without: bad406. Explicit BARTH5.BIN portrait | A; both paths verified. |
| HS_MAHORAZ / Hwell_Mahoraz | wsoul1; DR_Mahoraz (`DR_HS_MAHORAZ`) | EngageAndFace; mz0002; `gt_PLAYED_DR_HS_MAHORAZ`; with stake: mz0003, capture, `f_MAHORAZ_DEAD`, FX, `xp_MAHORAZ_DEAD`, consume stake; without: mz0004 | A; both paths verified. |
| LORDCRUX / Sassassin_Crux | manorint; LordCruxDR (`DR_LORDCRUX`) | lc0007; conditional menu lc0008..lc0014; topics can set `co_BLOODMASTER`, `co_GARGOS`, `co_MESSENGER`; `gt_PLAYED_DR_DRUX` (shipped spelling); `xp_DR_CRUX` | GenericDR; verified introduction/leave and repeat. |
| JALASTOR / Tdemon_Jalastor | msewer; DR_HexSeeker (`DR_JALASTOR`) | js0001 JALASTOR.BIN; `gt_DR_JALASTOR`; with stake: EngageAndFace, capture, `f_JALASTOR_DEAD`, FX, `xp_JALASTOR_DEAD`, consume stake; without: js0002 | A; both paths verified. |
| HS_KALDARATH / Tdemon_Kaldarath | extras; DRKaldarath (`DR_KALDARATH`) | kd0002; `gt_PLAYED_DR_KALDARATH`; with stake: EngageAndFace, capture, FX, `f_KALDARATH_DEAD`, `xp_KALDARATH_DEAD`, consume stake | GenericDR; both paths verified. |
| ALKADATH / Tsoldier_Alkadath | jake; DRAlkadath (`DR_ALKADATH`) | QuickSay lk0011; `gg_DR_ALKADATH`; no letterbox/menu | GenericDR; verified. |
| BISHOP / Rundead_Mortan | stemple; DR_BishopMortan (`DR_BISHOP`) | bm016a; Staff choice bm0018 sets `co_THEHEX`, unlocking bm0019; leave bm0020; `gt_DR_BISHOP`; `xp_MORTAN_THANKS` | GenericDR; verified Staff/leave, corpse restoration and latest-save full-level death vignette. |
| ELSBETH_BODY / Rcitizen_ElsbethBody | ravint1; DR_Elsbeth listens for `DR_ELSBETH_BODY`, but cinfo sends `DR_ELSBTH_BODY` | Shipped mismatch is corrected at runtime by [OB-004](../original-bug-fixes.md#ob-004--unreachable-elsbeth-body-deaths-recollection): `gt_DR_EL_BODY`, Hxdre1 only while `!f_ELSBETH_FREED` | Silent after `gt_DR_EL_BODY`; fixed casting/save-load and raw mismatch regressions. |

A: Andrus, Tamaran, Bart, Mahoraz and Jalastor call **`RunS DR_GENERIC_FAIL`** on repeat,
but there is no vignette of that name in the shipped scripts. The actual vignette is `GenericDR`.
Do not silently correct these calls. They finish without new speech. `GenericDR` itself chooses
Hxdr01/Hxdr03/Hxdr12. `UndeadDR` handles `DR_UNDEAD_FAIL`: Hxdr19/Hxdr23/Hxdr26/Hxdr28,
omitting Hxdr19 for Dutch. Existing `RecollectionTests` cover both common message paths.

## Live path (playtest fixes, 2026-10-26)

The earlier regressions aimed a ray at the body's origin and stripped the level scripts, so three breaks of
real play went unseen. `LiveRecollectionTests` now loads real saved games (local files, skipped when
absent) as the host does, keeps the full level scripts,
selects the spell through `HudActions.Run`, picks with the follow camera's ray (`Interactor.Pick`, as
`TerrainViewer.PickInView`) and clicks through `Interactor.Activate` (as `ClickWorld`).

- **Corpse picking.** Persons were picked by a fixed 48-unit cylinder on their origin. A lying corpse
  spans about 4 m (Mortan's `norm/fall1` end pose ±200 units), so a click on its head or legs hit the
  ground. The armed spell then received no target: no cast, no sparks, no message. `Interactor.Pick` also
  tests the box of the posed body points (0..28, weapon excluded, +16). The original picks the drawn model's
  screen rect (`0x555140`). While a spell or missile is armed, item meshes, usable objects and item labels
  (`TerrainViewer`) no longer take the click: Mortan's dropped kit lies on his corpse.
- **The held press walked away from the cast (in-session, 2026-10-26 second report).** The click on the
  corpse cast correctly, but a click holds the button for several frames. Once the spell had left the cursor
  the corpse was no longer pickable (dead persons are picked only while spell 301 is armed), so the next held
  frame hovered ground and `GroundClick` issued a walk; the walk's `HeroMoveInterrupt` cancelled the cast before
  its release: no mana, no message, no vignette. A loaded post-fight save behaved the same in the host; the
  earlier tests called `Interactor.Activate` once and never fed the held frames. In the original,
  `ui_update_cursor_mode` (0x554f10) runs `misc_update_mouse_move_command` (0x556e60) *instead of* the hover
  update while the button is down, so the cursor mode of the press is kept, and 0x556e60 moves only in normal
  mode. `GroundClick.Pointer` now latches this per press: a press that began on a person, item, object or with
  a spell/missile armed never becomes a ground order (a press that began on nothing still can).
  `LiveMortanFightTests` loads the pre-fight save `user-stemple-117` (Mortan at 197 hp; 115/116 are also
  mid-fight) and a fresh stemple entry, fights him to death with the hero's weapon moves, and casts through
  the per-frame `TerrainViewer.UpdateInteraction` sequence (hover pick, `GroundClick.Pointer`, click edge) with
  an 8-frame press on his head/feet/torso, both as soon as the hero's last swing ends and after `BishopDead`.
  The original gives no message or sound when a HUD spell is refused (`spell_use_by_index` 0x4168cc returns
  silently on `spell_can_cast` failure), so none is added.
- **Elsbeth's living body.** `ELSBETH_BODY` has 5000 HP. `0x407450` returns for HP > 0 before
  `0x5be9d4`, whose own living-ELSBETH_BODY exception therefore never ran, even with OB-004's spelling fix.
  The sparks played but nothing was queued. As part of OB-004, `OriginalBugFixes.LivingRecollection` lets
  this single person through at release.
- **Elsbeth's pose.** ravint1 SETUP plays `Capture ELSBETH_BODY cF_TALK_THEN_DIE` (`special/rs1fc2`, 887
  frames) once. The transition blend from the standing idle spans the whole clip; she ends lying on the
  table (the feature-raised ground at pELSBETH_BODY). On load, `RestoreControl` replayed the capture
  from frame 0, so she stood up again. A completed (`Done`) capture now holds its last frame on restore,
  as `ai_actor_load_from_file` (`0x10051a60`) restores playback.
- **Authored bodies on slabs (2026-10-26).** `PlaceC person point mcap` (Horath in barrowin, the "7 Kings
  Barrow"; DEAD_ADV_1..5 tert1; DEAD_CREDO efens; stemple's SB_SKEL_1..7) creates the person in its chars.s
  `SetMCap` capture at the given frame (`obj_spawn_npc_from_info` 0x613ff0 builds `special\<vigmcap file>`,
  ai 0x100041b0 / 0x10052770 start the motion there). The rebuild ignored the mode word, so these stood in the
  idle. Now `CombatSystem.PoseMcap` poses them (cM_V5_GET_OFF_BED1 = Mv5k1 frame 1, lying; "freeze" holds it,
  "run" skeletons rise after UnFreezeC). Zero hp alone does not lay a person down (ALVARIS stands). Loads: "freeze"
  bodies are posed from chars.s; s_rebuild.sav "pose" lines keep FreezeC and a still-running mcap playhead.
- **Elsbeth from original saves.** An original (imported) save has no rebuild control record; her capture
  playback lives in s_ai.sav, whose orders the rebuild does not read, so she loaded standing. A restored person without a record
  whose level script places it and then `Capture`s it once gets that capture as completed
  (`ScriptWorld.AuthoredCapture`). Tests: `AuthoredCorpsePoseTests` (fresh entry, re-entry, save/load, user and
  imported saves).

## Identity, lifecycle and level scope

`chars.s` binds person ids to cinfo profiles. The executable's release function
`fx_spawn_dead_actor_reaction_particle` (`0x407450`) creates the spark emitter, then only
calls `npc_queue_dead_reaction_string` (`0x5be9d4`) for HP <= 0. That helper resolves the
person's script identity through the character-init list, reads profile +0xb8, and queues
`i_` plus the reaction. No profile means no message. No reaction means generic or undead
failure according to cinfo +0x3c (`Ints[7]`). The original console `deathsrec <person>` (`0x4c8ab0`) also calls this helper directly;
it adds no extra narrative handler. The helper's living-ELSBETH_BODY exception is
not reachable through this spell's living-target early return.

The rebuild uses `Fighter.Name` / profile, not the rendered model name, for these identities.
`SwapModel` now changes the live model and the original `CSWAPMODELLIST` save section;
load/spawn applies that override without changing cinfo or the reaction. The two counted
strings exclude their terminator from the count (unlike the compass-string format). Original
model-swap lists round-trip without changing the surrounding opaque save sections.
`Interactor.Pick` includes dead persons only while spell 301 is armed; `Activate` forwards
the selected fighter to `HeroAimSpell`. Release pays five mana, emits the original Spirit
sparks/trails, queues the reaction, and `RunPendingCommands` makes its unprefixed message
available to the script trigger. In the original, living targets receive particles but no message or resurrection;
the rebuild refuses them as targets ([OB-014](../original-bug-fixes.md#ob-014--deaths-recollection-accepted-on-living-persons-usability-fix)), except Elsbeth's body (OB-004).

The complete additional placement inventory for these same identities is:

- BARTH: market, market1, faith1, talen, msewer as well as faith. Only faith contains DRBart.
- GARGOS: revcamp and barrowin. GARGOS_DEMON: talen. Only barrowin contains DRGargos.
- LORDCRUX: guild and manorint. Only manorint contains LordCruxDR.
- ALKADATH: faith1 and jake. Only jake contains DRAlkadath.
- JALASTOR also appears in dhex2; aliases MAHORAZ, KALDARATH and TAMARAN there reuse
  Hwell_Mahoraz, Tdemon_Kaldarath and Mdemon_Tamaran. dhex2 has no recollection handler.
  Its `ResetStats`/PlaceC rematch setup is a separate encounter, gated by the permanent
  staked-death flags. The matching recollection scripts must not be globally imported just
  to give these rematch bodies a new scene.

Mortan is placed as BISHOP at pBISH_UPPER. His combat death drops equipment and retains
the same person/profile; **stemple has no corpse-removal, replacement-model or ResetStats
command for him**. `BishopDead` runs on FIVESEC with `gt_MORTAN_ATTACKS`, `!f_BISHOP_DEAD`
and `ISDEAD-BISHOP`: it sets `f_BISHOP_DEAD`, removes ql014, and sets `gt_MEET_EL_SHADE`.
The recollection handler itself has no requirement for `f_BISHOP_DEAD`, staff ownership,
Elsbeth's release or a living ghost actor. Its only full-scene gate is `!gt_DR_BISHOP`.
The commented-out Tome menu choice is intentionally absent because its original VO was wrong.

Horath is placed with `mcap` at pHORATH_BODY, with a zero-current-HP profile. He does not
pass through combat `Die`. The old rebuild saved such actors as `Math.Max(1, Hp)` unless
`Fighter.Dead` was set, accidentally reviving him. `StorePersons` now preserves his actual
HP. This follows original `obj_spawn_npc_from_info` (`0x613ff0`, zero-HP renderer state)
and `objmgr_person_name_not_alive` (`0x5f6d64`, HP > 0).

Andrus's death scene sets him to one HP and waits for Tamaran to kill him; it does not replace
his body. If Tamaran is dead or missing, or has not struck within 45 game-time units (30 s), the rebuild kills
him through the same `Damage`/`Die` path (OB-015, docs/original-bug-fixes.md), so his fall, corpse and
recollection identity are unchanged. Bart's `SwapModel BARTH Barthelago5` keeps BARTH's script identity. msewer then
removes BARTH and places **JALASTOR**, intentionally giving that new person his own reaction.
RemoveC/KillC remove a person from targeting; decorative or swapped world models do not
acquire recollection identities. Do not create proxy corpses for removed actors. Other
narrative scenes above also retain their defeated person's identity.

`StorePersons` saves HP and name; `OriginalSave` writes current PSTART or per-level LSTART
records. Persons a template cannot represent remain in the rebuild sidecar. Restoration
resolves the same name through chars.s, creates a dead fighter and holds its fall pose;
flags stay in the original s_script format. The regression saves cover both the corpse
before its first cast and the played flag before its second cast. No recollection saves
an in-progress dialogue stack; tests save at scene boundaries as the original flow expects.

## Camera, animation, audio and effects

These handlers use Widescreen, speech/portrait menus and, where shown above, Engage/EngageAndFace.
They contain **no CamCut/CamPan/FreeCam command and no ghost-model spawn**. In particular,
Mortan's spirit speaks through the dialogue system; inventing a translucent Mortan actor or
new camera shot would change the shipped scene. Speech retains each script's explicit portrait
argument or default speaker resolution and requests `vo/english/<line>a.wav` for the first page;
normal dialogue timing owns later pages and voice playback.

The five staking scenes use `cM_STAKE_1`, mapped by vigmcap.dat to SPECIAL/moav1, wait 1000,
then `FX_HexStake <person>`. This command was previously a logged, unimplemented visual.
It now binds `fx_spawn_burst_fountain_at_named_obj` (`0x5185f4`): sound **0x281** at the body,
rate **0.2** / **66 FX-unit** owner emitter, and ten blood bursts from torso limb 11's midpoint
at ground +50. `0x4ed6c0` starts Spirit sparks at the corpse, destination random X/Y ±256,
height +2048, velocity -20..20, size 15..39, lifetime 200. They use page 69's two 32×32
frames and the same steering/Spirit trails as recollection, rising away instead of returning
to the casting hand. `0x45ec3c` adds ten scattered blood children per parent, with the
page-91 (129,193), 30×30 UV; `0x4f66c0` emits quarter-speed blood children.

Blood ground impacts now also create the original 1.5-size terrain rectangles (`0x4f5c60` →
`0x52c64c`). They grow for 50 FX units at 1/7 unit per edge per tick, then shrink at 1/15
until collapsed (`0x568550`). The platform renderer splits them at terrain-cell edges and
uses the blood art with normal alpha blending. The same drops and marks are the blood of a hit (combat-melee.md A8). Spark rendering retains the shared pool
ordering/timing and additive-billboard limitations. Terrain feature triangulation, exact depth
bias and GPU blend parity have not been compared to the original. No GPU screenshot,
voice-device playback or comparison to a running original was performed. Level entry and
world replacement clear transient particles/emitters/decals so none retain old corpse references.

## Verification

`NarrativeRecollectionTests` covers all eleven matching reactions (both Gargos profiles),
five stake branches, Elsbeth's OB-004 corrected reaction plus the raw shipped mismatch and `build/saves/latest` when present. The latest-save
case loads the actual stemple world, runs the full shipped entry/death trigger flow, defeats
BISHOP if still alive, casts, chooses Staff and Leave, saves/reloads and checks GenericDR.
Other cases isolate only the shipped recollection triggers to avoid unrelated timed encounters.
They assert mouse targeting, mana debit, queued reaction, dialogue/voice requests, corpse
identity/HP, first-play flags, one-time rewards, stake consumption and saved state.

References to the original are to the study's `src/game/` (addresses above),
`src/ai/` (actor/controller and motion loading), and `game/data/script/` / `game/data/cinfo.dat`.

Changed files:

- Documentation: `docs/mechanics/deaths-recollection.md`, `spell-fx.md`, `scripting-coverage.md`,
  and `docs/formats/savegame.md`.
- Formats: `Save/SaveModelSwap.cs`, `Save/SaveScriptFile.cs`.
- Game: `Combat/CombatSystem.cs`, `Combat/HeroRestore.cs`, `Play/PlaySession.cs`,
  `Scripting/ScriptWorld.cs`, `Scripting/ScriptCoverage.cs`, `World/WorldState.cs`,
  `World/OriginalSave.cs`, `Fx/HexStakeParticles.cs`, `Fx/GroundSprite.cs`,
  `Fx/ParticleSystem.cs`, `Fx/ParticleEmitter.cs`.
- Platform: `Soulbringer.Platform.MonoGame/SpellRenderer.cs`.
- Tests: `NarrativeRecollectionTests.cs`, `ModelSwapSaveTests.cs`.

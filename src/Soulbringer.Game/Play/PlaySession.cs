// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Camera;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Model;
using Soulbringer.Interaction;
using Soulbringer.Render;
using Soulbringer.Scripting;
using Soulbringer.Maths;
using Soulbringer.Physics;
using Soulbringer.World;

namespace Soulbringer.Play
{
    // The running game: the hero walking a level with WASD, animated from the
    // motion capture, followed by the camera. Engine-free: the host feeds input and draws what it reads back.
    // Runs a fixed 60 Hz tick; Alpha is the fraction of a tick for interpolated drawing.
    public class PlaySession
    {
        public const float TickSeconds = 1.0f / 60.0f;
        // The original's game clock runs 1.5x faster than real time: sys_update_frame_timing (0x589de0) passes
        // ai.dll 1.5 * frameSeconds * gameSpeed (gameSpeed 0x6b8604 = 1.0, debug keys only) as the AI tick dt,
        // and adds the same to g_game_time (0x709bf0). All clip playback and root motion run on that clock
        // (docs/mechanics/movement.md A5). The camera stays on real time.
        public const float GameTimeScale = 1.5f;

        public LevelTerrain Level;
        public LevelGround Ground;
        public CollisionWorld Collision = new CollisionWorld();
        public SightMap Sight = new SightMap();   // what blocks the persons' view
        public bool OriginalBigFireDuplicates; // OB-016 off: a reload stacks TempSetup's AddBigFire on the saved fire
        public bool OriginalAndrusDeathWait;   // OB-015 off: DeathOfAndrus waits for the seeker's kill forever
        public bool OriginalNearWellArea;      // OB-017 off: well's NEAR_WELL leaves the platform out (no flute tunes there)
        public bool OriginalWillGone;          // OB-018 off: after the siege market1 SETUP never puts Will back (f_WILL_DEAD follows)
        public bool OriginalJettyHole;         // OB-019 off (read at EnterLevel): thard cell (48,105) stays open, the gangway rail lets the hero drop to the sea floor
        public bool OriginalAllisDoorSilent;   // OB-020 off: Allis's locked hut door posts no c_o_dallis (his line never plays)
        public bool OriginalFloatingTrees;     // OB-021 off: newshad's pine (41) and bare tree (1) keep their floating shipped H
        public bool OriginalFloatingProps;     // OB-022 off: eriv's barrel (26) and jetty rails (46..49) keep their floating shipped H
        public bool OriginalFloatingBodies;    // OB-023 off (read when a body is posed, CombatSystem.PoseMcap): DEAD_ADV_1..5 and DEAD_CREDO lie 37.6 above the floor
        public bool OriginalPillarHole;        // OB-024 off (read at EnterLevel): stemple's wall cell (52,32) stays open, the hero walks into it
        public bool OriginalBlackTiles;        // OB-027 off: a character on a pitch-black floor cell (shade -128) is not drawn
        public bool OriginalTowerSceneCheck;   // OB-028 off: the scene outside the Tower of Blood tests only every five seconds (can be missed)
        public bool OriginalHexArrivalHidden;  // OB-030 off: a scene right after a hex-stone arrival plays with the hero hidden
        public bool OriginalSkornEscape;       // OB-031 off (read when a script is parsed): Skorn walks off, late, and can be killed before he gets away
        public bool OriginalSkornWellHealth;   // NF-044 off (read when the script is parsed): Skorn waits in the well with the health he fled with
        public bool NoWellGateLights;          // NF-043 off (read when the script is parsed): no fire at the gates out of the well
        public bool OriginalSpotItem;          // NF-045 off: Spot Item throws 64 random sparks once instead of marking every item in view for 10 s
        public bool OriginalWellSceneCamera;   // OB-033 off: meeting Skorn in the well is seen from wherever the camera was, walls in between
        public bool OriginalNecromicronRises;  // OB-032 off (the script half is read when it is parsed): he always rises on the first unburnt statue, stuck against it
        public bool OriginalKrakenContact;     // OB-029 off: a kraken's body, dead or alive, hits the hero within 130 on every AI tick
        // Original hero movement has no height cap: ai 0x1001a0b0 / 0x10019640;
        // map_get_height_at (0x692460) snaps to feature tops. Walkability comes from collision.
        public PlayerMover Hero = new PlayerMover { Params = new MoveParams { StepUp = int.MaxValue } };
        public HeroAnimator HeroAnim;
        public Soulbringer.Combat.CombatSystem Combat;   // handheld weapons (docs/mechanics/combat-melee.md)
        public FollowCamera Camera = new FollowCamera();
        // NF-036: what fades between the eye and the hero (geometry set by the renderer for the drawn region).
        public Soulbringer.Camera.OccluderFade Occluders = new Soulbringer.Camera.OccluderFade();
        // The C rand() draws of the entry camera side (Teleport); its own stream so other draws stay unchanged.
        public Soulbringer.Atmosphere.CrtRandom CameraRandom = new Soulbringer.Atmosphere.CrtRandom(1);
        public MotionLibrary Motion;
        public LimbSkeleton Skeleton;
        public int ShapeCount;
        // The level scripts (data/script/*.s): vignettes, flags, the scripted camera and cutscene state; null: none.
        public ScriptWorld Script;
        public long Ticks;
        public TickProfile Profile;
        public float Alpha;
        // Debug state set by the console (DevTools.GameCommands). Paused: the console is open, nothing advances.
        public bool Paused;
        public PlayWatch Watch = new PlayWatch();   // playtest log state diff (docs/playlog.md)
        public float TimeScale = 1.0f;      // multiplies real time into the simulation (--timescale)
        public bool Invulnerable;           // the original's "cheat" flag 0x355632c: player damage refills hp
        public Soulbringer.Items.ItemCatalog Items;   // obj.dat templates + names (null without the game data)
        // Interaction (docs/mechanics/interaction.md): doors of this level, their posed meshes and collision,
        // a one-line message (locked doors, character placeholder), level exits.
        public IFileSystem Files;
        public LevelObjects Objects;
        List<AreaRecord> scriptAreas;   // Objects.Areas with the OB-017 NEAR_WELL platform, set on entering the level
        public ObModelCache Models;
        public DoorSet Doors = new DoorSet();
        // Game-wide state (every level's doors; docs/mechanics/save-state.md). Start makes a new game's; the live
        // doors of the current level are written back to it every tick and when leaving.
        public WorldState World = new WorldState();
        public List<DoorPartMesh> DoorMeshes = new List<DoorPartMesh>();
        public int DoorRevision;            // bumped when DoorMeshes are rebuilt (renderers follow)
        // The on-screen message line (pickups, "Found an item!", sign texts, locked doors), in the original's
        // queue and timing; PanelText is data/lang/english/e_panel.uni (the message and sign texts).
        public Soulbringer.Ui.MessageQueue Messages = new Soulbringer.Ui.MessageQueue();
        public Soulbringer.Atmosphere.CrtRandom Rand = new Soulbringer.Atmosphere.CrtRandom(1);   // drop scatter
        public Soulbringer.Formats.Text.LangText PanelText;
        // Map items of this level (drawn as their models, picked by the cursor) and the placed objects with a
        // click command (rtr.dat: barrels to search, signs, the bell), docs/mechanics/world-items.md.
        public List<WorldThingMesh> ItemMeshes = new List<WorldThingMesh>();
        // Item-list models drawn by spell entries (Fools Gold's GoldLg, 0x56c3a0): drawn with the items (same
        // ItemRevision), but neither clickable nor tagged.
        public List<WorldThingMesh> SpellMeshes = new List<WorldThingMesh>();
        public List<WorldThingMesh> UsableObjects = new List<WorldThingMesh>();
        public Soulbringer.Items.GroundSparkles Sparkles = new Soulbringer.Items.GroundSparkles(1);   // ground-item twinkles
        public int ItemRevision;            // bumped when ItemMeshes are rebuilt (renderers follow)
        public List<SoundRequest> Sounds = new List<SoundRequest>();   // one-shots for the audio host to play
        public bool SamplesOff;              // SamplesOff / SamplesOn (0x200d524): no new 3D sound starts (LevelAudio)
        public List<Soulbringer.Audio.AttachedSound> AttachedSounds = new List<Soulbringer.Audio.AttachedSound>();   // AttachLoopSFXArea (0x200d528)
        public bool PickUpOne;              // Shift held: a click on a stack takes one unit ("pickupone")
        // A level exit fired: the host loads PendingLevel and calls EnterLevel(.., PendingPoint).
        public string PendingLevel;
        public string PendingPoint;
        public int LevelRevision;           // bumped by EnterLevel (renderers, audio, water follow)
        int heroTeleports;                  // ScriptActor.Teleports of the hero last seen
        public int RegionRevision;          // bumped by a same-level teleport (the region's meshes may change)
        // The .rom region under the hero, every tick: only it, region 5 and the faces on its border are drawn, so
        // walking through a doorway swaps the drawn world. was: game_run_frame (0x5edbd4) -> 0x2a988b8
        public byte CurrentRegion;
        public LightGrid Lights;            // terrain light with the level's fires and torches (lighting.md)
        public DoveFlock Doves;             // the level's doves (doves.md), emptied on every level load
        public List<LightningStrike> Strikes = new List<LightningStrike>();   // FX_Obelisk bolts (doves.md E)
        public Soulbringer.Atmosphere.CrtRandom FxRandom = new Soulbringer.Atmosphere.CrtRandom(1);
        double doveTicks;
        // Walk-to of a click on something out of reach: cancelled by any movement key.
        public bool WalkingTo;
        public GroundClick GroundClick = new GroundClick();
        // The hero's pick-up / search / sign reach in progress (walk to the stand point, the pick clip), or null.
        public Soulbringer.Interaction.PickAction Pick;
        // The hero type's pick clips (NORM Info.txt "pick" lines) with their hand points (PickMotion).
        public List<Soulbringer.Interaction.PickEntry> PickEntries;
        public InteractTarget WalkTarget;
        public Soulbringer.Formats.Items.ActionDef ArmedAction;   // a HUD action waiting for its target (a key: a door)
        public float WalkSeconds;           // gives up after WalkTimeout (stuck behind something)
        public List<float[]> WalkRoute;     // the walk-to's waypoints around obstacles (PathPlanner); null: straight
        public int WalkRouteIndex;
        public bool WalkHasGoal;            // a door's walk-to: a fixed goal (WalkGoalX/Y) instead of ApproachPoint
        public float WalkGoalX, WalkGoalY;
        public const float WalkTimeout = 8.0f;
        CollisionWorld doorCollision = new CollisionWorld();
        Dictionary<string, ColFile> cols = new Dictionary<string, ColFile>();
        float accumulator;
        // Exits fire only after the hero has stood outside every trigger once since the last arrival, so an
        // arrival point that collision pushes into a trigger cannot bounce the hero straight back.
        bool exitsArmed = true;
        float prevX, prevY, prevHeading;
        Vec3 prevTarget, prevEye;

        public static PlaySession Start(IFileSystem fs, LevelTerrain level, LevelObjects objects)
        {
            PlaySession s = new PlaySession();
            s.Files = fs;
            Soulbringer.World.OriginalSave.UseFiles(fs);
            s.Motion = new MotionLibrary(fs, "male");
            s.Skeleton = LimbSkeleton.Parse(fs.ReadAllText("mcap/male/SET.TY8"));
            s.HeroAnim = new HeroAnimator(s.Motion);
            s.PickEntries = Soulbringer.Interaction.PickMotion.Load(fs, s.Motion, "male");
            s.World = WorldState.NewGame(fs);
            if (fs.Exists("data/obj.dat"))
                s.Items = Soulbringer.Items.ItemCatalog.Load(fs);
            s.World.GiveStartingItems(fs, s.Items);
            s.Combat = Soulbringer.Combat.CombatSystem.Create(s, fs);
            s.Combat.Combos = s.World.Combos;   // the sequence slots save with the world (MACSTART)
            s.Combat.ComboLoopRow = k => s.World.ComboBook != null ? s.World.ComboBook.Loop(k) : -1;
            if (fs.Exists("data/lang/english/e_panel.uni"))
                s.PanelText = Soulbringer.Formats.Text.LangText.Read(fs.ReadAllBytes("data/lang/english/e_panel.uni"), 'e');
            s.EnterLevel(level, objects, null);
            return s;
        }

        // Makes `level` the current level and places the hero at the tele.dat/spos.dat record `pointName` (its
        // arrival point, TelePoints.ArrivalPoint), or at the level's start point when null. Level exits and
        // --gotomap come here. was: misc_level_load_with_loading_screen -> game_local_teleport_place_player (0x5487c8)
        public void EnterLevel(LevelTerrain level, LevelObjects objects, string pointName)
        {
            bool travel = !loadingWorld && Level != null;
            LeaveLevel();
            // The files' persons change level as the original's do: the left level's table goes to its limbo slot,
            // the entered level's slot comes back (level_unload_objects_to_limbo 0x58eec0, level_finish_load_and_init
            // 0x58f810), so a save made here has this level's persons in PSTART.
            if (travel && World.Base != null)
                Soulbringer.World.OriginalSave.MovePersons(World, World.Base, level.Directory, Script != null ? Script.Engine.GameTime : World.GameTime);
            if (!loadingWorld)
            {
                World.GlowFountains.Clear();
                World.MineCarts.Emitters.Clear();
            }
            Level = level;
            World.Compass.EnterLevel(level);
            Objects = objects;
            scriptAreas = OriginalBugFixes.ScriptAreas(level, objects);
            Ground = new LevelGround(level);
            Lights = new LightGrid(level.Map, level.Features);
            Doves = new DoveFlock(Ground, level.Map.Width, level.Map.Height);   // level_finish_load_and_init clears them
            Strikes.Clear();
            Camera.Regions = level;
            Occluders.Clear();   // NF-036: ids are per level
            Collision = new CollisionWorld();
            // Terrain cells (hcoll.dat, invis.dat, features) and map edges (docs/mechanics/movement.md A7a).
            Collision.AddTerrainCells(level.Map, level.Features, OriginalBugFixes.CollisionHcoll(level, objects, OriginalJettyHole, OriginalPillarHole),
                objects != null ? objects.Invis : null);
            Sight = SightMap.Build(level.Map, level.Features, OriginalBugFixes.CollisionHcoll(level, objects, OriginalJettyHole, OriginalPillarHole),
                objects != null ? objects.Invis : null);
            ShapeCount = 0;
            cols.Clear();
            if (Combat != null)
            {
                // The persons placed on this level earlier in the session come back as they were left (alive where
                // they stood, or dead), as the original keeps each level's person table; scripts that place
                // them only once (gd_PLACED_ER_BRIGAND_2) rely on it. A loaded save fills it (RestorePersons).
                Combat.ClearScrollEffects();
                Combat.Particles = new Soulbringer.Fx.ParticleSystem(); // original level-load FX pool reset
                Combat.Projectiles.Clear();
                Combat.Numbers.Active.Clear();
                Combat.PendingRanged = null;
                Combat.Hero.Ranged = null;
                Combat.Npcs.Clear();
                List<Soulbringer.Combat.Fighter> kept;
                if (levelPersons.TryGetValue(level.Directory, out kept))
                    Combat.Npcs.AddRange(kept);
                // the alignment table (CHARINFO +0x18) is by name and outlives the level: a person parked here takes
                // what SetGoodBad last gave it, wherever the command ran (obj_restore_saved_person 0x545d88 builds
                // the AI body's side flag from it)
                foreach (Soulbringer.Combat.Fighter f in Combat.Npcs)
                {
                    bool good;
                    if (World.Alignments.TryGetValue(f.Name, out good))
                        f.Good = good;
                }
                // a loaded save's effect-queue entries go to the persons they were saved for (MISCSTART keeps the owner
                // names, save_read_game_file 0x598190); an absent owner's entry waits, as in the original, for the tick
                Combat.ResolveLoadedObjectEffects();
                // a loaded save's buffs and curses on this level's persons (MISCSTART stat modifiers not named "P")
                if (loadingWorld)
                    Combat.ImportNpcModifiers(World.NpcModifiers);
                // a loaded save's fire / burn boxes, daze sparks and vomit (EMSTART; the level-load reset above
                // cleared the pool, the save's entries come back with the save)
                if (loadingWorld && World.FxEmitters != null)
                    Combat.Particles.ImportSaved(World.FxEmitters,
                        n => n == "P" ? Combat.Hero : Combat.Find(n), Skeleton);
                // restored AddBigFire boxes keep their 0x4f3fc0 light at the box centre (ground + 25)
                if (loadingWorld && World.FxEmitters != null && Lights != null)
                    foreach (Soulbringer.Fx.ParticleSystem.FireEmitter f in Combat.Particles.FireEmitters)
                        if (f.Permanent && f.SaveRecord != null)
                            Lights.Lights.Add(new PointLight((int)f.X, (int)f.Y, (int)f.Height + LightGrid.FireHeight,
                                LightGrid.FireIntensity, true, "AddBigFire"));
                // persons restored from a save stand on this level's ground
                foreach (Soulbringer.Combat.Fighter f in Combat.Npcs)
                    f.Mover.Z = Ground.GroundHeight(f.Mover.X, f.Mover.Y);
            }
            WalkingTo = false;
            GroundClick.Cancel();
            Pick = null;
            PendingLevel = null;
            PendingPoint = null;
            Doors = new DoorSet();
            DoorMeshes.Clear();
            if (objects != null)
            {
                Doors = DoorSet.Bind(objects, World.Doors);
                if (Files != null) Models = new ObModelCache(Files, level.Directory);
            }
            World.MineCarts.Bind(this);
            if (objects != null && Files != null) LoadCollision(Files, objects);
            doorCollision = new CollisionWorld();
            doorCollision.MinX = doorCollision.MinY = float.MinValue;
            Collision.Extra = doorCollision;
            RebuildDoors();
            // nwobj.dat objects of this level not placed yet (a new game's herbs, mushrooms...), then this level's
            // map items and usable objects. was: script_load_map_script_and_enter (0x596d04)
            World.WorldObjects.SpawnForLevel(level.Directory, Items, Ground, World.MapItems);
            BuildUsableObjects();
            RebuildItems();
            float x, y, heading;
            PointRecord start = pointName != null ? FindPoint(pointName) : null;
            if (start != null)
            {
                int ax, ay;
                TelePoints.ArrivalPoint(start, out ax, out ay);
                x = ax;
                y = ay;
                heading = start.Angle;
            }
            else
            {
                start = level.StartPoint();
                // maps.dat start names may refer to tele.dat rectangles (newhex's NX_HEXSTONE).
                // Default entry uses the same interior arrival as a named teleport, never its corner.
                // was: game_local_teleport_place_player (0x5487c8), misc_rect_pick_point_by_angle (0x549c8c)
                if (start != null)
                {
                    int ax, ay;
                    TelePoints.ArrivalPoint(start, out ax, out ay);
                    x = ax;
                    y = ay;
                }
                else
                {
                    x = level.Map.Width * 128;
                    y = level.Map.Height * 128;
                }
                heading = start != null ? start.Angle : 0;
            }
            LevelRevision++;
            // Through an exit (interaction.md B, "Arrival") or at the level's start point: the hero faces the record's
            // angle and the camera settles 36 degrees off the hero's front on a random side (Teleport), as the original.
            Teleport(x, y, heading);
            exitsArmed = false;
            bool loaded = loadingWorld;
            if (loadingWorld)
            {
                loadingWorld = false;
                if (World.HasPosition)
                    Teleport(World.X, World.Y, World.Heading, World.Heading);
            }
            Soulbringer.Play.PlayEvents.Emit("level", level.Directory, loaded ? "load" : travel ? "travel" : "start");
            // The level script's entry blocks (SETUP, EnteringMap, TempSetup: fires, weather, characters); a loaded
            // game runs no SETUP (ScriptWorld.EnterLevel).
            if (Script != null)
            {
                Dictionary<Soulbringer.Combat.Fighter, Soulbringer.Scripting.ScriptControl> before = SavedControlsBeforeEntry();
                Script.EnteredByLoad = loaded;
                Script.EnterLevel();
                // the hero's daze (s_rebuild.sav "daze"), after the entry blocks so a setup override does not end it
                if (loaded && Combat != null && World.HeroDazeSeconds > 0)
                    Combat.RestoreHeroDaze(World.HeroDazeSeconds);
                // a loaded save's controllers (s_rebuild.sav): the persons go on with what they were doing.
                // The save's own level: replayed after the entry blocks (the original loads s_ai.sav before
                // EnteringMap and TempSetup, save_read_game_file 0x598190). A level entered later (travel after a
                // load): an order the entry blocks gave the person wins, as the original restores the level's persons, ai controllers included, before it
                // runs them (level_finish_load_and_init 0x58f810: obj_restore_saved_person 0x545d88, then
                // script_load_map_script_and_enter 0x596d04). Replayed over them, a save made away from nforest
                // before the Hex put ANDRUS back on his AndrusActions chores over SETUP's `MeleeAttack ANDRUS`:
                // he walked off to pAN_WORK1 while Tamaran fought him.
                if (Combat != null)
                    foreach (Soulbringer.Combat.Fighter f in Combat.Npcs)
                    {
                        bool fromSave = f.FromSave;
                        f.FromSave = false;
                        if (!loaded && OrderedOnEntry(f, before))
                        {
                            f.SavedControl = null;
                            continue;
                        }
                        // An original save (or a rebuild save without its sidecar record) keeps the person's
                        // playback only in s_ai.sav, whose orders the rebuild does not read: a body the level's
                        // placement block captured once (ravint1 ELSBETH_BODY cF_TALK_THEN_DIE) stood up idle.
                        if (f.SavedControl == null && fromSave && f.Alive())
                            f.SavedControl = Script.AuthoredCapture(Level.Directory, f.Name);
                        if (f.SavedControl == null)
                            continue;
                        Script.RestoreControl(f, f.SavedControl);
                        f.SavedControl = null;
                    }
            }
        }

        // The controller slots of the persons a loaded save's controller waits for (Fighter.SavedControl / FromSave),
        // as they are before the entry blocks run.
        Dictionary<Soulbringer.Combat.Fighter, Soulbringer.Scripting.ScriptControl> SavedControlsBeforeEntry()
        {
            Dictionary<Soulbringer.Combat.Fighter, Soulbringer.Scripting.ScriptControl> slots =
                new Dictionary<Soulbringer.Combat.Fighter, Soulbringer.Scripting.ScriptControl>();
            if (Combat == null)
                return slots;
            foreach (Soulbringer.Combat.Fighter f in Combat.Npcs)
                if (f.SavedControl != null || f.FromSave)
                    slots[f] = f.Actor != null ? f.Actor.Control : null;
            return slots;
        }

        // Whether the entry blocks gave f a new controller (MeleeAttack, a walk, a capture ...).
        static bool OrderedOnEntry(Soulbringer.Combat.Fighter f,
            Dictionary<Soulbringer.Combat.Fighter, Soulbringer.Scripting.ScriptControl> before)
        {
            Soulbringer.Scripting.ScriptControl was;
            if (f.Actor == null || f.Actor.Control == null || !before.TryGetValue(f, out was))
                return false;
            return f.Actor.Control != was;
        }

        // Leaving the current level: its doors go back to the world table, doors still moving snap to their end
        // state and each door's state is copied to the same-named doors of other levels (the far side of an arch).
        // was: level_unload_objects_to_limbo (0x58eec0) -> door_table_sync_states (0x4873c0)
        // The areas.dat rectangles INAREA tests: the loaded ones, with the approved OB-017 platform unless it is off.
        public List<AreaRecord> ScriptAreas()
        {
            if (OriginalNearWellArea || scriptAreas == null)
                return Objects != null ? Objects.Areas : null;
            return scriptAreas;
        }

        void LeaveLevel()
        {
            if (Level == null || loadingWorld)
                return;
            Doors.Store();
            World.MineCarts.Save(World.MineCarts.Saved);
            World.Doors.Sync(Level.Directory);
            if (Combat != null)
            {
                Combat.DropNpcModifiers();     // only "P" records cross a level change (0x58eec0)
                Combat.DropNpcObjectEffects(); // and only "P" effect-queue entries (0x58eec0)
                levelPersons[Level.Directory] = new List<Soulbringer.Combat.Fighter>(Combat.Npcs);
            }
            StorePersons(Level.Directory);
            World.LeftLevelSinceBase = true;
        }

        // ---- persons kept per level (World.Persons) ----

        // The live persons of `level` back into World.Persons: position, hp, dead (what a save writes).
        void StorePersons(string level)
        {
            List<Soulbringer.Combat.Fighter> list;
            if (Combat != null && Level != null && string.Equals(level, Level.Directory, StringComparison.OrdinalIgnoreCase))
                list = Combat.Npcs;
            else if (!levelPersons.TryGetValue(level, out list))
                list = null;
            if (list != null)
            {
                foreach (Soulbringer.Combat.Fighter f in list)
                    StorePerson(level, f);
            }
        }

        // One live person of `level` into World.Persons, its backpack (Carried: GameObj +0x100) and held item included.
        void StorePerson(string level, Soulbringer.Combat.Fighter f)
        {
            if (f.IsHero)
                return;
            SavedPerson p = World.Persons.Get(level, f.Name);
            p.Carried = new List<Soulbringer.Items.Item>(f.Carried);
            p.Weapon = f.Stowed != null ? f.Stowed : f.Weapon;   // the bow in hand is in Carried
            p.X = f.Mover.X;
            p.Y = f.Mover.Y;
            p.Heading = f.Mover.Heading;
            p.Fall = f.Dead ? f.Fall : 0;
            p.HeldMotion = f.Dead ? null : HeldCapture(f);
            if (f.Dead || p.HeldMotion != null)
                p.Heading = AnimationPlayer.NormalizeAngle(p.Heading + f.Anim.RestingTurn());   // as it lies, not as it stood
            p.HasPosition = true;
            // Authored corpses such as Horath have zero HP without passing through Die.
            // HP is authoritative (objmgr_person_name_not_alive 0x5f6d64); saving
            // must not turn them into living actors with one HP.
            p.Hp = f.Dead ? 0 : f.Hp;
            p.HpMax = f.HpMax;
            p.ExperienceValue = f.ExperienceValue;
            p.HasExperienceValue = true;
            p.Removed = false;
            p.Frozen = f.Frozen;
            p.ScriptFlags = Soulbringer.Scripting.ScriptWorld.PersonFlags(f);
            p.McapTime = f.InMcap() ? f.Anim.Player.Time : -1;
            if (f.Actor != null)
                p.Control = f.Actor.SaveControl();
            else
                p.Control = f.SavedControl;   // null: placed anew without orders; an earlier namesake's routine is not its own
        }

        // The finished Capture whose last frame a person still holds (Elsbeth on her table, a kneeling Andrus).
        static string HeldCapture(Soulbringer.Combat.Fighter f)
        {
            const string special = "special/";
            ClipRef c = f.Anim != null ? f.Anim.Player.Current : null;
            if (c == null || !f.Anim.Player.Ended || f.InMcap() || f.Anim.Busy() || !c.Name.StartsWith(special, StringComparison.Ordinal))
                return null;
            return c.Name.Substring(special.Length);
        }

        // World.Persons -> the per-level live persons: every person whose cinfo archetype names a model (fighting
        // or peaceful, docs/mechanics/person-control.md); the rest stay in World.Persons only (ISDEAD- / ONMAP- read them). Persons without a decoded position are not placed.
        // was: save_read_game_file (0x598190: g_obj_table) and obj_restore_saved_person (0x545d88: limbo, on entry)
        void RestorePersons(WorldState w)
        {
            foreach (SavedPerson p in w.Persons.Persons)
            {
                if (!p.HasPosition || p.Removed)
                    continue;
                if (Combat == null)
                    continue;
                Soulbringer.Formats.Text.CharacterProfile prof = Combat.ProfileOfPerson(p.Name);
                if (prof == null || prof.Model == null)
                    continue;
                List<Soulbringer.Combat.Fighter> list;
                if (!levelPersons.TryGetValue(p.Level, out list))
                {
                    list = new List<Soulbringer.Combat.Fighter>();
                    levelPersons[p.Level] = list;
                }
                list.Add(RestoreFighter(p, prof));
            }
        }

        // A fighter as the save left it: no loot roll (its kit is the saved one), dead ones lying in a fall pose.
        Soulbringer.Combat.Fighter RestoreFighter(SavedPerson p, Soulbringer.Formats.Text.CharacterProfile prof)
        {
            Soulbringer.Combat.Fighter f = new Soulbringer.Combat.Fighter();
            f.Name = p.Name;
            f.Profile = prof;
            f.ExperienceValue = p.HasExperienceValue ? p.ExperienceValue : prof.Numbers[0];
            f.Good = prof.Ints[1] != 0;
            bool good;
            if (World.Alignments.TryGetValue(p.Name, out good))
                f.Good = good;   // the save's CHARINFO +0x18 (SetGoodBad), not the archetype's
            f.Model = World.PersonModel(p.Name, prof.Model);
            f.Mover = new PlayerMover();
            f.Mover.Params.Radius = Soulbringer.Combat.CombatSystem.BodyRadius;
            f.Mover.Params.StepUp = int.MaxValue;
            f.Mover.X = f.HomeX = p.X;
            f.Mover.Y = f.HomeY = p.Y;
            f.Mover.Heading = f.HomeHeading = p.Heading;
            // The save's GameObj keeps the attributes its first spawn copied from cinfo (0x613ff0). SavedPerson does
            // not carry them (the original record has them at +0x18, PersonRecord.Attr), so the archetype's again.
            Soulbringer.Combat.CombatSystem.SetSpawnStats(f, prof);
            f.Anim = Combat.CreateAnimator(prof);
            f.Anim.SpeedStat = f.Speed;
            f.HpMax = p.HpMax > 0 ? p.HpMax : (prof.Numbers[3] > 0 ? prof.Numbers[3] : 10);
            f.Hp = p.Hp;
            f.MaterialKind = Soulbringer.Combat.CombatSystem.MaterialOf(prof.Ints[4]);
            Soulbringer.Formats.Text.Macro m;
            if (prof.Macro != null && Combat.Macros.TryGetValue(prof.Macro, out m))
                f.Macro = m;
            bool posed = p.McapTime >= 0 || HeldMcap(p.Name);
            if (p.Dead && (posed || prof.Numbers[3] != 0))   // Alvaris was made without health and never fell: he stands
            {
                f.Dead = true;
                f.Hp = 0;
                f.Fall = Math.Max(1, p.Fall);
                f.Frozen = p.Frozen;
                // whatever its record still holds stays with it (a death in the game emptied it already)
                f.Carried.AddRange(p.Carried);
                f.Ai = Soulbringer.Combat.FighterAi.None;
                f.Anim.ActionRate = 0;
                // An mcap "freeze" body (Horath, DEAD_ADV_n, DEAD_CREDO) never left its SetMCap frame: s_ai
                // restores that playback, not a fall.
                if (posed && Combat.PoseMcap(f))
                {
                    if (p.McapTime >= 0)
                        f.Anim.Player.Time = Math.Min(p.McapTime, f.Anim.Player.Current.FrameCount - 1);
                    return f;
                }
                // ai_actor_load_from_file (0x10051a60) restores playback and sampled joints,
                // including the terminal dead pose. No new fall or standing-pose correction.
                ClipRef fall = f.Anim.Library.Resolve("norm", "fall" + f.Fall, false);
                f.Anim.Lie(fall, fall.FrameCount - 1, true);
                f.Anim.Player.Ended = true;
                return f;
            }
            f.Weapon = p.Weapon;
            if (f.Weapon == null && prof.HeldItem != null && Items != null)
            {
                Soulbringer.Formats.Items.ItemDef d = Items.Find(prof.HeldItem);
                if (d != null)
                    f.Weapon = Soulbringer.Items.Item.Create(d, p.Name, 1);
            }
            f.Anim.Player.StaffWeapon = Combat.Moves.StaffLayout(f.Weapon == null ? null : f.Weapon.Def);
            f.Carried.AddRange(p.Carried);
            f.Ai = Soulbringer.Combat.FighterAi.Wander;
            f.SavedControl = p.Control;
            f.FromSave = true;
            f.Frozen = p.Frozen;
            Soulbringer.Scripting.ScriptWorld.SetPersonFlags(f, p.ScriptFlags);
            // still in its mcap capture (a stemple skeleton not yet risen; s_rebuild.sav "pose") or a "freeze" body
            if (posed && Combat.PoseMcap(f) && p.McapTime >= 0)
                f.Anim.Player.Time = Math.Min(p.McapTime, f.Anim.Player.Current.FrameCount - 1);
            return f;
        }

        // A person whose SetMCap entry is "freeze": placed with `PlaceC ... mcap`, it holds that frame for good, so its
        // saved actor playback (s_ai, ai_actor_load_from_file 0x10051a60) is that frame. The rebuild's sidecar does not
        // keep playback; the pose follows from chars.s.
        bool HeldMcap(string name)
        {
            Soulbringer.Combat.PersonMcap m;
            return Combat != null && Combat.Mcaps.TryGetValue(name, out m) && !m.Run;
        }

        // ResetStats: person_remove_by_name (0x5f5d24) deletes the live person of that name, else the first parked
        // record of that name on any level (searched in level-slot order, the limbo slot last). The files' record goes
        // too (OriginalSave.DeletePerson). True when one was removed.
        public bool RemovePersonFirst(string name)
        {
            if (Combat != null)
            {
                Soulbringer.Combat.Fighter f = Combat.Find(name);
                if (f != null)
                {
                    Combat.Npcs.Remove(f);
                    ForgetPerson(name);
                    if (Level != null)
                        OriginalSave.DeletePerson(World, World.Base, Level.Directory, name);
                    return true;
                }
            }
            foreach (string level in LevelsInSlotOrder())
            {
                SavedPerson p = World.Persons.Find(level, name);
                if (p == null || p.Removed || (Level != null && string.Equals(p.Level, Level.Directory, StringComparison.OrdinalIgnoreCase)))
                    continue;
                p.Removed = true;
                List<Soulbringer.Combat.Fighter> list;
                if (levelPersons.TryGetValue(p.Level, out list))
                    list.RemoveAll(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                OriginalSave.DeletePerson(World, World.Base, p.Level, name);
                return true;
            }
            return false;
        }

        // The levels persons are kept on, in the original's slot order: paths.dat's levels, the limbo slot past them
        // (WorldState.LimboLevel), then any other the store knows (a save's unnamed groups).
        List<string> LevelsInSlotOrder()
        {
            List<string> order = new List<string>(World.LevelSlots);
            order.Add(World.LimboLevel());
            HashSet<string> seen = new HashSet<string>(order, StringComparer.OrdinalIgnoreCase);
            foreach (SavedPerson p in World.Persons.Persons)
                if (p.Level != null && seen.Add(p.Level))
                    order.Add(p.Level);
            foreach (string level in levelPersons.Keys)
                if (seen.Add(level))
                    order.Add(level);
            return order;
        }

        // RemoveC (otherLevels false) / the first half of KillC (true): the person leaves this level for the limbo slot
        // past the levels with everything it carries (the 0x278 record is the GameObj copy, backpack included; map
        // x/y and heading 0), where PlaceC on any level finds it again (TakeParkedPerson). With `otherLevels` a person
        // parked on another level is moved there. was: obj_send_to_limbo_by_name (0x5f61a4: the person must be on the
        // table) and obj_send_to_limbo_by_name_current_level (0x4d92d4)
        public void SendToLimbo(string name, bool otherLevels)
        {
            if (Level == null || string.Equals(name, Soulbringer.Formats.Save.SaveLimbo.Hero, StringComparison.OrdinalIgnoreCase))
                return;   // the hero is not modelled as a table person here (blands.s RemoveC P: a cutscene)
            string limbo = World.LimboLevel();
            double now = Script != null ? Script.Engine.GameTime : World.GameTime;
            Soulbringer.Combat.Fighter f = Combat != null ? Combat.Find(name) : null;
            string from = null;
            if (f != null && !f.IsHero)
            {
                Combat.Npcs.Remove(f);
                from = Level.Directory;
            }
            else if (otherLevels && f == null)
                f = TakeFromOtherLevel(name, out from);
            else
                f = null;
            bool onTable = from == Level.Directory || (f == null && SavedPersonHere(name) != null);
            if (onTable)
                ForgetPerson(name);
            if (World.Base != null && (onTable || otherLevels))
                OriginalSave.SendToLimbo(World, World.Base, Level.Directory, name, otherLevels, now);
            if (f == null)
                return;
            f.Mover.X = f.HomeX = 0;
            f.Mover.Y = f.HomeY = 0;
            f.Mover.Heading = f.HomeHeading = 0;
            f.Mover.Speed = 0;
            f.Mover.State = MoveState.Idle;
            List<Soulbringer.Combat.Fighter> list;
            if (!levelPersons.TryGetValue(limbo, out list))
            {
                list = new List<Soulbringer.Combat.Fighter>();
                levelPersons[limbo] = list;
            }
            list.RemoveAll(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
            list.Add(f);
            StorePerson(limbo, f);
        }

        // The person `name` kept on a level other than this one and the limbo slot (first in slot order), taken out of
        // it; null when none. `from`: its level.
        Soulbringer.Combat.Fighter TakeFromOtherLevel(string name, out string from)
        {
            from = null;
            string limbo = World.LimboLevel();
            foreach (string level in LevelsInSlotOrder())
            {
                List<Soulbringer.Combat.Fighter> list;
                if (string.Equals(level, limbo, StringComparison.OrdinalIgnoreCase) || string.Equals(level, Level.Directory, StringComparison.OrdinalIgnoreCase)
                    || !levelPersons.TryGetValue(level, out list))
                    continue;
                Soulbringer.Combat.Fighter f = list.Find(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
                if (f == null)
                    continue;
                list.Remove(f);
                SavedPerson s = World.Persons.Find(level, name);
                if (s != null)
                    s.Removed = true;
                from = level;
                return f;
            }
            return null;
        }

        // KillC: to limbo, then person_remove_by_name deletes the first record of that name (the one just parked,
        // unless another level holds the name too). was: script_handler_character_dialog_door_commands (0x5eb490)
        public void KillPerson(string name)
        {
            SendToLimbo(name, true);
            RemovePersonFirst(name);
        }

        // SwapObj id model: the placement given rtr.dat id `id` at level load (xform_set_message_and_id_by_pos_and_model_name
        // 0x49ea2c) takes the level model `model` (xform_set_model_by_names 0x557258); false when either is unknown.
        public bool SwapObject(string id, string model)
        {
            if (Objects == null)
                return false;
            int placement = RtrPlacement(id);
            int m = -1;
            for (int i = 0; i < Objects.Models.Count && m < 0; i++)
                if (string.Equals(Objects.ModelName(i), model, StringComparison.OrdinalIgnoreCase))
                    m = i;
            if (placement < 0 || m < 0)
                return false;
            if (Objects.Placements[placement].ModelIndex == m)
                return true;
            Objects.Placements[placement].ModelIndex = m;
            BuildUsableObjects();
            RegionRevision++;   // the host rebuilds the static object meshes
            return true;
        }

        // rtr.dat record -> placement index, matched once per level before any swap (x, y and model name).
        LevelObjects rtrFor;
        List<int> rtrPlacement;

        int RtrPlacementOf(RtrRecord r)
        {
            if (rtrFor != Objects)
            {
                rtrFor = Objects;
                rtrPlacement = new List<int>();
                foreach (RtrRecord q in Objects.Rtr)
                {
                    int at = -1;
                    for (int i = 0; i < Objects.Placements.Count && at < 0; i++)
                    {
                        ObjectPlacement p = Objects.Placements[i];
                        if (p.X == q.X && p.Y == q.Y && string.Equals(Objects.ModelName(p.ModelIndex), q.Model, StringComparison.OrdinalIgnoreCase))
                            at = i;
                    }
                    rtrPlacement.Add(at);
                }
            }
            return rtrPlacement[Objects.Rtr.IndexOf(r)];
        }

        int RtrPlacement(string id)
        {
            foreach (RtrRecord r in Objects.Rtr)
                if (string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    int at = RtrPlacementOf(r);
                    if (at >= 0)
                        return at;
                }
            return -1;
        }

        // A script took the person off the map (RemoveC).
        public void ForgetPerson(string name)
        {
            if (Level == null)
                return;
            SavedPerson p = World.Persons.Find(Level.Directory, name);
            if (p != null)
                p.Removed = true;
        }

        // The saved record of a person of the current level that is not live here (not modelled by the rebuild):
        // null when the world does not know one.
        public SavedPerson SavedPersonHere(string name)
        {
            if (Level == null)
                return null;
            SavedPerson p = World.Persons.Find(Level.Directory, name);
            return p != null && !p.Removed ? p : null;
        }

        // The levels that hold a person named `name` (the current one first, then the kept levels; the limbo slot
        // counts as a level). The original keeps one object per placed person: more than one entry is a duplicate.
        public List<string> LevelsHolding(string name)
        {
            List<string> r = new List<string>();
            if (Combat != null && Level != null && Combat.Find(name) != null)
                r.Add(Level.Directory);
            foreach (KeyValuePair<string, List<Soulbringer.Combat.Fighter>> e in levelPersons)
            {
                if (Level != null && string.Equals(e.Key, Level.Directory, StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (Soulbringer.Combat.Fighter f in e.Value)
                    if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        r.Add(e.Key);
                        break;
                    }
            }
            return r;
        }

        // Level directory -> its persons when the hero left it (filled from a loaded save too; World.Persons is the saved form).
        Dictionary<string, List<Soulbringer.Combat.Fighter>> levelPersons =
            new Dictionary<string, List<Soulbringer.Combat.Fighter>>(StringComparer.OrdinalIgnoreCase);

        // Script commands IDoorOpen/IDoorClosed/IDoorLocked: every door `name` of every level is set to `state` at once
        // (current-level doors re-posed). False when no door has that name. was: door_reset_closed_by_name (0x488f94),
        // door_set_open_by_name (0x488874), door_force_open_by_name (0x488144)
        public bool SetDoorsByName(string name, DoorState state)
        {
            Doors.Store();
            int n = World.Doors.SetAll(name, state);
            if (Doors.Load())
                RebuildDoors();
            return n > 0;
        }

        // A spos.dat point or a tele.dat record by name.
        public PointRecord FindPoint(string name)
        {
            PointRecord p = PointRecord.Find(Level.Points, name);
            if (p == null && Objects != null)
                p = Objects.FindPoint(name);
            return p;
        }

        // PlaceC: a person of the level scripts at (x, y) from its AddCharacter archetype's cinfo profile (model,
        // portrait, held item, good / bad); null when it has no profile with a model. A person of that name parked on
        // another level is taken from there (the next branch of obj_place_or_spawn_by_name 0x5c9640): Bane and the
        // Blood Kin mustered in shadpass march into blood and are gone from the pass. A person already on the level is
        // only moved there (the first branch, obj_move_render_object_to_free_pos 0x6139e0): it keeps its hp, its
        // state and what it carries. Before, it was spawned anew from the profile, which dropped an AwardOb item
        // (faith SETUP takes Barthelago from limbo for pBARTH_INTRO, then places him again at the hex stone).
        public Soulbringer.Combat.Fighter PlacePerson(string name, float x, float y, float heading)
        {
            if (Combat == null)
                return null;
            FreePlacementSpot(ref x, ref y, heading);
            Soulbringer.Combat.Fighter live = Combat.Find(name);
            if (live != null)
            {
                live.Mover.X = live.HomeX = x;
                live.Mover.Y = live.HomeY = y;
                live.Mover.Heading = live.HomeHeading = heading;
                live.Mover.Z = Ground != null ? Ground.GroundHeight(x, y) : 0;
                if (Level != null)
                    DropOtherCopies(name, Level.Directory);
                return live;
            }
            Soulbringer.Combat.Fighter parked = TakeParkedPerson(name);
            if (parked != null && Level != null)
                DropOtherCopies(name, Level.Directory);
            if (parked != null)
            {
                parked.Mover.X = parked.HomeX = x;
                parked.Mover.Y = parked.HomeY = y;
                parked.Mover.Heading = parked.HomeHeading = heading;
                parked.Mover.Z = Ground != null ? Ground.GroundHeight(x, y) : 0;
                parked.Mover.Speed = 0;
                parked.Mover.State = MoveState.Idle;
                parked.Queue.Clear();
                parked.Target = null;
                Combat.Npcs.Add(parked);
                return parked;
            }
            Soulbringer.Formats.Text.CharacterProfile p = Combat.ProfileOfPerson(name);
            if (p == null || p.Model == null)
                return null;
            return Combat.Spawn(name, p, x, y, heading);
        }

        public const float PlacementStep = 10.0f;      // doubles 0x368eb08 / 0x368eb10 (0x369e098 / 0x369e0a0, 0x368b948 / 0x368b950)
        public const int PlacementRandomTries = 4096;  // the original retries random cell centres forever

        // Moves a person's placement spot off collision, as the original does on every person placement: the spot
        // is tried as given; when the person's body (radius 50) would overlap a wall there, the spot steps 10 units
        // at a time along (sin heading, cos heading) until it is free, and when that walk comes within 50 of the
        // map edge, random cell centres ((rand * (W - 10) / 32768 + 4) * 256 + 128) are tried until one is free.
        // So a PlaceC point inside a blocked area puts the person on the nearest free ground in its facing
        // direction: ravint1's RKI_BODY_2 at pBODY_2 (down in the sewer drain, angle 0) stands on the south walkway
        // 620 units further (the original: 19459,37183 right after entry), RKI_BODY_3 at pBODY_3 2420 units south,
        // mires2's MIRE_EVIL_06 / 09 3160 / 4790 units south; the mine's ASM_GUARD_8 and ASM_MINER_5..7 (inside
        // solid rock, angle 0, nothing free before the map edge) at random cell centres, as in the original.
        // The free test is the level's collision (terrain cells, placed objects, doors). The original's box test
        // (ai 0x100035b0 -> ai_obj_test_bbox_overlap_any ai 0x1001a930) also counts the other persons' boxes;
        // here persons placed on top of each other are pushed apart by SeparateActors instead.
        // was: obj_create_render_object_at_free_pos (0x582a70), obj_move_render_object_to_free_pos (0x6139e0),
        // obj_place_at_map_pos (0x54bc80): renderer +0x3c (ai_map_add_box_obj_at_angle_with_flags, size 0x32)
        public void FreePlacementSpot(ref float x, ref float y, float heading)
        {
            if (Collision == null || Collision.CellsWide <= 0 || Collision.CellsHigh <= 0)
                return;
            float r = Soulbringer.Combat.CombatSystem.BodyRadius;
            if (!Collision.MovementOverlaps(x, y, r))
                return;
            double fx = x, fy = y;
            double sx = Math.Sin(heading) * PlacementStep, sy = Math.Cos(heading) * PlacementStep;
            float right = Collision.CellsWide * 256.0f, bottom = Collision.CellsHigh * 256.0f;   // (g_map_width - 1) << 8
            for (;;)
            {
                fx += sx;
                fy += sy;
                if (fx - r < 0 || fy - r < 0 || fx + r >= right || fy + r >= bottom)
                    break;
                int ix = (int)fx, iy = (int)fy;
                if (!Collision.MovementOverlaps(ix, iy, r))
                {
                    x = ix;
                    y = iy;
                    return;
                }
            }
            // Walked off the map: random in-bounds cell centres until one is free.
            int wr = Collision.CellsWide + 1 - 10, hr = Collision.CellsHigh + 1 - 10;
            if (wr <= 0 || hr <= 0)
                return;
            for (int i = 0; i < PlacementRandomTries; i++)
            {
                int rx = (int)(Rand.Next() * (float)wr * 3.0517578125e-05f);
                int ry = (int)(Rand.Next() * (float)hr * 3.0517578125e-05f);
                float px = (rx + 4) * 256.0f + 128.0f, py = (ry + 4) * 256.0f + 128.0f;
                if (!Collision.MovementOverlaps(px, py, r))
                {
                    x = px;
                    y = py;
                    return;
                }
            }
        }

        // The person `name` kept on another level (alive or a body), removed from that level's persons; null when no
        // other level holds one. It comes with what it carries (the record's backpack: Barthelago's scroll, RemoveC'd in
        // the sewers and placed at Madrigal's hex stone). Levels in slot order, the limbo slot (RemoveC) last; the
        // files' record moves into PSTART with it. was: the stash loop of obj_place_or_spawn_by_name (0x5c9640: every
        // level slot's 0x278-byte records, the record is deleted from its slot)
        Soulbringer.Combat.Fighter TakeParkedPerson(string name)
        {
            foreach (string level in LevelsInSlotOrder())
            {
                List<Soulbringer.Combat.Fighter> list;
                if ((Level != null && string.Equals(level, Level.Directory, StringComparison.OrdinalIgnoreCase))
                    || !levelPersons.TryGetValue(level, out list))
                    continue;
                Soulbringer.Combat.Fighter f = list.Find(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
                if (f == null)
                    continue;
                list.Remove(f);
                SavedPerson s = World.Persons.Find(level, name);
                if (s != null)
                    s.Removed = true;
                if (Level != null)
                    OriginalSave.TakeParked(World, World.Base, level, Level.Directory, name);
                if (f.Actor != null)
                    f.Actor.ReleaseToPlayer();
                // The stash record is the GameObj copy only (0x1d0 bytes + slot arrays): the person's ai controller
                // stays with the level it left. A loaded save's controller for that level (s_rebuild.sav, replayed
                // on entering it) goes too: replayed here after the entry scripts, faith1's idle routine for ELRIC
                // (Filter Timeout 5 Wander + captures, SequenceRandomlySelects, never completes) replaced
                // StartBartsAssault's EngageAndFace walk, and both waits on him ran into their 30 s timeouts.
                f.SavedControl = null;
                f.FromSave = false;
                return f;
            }
            return null;
        }

        // A person is drawn only when the .rom region under it is the current region (exactly: no shared-region-5
        // exception, unlike placed models) and it is not MakeInvisible: hadesrim's statue persons (Necronom model)
        // stay hidden, and a person inside a house is not drawn from outside. was: gfx_draw_actor_item_and_run_effect_lists
        // (0x4f9790) / _with_depth_bucket (0x4f9a70): terrain_get_cell_byte_at != 0x2a988b8, or GameObj +0xa8 bit 1
        public bool PersonDrawn(Soulbringer.Combat.Fighter f)
        {
            if (f.SuppressDamageNumbers)
                return false;
            return Level == null || Level.RegionAt((int)f.Mover.X, (int)f.Mover.Y) == CurrentRegion;
        }

        // Script RDoor* commands: start the live door's animation (IDoor* use SetDoorsByName).
        public bool SetDoor(string name, DoorState state)
        {
            Door d = Doors.Find(name);
            if (d == null)
                return false;
            d.State = state;
            return true;
        }

        // .col shapes of every placed object (level directory first, then data/), as static colliders.
        void LoadCollision(IFileSystem fs, LevelObjects objects)
        {
            Dictionary<string, ColFile> cols = new Dictionary<string, ColFile>();
            for (int i = 0; i < objects.Placements.Count; i++)
            {
                ObjectPlacement p = OriginalBugFixes.StaticPlacement(Level, objects, i, false, OriginalFloatingTrees, OriginalFloatingProps);
                if (p.ModelIndex < 0 || p.ModelIndex >= objects.Models.Count)
                    continue;
                if ((i < Doors.IsDoorPart.Length && Doors.IsDoorPart[i]) ||
                    (i < World.MineCarts.IsCart.Length && World.MineCarts.IsCart[i]))
                    continue;
                ColFile col = ColOf(objects.ModelName(p.ModelIndex));
                if (col == null)
                    continue;
                int before = Collision.Polygons.Count + Collision.Circles.Count;
                Collision.AddStatic(col, p);
                ShapeCount += Collision.Polygons.Count + Collision.Circles.Count - before;
            }
        }

        public ColFile ColOf(string name)
        {
            ColFile col;
            if (!cols.TryGetValue(name.ToLowerInvariant(), out col))
            {
                string path = "levels/" + Level.Directory + "/" + name + ".col";
                if (!Files.Exists(path))
                    path = "data/" + name + ".col";
                col = Files.Exists(path) ? ColFile.Parse(Files.ReadAllText(path), name) : null;
                cols[name.ToLowerInvariant()] = col;
            }
            return col;
        }

        // The static object mesh of `region`: every placement except the door parts, which the doors draw in
        // their current pose (the original flags a door's xforms, +0x38 bit 1, and poses them in place, so a
        // part is never drawn twice). Every host path that builds the level's objects must come here.
        public ObjectMesh BuildStaticObjects(byte region)
        {
            bool[] skip = (bool[])Doors.IsDoorPart.Clone();
            for (int i = 0; i < skip.Length && i < World.MineCarts.IsCart.Length; i++)
                skip[i] |= World.MineCarts.IsCart[i];
            return ObjectMeshBuilder.Build(Level, Objects, Models, region, skip, false, OriginalFloatingTrees, OriginalFloatingProps);
        }

        // Rebuilds the posed meshes and collision shapes of every door part.
        void RebuildDoors()
        {
            DoorMeshes.Clear();
            doorCollision = new CollisionWorld();
            doorCollision.MinX = doorCollision.MinY = float.MinValue;
            Collision.Extra = doorCollision;
            if (Objects != null)
            {
                foreach (Door d in Doors.Doors)
                {
                    for (int k = 0; k < d.Parts.Length; k++)
                    {
                        ObjectPlacement saved = Objects.Placements[d.Placements[k]];
                        ObjectPlacement posed = d.PosedPart(saved, k);
                        string name = Objects.ModelName(saved.ModelIndex);
                        if (Files != null && d.BlocksMovement())
                            doorCollision.AddStatic(ColOf(name), saved);
                        ObModel model = Models != null ? Models.Get(name) : null;
                        if (model == null)
                            continue;
                        DoorPartMesh m = new DoorPartMesh();
                        m.Door = d;
                        m.Part = k;
                        m.Placement = d.Placements[k];
                        m.Mesh = new ObjectMesh();
                        ObjectMeshBuilder.AddPlacement(m.Mesh, Level.Map, model, posed);
                        m.UpdateBounds();
                        DoorMeshes.Add(m);
                    }
                }
            }
            doorCollision.Extra = World.MineCarts.Carts.Count > 0 ? World.MineCarts.Collision : null;
            DoorRevision++;
        }

        void SavePrevious()
        {
            prevX = Hero.X;
            prevY = Hero.Y;
            prevHeading = Hero.Heading;
            prevTarget = Camera.Target;
            prevEye = Camera.Eye;
        }

        // Ticks run per Update call during the '.' run-out (20 s of world time per drawn frame at most).
        public const int FastSkipTicksPerUpdate = 1200;

        // Advances real time `dt`; input is applied on every fixed tick that runs (camera yaw delta on the first).
        public void Update(float dt, MoveInput move, CameraInput camera)
        {
            Messages.Update(dt);
            if (Paused)
                return;
            if (Script != null && Script.FastSkip)
            {
                // The '.' run-out (ScriptWorld.FastSkip): ticks as fast as the machine allows, nothing drawn, no new
                // sounds; it ends with the vignette or at a talk menu.
                for (int i = 0; i < FastSkipTicksPerUpdate && Script.FastSkip && PendingLevel == null && !Paused; i++)
                {
                    SavePrevious();
                    Tick(move, camera);
                    camera.YawDelta = 0;
                    Sounds.Clear();
                }
                accumulator = 0;
                Alpha = 0;
                return;
            }
            accumulator += Math.Min(dt * TimeScale, 0.25f);
            while (accumulator >= TickSeconds)
            {
                SavePrevious();
                Tick(move, camera);
                camera.YawDelta = 0;
                accumulator -= TickSeconds;
            }
            Alpha = accumulator / TickSeconds;
        }

        // Character against character (docs/mechanics/movement.md A7b). In the original every actor is a body in
        // ai.dll's collision grid and a step that would overlap another body is rejected (no slide), for player
        // input and scripted go-to tasks alike. Here: a mover whose step ends inside the other's circle (radius sum)
        // and brought them closer keeps its old position; actors that already overlap (placed on top of each other)
        // are pushed apart instead so they can never stay merged. Returns true when a step was rejected.
        // Only the mover whose step was rejected is marked Blocked (the original sets the collision flags +0x50/+0x54 on
        // the moving entity only, 0x1001a6a0), and the flag is never cleared here: PlayerMover.Tick clears it at the start
        // of the mover's own tick. Clearing it per pair let a later NPC pair wipe the hero's block by an earlier one, so a
        // click order pushed against a body forever.
        // was: ai_entity_check_collision_or_update_grid (0x1001a6a0), ai_entity_finish_move_step (0x10019640)
        public static bool SeparateActors(PlayerMover a, float ax, float ay, PlayerMover b, float bx, float by, IGroundHeight ground, CollisionWorld world = null)
        {
            float min = a.Params.Radius + b.Params.Radius;
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float d2 = dx * dx + dy * dy;
            if (d2 >= min * min)
                return false;
            float px = bx - ax, py = by - ay;
            float before = px * px + py * py;
            bool rejected = false;
            if (before >= min * min || d2 < before)
            {
                // Reject the step of whichever mover closed the gap (both when neither alone did).
                bool aMoved = a.X != ax || a.Y != ay, bMoved = b.X != bx || b.Y != by;
                bool revertA = aMoved && Dist2(a.X, a.Y, bx, by) < before;
                bool revertB = bMoved && Dist2(ax, ay, b.X, b.Y) < before;
                if (!revertA && !revertB) { revertA = aMoved; revertB = bMoved; }
                if (revertA) { a.X = ax; a.Y = ay; a.Speed = 0; a.Blocked = true; rejected = true; }
                if (revertB) { b.X = bx; b.Y = by; b.Speed = 0; b.Blocked = true; rejected = true; }
                dx = b.X - a.X; dy = b.Y - a.Y;
                d2 = dx * dx + dy * dy;
            }
            if (d2 < min * min - 1e-3f)
            {
                // Still overlapping (they started that way): push both apart along the line between them.
                float d = (float)Math.Sqrt(d2);
                float push = (min - d) * 0.5f;
                if (d < 1e-3f) { dx = 1; dy = 0; d = 1; }
                a.MoveBy(-dx / d * push, -dy / d * push, world, ground);
                b.MoveBy(dx / d * push, dy / d * push, world, ground);
            }
            if (ground != null)
            {
                a.Z = ground.GroundHeight(a.X, a.Y);
                b.Z = ground.GroundHeight(b.X, b.Y);
            }
            return rejected;
        }

        static float Dist2(float x0, float y0, float x1, float y1)
        {
            return (x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0);
        }

        public void Tick(MoveInput move, CameraInput camera)
        {
            long stamp = Profile != null ? Profile.Begin() : 0;
            Watch.Tick(this, TickSeconds);   // playtest log (docs/playlog.md); nothing without a sink
            float gameDt = TickSeconds * GameTimeScale;
            // FX age uses g_frame_dt, the smoothed real frame duration / 30ms (0x589de0),
            // independently of the AI clock's 1.5x speed.
            Sparkles.Advance(TickSeconds / 0.03);
            World.GlowFountains.Update(TickSeconds, Ground);
            if (Combat != null)
                Combat.Numbers.Update(TickSeconds, Camera.Eye, Camera.Target,
                    Level != null ? Level.Map.Width : 0, Level != null ? Level.Map.Height : 0);
            if (Profile != null) stamp = Profile.Mark("effects", stamp);
            if (PendingLevel != null)
                return;   // the host loads the next level before the next tick
            float cameraYaw = Camera.Yaw;
            if (Combat != null)
                Combat.UpdateInView();   // before scripts and AI start clips this tick
            if (Script != null)
            {
                Script.Tick(TickSeconds, gameDt);
                if (PendingLevel != null)
                    return;
                if (Script.InputLocked())
                {
                    move = new MoveInput();
                    camera = new CameraInput();
                    WalkingTo = false;
                    GroundClick.Cancel();
                }
                ScriptActor hero = Script.Hero;
                // A scripted walk under PlayerControl Off (ClickFaithHex: MoveCDir P pP_FAITH_HEX + SetScriptFlagControl)
                // is left alone: its arrival flag drives the story on.
                if (hero != null && hero.Busy() && !Script.InputLocked() && !hero.OverrideActive() &&
                    !(!Script.PlayerControl && hero.Task == ScriptTask.Move) &&
                    (move.Forward != 0 || move.Right != 0 || GroundClick.Active || WalkingTo || Pick != null))
                    hero.ReleaseToPlayer();   // keys / a click outside a vignette win over a leftover controller
                if (hero != null && !hero.Busy() && (move.Forward != 0 || move.Right != 0 || GroundClick.Active))
                    hero.Runs = false;   // his own steps end a SetWalkType. was: ai 0x100085e0, 0x100087e0
                if (hero != null && hero.Busy())
                {
                    move = hero.Drive(gameDt);
                    cameraYaw = 0;
                }
                if (hero != null && hero.Teleports != heroTeleports)
                {
                    // a MoveC_1tel took the hero through a same-level teleport: like UseTeleMessage
                    heroTeleports = hero.Teleports;
                    RegionRevision++;
                }
            }
            if (Profile != null) stamp = Profile.Mark("scripting", stamp);
            if (move.Forward != 0 || move.Right != 0)
            {
                WalkingTo = false;
            }
            move = GroundClick.Drive(this, move, gameDt);
            if (WalkingTo)
                move = WalkToInput(move.Run);
            if (Pick != null)
            {
                if (Script != null && Script.InputLocked() && Pick.State == Soulbringer.Interaction.PickAction.Phase.Walk)
                    Pick = null;
                else
                {
                    move = Pick.Input(this, move);
                    if (!Pick.Active)
                        Pick = null;
                }
            }
            if (Profile != null) stamp = Profile.Mark("input", stamp);
            // Door animation in the original's 30 ms ticks of game time (g_frame_dt).
            if (Doors.Update(gameDt / 0.03))
                RebuildDoors();
            Doors.Store();
            if (Profile != null) stamp = Profile.Mark("doors", stamp);
            if (World.MineCarts.Update(this, TickSeconds)) DoorRevision++;
            if (Profile != null) stamp = Profile.Mark("carts", stamp);
            bool scripted = cameraYaw == 0 && Script != null && Script.Hero != null && Script.Hero.Task == ScriptTask.Move && !Script.Hero.OverrideActive();
            bool noClip = Hero.Params.NoClip;
            if (scripted)
                Hero.Params.NoClip = true;   // scripted walks follow the authored path (boat -> jetty)
            float heroX = Hero.X, heroY = Hero.Y;
            if (Combat != null)
            {
                if (!scripted && (move.Forward != 0 || move.Right != 0))
                    Combat.HeroMoveInterrupt();   // movement cancels the attack queue (combat-melee.md B3)
                Combat.Think(gameDt);
                if (Combat.HeroLocked())
                    move = new MoveInput();
                else if (!scripted)
                    move = Combat.HeroInput(move, gameDt, cameraYaw);
            }
            if (Profile != null) stamp = Profile.Mark("combat", stamp);
            if (World.MineCarts.Carts.Count > 0) doorCollision.Extra = null;
            Hero.Tick(gameDt, move, cameraYaw, Collision, Ground);
            World.MineCarts.ResolveHero(this, heroX, heroY);
            doorCollision.Extra = World.MineCarts.Carts.Count > 0 ? World.MineCarts.Collision : null;
            Hero.Params.NoClip = noClip;
            HeroAnim.Tick(gameDt, Hero);
            if (Pick != null)
            {
                Pick.AfterAnim(this);
                if (!Pick.Active)
                    Pick = null;
            }
            if (Combat != null)
                Combat.AfterHero();
            if (Profile != null) stamp = Profile.Mark("movement", stamp);
            camera.ZoomHeld = Camera.ApplyKeys(camera, Hero.Heading, TickSeconds);
            if (Combat != null)
                Camera.Bump(Combat.Particles.TakeCameraBump());
            Camera.Tick(TickSeconds, camera, CameraFocus(), Ground);
            if (Script != null && Script.Camera.Active)
            {
                Camera.Eye = Script.Camera.Eye;
                Camera.Target = Script.Camera.Target;
            }
            if (Profile != null) stamp = Profile.Mark("camera", stamp);
            World.Compass.Refresh(World.Player);
            World.Compass.Update(TickSeconds, Level, new Vec3(Hero.X, Hero.Y, Hero.Z), Camera.Eye, Camera.Target);
            CurrentRegion = Level.RegionAt((int)Hero.X, (int)Hero.Y);
            Occluders.Tick(TickSeconds, Camera.Eye, new Vec3(Hero.X, Hero.Y, Hero.Z),
                Script != null && (Script.Camera.Active || Script.Camera.Follow != null));
            if (Profile != null) stamp = Profile.Mark("compass", stamp);
            if (Lights != null)
                Lights.Update(gameDt / 0.03);
            if (Combat != null && Lights != null) Combat.LightScrollEffects();
            if (Combat != null && Lights != null) Combat.LightEffects();
            if (Profile != null) stamp = Profile.Mark("lighting", stamp);
            UpdateEffects(gameDt / 0.03);
            if (Profile != null) stamp = Profile.Mark("fx", stamp);
            Ticks++;
            if (Sounds.Count > 64)
                Sounds.Clear();   // no audio host draining them (tests, --no-audio)
            CheckExits();
            if (Profile != null) Profile.Mark("exits", stamp);
        }

        // Doves step in whole 30 ms ticks (dove_update_all 0x478300); FX_Obelisk bolts age and flash the light grid
        // (every cell full bright, restored by the next light pass).
        void UpdateEffects(double ticks)
        {
            doveTicks += ticks;
            int whole = (int)doveTicks;
            doveTicks -= whole;
            if (Doves != null && whole > 0)
                Doves.Update(whole);
            for (int i = Strikes.Count - 1; i >= 0; i--)
            {
                LightningStrike st = Strikes[i];
                if (st.Flashing && Lights != null)
                {
                    for (int k = 0; k < Lights.Shade.Length; k++)
                        Lights.Shade[k] = 0x7f;
                    Lights.Revision++;
                }
                // The sparks' timer (0x47c920) runs on g_frame_dt (0x6b80d0), the real 30 ms effect clock,
                // rather than the 1.5x AI/game clock (0x708bc0 / 0x709bf0).
                st.Update(TickSeconds / 0.03f);
                if (st.Done)
                    Strikes.RemoveAt(i);
            }
        }

        // tele.dat triggers under the hero: `t_XX_POINT` leaves for the level with maps.dat code XX at POINT,
        // `m_POINT` moves within the level. was: misc_rect_records_run_triggers_for_objs_inside (0x6804d0),
        // file_level_list_enter_by_code (0x54c694), game_local_teleport_find_by_name_and_enter (0x548f88)
        void CheckExits()
        {
            if (Objects == null || Hero.Params.NoClip)
                return;
            PointRecord r = TelePoints.TriggerAt(Objects.Tele, (int)Hero.X, (int)Hero.Y);
            if (r == null)
            {
                exitsArmed = true;
                return;
            }
            if (!exitsArmed)
                return;
            UseTeleMessage(r.Message);
        }

        // A tele message: `t_XX_POINT` leaves for the level with maps.dat code XX at POINT, `m_POINT` moves within
        // the level (tele triggers, the travel map's stone clicks).
        public void UseTeleMessage(string message)
        {
            if (message == null || message.Length < 3)
                return;
            string target = message.Substring(2);
            if (message[0] == 't')
            {
                string dir = LevelOfCode(target);
                if (dir == null)
                {
                    Post("No level for exit " + target);
                    return;
                }
                RequestLevel(dir, target);
                return;
            }
            PointRecord p = FindPoint(target);
            if (p == null)
                return;
            int ax, ay;
            TelePoints.ArrivalPoint(p, out ax, out ay);
            Teleport(ax, ay, p.Angle);
            exitsArmed = false;
            RegionRevision++;
        }

        // A named point of another level (its tele.dat, spos.dat, hexstone.dat); null when unknown.
        public PointRecord FindPointIn(string level, string name)
        {
            if (Files == null || level == null)
                return null;
            string dir = "levels/" + level + "/";
            foreach (string file in new string[] { "tele.dat", "spos.dat", "hexstone.dat" })
            {
                if (!Files.Exists(dir + file))
                    continue;
                PointRecord p = PointRecord.Find(PointRecord.Parse(Files.ReadAllText(dir + file)), name);
                if (p != null)
                    return p;
            }
            return null;
        }

        // A person of this level walks out through a level exit (MoveC_1tel through a `t_` record): it leaves this
        // map and joins `level`'s persons at (x, y), where that level's scripts find it (newshad.s: IF
        // ONMAP-FOS_ASSN_F RemoveC). Its orders end. The original's staged go-to carries the person across and walks
        // it on to the point; the rebuild puts it at the point (the walk there happens off screen).
        public void SendPersonToLevel(Soulbringer.Combat.Fighter f, string level, float x, float y, float heading)
        {
            if (Combat != null)
                Combat.Npcs.Remove(f);
            ForgetPerson(f.Name);
            // the files' record goes with it (obj_send_to_limbo_at_rect 0x5491d8): left in PSTART, a save and load
            // brought the person back here as well as there
            List<Soulbringer.Combat.Fighter> list;
            if (!levelPersons.TryGetValue(level, out list))
            {
                list = new List<Soulbringer.Combat.Fighter>();
                levelPersons[level] = list;
            }
            // a stale copy of the name on the level it goes to (an older save, see DropOtherCopies) makes way
            SavedPerson stale = World.Persons.Find(level, f.Name);
            if (list.RemoveAll(o => string.Equals(o.Name, f.Name, StringComparison.OrdinalIgnoreCase)) > 0
                || (stale != null && !stale.Removed))
                OriginalSave.DeletePerson(World, World.Base, level, f.Name);
            if (Level != null && World.Base != null)
                OriginalSave.SendToLevel(World, World.Base, Level.Directory, level, f.Name,
                    Script != null ? Script.Engine.GameTime : World.GameTime);
            DropOtherCopies(f.Name, level);
            if (f.Actor != null)
                f.Actor.ReleaseToPlayer();
            f.Mover.X = f.HomeX = x;
            f.Mover.Y = f.HomeY = y;
            f.Mover.Heading = f.HomeHeading = heading;
            f.Mover.Speed = 0;
            f.Mover.State = MoveState.Idle;
            list.Add(f);
            StorePersons(level);
        }

        // One person per name. The original holds a placed person once: obj_place_or_spawn_by_name (0x5c9640) moves
        // the live one or takes the first stashed record of that name (any level slot, the record leaves its slot)
        // and spawns only when there is none, and a person leaving by an exit is destroyed here as it is stashed
        // there (0x54912c). Saves the rebuild wrote before PlaceC took parked persons (2026-12-06; until then it
        // spawned a new one on each level) hold some persons on several levels: saves of chapter 4 have ALLIS
        // on eriv (the files' record) and on constep (an s_rebuild.sav body line), so PlaceC in faith took one, the
        // other stayed, and faith1's PlaceC took that one while the first stood outside in faith. Once a script
        // places the person (or it leaves for `keep`), every other copy is stale: it goes from the other levels'
        // persons, from World.Persons and from the files (person_remove_by_name's file form, OriginalSave.DeletePerson).
        void DropOtherCopies(string name, string keep)
        {
            if (string.Equals(name, Soulbringer.Formats.Save.SaveLimbo.Hero, StringComparison.OrdinalIgnoreCase))
                return;
            // the levels holding the name besides `keep` (one pass; PlaceC runs often)
            List<string> levels = new List<string>();
            foreach (SavedPerson p in World.Persons.Persons)
                if (!p.Removed && p.Level != null && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(p.Level, keep, StringComparison.OrdinalIgnoreCase) && !levels.Contains(p.Level))
                    levels.Add(p.Level);
            foreach (KeyValuePair<string, List<Soulbringer.Combat.Fighter>> e in levelPersons)
            {
                if (string.Equals(e.Key, keep, StringComparison.OrdinalIgnoreCase) || levels.Contains(e.Key)
                    || (Level != null && string.Equals(e.Key, Level.Directory, StringComparison.OrdinalIgnoreCase)))
                    continue;
                foreach (Soulbringer.Combat.Fighter f in e.Value)
                    if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        levels.Add(e.Key);
                        break;
                    }
            }
            if (Level != null && Combat != null && !string.Equals(Level.Directory, keep, StringComparison.OrdinalIgnoreCase)
                && !levels.Contains(Level.Directory) && Combat.Find(name) != null)
                levels.Add(Level.Directory);
            foreach (string level in levels)
            {
                bool found = false;
                if (Level != null && string.Equals(level, Level.Directory, StringComparison.OrdinalIgnoreCase))
                {
                    if (Combat != null)
                        found = Combat.Npcs.RemoveAll(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)) > 0;
                }
                else
                {
                    List<Soulbringer.Combat.Fighter> list;
                    if (levelPersons.TryGetValue(level, out list))
                        found = list.RemoveAll(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)) > 0;
                }
                SavedPerson p = World.Persons.Find(level, name);
                if (p != null && !p.Removed)
                {
                    p.Removed = true;
                    found = true;
                }
                if (found)
                    OriginalSave.DeletePerson(World, World.Base, level, name);
            }
        }

        // The level directory of a "XX_POINT" exit code: maps.dat's line whose code is the first two letters.
        public string LevelOfCode(string code)
        {
            if (Files == null || code.Length < 2 || !Files.Exists("data/maps.dat"))
                return null;
            foreach (MapsDatEntry e in MapsDat.Parse(Files.ReadAllText("data/maps.dat")))
            {
                if (string.Equals(e.Code, code.Substring(0, 2), StringComparison.OrdinalIgnoreCase))
                    return e.Directory;
            }
            return null;
        }

        // Asks the host to switch to level `dir`, arriving at point `point` (null: its start point).
        public void RequestLevel(string dir, string point)
        {
            PendingLevel = dir;
            PendingPoint = point;
        }

        // Movement toward the walk-to target (camera-relative, like the keys); on reaching it, uses it.
        MoveInput WalkToInput(bool run)
        {
            MoveInput m = new MoveInput();
            WalkSeconds += TickSeconds;
            if (WalkSeconds > WalkTimeout)
            {
                WalkingTo = false;
                return m;
            }
            if (Interactor.DistanceTo(this, WalkTarget) <= Interactor.Reach(this) - 8)
            {
                WalkingTo = false;
                Interactor.Use(this, WalkTarget);
                return m;
            }
            float tx, ty;
            if (WalkHasGoal)
            {
                tx = WalkGoalX;
                ty = WalkGoalY;
            }
            else
                Interactor.ApproachPoint(this, WalkTarget, out tx, out ty);
            // round the obstacles on the way (the original's go-to task path-finds; a ring of standing stones
            // around a hex stone blocks the straight line); the last waypoint is the target itself
            while (WalkRoute != null && WalkRouteIndex < WalkRoute.Count - 1)
            {
                float wx = WalkRoute[WalkRouteIndex][0] - Hero.X, wy = WalkRoute[WalkRouteIndex][1] - Hero.Y;
                if (wx * wx + wy * wy > ScriptActor.ArriveDistance * ScriptActor.ArriveDistance)
                {
                    tx = WalkRoute[WalkRouteIndex][0];
                    ty = WalkRoute[WalkRouteIndex][1];
                    break;
                }
                WalkRouteIndex++;
            }
            float dx = tx - Hero.X, dy = ty - Hero.Y;
            float l = (float)Math.Sqrt(dx * dx + dy * dy);
            if (l < 1)
            {
                WalkingTo = false;
                return m;
            }
            dx /= l;
            dy /= l;
            float c = (float)Math.Cos(Camera.Yaw), sn = (float)Math.Sin(Camera.Yaw);
            m.Right = dx * c - dy * sn;
            m.Forward = -(dx * sn + dy * c);
            m.Run = run;
            m.GoalDistance = l;
            return m;
        }

        // Copies the live state the save needs into World: level, hero position, the current level's doors. Between
        // LoadWorld and entering its level the live hero, doors and persons still belong to the old level while World
        // is the loaded save, which is already complete: nothing is copied (a save then writes the loaded state as is).
        public void SyncWorld()
        {
            if (loadingWorld)
                return;
            if (Level != null)
                World.Level = Level.Directory;
            World.X = Hero.X;
            World.Y = Hero.Y;
            World.Heading = Hero.Heading;
            World.HasPosition = true;
            World.Player.Held = Soulbringer.Combat.HeroRestore.HeldItem(Combat, World.Player);
            if (Combat != null)
            {
                World.ObjectEffectQueue = Combat.ExportObjectEffects();
                World.NpcModifiers = Combat.ExportNpcModifiers();
                World.FxEmitters = Combat.Particles.ExportSaved();
                World.HeroDazeSeconds = Combat.HeroDazeLeft();
                World.Profiles = Combat.ExportProfileFlags();
                World.HeroFlags = Soulbringer.Scripting.ScriptWorld.PersonFlags(Combat.Hero);
            }
            World.HasShake = true;
            World.ShakeIntensity = Camera.Shake.Intensity;
            World.ShakePhase = Camera.Shake.Phase;
            World.ShakeRoll = Camera.Shake.Roll;
            World.ShakeRollGoal = Camera.Shake.RollGoal;
            if (Script != null)
                World.GameTime = Script.Engine.GameTime;
            if (Level != null)
            {
                Doors.Store();
                StorePersons(Level.Directory);
            }
            foreach (string lv in levelPersons.Keys)
                StorePersons(lv);
        }

        // Replaces the world with a loaded one and asks the host for its level; the hero is placed at the save's
        // position (or its last teleport entry) on arrival. was: save_read_game_file (0x598190)
        public void LoadWorld(WorldState w)
        {
            World = w;
            // level_finish_load_and_init (0x58f810) clears messages and FX; none belong
            // to the save being entered. Host renderers follow LevelRevision on EnterLevel.
            Messages.Entries.Clear();
            Messages.Muted = false;
            Sounds.Clear();
            Strikes.Clear();
            Doves = null;
            doveTicks = 0;
            ArmedAction = null;
            WalkingTo = false;
            GroundClick.Cancel();
            Pick = null;
            WalkTarget = new InteractTarget();
            WalkRoute = null;
            WalkRouteIndex = 0;
            WalkSeconds = 0;
            PendingShop = null;
            PendingShopNpc = PendingHexStone = null;
            PendingShopMode = 0;
            PendingSpellPanel = -1;
            ShopOpen = HexMapOpen = false;
            accumulator = Alpha = 0;
            Camera.GoalPitch = Soulbringer.Camera.CameraSettings.DefaultPitch;
            loadingWorld = true;
            levelPersons.Clear();
            // save_read_misc_section (0x59bad0) / save_read_camera_section (0x59bff0): the drunken roll goes on
            Camera.Shake.Reset();
            Camera.Shake.Phase = 0;
            if (w.HasShake)
            {
                Camera.Shake.Intensity = w.ShakeIntensity;
                Camera.Shake.Phase = w.ShakePhase;
                Camera.Shake.Roll = w.ShakeRoll;
                Camera.Shake.RollGoal = w.ShakeRollGoal;
            }
            Camera.BumpZ = 0;
            RestorePersons(w);
            if (Script != null)
            {
                Script.ResetForWorld();
                // Rebuild choice: a loaded game starts with world clicks allowed (the original keeps 0x6b84e8 as it
                // was, so a PlayerControl Off from the game left behind would carry over into the loaded one).
                Script.PlayerControl = true;
                Script.Engine.Flags = w.Flags;
                Script.Engine.GameTime = w.GameTime;
            }
            if (Combat != null)
            {
                Combat.Combos = w.Combos;
                Combat.ImportProfileFlags(w.Profiles);
                Soulbringer.Combat.HeroRestore.Apply(Combat, w);
            }
            RequestLevel(w.Level, w.EntryPoint);
        }

        // Shared by TerrainViewer and headless host-path regression tests.
        public void EnterPendingLevel(GameFileSystem files)
        {
            if (PendingLevel == null) return;
            LevelTerrain next = LevelLoader.Load(files, PendingLevel);
            LevelObjects objects = LevelObjects.Load(files, PendingLevel, null);
            EnterLevel(next, objects, PendingPoint);
        }

        bool loadingWorld;

        public const string StartLevel = "eriv";   // a new game begins at the Eastern River ferry

        // Title screen "New Game" while a game is running (after Quit to the title): a fresh world with the starting
        // items, entered like a loaded save.
        public void NewGame()
        {
            WorldState w = WorldState.NewGame(Files);
            w.GiveStartingItems(Files, Items);
            w.Level = StartLevel;
            LoadWorld(w);
        }

        // Queues a message in the red font (the original's kind 0: warnings, refusals).
        public void Post(string text)
        {
            Messages.Post(text, false);
        }

        public void Post(string text, bool green)
        {
            Messages.Post(text, green);
        }

        // The hero gains xp experience: "<pan206> xp" in green, then per level gained the level-up message (pan201,
        // 5 s / 10 s), six stat points, and the scripts' CompleteQuest vignette (the original runs it unless its
        // hex-stone-activation.wav is already playing). was: player_award_xp_and_level_up (0x5177e4)
        public void AwardExperience(int xp)
        {
            Post((PanelString("pan206") ?? "Experience: ") + (PanelString("pan211") ?? "") + xp + (PanelString("pan212") ?? ""), true);
            int gained = Soulbringer.Progress.Experience.Award(ref World.Experience, ref World.PlayerLevel, ref World.StatPoints, xp);
            for (int i = 0; i < gained; i++)
            {
                Messages.Post(PanelString("pan201") ?? "Level up!", true, 5000, 10000);
                if (LevelUp != null)
                    LevelUp();
            }
        }

        // was: player_consume_amount_notify (0x5177a4). Losing XP never demotes the hero.
        public void LoseExperience(int amount)
        {
            int current = unchecked((int)World.Experience);
            World.Experience = amount > current ? 0u : unchecked((uint)(current - amount));
            Post((PanelString("pan207") ?? "Experience lost: ") + (PanelString("pan211") ?? "") + amount + (PanelString("pan212") ?? ""));
        }

        // A ShopPanel request for the UI (the host opens the trade screen and clears it).
        public int PendingSpellPanel = -1;   // SpellPanel: the magic screen's school index (0x6b810c) to open; -1 none
        public Soulbringer.Items.Shop PendingShop;
        public string PendingShopNpc;
        public int PendingShopMode;
        public bool ShopOpen;   // the trade screen is up (set by the host)

        public bool HasShopUi;  // a host that shows the trade screen; without one ShopPanel does not block

        public void OpenShop(Soulbringer.Items.Shop shop, string npc, int mode)
        {
            if (!HasShopUi)
                return;
            PendingShop = shop;
            PendingShopNpc = npc;
            PendingShopMode = mode;
        }

        // Runs the CompleteQuest vignette (set by the script host).
        public System.Action LevelUp;

        // A DoHexStone request for the UI (the host opens the travel map at that stone and clears it).
        public string PendingHexStone;
        public bool HexMapOpen;  // the travel map is up (set by the host)
        public bool HasMapUi;    // a host that shows the map; without one DoHexStone does nothing

        public bool RequestHexMap(string stone)
        {
            if (!HasMapUi)
                return false;
            PendingHexStone = stone;
            return true;
        }

        // An e_panel.uni text by key ("pan226", "sign01"), or null.
        public string PanelString(string key)
        {
            string t;
            if (PanelText == null || key == null || !PanelText.Table.TryGetValue(key, out t))
                return null;
            return t;
        }

        // The map items lying on the current level.
        public IEnumerable<Soulbringer.Items.Item> LevelItems()
        {
            if (Level == null)
                yield break;
            foreach (Soulbringer.Items.Item it in World.MapItems)
            {
                if (string.Equals(it.Level, Level.Directory, StringComparison.OrdinalIgnoreCase))
                    yield return it;
            }
        }

        // The hero's Special animation of a HUD action (actions.dat +0x18: MOAL1 eat, RNMECA1 drink, MOAH2 unlock),
        // played as a one-shot action clip from mcap/SPECIAL. Skipped while another action plays (an attack, a
        // draw) or when the clip is missing. The effect and its event sound are not delayed to the clip's event yet.
        // was: spell_use_by_index (0x4168cc) -> renderer +0x19c special action (docs/mechanics/hud-actions.md A3)
        public bool PlayHeroSpecial(string anim)
        {
            if (string.IsNullOrEmpty(anim) || anim == "#" || Motion == null || HeroAnim == null || HeroAnim.Busy())
                return false;
            Soulbringer.Animation.ClipRef clip = Motion.Special(anim);
            if (clip == null)
                return false;
            HeroAnim.ActionRate = 0;
            HeroAnim.PlayAction(clip, -1, false);
            return true;
        }

        // Item models (data/iobjs.dat's list) are read at 1/100 of their file units, unlike level objects.
        // was: map_entity_models_load_obfile (0x5410d4), constants 0x368b048..58 = 0.01
        public const float ItemModelScale = 0.01f;

        // The model of a map item: its template's 3D model; gold piles by amount (iobjs.dat records 6 GoldSm below
        // 20, 7 GoldLg below 100, 5 GIngot from 100). was: gfx_draw_map_entity_model (0x505fa8)
        public static string ItemModelName(Soulbringer.Items.Item it)
        {
            if (string.Equals(it.Def.Name, Soulbringer.Items.Inventory.GoldName, StringComparison.OrdinalIgnoreCase))
                return it.Quantity < 20 ? "GoldSm" : it.Quantity < 100 ? "GoldLg" : "GIngot";
            return it.Def.Model;
        }

        // Rebuilds the meshes of this level's map items (after a spawn, pick-up or drop). An item is its model at
        // its map position, unrotated, at ItemModelScale (gfx_draw_map_entity_model 0x505fa8).
        public void RebuildItems()
        {
            ItemMeshes.Clear();
            if (Level != null && Models != null)
            {
                foreach (Soulbringer.Items.Item it in LevelItems())
                {
                    string name = ItemModelName(it);
                    ObModel model = name != null ? Models.Get(name) : null;
                    WorldThingMesh m = new WorldThingMesh();
                    m.Item = it;
                    m.Mesh = new ObjectMesh();
                    m.Region = Level.RegionAt(it.X, it.Y);
                    if (model != null)
                    {
                        ObjectPlacement p = new ObjectPlacement();
                        p.X = it.X;
                        p.Y = it.Y;
                        p.Height = it.Height;
                        p.ScaleX = p.ScaleY = p.ScaleZ = ItemModelScale;
                        ObjectMeshBuilder.AddPlacement(m.Mesh, Level.Map, model, p);
                    }
                    m.UpdateBounds();
                    if (model == null)
                    {
                        m.MinX = it.X - 16; m.MaxX = it.X + 16;
                        m.MinY = it.Y - 16; m.MaxY = it.Y + 16;
                        m.MinZ = it.Height; m.MaxZ = it.Height + 32;
                    }
                    ItemMeshes.Add(m);
                }
            }
            ItemRevision++;
        }

        // An iobjs.dat model at a map point (unrotated, ItemModelScale), for SpellMeshes. Null without the model.
        public WorldThingMesh ModelMesh(string name, float x, float y, float height)
        {
            ObModel model = Models != null && Level != null ? Models.Get(name) : null;
            if (model == null)
                return null;
            WorldThingMesh m = new WorldThingMesh();
            m.Mesh = new ObjectMesh();
            m.Region = Level.RegionAt((int)x, (int)y);
            ObjectPlacement p = new ObjectPlacement();
            p.X = (int)x;
            p.Y = (int)y;
            p.Height = (int)height;
            p.ScaleX = p.ScaleY = p.ScaleZ = ItemModelScale;
            ObjectMeshBuilder.AddPlacement(m.Mesh, Level.Map, model, p);
            m.UpdateBounds();
            return m;
        }

        // The placed objects whose rtr.dat message is a click command ("c_r_er_knife;", "c_x_sign01;"): the first
        // placement at the record's x, y with its model name gets it (xform_set_message_and_id_by_pos_and_model_name
        // 0x49ea2c). "c_b_" ones (no use cursor) and door parts are left out. The pick mesh uses the placement the
        // static mesh draws (OB-022's barrel): the original picks the drawn model, and its r_ reach point uses the
        // same xform H (gfx_player_render_place_at_nearest_point 0x537518 reads +0x04; x_ goes through its sibling).
        void BuildUsableObjects()
        {
            UsableObjects.Clear();
            if (Objects == null || Models == null)
                return;
            foreach (RtrRecord r in Objects.Rtr)
            {
                string msg = r.Message;
                if (msg.Length < 4 || msg[0] != 'c' || msg[2] == 'b')
                    continue;
                int end = msg.IndexOfAny(new char[] { ';', ':' });
                string cmd = msg.Substring(2, (end < 0 ? msg.Length : end) - 2);
                int i = RtrPlacementOf(r);   // matched at level load, so a SwapObj keeps the message
                if (i < 0 || i >= Objects.Placements.Count)
                    continue;
                ObjectPlacement p = OriginalBugFixes.StaticPlacement(Level, Objects, i, false, OriginalFloatingTrees, OriginalFloatingProps);
                if ((i < Doors.IsDoorPart.Length && Doors.IsDoorPart[i]) ||
                    (i < World.MineCarts.IsCart.Length && World.MineCarts.IsCart[i]))
                    continue;
                ObModel model = Models.Get(Objects.ModelName(p.ModelIndex));
                if (model == null)
                    continue;
                WorldThingMesh m = new WorldThingMesh();
                m.Placement = i;
                m.Command = cmd;
                m.Region = p.Region;
                m.Mesh = new ObjectMesh();
                ObjectMeshBuilder.AddPlacement(m.Mesh, Level.Map, model, p);
                m.UpdateBounds();
                UsableObjects.Add(m);
            }
        }

        // The ground point the follow camera looks at (+ the target height): the hero, or the person a script named
        // in CamCut/CamPan/CamCentre <person> while that person is still placed here. The original follows
        // g_camera_target_obj_id (0x3575f84) the same way. was: gfx_camera_set_b_goal_to_target (0x44fca0)
        public Vec3 CameraFocus()
        {
            Soulbringer.Combat.Fighter f = Script != null ? Script.Camera.Follow : null;
            if (f != null && Combat != null && Combat.Npcs.Contains(f))
                return new Vec3(f.Mover.X, f.Mover.Y, f.Mover.Z);
            return new Vec3(Hero.X, Hero.Y, Hero.Z);
        }

        // Yaw of the camera eye directly behind a hero facing `heading` (yaw 0 = eye south; heading 0 = facing south).
        public static float YawBehind(float heading)
        {
            return heading + (float)Math.PI;
        }

        // Moves the hero to (x, y) facing `heading` and snaps the camera, no smoothing across the cut (level start
        // point, level exits, m_ teleports, PlaceC P, console teleport). As the original, the camera settles at the
        // hero's heading +/- 0.628 rad on a random side, i.e. 36 degrees off the hero's front (yaw = heading is the
        // side the hero faces, numpad 8): obj_place_at_map_pos (0x54bc80) and game_local_teleport_place_player
        // (0x5487c8) both end in gfx_camera_place_near_player_random_side (0x450f04). docs/mechanics/camera.md A7.
        public void Teleport(float x, float y, float heading)
        {
            Teleport(x, y, heading, FollowCamera.EntryYaw(heading, CameraRandom.Next()));
        }

        // As Teleport, with the camera at `cameraYaw`.
        public void Teleport(float x, float y, float heading, float cameraYaw)
        {
            GroundClick.Cancel();
            Sparkles.Active.Clear();
            // OB-019: a save made down in the closed jetty cell would leave the hero stuck inside its block.
            if (!OriginalJettyHole && Collision.CellShapeAt(x, y) == 0)
                OriginalBugFixes.JettyHoleArrival(Level, ref x, ref y);
            // OB-024: the same for a save made inside the wall by Mortan's pillar.
            if (!OriginalPillarHole && Collision.CellShapeAt(x, y) != TerrainCollision.Open)
                OriginalBugFixes.PillarHoleArrival(Level, ref x, ref y);
            Hero.X = x;
            Hero.Y = y;
            Hero.Heading = heading;
            Hero.Speed = 0;
            if (!Hero.Params.NoClip)
            {
                for (int k = 0; k < 4; k++)
                    Collision.PushOut(ref Hero.X, ref Hero.Y, Hero.Params.Radius);
            }
            Hero.Z = Ground.GroundHeight(Hero.X, Hero.Y);
            CurrentRegion = Level.RegionAt((int)Hero.X, (int)Hero.Y);
            Camera.SnapTo(new Vec3(Hero.X, Hero.Y, Hero.Z), cameraYaw, Ground);
            exitsArmed = true;   // a plain teleport may land on an exit on purpose; arrivals disarm after this
            SavePrevious();
        }

        // Interpolated hero placement and camera for drawing; also refreshes the posed points.
        public void PoseForDraw(out Vec3 eye, out Vec3 target)
        {
            float x = prevX + (Hero.X - prevX) * Alpha;
            float y = prevY + (Hero.Y - prevY) * Alpha;
            float h = prevHeading + PlayerMover.AngleDiff(Hero.Heading, prevHeading) * Alpha;
            HeroAnim.Pose(x, y, h, Ground);
            if (Combat != null)
            {
                foreach (Soulbringer.Combat.Fighter f in Combat.Npcs)
                    f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, Ground);
            }
            eye = Lerp(prevEye, Camera.Eye, Alpha);
            target = Lerp(prevTarget, Camera.Target, Alpha);
        }

        static Vec3 Lerp(Vec3 a, Vec3 b, float t)
        {
            return new Vec3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        }
    }
}

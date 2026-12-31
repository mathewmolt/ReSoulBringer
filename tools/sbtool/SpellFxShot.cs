// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Play;
using Soulbringer.Platform.MonoGame;
using Soulbringer.World;
namespace Soulbringer.Tools
{
    // Deterministic rebuild-only scenario using the actual cast animation, delivery and FX pipeline.
    public static class SpellFxShot
    {
        public static void Configure(TerrainViewer viewer, GameFileSystem fs, LevelTerrain level,
            float x, float y, int spell, string stage)
        {
            PlaySession play = Simulate(fs, level, x, y, spell, stage);
            viewer.Play = play;
            viewer.Files = fs;
            viewer.TexturesDir = Path.Combine(LevelLoader.AssetsDir(), "textures");
        }

        // Rebuild-only script command fixture, using the same shared pool and character renderer.
        public static void ConfigureFire(TerrainViewer viewer, GameFileSystem fs, LevelTerrain level,
            float x, float y, string command)
        {
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, level.Directory, null));
            play.OriginalFloatingBodies = OriginalBodies;
            play.Combat.Npcs.Clear();
            play.Teleport(x, y, 0);
            play.Collision = null;
            var scripts = new Soulbringer.Scripting.ScriptWorld(play);
            // Several commands separated by ';'; a bare FX_* name is run on the hero ("FX_GreenFire P"), a command with
            // arguments as written ("AddBigFire 21750 27739", "FX_Torch x y z", "FX_Lava a 321").
            foreach (string c in command.Split(';'))
            {
                string t = c.Trim();
                if (t.Length > 0) scripts.Engine.ExecuteNow(t.IndexOf(' ') >= 0 ? t : t + " P");
            }
            if (Environment.GetEnvironmentVariable("SB_NO_FX_LIGHT") == "1") play.Lights.Lights.Clear();
            for (int i = 0; i < ReleaseTicks; i++) {
                play.HeroAnim.Tick(0.03f, play.Hero);
                play.Combat.Particles.Update(1, play.Ground);
            }
            play.HeroAnim.Pose(play.Hero.X, play.Hero.Y, play.Hero.Heading, play.Ground);
            foreach (Fighter f in play.Combat.Npcs) f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, play.Ground);   // a PlaceC'd person
            play.Lights.Apply();
            viewer.Play = play;
            viewer.Files = fs;
            viewer.TexturesDir = Path.Combine(LevelLoader.AssetsDir(), "textures");
            Console.WriteLine("Script FX shot: {0}, ticks {1}, particles {2}", command, ReleaseTicks, play.Combat.Particles.Particles.Count);
        }

        // --original-bodies: OB-023 off for --script-fx (a PlaceC ... mcap corpse floats as in the original).
        public static bool OriginalBodies;

        // --fx-ticks: release-stage frames to simulate after the release (default 40).
        public static int ReleaseTicks = 40;

        public static PlaySession Simulate(GameFileSystem fs, LevelTerrain level, float x, float y, int spell, string stage)
        {
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, level.Directory, null));
            // The camera looks at (x, y): an impact shot casts from 1400 units west so the hit is in view.
            float targetX = x + 1400;
            // SB_FX_DEAD=1: the target is a dead body 300 units away (Death's Recollection on an ordinary corpse).
            bool dead = Environment.GetEnvironmentVariable("SB_FX_DEAD") == "1";
            if (dead) targetX = x + 300;
            // "trigger" (glyphs): a hostile dummy at the camera point is the target, so the glyph lands under it
            // and fires its payload; the shot is taken --fx-ticks frames after the glyph is consumed.
            if (stage == "impact" || stage == "trigger") { targetX = x; x -= 1400; }
            // "area" (Pax, Fools Gold, Secumind, Scorch): a hostile dummy at the camera point is the target, the hero
            // casts from 900 units west, scripts run (the priority-slot sequences) and the camera stays on the target.
            bool area = stage == "area";
            float cameraX = x;
            if (area) { targetX = x; x -= 900; }
            play.Combat.Npcs.Clear();
            // SB_FX_SCHOOL=k: every Secumind burst takes school k (0 Air, 1 Earth, 2 Spirit, 3 Fire, 4 Water).
            string school = Environment.GetEnvironmentVariable("SB_FX_SCHOOL");
            if (!string.IsNullOrEmpty(school)) play.Combat.SecumindForceSchool = int.Parse(school, System.Globalization.CultureInfo.InvariantCulture);
            if (!area) play.Collision = null; // isolate FX presentation from nearby level collision geometry
            else new Soulbringer.Scripting.ScriptWorld(play);
            play.Hero.X = x; play.Hero.Y = y;
            play.Hero.Z = play.Ground.GroundHeight(x, y);
            play.World.Mana = 10000;
            play.World.Player.Stats.Base[4] = 100;
            ActionDef action = null;
            foreach (ActionDef a in play.Items.Actions.All) if (a.Id == spell) action = a;
            if (action == null) throw new ArgumentException("Unknown spell id");
            if (Soulbringer.Magic.ItemSpecials.Supported(spell))
            {
                // a weapon's own special (400..411), with the weapon in the hand
                var weapon = Soulbringer.Items.Item.Create(play.Items.Find(action.Item), "FX_WEAPON", 1);
                play.World.Player.Give(weapon);
                play.Combat.Hero.Weapon = weapon;
                play.Combat.Hero.Drawn = true;
                action = Soulbringer.Magic.ItemSpecials.AsSpell(action);
            }
            else
                play.World.Flags.Set("f_ATTUNED_" + action.Group28.ToUpperInvariant(), 1);
            // Self/target spells are cast on the hero so their release and body FX have an owner.
            Fighter self = stage == "release" && spell != 0x107 ? play.Combat.Hero : null;
            // Impact needs a body at the destination: person-hit callbacks (Spirit Knives, bolts) draw
            // their impact there, and person-target spells (mode 2) need someone to cast on.
            if (stage == "impact" || stage == "trigger" || area || action.TargetMode == 2 || action.TargetMode == 3) {
                Fighter dummy = play.Combat.Spawn("FX_TARGET", new Soulbringer.Formats.Text.CharacterProfile { Name = "fx_target" }, targetX, y, 0);
                dummy.Hp = dummy.HpMax = 100000; dummy.Ai = FighterAi.None;
                if (spell == 0x10c) { dummy.Profile.Ints[7] = 1; dummy.Good = false; }
                if (area) dummy.Good = false;
                // SB_FX_MODEL=name: draw the dummy with that character art (the Secumind Earth tint needs a model).
                string model = Environment.GetEnvironmentVariable("SB_FX_MODEL");
                if (!string.IsNullOrEmpty(model)) dummy.Model = model;
                if (dead) { dummy.Hp = 0; dummy.Dead = true; self = dummy; }
                if (stage != "release" || spell == 0x107 || spell == 0x10c) self = dummy;
            }
            if (spell == 0x11b) {
                play.OriginalSpotItem = true;   // the original's sparks; NF-045's stars are drawn by the game's own view
                // A controlled ground item exercises the spell even on an otherwise empty camera patch.
                var item = Soulbringer.Items.Item.Create(play.Items.Find("knife"), "FX_ITEM", 1);
                item.Level = level.Directory; item.X = (int)x + 80; item.Y = (int)y; item.Height = (int)play.Hero.Z;
                item.Flags &= ~Soulbringer.Items.Item.FlagInContainer;
                play.World.MapItems.Add(item);
            }
            play.Camera.SnapTo(new Soulbringer.Maths.Vec3(area ? cameraX : x, y, area ? play.Ground.GroundHeight(cameraX, y) : play.Hero.Z), 0, play.Ground);
            if (!play.Combat.StartSpell(play.Combat.Hero, action, self, targetX, y))
                throw new ArgumentException("Cannot cast this spell in the shot scenario");
            bool reached = false, flew = false, placed = false; int after = 0, lastFlying = 0;
            for (int i = 0; i < 2400; i++)
            {
                play.Combat.Think(1f / 60);
                play.HeroAnim.Tick(1f / 60, play.Hero);
                play.Combat.AfterHero();
                if (stage == "cast" && i >= 120 && play.Combat.Hero.Casting != null && !play.Combat.Hero.Casting.Released)
                    reached = true;
                if (stage == "flight")
                {
                    foreach (var p in play.Combat.MagicProjectiles) if (p.Age >= 5) reached = true;
                    foreach (var c in play.Combat.ThrownChains) if (c.Ball.Age >= 6) reached = true;
                }
                if ((stage == "release" || area) && play.Combat.Hero.Casting != null && play.Combat.Hero.Casting.Released) after++;
                if (area && (after > 0 || play.Combat.Hero.Casting == null) && ++after >= ReleaseTicks) reached = true;
                // Lightning's bolt segments (0x5bbcfc) only live a few ticks.
                if (stage == "release" && (after > 0 || play.Combat.Hero.Casting == null) && ++after >= (spell == 0x107 ? 3 : ReleaseTicks)) reached = true;
                if (stage == "trigger") {
                    if (play.Combat.Glyphs.Count > 0 && !placed) {
                        // The lob lands beyond its aim point; walk the dummy onto the glyph.
                        var g = play.Combat.Glyphs[0];
                        foreach (Fighter f in play.Combat.Npcs) { f.Mover.X = (g.X0 + g.X1) / 2; f.Mover.Y = (g.Y0 + g.Y1) / 2; }
                        placed = true;
                    }
                    else if (placed && ++after >= ReleaseTicks) reached = true;
                }
                if (stage == "impact") {
                    // Flare's lobbed head turns into a resting marker (0x5b6640) instead of disappearing.
                    // Multi-missile spells (Spirit Knives' stream, Shards) are captured after the first hit.
                    int flying = 0;
                    foreach (var p in play.Combat.MagicProjectiles) if (!p.Resting) flying++;
                    if (after > 0 || (flew && flying < lastFlying)) { if (++after >= (spell == 0x10b ? 120 : 3)) reached = true; }
                    if (flying > 0) flew = true;
                    lastFlying = flying;
                }
                if (reached) break;
            }
            if (!reached) throw new InvalidOperationException("Spell FX scenario did not reach " + stage);
            play.HeroAnim.Pose(x, y, play.Hero.Heading, play.Ground);
            foreach (Fighter f in play.Combat.Npcs) f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, play.Ground);
            // One light-grid pass as PlaySession.Tick does it: base shades + level lights, then the effect lights
            // (Flare 0x5b6850, lighting.md A9). SB_NO_FX_LIGHT=1 leaves the effect lights out for a before shot.
            play.Lights.Apply();
            play.Combat.LightScrollEffects();
            if (Environment.GetEnvironmentVariable("SB_NO_FX_LIGHT") != "1")
                play.Combat.LightEffects();
            int lit = 0;
            for (int i = 0; i < play.Lights.Shade.Length; i++) if (play.Lights.Shade[i] != play.Lights.Base[i]) lit++;
            foreach (var p in play.Combat.MagicProjectiles)
                Console.WriteLine("FX light: projectile at ({0:0}, {1:0}, {2:0}), ground {3:0}, {4} lit vertices",
                    p.X, p.Y, p.Height, play.Ground.GroundHeight(p.X, p.Y), lit);
            if (spell == 0x134)
                foreach (Fighter f in play.Combat.Npcs)
                    Console.WriteLine("FX shot: {0} shade offset {1}, flashes {2}, status emitters {3}", f.Name, f.ShadeOffset,
                        play.Combat.ActorFlashes.Count, play.Combat.Particles.StatusEmitters.Count);
            Console.WriteLine("FX shot: spell {0:x}, {1}, particles {2}, projectiles {3}",
                spell, stage, play.Combat.Particles.Particles.Count, play.Combat.MagicProjectiles.Count);
            return play;
        }
    }
}

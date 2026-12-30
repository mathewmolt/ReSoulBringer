// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Death's Recollection through the live play path (docs/mechanics/deaths-recollection.md "Live path"): the
    // saved games loaded as the host loads them, the full level scripts, the HUD spell line (HudActions.Run), the
    // follow camera's cursor ray (Interactor.Pick, as TerrainViewer.PickInView) and the click (Interactor.Activate,
    // as TerrainViewer.ClickWorld), then normal session ticks until the vignette has spoken.
    public class LiveRecollectionTests
    {
        static string UserSave(string name)
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Soulbringer.sln"))) d = d.Parent;
            if (d == null) return null;
            string p = Path.Combine(d.FullName, "build/saves", name);
            return File.Exists(Path.Combine(p, "s_main.sav")) ? p : null;
        }

        // As TerrainViewer's load: SaveService.Load's steps, LoadWorld, then the level change the host performs.
        static PlaySession Load(string dir, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }

        // The posed body point (0..28) farthest from the person's origin: a click on the head or feet of a lying body.
        static Vec3 FarPoint(PlaySession s, Fighter f)
        {
            f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, s.Ground);
            Vec3 best = f.Anim.World[0];
            float bestD = -1;
            for (int i = 0; i < 29; i++)
            {
                Vec3 p = f.Anim.World[i];
                float dx = p.X - f.Mover.X, dy = p.Z - f.Mover.Y, dd = dx * dx + dy * dy;
                if (dd > bestD) { bestD = dd; best = p; }
            }
            return new Vec3(best.X, best.Z, best.Y);   // (x, y, height)
        }

        static Vec3 Ray(Vec3 o, Vec3 aim)
        {
            Vec3 d = new Vec3(aim.X - o.X, aim.Y - o.Y, aim.Z - o.Z);
            float len = (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            return new Vec3(d.X / len, d.Y / len, d.Z / len);
        }

        // Selects spell 301 on the HUD, clicks the cursor ray from the camera through `aim`, plays until idle.
        static List<string> LiveCast(PlaySession s, ScriptWorld scripts, Fighter body, Vec3 aim)
        {
            int mana = s.World.Mana;
            var spell = s.Items.Actions.All.Find(a => a.Id == 301);
            Assert.True(HudActions.Run(s, spell), "cast refused: mana " + s.World.Mana + " busy " + s.Combat.Hero.Busy() + " can " + s.Combat.CanCast(s.Combat.Hero, spell));
            Assert.Same(spell, s.Combat.PendingSpell);
            InteractTarget hit = Interactor.Pick(s, s.Camera.Eye, Ray(s.Camera.Eye, aim));
            Assert.Same(body, hit.Fighter);
            Assert.Equal(CursorMode.Spell, Interactor.CursorFor(s, hit));
            Assert.False(scripts.WorldClicksLocked());
            Interactor.Activate(s, hit);
            Assert.Null(s.Combat.PendingSpell);
            Assert.NotNull(s.Combat.Hero.Casting);
            List<string> said = new List<string>();
            bool fx = false;
            for (int i = 0; i < 1500; i++)
            {
                foreach (string l in PersonControlTests.Play(s, scripts, 1))
                    if (said.Count == 0 || said[said.Count - 1] != l) said.Add(l);
                fx |= s.Combat.Particles.Emitters.Exists(e => e.RecollectionTarget == body);
                if (i > 600 && !scripts.Engine.Busy()) break;
            }
            Assert.True(fx, "recollection sparks on the body");
            Assert.Equal(mana - 5, s.World.Mana);
            return said.ConvertAll(l => l.ToLowerInvariant());
        }

        [GameDataFact]
        public void UserMortanSaveCorpseClickStartsHisRecollection()
        {
            string dir = UserSave("user-mortan");   // playtest "stemple 00:43 post mortan new" (gitignored)
            if (dir == null) return;
            ScriptWorld scripts;
            PlaySession s = Load(dir, out scripts);
            PersonControlTests.Play(s, scripts, 120);
            Fighter bishop = s.Combat.Find("BISHOP");
            Assert.False(bishop.Alive());
            Assert.False(s.World.Flags.Has("gt_DR_BISHOP"));
            Vec3 aim = FarPoint(s, bishop);
            // The old fixed 48-unit cylinder on the origin misses the far end of his lying corpse.
            Assert.Equal(float.MaxValue, Picking.RayCylinder(s.Camera.Eye, Ray(s.Camera.Eye, aim), bishop.Mover.X,
                bishop.Mover.Y, Interactor.CharacterRadius, bishop.Mover.Z, bishop.Mover.Z + Interactor.CharacterHeight));
            List<string> said = LiveCast(s, scripts, bishop, aim);
            Assert.Contains("bm016a", said);
            Assert.True(s.World.Flags.Has("gt_DR_BISHOP"));
        }

        static void AssertLying(PlaySession s, Fighter body)
        {
            Assert.Equal("special/rs1fc2", body.Anim.Player.Current.Name);
            Assert.True(body.Anim.Player.Ended);
            body.Anim.Pose(body.Mover.X, body.Mover.Y, body.Mover.Heading, s.Ground);
            float top = float.MinValue;
            for (int i = 0; i < 29; i++) top = Math.Max(top, body.Anim.World[i].Y);
            Assert.True(top - body.Mover.Z < 130, "lying, top " + (top - body.Mover.Z));
            // On her back on the table (ravint1 floor 736, table top 880): head (point 0) and feet (19, 20) level.
            float head = body.Anim.World[0].Y, feet = (body.Anim.World[19].Y + body.Anim.World[20].Y) / 2;
            Assert.True(Math.Abs(head - feet) < 40, "head " + head + " feet " + feet);
            Assert.True(Math.Abs(feet - 880) < 40 && Math.Abs(body.Mover.Z - 880) < 1, "on the table: feet " + feet + " z " + body.Mover.Z);
        }

        // was: fx_missile_find_hit_obj_mark_burnt (0x57e184) from Fire Bolt's hit callback 0x57cc60: the bolt on
        // ELSBETH_BODY adds ELSBETH_BURNT and ravint1's BurnElsbeth frees her once.
        [GameDataFact]
        public void FireBoltOnElsbethsBodyRunsBurnElsbethOnce()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter body = s.Combat.Find("ELSBETH_BODY");
            PersonControlTests.Play(s, scripts, 1200);
            AssertLying(s, body);
            var bolt = s.Items.Actions.All.Find(a => a.Id == 0x122);
            s.World.Player.Stats.Base[Soulbringer.Progress.HeroStats.Magic] = 100;
            for (int n = 0; n < 2; n++)
            {
                s.World.Mana = 100;
                s.World.Flags.Set("f_ATTUNED_" + bolt.Group28.ToUpperInvariant(), 1);
                s.Teleport(body.Mover.X - 300, body.Mover.Y, 0);
                PersonControlTests.Play(s, scripts, 120);
                Assert.True(HudActions.Run(s, bolt), "cast refused");
                InteractTarget hit = Interactor.Pick(s, s.Camera.Eye, Ray(s.Camera.Eye, FarPoint(s, body)));
                Assert.Same(body, hit.Fighter);
                Interactor.Activate(s, hit);
                List<string> said = new List<string>();
                for (int i = 0; i < 1500; i++)
                {
                    foreach (string l in PersonControlTests.Play(s, scripts, 1))
                        said.Add(l.ToLowerInvariant());
                    if (i > 600 && !scripts.Engine.Busy()) break;
                }
                Assert.True(s.World.Flags.Has("ELSBETH_BURNT"));
                Assert.True(s.World.Flags.Has("f_ELSBETH_FREED"));
                if (n == 0) Assert.Contains("erbody", said);
                else Assert.DoesNotContain("erbody", said);
            }
        }

        [GameDataFact]
        public void UserRavint1SaveElsbethLiesAndRecollectionSpeaks()
        {
            string dir = UserSave("user-ravint1");   // playtest "ravint1 23:27" (gitignored)
            if (dir == null) return;
            ScriptWorld scripts;
            PlaySession s = Load(dir, out scripts);
            Fighter body = s.Combat.Find("ELSBETH_BODY");
            // The completed cF_TALK_THEN_DIE capture holds its last frame after the load, not replayed standing.
            AssertLying(s, body);
            PersonControlTests.Play(s, scripts, 60);
            AssertLying(s, body);
            Assert.True(body.Alive());
            s.Teleport(body.Mover.X - 300, body.Mover.Y, 0);
            PersonControlTests.Play(s, scripts, 120);
            Assert.False(s.World.Flags.Has("f_ELSBETH_FREED"));
            List<string> said = LiveCast(s, scripts, body, FarPoint(s, body));
            Assert.Equal(new[] { "hxdre1" }, said);
            Assert.True(s.World.Flags.Has("gt_DR_EL_BODY"));
            AssertLying(s, body);
        }

        [GameDataFact]
        public void FreshRavint1ElsbethRecollectionThroughLivePath()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter body = s.Combat.Find("ELSBETH_BODY");
            Assert.NotNull(body);
            PersonControlTests.Play(s, scripts, 1200);   // the capture (887 frames at 120/s) plays out
            AssertLying(s, body);
            s.World.Mana = 100;
            s.World.Flags.Set("f_ATTUNED_" + s.Items.Actions.All.Find(a => a.Id == 301).Group28.ToUpperInvariant(), 1);
            s.Teleport(body.Mover.X - 300, body.Mover.Y, 0);
            PersonControlTests.Play(s, scripts, 120);
            List<string> said = LiveCast(s, scripts, body, FarPoint(s, body));
            Assert.Contains("hxdre1", said);
            Assert.True(s.World.Flags.Has("gt_DR_EL_BODY"));
        }
    }
}

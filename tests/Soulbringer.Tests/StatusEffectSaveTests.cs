// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Fx;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Daze sparks, vomit, the save / load of the camera roll, the daze and the fire boxes, and Boulder's camera bump
    // (docs/mechanics/potions.md, docs/formats/savegame.md, docs/mechanics/spell-fx.md).
    public class StatusEffectSaveTests
    {
        static PlaySession Session(out ScriptWorld scripts)
        {
            PlaySession s = PersonControlTests.Enter("eriv", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Combat.Npcs.Clear();
            s.Combat.BypassArmour = true;
            s.World.HpMax = s.Combat.Hero.HpMax = 3000;
            s.World.Hp = s.Combat.Hero.Hp = 1000;
            return s;
        }

        static bool Use(PlaySession s, string item)
        {
            ActionDef a = s.Items.Actions.ForItem(item)[0];
            s.World.Player.Give(Item.Create(s.Items.Find(item), "t" + item, 2));
            return ItemUse.Use(s.World, a, s.Combat);
        }

        [GameDataFact]
        public void TrippyStartsDazeSparksForThirtyThreeTicksPerSecondAndASecondOneKeepsTheLonger()
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            Assert.True(Use(s, "mshrm_trippy"));
            ParticleSystem.StatusEmitter e = Assert.Single(s.Combat.Particles.StatusEmitters);
            Assert.Equal(ParticleSystem.StatusKind.Daze, e.Kind);
            Assert.Same(s.Combat.Hero, e.Owner);
            Assert.Equal(330f, e.Remaining);
            Assert.Equal(0.05f, e.Rate);
            e.Remaining = 400;
            Assert.True(Use(s, "mshrm_trippy"));
            Assert.Single(s.Combat.Particles.StatusEmitters);
            Assert.Equal(400f, e.Remaining);   // max(old, new)
            e.Remaining = 100;
            Assert.True(Use(s, "mshrm_trippy"));
            Assert.Equal(330f, e.Remaining);
            // sparks above the head that grow to 50 and shrink away
            int seen = 0;
            float biggest = 0;
            for (int i = 0; i < 200; i++)
            {
                s.Tick(new MoveInput(), new CameraInput());
                foreach (FxParticle p in s.Combat.Particles.Particles)
                    if (p.Definition == ParticleSystem.DazeSpark) { seen++; biggest = Math.Max(biggest, p.Size); }
            }
            Assert.True(seen > 0);
            Assert.True(biggest > 40 && biggest <= 50, "size " + biggest);
            Assert.True(s.Combat.HeroDazeLeft() > 0);
        }

        [GameDataFact]
        public void SickmanVomitsAStreamWithTrailingChildrenAtTheVEvent()
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            Assert.True(Use(s, "mshrm_sick"));
            bool emitter = false;
            int drops = 0, trail = 0;
            for (int i = 0; i < 400; i++)
            {
                s.Tick(new MoveInput(), new CameraInput());
                foreach (ParticleSystem.StatusEmitter e in s.Combat.Particles.StatusEmitters)
                    if (e.Kind == ParticleSystem.StatusKind.Vomit) { emitter = true; Assert.Equal(0.2f, e.Rate); }
                foreach (FxParticle p in s.Combat.Particles.Particles)
                {
                    if (p.Definition == ParticleSystem.VomitSpark) { drops++; Assert.True(p.Vz == -10); Assert.InRange(p.Size, 5, 14); }
                    if (p.Definition == ParticleSystem.VomitTrail) trail++;
                }
            }
            Assert.True(emitter);
            Assert.True(drops > 0 && trail > 0, drops + " / " + trail);
            Assert.Empty(s.Combat.Particles.StatusEmitters);   // timer 40
        }

        [Fact]
        public void DazeSparkGrowsToFiftyThenShrinksAndDies()
        {
            ParticleSystem ps = new ParticleSystem();
            FxParticle p = ps.Spawn(ParticleSystem.DazeSpark, 0, 0, 100);
            p.Size = 1; p.OrbitTime = 1;
            int ticks = 0;
            float max = 0;
            while (ps.Particles.Count > 0 && ticks < 200) { ps.Update(1, null); ticks++; max = Math.Max(max, p.Size); }
            Assert.Equal(50f, max);
            // 1 -> 50 by +2 a tick (25 ticks), then -4 a tick to below 1 (13 ticks)
            Assert.InRange(ticks, 36, 40);
        }

        [Fact]
        public void BoulderBumpsTheLookAtAboveSizeTwentyFive()
        {
            ParticleSystem ps = new ParticleSystem();
            ps.BoulderSplit(0, 0, 0, 0, -10, 20, null);
            Assert.Equal(0f, ps.TakeCameraBump());
            ps.BoulderSplit(0, 0, 0, 0, -10, 80.7f, null);
            Assert.Equal(80f, ps.TakeCameraBump());
            Assert.Equal(0f, ps.CameraBump);
        }

        [Fact]
        public void CameraBumpMovesOnlyTheLookAtAndSettlesBack()
        {
            FollowCamera c = new FollowCamera();
            Vec3 hero = new Vec3(5000, 5000, 300);
            c.SnapTo(hero, 0, null);
            for (int i = 0; i < 100; i++) c.Tick(0.03f, new CameraInput(), hero, null);
            Vec3 eye = c.Eye, target = c.Target;
            c.Bump(80);
            Assert.Equal(target.Z + 80, c.Target.Z, 3);
            c.Tick(0.03f, new CameraInput(), hero, null);
            Assert.Equal(eye.Z, c.Eye.Z, 2);
            Assert.True(c.Target.Z > target.Z + 40);
            for (int i = 0; i < 200; i++) c.Tick(0.03f, new CameraInput(), hero, null);
            Assert.Equal(target.Z, c.Target.Z, 2);
            Assert.Equal(eye.Z, c.Eye.Z, 2);
        }

        [Fact]
        public void SidecarCarriesTheDaze()
        {
            string text = ControlSaveFile.WithDaze(ControlSaveFile.Write(new List<KeyValuePair<string[], ControlRecord>>()), 7.25f);
            Assert.Equal(7.25f, ControlSaveFile.ReadDaze(text));
            Assert.Equal(0f, ControlSaveFile.ReadDaze(ControlSaveFile.Write(new List<KeyValuePair<string[], ControlRecord>>())));
        }

        static byte[] Record(byte kind, byte owner, float timer, float rate, int spawn, int init)
        {
            byte[] b = new byte[FxEmitterSave.Size];
            SaveBytes.SetFloat(b, 0x18, timer);
            b[0x1c] = kind; b[0x1d] = owner;
            SaveBytes.SetFloat(b, 0x20, rate);
            SaveBytes.SetFloat(b, 0x24, 0.5f);
            SaveBytes.SetInt(b, 0x28, FxEmitterSave.TimerId);
            SaveBytes.SetInt(b, 0x2c, spawn);
            SaveBytes.SetInt(b, 0x30, init);
            return b;
        }

        static byte[] Fire(float x, float y, float h, float timer, int init)
        {
            byte[] b = Record(1, 0xff, timer, 2, FxEmitterSave.BoxId, init);
            SaveBytes.SetFloat(b, 0, x - 50); SaveBytes.SetFloat(b, 4, y - 50); SaveBytes.SetFloat(b, 8, h + 5);
            SaveBytes.SetFloat(b, 12, x + 50); SaveBytes.SetFloat(b, 16, y + 50); SaveBytes.SetFloat(b, 20, h + 45);
            return b;
        }

        [Fact]
        public void HeroDazeIsInferredFromTheSparksTimer()
        {
            var list = new List<SavedFxEmitter> {
                new SavedFxEmitter { Raw = Record(8, 0, 330, 0.05f, FxEmitterSave.RenderPointId, FxEmitterSave.DazeId), Owner = "P" } };
            Assert.Equal(15f, FxEmitterSave.InferHeroDaze(list), 4);
            list[0].Owner = "ER_BRIGAND";
            Assert.Equal(0f, FxEmitterSave.InferHeroDaze(list));
        }

        [GameDataFact]
        public void EmitterRecordsRoundTripByteIdenticalAndInPlace()
        {
            SaveGameFiles files = SaveGameFiles.ReadDirectory(SaveFormatTests.SampleDirs()[0]);
            SaveMainFile m = files.Main;
            int hero = m.Persons.IndexOf(m.Player());
            byte[] other = Record(8, 0, 10, 1, 0x0c, 0x46);   // a release spark: not simulated, kept in place
            m.Particles.Clear();
            m.Particles.Add(Fire(1000, 2000, 300, 450, FxEmitterSave.YellowFireId));
            m.Particles.Add(other);
            m.Particles.Add(Record(8, (byte)hero, 200, 0.05f, FxEmitterSave.RenderPointId, FxEmitterSave.DazeId));
            m.Particles.Add(Fire(3000, 2000, 100, 30, FxEmitterSave.BlueFireRaw));
            byte[] before = m.Write();
            List<SavedFxEmitter> list = FxEmitterSave.Load(m);
            Assert.Equal(3, list.Count);
            Assert.Equal("P", list[1].Owner);
            FxEmitterSave.Store(m, list);
            Assert.Equal(before, m.Write());
            // through the live pool: an unticked import exports the same records
            Fighter p = new Fighter { Name = "P", IsHero = true };
            ParticleSystem ps = new ParticleSystem();
            ps.ImportSaved(list, n => n == "P" ? p : null, null);
            Assert.Equal(2, ps.FireEmitters.Count);
            Assert.Single(ps.StatusEmitters);
            Assert.Equal(1000f, ps.FireEmitters[0].X);
            Assert.Equal(300f, ps.FireEmitters[0].Height);
            Assert.Same(ParticleSystem.ScriptFire[1], ps.FireEmitters[1].Definition);
            FxEmitterSave.Store(m, ps.ExportSaved());
            Assert.Equal(before, m.Write());
            // the timers go on; a second daze for the same owner only raises its timer; a new emitter is appended
            ps.StatusEmitters[0].Remaining = 50;
            ps.Daze(p, 40);
            Assert.Single(ps.StatusEmitters);
            ps.Fire(5000, 5000, null, 2, 40);
            FxEmitterSave.Store(m, ps.ExportSaved());
            Assert.Equal(5, m.Particles.Count);
            Assert.Same(other, m.Particles[1]);
            Assert.True(FxEmitterSave.IsDaze(m.Particles[2]));
            Assert.Equal(50f, SaveBytes.GetFloat(m.Particles[2], 0x18));
            Assert.Equal(hero, m.Particles[2][0x1d]);
            Assert.Equal(2, FxEmitterSave.FireColour(m.Particles[4]));
            Assert.Equal(4950f, SaveBytes.GetFloat(m.Particles[4], 0));
            Assert.Equal(40f, SaveBytes.GetFloat(m.Particles[4], 0x18));
        }

        [GameDataFact]
        public void ShakeRoundTripsThroughMiscAndCameraAndAnUnchangedSaveStaysIdentical()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            SaveGameFiles files = SaveGameFiles.ReadDirectory(SaveFormatTests.SampleDirs()[0]);
            byte[] before = files.Main.Write();
            WorldState w = new WorldState();
            OriginalSave.Load(files, items, w);
            Assert.True(w.HasShake);
            OriginalSave.Apply(w, files, null);
            Assert.Equal(before, files.Main.Write());
            w.ShakeIntensity = 6.5f; w.ShakePhase = 1.25f; w.ShakeRoll = 0.1f; w.ShakeRollGoal = 0.2f;
            OriginalSave.Apply(w, files, null);
            WorldState loaded = new WorldState();
            OriginalSave.Load(SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai), items, loaded);
            Assert.Equal(6.5f, loaded.ShakeIntensity);
            Assert.Equal(1.25f, loaded.ShakePhase);
            Assert.Equal(0.1f, loaded.ShakeRoll);
            Assert.Equal(0.2f, loaded.ShakeRollGoal);
            // the misc tail after the shake (5 dwords) is untouched
            int at = HeroSave.ShakeOffset(files.Main);
            Assert.Equal(at + 8 + 20, files.Main.Misc.Length);
        }

        [GameDataFact]
        public void LoadingASaveBringsBackTheRollTheDazeAndTheEmitters()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            SaveGameFiles files = SaveGameFiles.ReadDirectory(SaveFormatTests.SampleDirs()[0]);
            SaveMainFile m = files.Main;
            int hero = m.Persons.IndexOf(m.Player());
            m.Particles.Add(Record(8, (byte)hero, 200, 0.05f, FxEmitterSave.RenderPointId, FxEmitterSave.DazeId));
            m.Particles.Add(Fire(1000, 2000, 300, 450, FxEmitterSave.GreenFireId));
            WorldState w = new WorldState();
            OriginalSave.Load(files, items, w);
            Assert.Equal(200f / 33 * 1.5f, w.HeroDazeSeconds, 3);
            w.ShakeIntensity = 5; w.ShakePhase = 2;
            LevelTerrain level = LevelLoader.Load(fs, w.Level);
            LevelObjects objects = LevelObjects.Load(fs, w.Level, null);
            PlaySession play = PlaySession.Start(fs, level, objects);
            ScriptWorld scripts = new ScriptWorld(play);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            play.Camera.Shake.Intensity = 1;
            play.LoadWorld(w);
            play.EnterLevel(level, objects, null);
            Assert.Equal(5f, play.Camera.Shake.Intensity);
            Assert.Equal(2f, play.Camera.Shake.Phase);
            Assert.Single(play.Combat.Particles.FireEmitters, f => !f.Permanent);   // the level's AddBigFire boxes are re-made
            ParticleSystem.StatusEmitter e = Assert.Single(play.Combat.Particles.StatusEmitters);
            Assert.Same(play.Combat.Hero, e.Owner);
            Assert.Equal(200f, e.Remaining);
            Assert.True(scripts.Hero.OverrideActive());
            Assert.Equal(200f / 33 * 1.5f, play.Combat.HeroDazeLeft(), 3);
            play.SyncWorld();
            Assert.Equal(5f, play.World.ShakeIntensity);
            Assert.Equal(2, play.World.FxEmitters.FindAll(f => !FxEmitterSave.IsBigFire(f.Raw)).Count);
            // the save's AddBigFire boxes come back; OB-016: TempSetup's AddBigFire on the same spot is not stacked
            int saved = files.Main.Particles.FindAll(FxEmitterSave.IsBigFire).Count;
            Assert.Equal(saved, play.World.FxEmitters.FindAll(f => FxEmitterSave.IsBigFire(f.Raw)).Count);
        }
    }
}

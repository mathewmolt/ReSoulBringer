// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Fx;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class ScriptFireTests
    {
        class Ground : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 100; }
        }
        [Fact]
        public void OriginalBoxMotionArtAndFinalEmission()
        {
            for (int colour = 0; colour < 3; colour++) {
                ParticleSystem fx = new ParticleSystem();
                fx.Fire(1000, 2000, new Ground(), colour, 40);
                for (int i = 0; i < 41; i++) fx.Update(1, new Ground());
                Assert.Empty(fx.FireEmitters);
                Assert.Equal(66, fx.Particles.Count); // Frame lifetime plus the original new-entry skip.
                ParticleDefinition d = fx.Particles[0].Definition;
                Assert.Equal(65, d.Page); Assert.Equal(new[] { 0, 128, 192 }[colour], d.V);
                Assert.Equal(16, d.Frames); Assert.Equal(0.5f, d.FrameRate);
                Assert.Equal(32, d.Lifetime); Assert.Equal(50, d.Size);
                Assert.Equal(0.4f, d.Gravity); Assert.True(d.Oriented); Assert.True(d.GroundKill);
                FxParticle last = fx.Particles[fx.Particles.Count - 1];
                Assert.InRange(last.X, 950, 1049); Assert.InRange(last.Y, 1950, 2049);
                Assert.InRange(last.Height, 105, 144); Assert.Equal(1, last.Vz);
                Assert.InRange(last.Vx, -3, 3); Assert.InRange(last.Vy, -3, 3);
                Assert.Equal(0, last.Age); // Fire is emitted after the particle pass.
                for (int i = 0; i < 32; i++) fx.Update(1, new Ground());
                Assert.NotEmpty(fx.Particles);
                fx.Update(1, new Ground()); Assert.Empty(fx.Particles);
            }
        }

        [Fact]
        public void OB016BigFireIsNotStackedUnlessFixesOff()
        {
            ParticleSystem fx = new ParticleSystem();
            Assert.False(OriginalBugFixes.BigFireAlreadyBurning(false, fx, 23403, 33909));
            Assert.NotNull(fx.BigFire(23403, 33909, new Ground()));
            Assert.True(OriginalBugFixes.BigFireAlreadyBurning(false, fx, 23403, 33909));
            Assert.False(OriginalBugFixes.BigFireAlreadyBurning(false, fx, 24000, 33909));
            Assert.False(OriginalBugFixes.BigFireAlreadyBurning(true, fx, 23403, 33909));
        }

        [Fact]
        public void BigFireIsPermanentYellowBoxSavedWithItsLightCallback()
        {
            ParticleSystem fx = new ParticleSystem();
            Assert.NotNull(fx.BigFire(23403, 33909, new Ground()));
            for (int i = 0; i < 1000; i++) fx.Update(1, new Ground());
            Assert.Single(fx.FireEmitters);
            Assert.NotEmpty(fx.Particles);
            Assert.Same(ParticleSystem.ScriptFire[0], fx.Particles[0].Definition);
            FxParticle p = fx.Particles[fx.Particles.Count - 1];
            Assert.InRange(p.X, 23353, 23452); Assert.InRange(p.Height, 105, 144);
            // EMSTART keeps it with the light callback id 1 (0x4f3fc0) and restores it as the same permanent box
            SavedFxEmitter saved = Assert.Single(fx.ExportSaved());
            Assert.True(FxEmitterSave.IsBigFire(saved.Raw));
            Assert.Equal(FxEmitterSave.LightId, SaveBytes.GetInt(saved.Raw, 0x28));
            Assert.Equal(23353f, SaveBytes.GetFloat(saved.Raw, 0)); Assert.Equal(145f, SaveBytes.GetFloat(saved.Raw, 0x14));
            ParticleSystem back = new ParticleSystem();
            back.ImportSaved(new System.Collections.Generic.List<SavedFxEmitter> { saved }, null, null);
            ParticleSystem.FireEmitter e = Assert.Single(back.FireEmitters);
            Assert.True(e.Permanent); Assert.Equal(23403f, e.X); Assert.Equal(100f, e.Height);
            Assert.Same(ParticleSystem.ScriptFire[0], e.Definition);
            Assert.Equal(saved.Raw, Assert.Single(back.ExportSaved()).Raw);
        }

        [GameDataFact]
        public void RatesAndSeekingVelocityMatchOriginalInitializedImage()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream)) {
                uint[] rates = { 0x36899ac, 0x368997c, 0x36899dc, 0x36889f4, 0x3688a24, 0x3688a54, 0x3689a0c, 0x368d414 };
                uint[] speeds = { 0x3687664, 0x36876a4, 0x3687864 };
                foreach (uint address in rates) Assert.Equal(2, ImageFloat(image, pe, address));
                foreach (uint address in speeds) Assert.Equal(3, ImageFloat(image, pe, address));
            }
        }
        static float ImageFloat(byte[] image, System.Reflection.PortableExecutable.PEReader pe, uint address)
        {
            uint rva = address - 0x400000;
            foreach (var section in pe.PEHeaders.SectionHeaders)
                if (rva >= section.VirtualAddress && rva < section.VirtualAddress + section.SizeOfRawData)
                    return System.BitConverter.ToSingle(image, (int)(section.PointerToRawData + rva - section.VirtualAddress));
            throw new System.Exception("Original image address missing");
        }

        [GameDataFact]
        public void EachScriptCommandUsesOriginalEmitterTimerColourAndSound()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "eriv");
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(play);
            string[] commands = { "FX_GreenFire P", "FX_GreenFire 123 456", "FX_BlueFire P", "FX_BlueFire 123 456",
                "FX_YellowFire P", "FX_YellowFire 123 456", "FX_BurnPerson P", "FX_BlueBurn P", "FX_GreenBurn P", "FX_YellowBurn P" };
            int[] colours = { 2, 2, 1, 1, 0, 0, 0, 1, 2, 0 };
            int[] sounds = { 0x2d4, 0x2d4, 0x2d3, 0x2d3, 0x2e6, 0x2e6, 0x2cf, -1, -1, -1 };
            for (int i = 0; i < commands.Length; i++) {
                play.Combat.Particles.FireEmitters.Clear(); play.Sounds.Clear();
                scripts.Engine.ExecuteNow(commands[i]);
                var e = Assert.Single(play.Combat.Particles.FireEmitters);
                Assert.Same(ParticleSystem.ScriptFire[colours[i]], e.Definition);
                Assert.Equal(i == 6 ? 500 : i > 6 ? 33 : 40, e.Remaining);
                Assert.Equal(2, e.Rate);
                Assert.Equal(commands[i].Contains("123") ? 123 : (int)play.Hero.X, e.X);
                Assert.Equal(commands[i].Contains("456") ? 456 : (int)play.Hero.Y, e.Y);
                Assert.Equal((int)play.Ground.GroundHeight(e.X, e.Y), e.Height);
                if (sounds[i] < 0) Assert.Empty(play.Sounds);
                else Assert.Equal(sounds[i], Assert.Single(play.Sounds).Index);
            }
            string[] glows = { "FX_BlueFireGlow", "FX_RedFireGlow", "FX_WhiteFireGlow" };
            int[] glowSounds = { 0x2cd, 0x2de, 0x2e5 };
            for (int i = 0; i < glows.Length; i++) {
                play.World.GlowFountains.Clear(); play.Sounds.Clear();
                scripts.Engine.ExecuteNow(glows[i] + " P");
                Assert.Equal(2, play.World.GlowFountains.Emitters.Count);
                Assert.Equal(glowSounds[i], Assert.Single(play.Sounds).Index);
                Assert.Equal(165, play.World.GlowFountains.Emitters[0].Remaining);
                Assert.Equal(1, play.World.GlowFountains.Emitters[0].Rate);
            }
            play.Combat.Particles.FireEmitters.Clear();
            scripts.Engine.ExecuteNow("FX_GreenFire missing");
            scripts.Engine.ExecuteNow("FX_BurnPerson missing");
            Assert.Empty(play.Combat.Particles.FireEmitters);
        }

        [GameDataFact]
        public void JakeRemovalWaitsFastForwardAndSkipKeepFiniteDetachedFire()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var level = LevelLoader.Load(fs, "jake");
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, "jake", null));
            ScriptWorld scripts = new ScriptWorld(play);
            string[] names = { "JAKE", "JAKE_RAAL", "JAKE_SHADOW1" };
            for (int mode = 0; mode < 3; mode++) {
                play.Combat.Particles.FireEmitters.Clear(); play.Combat.Particles.Particles.Clear();
                foreach (string name in names) {
                    scripts.Engine.ExecuteNow("PlaceC " + name + " pJAKE_JAKES_STUDY");
                    Assert.NotNull(play.Combat.Find(name));
                }
                var block = ScriptFile.Parse("VIG Fire FALSE\rFX_GreenFire JAKE\rKillC JAKE\rWait 100\rFX_GreenFire JAKE_RAAL\rKillC JAKE_RAAL\rWait 200\rFX_GreenFire JAKE_SHADOW1\rKillC JAKE_SHADOW1\rEND\r", "sb-fire.s").Blocks[0];
                scripts.Engine.RunBlock(block);
                Assert.Single(play.Combat.Particles.FireEmitters);
                Assert.Null(play.Combat.Find("JAKE"));
                if (mode == 1) scripts.Engine.FastForward();
                if (mode == 2) scripts.Engine.Skip();
                for (int i = 0; i < 12; i++) {
                    scripts.Engine.Tick(0.03, 0.045);
                    play.Combat.Particles.Update(1, play.Ground);
                }
                Assert.False(scripts.Engine.Busy());
                foreach (string name in names) Assert.Null(play.Combat.Find(name));
                Assert.Equal(3, play.Combat.Particles.FireEmitters.Count);
                Assert.NotEmpty(play.Combat.Particles.Particles);
                for (int i = 0; i < 73; i++) play.Combat.Particles.Update(1, play.Ground);
                Assert.Empty(play.Combat.Particles.FireEmitters); Assert.Empty(play.Combat.Particles.Particles);
            }
        }
    }
}

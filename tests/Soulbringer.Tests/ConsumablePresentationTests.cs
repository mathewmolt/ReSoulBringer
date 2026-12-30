// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // Ale / booze camera roll, the SICKMAN special and the mshrm_trippy daze (docs/mechanics/potions.md,
    // docs/mechanics/camera.md A9).
    public class ConsumablePresentationTests
    {
        [Fact]
        public void AleAloneNeverRollsAndDecaysInTwoHundredFiftyTicks()
        {
            CameraShake c = new CameraShake();
            Assert.False(c.Add(1, () => 32767));
            Assert.Equal(1f, c.Intensity);
            c.Tick(1);
            Assert.Equal(0f, c.RollGoal);            // (1 - 2) < 0: no roll at or below 2
            Assert.Equal(1 - 0.004f, c.Intensity, 6);
            for (int i = 0; i < 250; i++) c.Tick(1);
            Assert.Equal(0f, c.Intensity);
            Assert.Equal(0f, c.Roll);
        }

        [Fact]
        public void BoozeRollsByCosPhaseTimesTenthOfExcessClampedAtTwentyTwoAndAHalfDegrees()
        {
            CameraShake c = new CameraShake();
            Assert.False(c.Add(5, () => 32767));     // 5 is not above 5
            c.Step(1);
            Assert.Equal(4.996f, c.Intensity, 5);
            Assert.Equal(0.015625f, c.Phase);
            Assert.Equal((float)(Math.Cos(0.015625) * (4.996f - 2) * 0.1), c.RollGoal, 5);
            CameraShake big = new CameraShake();
            big.Add(20, () => 0);
            big.Step(1);
            Assert.Equal((float)(Math.Cos(0.015625) * 0.392657475), big.RollGoal, 6);
            // the roll follows by 0.1 of the gap per tick and snaps within 0.001
            float goal = c.RollGoal;
            c.SmoothRoll(1);
            Assert.Equal(goal * 0.1f, c.Roll, 6);
            c.SmoothRoll(20);
            Assert.Equal(goal, c.Roll);
            // 5 -> 2 at 0.004 per tick: the roll lasts 750 ticks (22.5 s)
            CameraShake d = new CameraShake();
            d.Add(5, () => 0);
            for (int i = 0; i < 749; i++) d.Step(1);
            Assert.True(d.Intensity > 2);
            d.Step(2);
            Assert.True(d.Intensity < 2);
            Assert.Equal(0f, d.RollGoal);
        }

        [Fact]
        public void AboveFiveACoinTossMakesTheHeroSick()
        {
            CameraShake c = new CameraShake();
            c.Add(5, () => 0);
            Assert.True(c.Add(1, () => 16384));     // trunc(16384 * 2 / 32768) = 1
            Assert.False(c.Add(1, () => 16383));    // 0
        }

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
        public void AleAndBoozeAddToTheCameraShake()
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            Assert.True(Use(s, "ale"));
            Assert.Equal(1f, s.Camera.Shake.Intensity);
            Assert.True(Use(s, "ptn_booze"));
            Assert.Equal(6f, s.Camera.Shake.Intensity);
            for (int i = 0; i < 200; i++) s.Tick(new MoveInput(), new CameraInput());
            Assert.NotEqual(0f, s.Camera.Shake.Roll);
        }

        [GameDataTheory]
        [InlineData("mshrm_sick")]
        [InlineData("mshrm_bigmana")]
        public void SickmanPlaysTheSpecialClipAndVomitsForTenAtFrame180(string item)
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            Assert.True(Use(s, item));
            Assert.True(s.Combat.SickmanPending);
            s.Tick(new MoveInput(), new CameraInput());
            var clip = s.Combat.Hero.Anim.Action;
            Assert.NotNull(clip);
            Assert.Equal("special/sickman", clip.Name);
            Assert.True(clip.FrameCount > CombatSystem.SickmanEventFrame);
            int hp = s.Combat.Hero.Hp;
            int sounds = 0;
            for (int i = 0; i < 2000 && s.Combat.Hero.Anim.Action == clip; i++)
            {
                s.Sounds.Clear();
                s.Tick(new MoveInput(), new CameraInput());
                sounds += s.Sounds.FindAll(r => r.Index == CombatSystem.VomitSound).Count;
            }
            Assert.Equal(1, sounds);
            Assert.Equal(hp - CombatSystem.VomitDamage, s.Combat.Hero.Hp);
            Assert.NotSame(clip, s.Combat.Hero.Anim.Action);   // ended (a hit reaction to the damage may follow)
        }

        [GameDataFact]
        public void TrippyDazesTheHeroForFifteenSecondsThenReturnsControl()
        {
            ScriptWorld scripts;
            PlaySession s = Session(out scripts);
            Assert.True(Use(s, "mshrm_trippy"));
            Assert.Contains(s.Sounds, r => r.Index == CombatSystem.DazeSound);
            ScriptActor hero = scripts.Hero;
            Assert.NotNull(hero);
            Assert.True(hero.OverrideActive());
            float x0 = s.Hero.X, y0 = s.Hero.Y;
            // the keys do not take the hero back while dazed
            int ticks = (int)(14.5f / (PlaySession.TickSeconds * PlaySession.GameTimeScale));
            int driven = 0;
            for (int i = 0; i < ticks; i++)
            {
                MoveInput m = new MoveInput();
                m.Forward = 1;
                s.Tick(m, new CameraInput());
                if (hero.Task != ScriptTask.None) driven++;
            }
            Assert.True(hero.OverrideActive());
            Assert.True(driven > ticks / 2, "the sequence drives the hero: " + driven + "/" + ticks);
            foreach (string clip in ConfusionSequence.Staggers)
                Assert.NotNull(scripts.CaptureClip(clip));
            for (int i = 0; i < ticks && hero.OverrideActive(); i++)
                s.Tick(new MoveInput(), new CameraInput());
            Assert.False(hero.OverrideActive());
            Assert.Equal(ScriptTask.None, hero.Task);
            // the keys move the hero again (a vignette the wander may have walked into is played out first)
            PersonControlTests.Settle(s, scripts);
            Assert.False(hero.OverrideActive());
            float x1 = s.Hero.X, y1 = s.Hero.Y;
            for (int i = 0; i < 30; i++)
            {
                MoveInput m = new MoveInput();
                m.Forward = 1;
                s.Tick(m, new CameraInput());
            }
            Assert.True(Math.Abs(s.Hero.X - x1) + Math.Abs(s.Hero.Y - y1) > 20, "keys walk after the daze");
        }

        [Fact]
        public void ConfusionSequenceShape()
        {
            FilterControl outer = Assert.IsType<FilterControl>(ConfusionSequence.Build(15, true));
            Assert.Equal(FilterKind.Timeout, outer.Kind);
            Assert.Equal(15f, outer.Seconds);
            SequenceControl list = Assert.IsType<SequenceControl>(outer.Inner);
            Assert.Equal(2, list.Mode);
            Assert.Equal(2, list.Items.Count);
            FilterControl wander = Assert.IsType<FilterControl>(list.Items[0]);
            Assert.Equal(5f, wander.Seconds);
            Assert.IsType<WanderControl>(wander.Inner);
            FilterControl stagger = Assert.IsType<FilterControl>(list.Items[1]);
            Assert.Equal(1f, stagger.Seconds);
            Assert.Equal(3, Assert.IsType<SequenceControl>(stagger.Inner).Items.Count);
        }

        [GameDataFact]
        public void ConstantsMatchOriginalImageData()
        {
            byte[] image = GameFileSystem.FromEnvironment().ReadAllBytes("SoulbringeVCnoeax.exe");
            using (var stream = new System.IO.MemoryStream(image))
            using (var pe = new System.Reflection.PortableExecutable.PEReader(stream))
            {
                byte[] At(uint va, int n)
                {
                    foreach (var section in pe.PEHeaders.SectionHeaders)
                    {
                        uint rva = va - 0x400000;
                        if (rva < section.VirtualAddress || rva >= section.VirtualAddress + section.SizeOfRawData) continue;
                        byte[] b = new byte[n];
                        Array.Copy(image, (int)(section.PointerToRawData + rva - section.VirtualAddress), b, 0, n);
                        return b;
                    }
                    throw new Exception("unmapped");
                }
                float F(uint va) { return BitConverter.ToSingle(At(va, 4), 0); }
                double D(uint va) { return BitConverter.ToDouble(At(va, 8), 0); }
                string S(uint va, int n) { return SaveBytes.GetString(At(va, n), 0, n); }
                Assert.Equal(CameraShake.Decay, D(0x367a778));
                Assert.Equal(CameraShake.Threshold, F(0x367a788));
                Assert.Equal(CameraShake.Scale, D(0x367a7a0));
                Assert.Equal(CameraShake.PhaseRate, D(0x367a798));
                Assert.Equal(CameraShake.MaxRoll, D(0x367a7a8), 9);
                Assert.Equal(CameraShake.MaxRoll, D(0x367a7b8), 9);
                Assert.Equal(CameraShake.SickmanAbove, F(0x367d318));
                Assert.Equal(CameraShake.RollSnap, D(0x367adc8));
                Assert.Equal((double)ConfusionSequence.DurationScale, D(0x367d3a8));
                Assert.Equal("Special\\", S(0x367707c, 8));
                Assert.Equal(CombatSystem.SickmanClip, S(0x3677074, 8));
                Assert.Equal("V", S(0x3677088, 4));
                // daze sparks / vomit (Fx/StatusParticles.cs) and Boulder's bump threshold
                Assert.Equal(Soulbringer.Fx.ParticleSystem.DazeTicksPerSecond, F(0x367d3b0));
                Assert.Equal(Soulbringer.Fx.ParticleSystem.DazeRate, F(0x367d3b4));
                Assert.Equal(Soulbringer.Fx.ParticleSystem.VomitRate, F(0x3688c74));
                Assert.Equal(Soulbringer.Fx.ParticleSystem.VomitDrop, F(0x3688c7c));
                Assert.Equal(50f, F(0x3686d98));
                Assert.Equal((double)Soulbringer.Fx.ParticleSystem.VomitBlend, D(0x3687548), 6);
                Assert.Equal(1 - (double)Soulbringer.Fx.ParticleSystem.VomitBlend, D(0x3687550), 6);
                Assert.Equal(0.25, D(0x3687b90));
                Assert.Equal(Soulbringer.Fx.ParticleSystem.CameraBumpAbove, F(0x36870c8));
            }
        }
    }
}

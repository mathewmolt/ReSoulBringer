// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Text;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Ui;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    public class ExperienceCombatTests
    {
        readonly ITestOutputHelper output;
        public ExperienceCombatTests(ITestOutputHelper output) { this.output = output; }

        [LocalSaveFact("ravenscar-xp")]
        public void RavenscarSaveKillAwardsItsStoredExperienceAndRoundTrips()
        {
            string dir = Path.GetFullPath("../../../../../build/saves/ravenscar-xp", AppContext.BaseDirectory);
            Assert.True(Directory.Exists(dir), "Provide the build/saves/ravenscar-xp fixture");
            SaveGameFiles save = SaveGameFiles.ReadDirectory(dir);
            Assert.Equal("ravint1", save.Main.LevelName());
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            WorldState w = WorldState.NewGame(GameFileSystem.FromEnvironment());
            OriginalSave.Load(save, s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            s.EnterPendingLevel(GameFileSystem.FromEnvironment());
            Fighter target = null;
            foreach (Fighter f in s.Combat.Npcs)
            {
                output.WriteLine(f.Name + " hp=" + f.Hp + " xp=" + f.ExperienceValue);
                if (target == null && f.Alive() && !f.Good && f.Name.StartsWith("RAV_SPIDER_")) target = f;
            }
            Assert.NotNull(target);
            Assert.Equal(2, target.ExperienceValue); // shipped Mmonster_Spider +0x4c
            uint before = w.Experience;
            s.Combat.Damage(target, target.Hp, s.Combat.Hero);
            Assert.Equal(before + 2u, w.Experience);
            s.Combat.Damage(target, 100, s.Combat.Hero);
            Assert.Equal(before + 2u, w.Experience); // no second corpse reward
            Assert.Contains(s.Messages.Entries, e => e.Green && e.Text.Contains("2"));
            OriginalSave.Apply(w, save, null);
            SaveGameFiles read = SaveGameFiles.Read(save.Main.Write(), save.Script.Write(), save.Ai);
            WorldState loaded = WorldState.NewGame(GameFileSystem.FromEnvironment());
            OriginalSave.Load(read, s.Items, loaded);
            Assert.Equal(w.Experience, loaded.Experience);
            Assert.Equal(w.PlayerLevel, loaded.PlayerLevel);
            Assert.Equal(w.StatPoints, loaded.StatPoints);
            Assert.Equal(unchecked((int)w.Experience), read.Main.Player().Experience);
            output.WriteLine("hero xp=" + before + " -> " + w.Experience + ", level=" + w.PlayerLevel);
        }

        [GameDataFact]
        public void KillingBlowCreditFriendlyPenaltyAndZeroValueMatchOriginal()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            Fighter f = s.Combat.Spawn("TEST", s.Combat.FindProfile("Mmonster_Spider"), s.Hero.X, s.Hero.Y, 0);
            s.World.Experience = 30;
            s.Combat.Damage(f, f.Hp - 1, s.Combat.Hero);
            s.Combat.Damage(f, 1, null); // environment / script has no hero credit
            Assert.Equal(30u, s.World.Experience);
            f = s.Combat.Spawn("TEST", f.Profile, s.Hero.X, s.Hero.Y, 0);
            f.Good = true;
            f.ExperienceValue = 100;
            s.World.PlayerLevel = 5;
            int points = s.World.StatPoints;
            s.Combat.Damage(f, f.Hp, s.Combat.Hero);
            Assert.Equal(0u, s.World.Experience);
            Assert.Equal(5, s.World.PlayerLevel);
            Assert.Equal(points, s.World.StatPoints);
            Assert.False(s.Messages.Entries[s.Messages.Entries.Count - 1].Green);
            f = s.Combat.Spawn("TEST", f.Profile, s.Hero.X, s.Hero.Y, 0);
            f.ExperienceValue = 0;
            s.Combat.Damage(f, f.Hp, s.Combat.Hero);
            Assert.Equal(0u, s.World.Experience);
        }

        [GameDataFact]
        public void MinecartLethalContactCreditsHeroWithoutAnAttackingFighter()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            Fighter f = s.Combat.Spawn("CART_VICTIM", s.Combat.FindProfile("Mmonster_Spider"), s.Hero.X, s.Hero.Y, 0);
            f.Hp = 1;
            uint before = s.World.Experience;
            s.Combat.CartHit(f);
            Assert.True(f.Dead);
            Assert.Equal(before + 2u, s.World.Experience);
        }

        [LocalSaveFact("ravenscar-xp")]
        public void OriginalPersonAndLimboRecordsDecodeTheirExperienceValue()
        {
            string dir = Path.GetFullPath("../../../../../build/saves/ravenscar-xp", AppContext.BaseDirectory);
            SaveGameFiles save = SaveGameFiles.ReadDirectory(dir);
            foreach (PersonRecord person in save.Main.Persons)
                if (!person.IsPlayer()) person.Experience = 19;
            for (int group = 0; group < save.Main.LevelLimbo.Count; group++)
                for (int index = 0; index < save.Main.LevelLimbo[group].Count; index++)
                    SaveBytes.SetInt(save.Main.LevelLimbo[group][index], 0x34, 19);
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(save, Soulbringer.Items.ItemCatalog.Load(fs), w);
            Assert.NotEmpty(w.Persons.Persons);
            foreach (SavedPerson person in w.Persons.Persons)
            {
                Assert.True(person.HasExperienceValue);
                Assert.Equal(19, person.ExperienceValue);
            }
        }

        [LocalSaveFact("ravenscar-xp")]
        public void SavedNpcRewardOverridesTheProfileIncludingZero()
        {
            string dir = Path.GetFullPath("../../../../../build/saves/ravenscar-xp", AppContext.BaseDirectory);
            foreach (int amount in new[] { 0, 19 })
            {
                SaveGameFiles save = SaveGameFiles.ReadDirectory(dir);
                ScriptWorld scripts;
                PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
                WorldState w = WorldState.NewGame(GameFileSystem.FromEnvironment());
                OriginalSave.Load(save, s.Items, w);
                SaveService.ReadControls(dir, w);
                SavedPerson person = w.Persons.Find("ravint1", "RAV_SPIDER_1");
                // Simulate a decoded GameObj +0x34 overriding the profile; zero is a real value.
                person.ExperienceValue = amount;
                person.HasExperienceValue = true;
                s.LoadWorld(w);
                s.EnterPendingLevel(GameFileSystem.FromEnvironment());
                Fighter f = s.Combat.Find("RAV_SPIDER_1");
                Assert.Equal(2, f.Profile.Numbers[0]);
                Assert.Equal(amount, f.ExperienceValue);
                uint before = w.Experience;
                s.Combat.Damage(f, f.Hp, s.Combat.Hero);
                Assert.Equal(before + (uint)amount, w.Experience);
            }
        }

        [GameDataFact]
        public void ThresholdCrossingAddsOnlySixPointsAndRunsOriginalVignette()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            scripts.Engine.LoadFile("common.s");
            s.Messages.Entries.Clear(); s.Sounds.Clear();
            s.World.Experience = 74; s.World.PlayerLevel = 1; s.World.StatPoints = 6;
            s.World.Hp = 7; s.World.Mana = 3;
            int hpMax = s.World.HpMax, manaMax = s.World.ManaMax;
            short[] stats = (short[])s.World.Player.Stats.Base.Clone();
            Fighter f = s.Combat.Spawn("TEST", s.Combat.FindProfile("Mmonster_Spider"), s.Hero.X, s.Hero.Y, 0);
            s.Combat.Damage(f, f.Hp, s.Combat.Hero);
            Assert.Equal(76u, s.World.Experience);
            Assert.Equal(2, s.World.PlayerLevel); Assert.Equal(12, s.World.StatPoints);
            Assert.Equal(7, s.World.Hp); Assert.Equal(3, s.World.Mana);
            Assert.Equal(hpMax, s.World.HpMax); Assert.Equal(manaMax, s.World.ManaMax);
            Assert.Equal(stats, s.World.Player.Stats.Base);
            Assert.Contains(s.Messages.Entries, e => e.Green && e.Short == 5000 && e.Long == 10000);
            Assert.Single(s.Sounds, r => r.Name == "hex-stone-activation.wav");
            s.AwardExperience(200); // more levels while the activation sound is queued
            Assert.Single(s.Sounds, r => r.Name == "hex-stone-activation.wav");
        }

        [GameDataFact]
        public void ScriptRewardsChangesAndRemovalUseTheirOriginalSemantics()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            scripts.Engine.DropRunning();
            Fighter old = s.Combat.Find("RAV_SPIDER_1");
            int original = old.ExperienceValue;
            s.World.Flags.Set("test_xp", 123);
            scripts.Engine.Commands.Find("ChangeXP", 3).Handler(new[] { "ChangeXP", "Mmonster_Spider", "test_xp" });
            Assert.Equal(original, old.ExperienceValue);
            Fighter next = s.Combat.Spawn("NEW_SPIDER", old.Profile, s.Hero.X, s.Hero.Y, 0);
            Assert.Equal(123, next.ExperienceValue);
            uint before = s.World.Experience;
            scripts.Engine.Commands.Find("KillC", 2).Handler(new[] { "KillC", "NEW_SPIDER" });
            Assert.Equal(before, s.World.Experience);
            scripts.Engine.Commands.Find("AwardEP", 2).Handler(new[] { "AwardEP", "missing_xp_flag" });
            Assert.Equal(before, s.World.Experience);
            scripts.Engine.Commands.Find("AwardEP", 2).Handler(new[] { "AwardEP", "test_xp" });
            Assert.Equal(before + 123u, s.World.Experience);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(19)]
        [InlineData(-3)]
        public void SidecarRetainsSpawnedRewardWithoutChangingLegacyBodies(int amount)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sb-xp-" + Guid.NewGuid());
            Directory.CreateDirectory(dir);
            try
            {
                WorldState world = new WorldState();
                SavedPerson person = world.Persons.Get("ravint1", "TEST");
                person.HasPosition = true;
                person.Hp = 30;
                person.ExperienceValue = amount;
                person.HasExperienceValue = true;
                SaveService.WriteControls(dir, world, new System.Collections.Generic.List<SavedPerson> { person });
                WorldState loaded = new WorldState();
                SaveService.ReadControls(dir, loaded);
                SavedPerson read = loaded.Persons.Find("ravint1", "TEST");
                Assert.True(read.HasExperienceValue);
                Assert.Equal(amount, read.ExperienceValue);
                PersonBody legacy = ControlSaveFile.ReadBodies("SBCONTROL 1\nbody\travint1\tTEST\t0\t0\t0\t30\t30\t0\n")[0];
                Assert.False(legacy.HasExperienceValue);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void CharacterScreenDrawsLevelTotalExperienceAndAbsoluteThreshold()
        {
            WorldState w = new WorldState();
            w.PlayerLevel = 5; w.Experience = 317;
            CharacterScreen screen = new CharacterScreen(w);
            FontFile file = new FontFile { MaxExtent = 9 };
            for (int ch = 32; ch < 127; ch++)
                file.Glyphs.Add(new FontGlyph { Code = ch, Page = 78, U = ch, Width = 4, Height = 9 });
            UiFonts fonts = new UiFonts(); fonts.Add(UiFonts.Hud, new UiFont(file));
            UiDrawList list = new UiDrawList();
            screen.Build(list, fonts, new UiText());
            StringBuilder row = new StringBuilder();
            foreach (UiDrawCmd c in list.Cmds)
                if (c.Image == "fonts/page78" && c.Dst.Y0 == (float)Math.Floor(402 * UiRect.ArtScaleY - 4.5f))
                    row.Append((char)c.U);
            Assert.Equal(w.Hp + "/" + w.HpMax + w.Mana + "/" + w.ManaMax + "5317600", row.ToString());
        }
    }
}

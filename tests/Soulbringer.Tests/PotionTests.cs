// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.Progress;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // A theory that needs the original game files; skipped when SB_GAME_DIR is not set.
    public class GameDataTheoryAttribute : TheoryAttribute
    {
        public GameDataTheoryAttribute()
        {
            if (GameFileSystem.FromEnvironment() == null)
                Skip = "SB_GAME_DIR not set";
        }
    }

    // Consumables' immediate and over-time effects (docs/mechanics/potions.md).
    public class PotionTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); s.Collision = null; s.Ground = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.Combat.BypassArmour = true;
            s.World.HpMax = s.Combat.Hero.HpMax = 3000;
            s.World.Hp = s.Combat.Hero.Hp = 100;
            s.World.ManaMax = 5000; s.World.Mana = 100;
            return s;
        }

        // Real seconds of combat time (Think takes game-scaled seconds: real * GameTimeScale).
        static void Run(PlaySession s, double seconds)
        {
            int steps = (int)Math.Round(seconds * 100);
            for (int i = 0; i < steps; i++) s.Combat.Think(0.01f * PlaySession.GameTimeScale);
        }

        static bool Drink(PlaySession s, string item)
        {
            ActionDef a = s.Items.Actions.ForItem(item)[0];
            s.World.Player.Give(Item.Create(s.Items.Find(item), "t" + item, 2));
            return ItemUse.Use(s.World, a, s.Combat);
        }

        static StatModifier Mod(PlaySession s, string tag)
        {
            foreach (StatModifier m in s.World.Player.Stats.Modifiers)
                if (SaveBytes.GetString(m.Raw, 0x38, 16) == tag) return m;
            return null;
        }

        [GameDataTheory]
        [InlineData("apple", 20, 0)] [InlineData("bread", 35, 0)] [InlineData("fish", 50, 0)]
        [InlineData("chicken", 75, 0)] [InlineData("ham", 100, 0)] [InlineData("ale", 2, 0)]
        [InlineData("ptn_heal_l", 65, 0)] [InlineData("ptn_heal_m", 125, 0)] [InlineData("ptn_heal_g", 225, 0)]
        [InlineData("ptn_heal_f", 2250, 0)] [InlineData("ptn_mana_l", 0, 75)] [InlineData("ptn_mana_m", 0, 150)]
        [InlineData("ptn_mana_g", 0, 250)] [InlineData("ptn_mana_f", 0, 2500)] [InlineData("ptn_water", 1, 0)]
        [InlineData("ptn_nomana", 0, -15)] [InlineData("mshrm_mana", 0, 20)] [InlineData("herb_heal", 20, 0)]
        [InlineData("herb_bheal", 200, 0)] [InlineData("herb_hex", 15, 15)] [InlineData("herb_magic", 0, 40)]
        [InlineData("mshrm_bigmana", 0, 40)] [InlineData("herb_nothing", 0, 0)] [InlineData("mshrm_nothing", 0, 0)]
        public void ImmediateHpAndManaMatchTheHandlers(string item, int hp, int mana)
        {
            PlaySession s = Session();
            Assert.True(Drink(s, item));
            Assert.Equal(100 + hp, s.World.Hp);
            Assert.Equal(100 + mana, s.World.Mana);
        }

        [GameDataFact]
        public void HastePotionAddsAuto7SpeedForThousandUnitsAndRefreshes()
        {
            PlaySession s = Session();
            Assert.True(Drink(s, "ptn_haste"));
            StatModifier m = Mod(s, "auto7");
            Assert.Equal(20, m.Attr(HeroStats.Speed)); Assert.Equal("P", m.Name);
            Assert.Equal(1000f, BitConverter.ToSingle(m.Raw, 0x48));
            SpellModifiers.Tick(s.World.Player.Stats.Modifiers, 600);
            Assert.True(Drink(s, "ptn_haste"));
            Assert.Single(s.World.Player.Stats.Modifiers);
            Assert.Equal(1000f, BitConverter.ToSingle(m.Raw, 0x48));
            SpellModifiers.Tick(s.World.Player.Stats.Modifiers, 1000.5f);
            Assert.Empty(s.World.Player.Stats.Modifiers);
        }

        [GameDataTheory]
        [InlineData("ptn_strength", "auto8", 20, 0, 0, 0, 0, 1000f)]
        [InlineData("herb_str", "musha", 3, 0, 0, 0, 0, 1980f)]
        [InlineData("herb_magic", "mushb", 0, 0, 0, 0, 2, 1980f)]
        [InlineData("mshrm_mad", "mushc", 5, 5, 0, 5, 0, 1485f)]
        public void StatItemsAddTheirModifier(string item, string tag, int str, int spd, int hea, int com, int mag, float duration)
        {
            PlaySession s = Session();
            Assert.True(Drink(s, item));
            StatModifier m = Mod(s, tag);
            int[] want = { str, spd, hea, com, mag };
            for (int i = 0; i < 5; i++) Assert.Equal(want[i], m.Attr(i));
            Assert.Equal(duration, BitConverter.ToSingle(m.Raw, 0x48));
        }

        [GameDataFact]
        public void ModifierListIsGlobalAndFullAt32()
        {
            PlaySession s = Session();
            for (int i = 0; i < 32; i++)
                s.World.Player.Stats.Modifiers.Add(new StatModifier(new byte[StatModifier.Size]));
            Assert.True(Drink(s, "ptn_strength"));
            Assert.Null(Mod(s, "auto8"));
            Assert.Equal(32, s.World.Player.Stats.Modifiers.Count);
        }

        [GameDataFact]
        public void PoisonPotionTicksTenEveryFiveSecondsUntilItsTimerRunsOut()
        {
            PlaySession s = Session();
            Assert.True(Drink(s, "ptn_poison"));
            ObjectEffect e = Assert.Single(s.Combat.ObjectEffects);
            Assert.Equal(10, e.Amount); Assert.Equal(1, e.Kind); Assert.Same(s.Combat.Hero, e.Target);
            Assert.InRange(e.Timer, 363, 363 + 49 * 33);
            Assert.Equal(0, (e.Timer - 363) % 33);
            Run(s, 4.95);
            Assert.Equal(100, s.World.Hp);
            Run(s, 0.1);
            Assert.Equal(90, s.World.Hp);
            for (int i = 0; i < 400 && s.Combat.ObjectEffects.Count > 0; i++) Run(s, 1);
            Assert.Empty(s.Combat.ObjectEffects);
        }

        [Fact]
        public void PotionPoisonTimerFormula()
        {
            Assert.Equal(363, CombatSystem.PotionPoisonTimer(0));
            Assert.Equal(363 + 49 * 33, CombatSystem.PotionPoisonTimer(32767));
            Assert.Equal(363 + 25 * 33, CombatSystem.PotionPoisonTimer(16384));
        }

        [GameDataTheory]
        [InlineData("mshrm_poison", 2, 3960f)] [InlineData("herb_poison", 1, 3960f)] [InlineData("mshrm_dpoison", 1, 65535f)]
        public void PoisonItemsQueueTenSecondEntries(string item, int amount, float timer)
        {
            PlaySession s = Session();
            Assert.True(Drink(s, item));
            ObjectEffect e = Assert.Single(s.Combat.ObjectEffects);
            Assert.Equal(amount, e.Amount); Assert.Equal(2, e.Kind); Assert.Equal(timer, e.Timer);
            Run(s, 9.95);
            Assert.Equal(100, s.World.Hp);
            Run(s, 0.1);
            Assert.Equal(100 - amount, s.World.Hp);
        }

        [GameDataTheory]
        [InlineData("ptn_curing")] [InlineData("herb_cure")]
        public void CuringEmptiesTheWholeQueue(string item)
        {
            PlaySession s = Session();
            s.Combat.OriginalCureEmptiesQueue = true; // OB-008 off
            Fighter npc = s.Combat.Spawn("OTHER", new Soulbringer.Formats.Text.CharacterProfile { Name = "other" }, 3000, 3000, 0);
            npc.Ai = FighterAi.None;
            Assert.True(Drink(s, "mshrm_poison"));
            s.Combat.QueueObjectEffect(npc, -5, 1980, 0);
            s.Combat.QueueObjectEffect(npc, 3, 1980, 0);
            Assert.Equal(3, s.Combat.ObjectEffects.Count);
            Assert.True(Drink(s, item));
            // The original's loop decrements the count every pass: every object's entries go (suspected bug).
            Assert.Empty(s.Combat.ObjectEffects);
            Run(s, 10.05);
            Assert.Equal(100, s.World.Hp);
        }

        [GameDataTheory]
        [InlineData("ptn_curing")] [InlineData("herb_cure")]
        public void OB008CuringRemovesOnlyTheDrinkersPoison(string item)
        {
            PlaySession s = Session();
            Fighter npc = s.Combat.Spawn("OTHER", new Soulbringer.Formats.Text.CharacterProfile { Name = "other" }, 3000, 3000, 0);
            npc.Ai = FighterAi.None;
            Assert.True(Drink(s, "mshrm_poison"));
            s.Combat.QueueObjectEffect(s.Combat.Hero, -5, 1980, 0);
            s.Combat.QueueObjectEffect(npc, -5, 1980, 0);
            s.Combat.QueueObjectEffect(npc, 3, 1980, 0);
            Assert.True(Drink(s, "mshrm_poison"));
            Assert.Equal(5, s.Combat.ObjectEffects.Count);
            Assert.True(Drink(s, item));
            // Both hero poisons go; the hero's regeneration and both NPC entries stay.
            Assert.Equal(3, s.Combat.ObjectEffects.Count);
            Assert.DoesNotContain(s.Combat.ObjectEffects, e => e.Target.IsHero && e.Amount > 0);
            Assert.Contains(s.Combat.ObjectEffects, e => e.Target.IsHero && e.Amount == -5);
            Assert.Equal(2, s.Combat.ObjectEffects.FindAll(e => e.Target == npc).Count);

            // Saving still writes the original 0x24-byte entries.
            List<byte[]> saved = s.Combat.ExportObjectEffects();
            Assert.All(saved, r => Assert.Equal(ObjectEffect.Size, r.Length));
            Assert.Equal(2, saved.FindAll(r => SaveBytes.GetString(r, 0, 16) == "OTHER").Count);
        }

        [GameDataFact]
        public void AcidMushroomDoesFiftyAndTrippyFive()
        {
            PlaySession s = Session();
            Assert.True(Drink(s, "mshrm_acid"));
            Assert.Equal(50, s.World.Hp);
            Assert.True(Drink(s, "mshrm_trippy"));
            Assert.Equal(45, s.World.Hp);
        }

        [GameDataFact]
        public void BoomMushroomExplodesAtTheUser()
        {
            PlaySession s = Session();
            Fighter near = s.Combat.Spawn("NEAR", new Soulbringer.Formats.Text.CharacterProfile { Name = "near" }, 2300, 2000, 0);
            Fighter far = s.Combat.Spawn("FAR", new Soulbringer.Formats.Text.CharacterProfile { Name = "far" }, 2600, 2000, 0);
            near.Ai = far.Ai = FighterAi.None;
            near.Hp = near.HpMax = far.Hp = far.HpMax = 500;
            Assert.True(Drink(s, "mshrm_boom"));
            Assert.Equal(50, s.World.Hp);                              // d = 0 - 256 -> 0: (512)/512*50
            Assert.Equal(500 - (int)((512 - 44) * 0.001953125 * 50), near.Hp); // h 300 -> d 44
            Assert.Equal(500, far.Hp);                                  // h 600 >= 512
            Assert.Contains(s.Sounds, r => r.Index == 0x308);
        }

        [GameDataFact]
        public void EveryShippedConsumableHasAHandler()
        {
            PlaySession s = Session();
            int[] consumables = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21,
                26, 27, 28, 29, 30, 31, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81 };
            foreach (ActionDef a in s.Items.Actions.All)
                if (Array.IndexOf(consumables, a.Id) >= 0 && a.Item != null)
                    Assert.True(ItemUse.Supported(a), a.Item);
        }

        static SaveMainFile MiscSave(int queued)
        {
            // 6 bytes, target, n=0 modifiers, game time, 4 compass, 2 bytes, dword, doves 0, serial, queue, 7 dwords.
            SaveMainFile m = new SaveMainFile();
            int q = 14 + 8 + 16 + 2 + 4 + 4 + 4;
            m.Misc = new byte[q + 4 + queued * 0x24 + 28];
            SaveBytes.SetInt(m.Misc, q, queued);
            m.Misc[m.Misc.Length - 1] = 77;
            return m;
        }

        [GameDataFact]
        public void SaveAndLoadMidPoisonResumesTicking()
        {
            PlaySession s = Session();
            Assert.True(Drink(s, "mshrm_poison"));
            Run(s, 10.05);
            Assert.Equal(98, s.World.Hp);
            float left = s.Combat.ObjectEffects[0].Timer;

            SaveMainFile m = MiscSave(0);
            HeroSave.WriteObjectEffects(m, s.Combat.ExportObjectEffects());
            Assert.Equal(77, m.Misc[m.Misc.Length - 1]);
            int at = HeroSave.ObjectEffectOffset(m);
            Assert.Equal(1, SaveBytes.GetInt(m.Misc, at));
            Assert.Equal("P", SaveBytes.GetString(m.Misc, at + 4, 16));
            Assert.Equal(2, SaveBytes.GetShort(m.Misc, at + 4 + 0x10));
            Assert.Equal(2, m.Misc[at + 4 + 0x1c]);
            Assert.Equal(left, BitConverter.ToSingle(m.Misc, at + 4 + 0x20));

            PlaySession t = Session();
            t.World.ObjectEffectQueue = HeroSave.ReadObjectEffects(m);
            HeroRestore.Apply(t.Combat, t.World);
            ObjectEffect e = Assert.Single(t.Combat.ObjectEffects);
            Assert.Same(t.Combat.Hero, e.Target); Assert.Equal(left, e.Timer);
            Run(t, 10.05);
            Assert.Equal(98, t.World.Hp);

            // An unmodified queue is not rewritten.
            byte[] before = (byte[])m.Misc.Clone();
            HeroSave.WriteObjectEffects(m, HeroSave.ReadObjectEffects(m));
            Assert.Equal(before, m.Misc);
        }

        // Leaving a level drops every entry not named "P" (level_unload_objects_to_limbo 0x58eec0 /
        // level_unload_objects_and_models 0x465bc0): the hero's stay, a person's and a loaded entry whose owner was
        // never found go.
        [GameDataFact]
        public void LevelChangeDropsNpcEntriesAndKeepsTheHeros()
        {
            PlaySession s = Session();
            Fighter npc = s.Combat.Spawn("OTHER", new Soulbringer.Formats.Text.CharacterProfile { Name = "other" }, 3000, 3000, 0);
            npc.Ai = FighterAi.None;
            s.Combat.QueueObjectEffect(npc, 4, 990, 0);
            s.Combat.QueueObjectEffect(s.Combat.Hero, -5, 990, 0);
            List<byte[]> saved = s.Combat.ExportObjectEffects();
            byte[] absent = (byte[])saved[0].Clone();
            absent[0] = (byte)'Z';   // "ZTHER": nobody on this level
            saved.Add(absent);
            s.Combat.ImportObjectEffects(saved);
            s.Combat.ResolveLoadedObjectEffects();
            Assert.Equal("ZTHER", Assert.Single(s.Combat.ObjectEffects, e => e.Target == null).OwnerName);

            s.Combat.DropNpcObjectEffects();
            Assert.Same(s.Combat.Hero, Assert.Single(s.Combat.ObjectEffects).Target);
        }

        // A loaded queue keeps the saved owner names (save_read_game_file 0x598190 renames the queue to "P" in
        // 0x598bf0 only before MISCSTART is read): the hero's entry is the hero's, a person's goes back on that person,
        // and an entry whose owner is not on the level stays, named and applied to no one, until its kind's gate opens
        // and the tick's name lookup (0x5839d0) finds no object; a person of that name present by then gets it.
        [GameDataFact]
        public void LoadedNpcEntriesKeepTheirOwnerAndAnAbsentOwnersEntryWaitsForItsGate()
        {
            PlaySession s = Session();
            Fighter npc = s.Combat.Spawn("OTHER", new Soulbringer.Formats.Text.CharacterProfile { Name = "other" }, 3000, 3000, 0);
            npc.Ai = FighterAi.None;
            npc.HpMax = 500;
            npc.Hp = 400;
            s.Combat.QueueObjectEffect(npc, 4, 990, 0);
            s.Combat.QueueObjectEffect(s.Combat.Hero, -5, 990, 0);
            s.Combat.QueueObjectEffect(npc, 2, 990, 2);
            List<byte[]> saved = s.Combat.ExportObjectEffects();

            // Owner present on the arriving level: bound to it; the saved bytes are written back unchanged.
            s.Combat.ImportObjectEffects(saved);
            Assert.Same(s.Combat.Hero, Assert.Single(s.Combat.ObjectEffects, e => e.Amount < 0).Target);
            Assert.All(s.Combat.ObjectEffects.FindAll(e => e.Amount > 0), e => Assert.Equal("OTHER", e.OwnerName));
            Assert.Equal(saved, s.Combat.ExportObjectEffects()); // before the level arrives
            s.Combat.ResolveLoadedObjectEffects();
            Assert.Equal(3, s.Combat.ObjectEffects.Count);
            Assert.Equal(2, s.Combat.ObjectEffects.FindAll(e => e.Target == npc).Count);
            Assert.Equal(saved, s.Combat.ExportObjectEffects());
            Run(s, 1.05);                  // one 1000 ms gate (kind 0)
            Assert.Equal(105, s.World.Hp); // the hero's regeneration only
            Assert.Equal(396, npc.Hp);     // the NPC's kind-0 poison, on the NPC

            // Owner absent: nothing is applied and the entries keep their name and timer until their own gate.
            s.Combat.Npcs.Clear();
            s.Combat.ImportObjectEffects(saved);
            s.Combat.ResolveLoadedObjectEffects();
            Assert.Equal(2, s.Combat.ObjectEffects.FindAll(e => e.Target == null && e.OwnerName == "OTHER").Count);
            Run(s, 0.5);                   // no gate yet (the 1000 ms gate last opened at 1.01 s)
            Assert.Equal(3, s.Combat.ObjectEffects.Count);
            List<byte[]> waiting = s.Combat.ExportObjectEffects();
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(saved[i].AsSpan(0, 0x20).ToArray(), waiting[i].AsSpan(0, 0x20).ToArray());
                Assert.True(BitConverter.ToSingle(waiting[i], 0x20) < BitConverter.ToSingle(saved[i], 0x20));
            }
            Run(s, 0.6);                   // the 1000 ms gate: the kind-0 entry finds no "OTHER" and goes
            Assert.Equal(110, s.World.Hp);
            Assert.Equal(396, npc.Hp);
            Assert.Equal(2, s.Combat.ObjectEffects.Count);
            ObjectEffect slow = Assert.Single(s.Combat.ObjectEffects, e => e.Target == null);
            Assert.Equal(2, slow.Kind);

            // Back on the level before its 10000 ms gate: the waiting entry finds the person and applies there.
            s.Combat.Npcs.Add(npc);
            Run(s, 8.0);                   // the 10000 ms gate opens at 10.01 s
            Assert.Same(npc, slow.Target);
            Assert.Null(slow.OwnerName);
            Assert.Equal(394, npc.Hp);
        }

        [GameDataFact]
        public void OB010ItemBuffRefreshesOnlyTheDrinkersOwnModifier()
        {
            foreach (bool original in new[] { false, true })
            {
                PlaySession s = Session();
                s.Combat.OriginalItemModifierLookup = original;
                Fighter npc = s.Combat.Spawn("OTHER", new Soulbringer.Formats.Text.CharacterProfile { Name = "other" }, 3000, 3000, 0);
                npc.Ai = FighterAi.None;
                s.Combat.ItemModifier(npc, "auto7", new short[] { 0, 20, 0, 0, 0 }, 100);
                StatModifier theirs = Assert.Single(npc.SpellModifiers);
                Assert.True(Drink(s, "ptn_haste"));
                if (original)
                {
                    // Original: the NPC's auto7 is re-timed, the hero gets nothing.
                    Assert.Null(Mod(s, "auto7"));
                    Assert.Equal(1000f, BitConverter.ToSingle(theirs.Raw, 0x48));
                }
                else
                {
                    StatModifier mine = Mod(s, "auto7");
                    Assert.NotNull(mine);
                    Assert.Equal("P", SaveBytes.GetString(mine.Raw, 0, 16));
                    Assert.Equal(StatModifier.Size, mine.Raw.Length);
                    Assert.Equal(100f, BitConverter.ToSingle(theirs.Raw, 0x48));
                    // Re-drinking refreshes the hero's own record (no second one).
                    BitConverter.TryWriteBytes(new Span<byte>(mine.Raw, 0x48, 4), 5f);
                    Assert.True(Drink(s, "ptn_haste"));
                    Assert.Equal(1000f, BitConverter.ToSingle(mine.Raw, 0x48));
                    Assert.Single(s.World.Player.Stats.Modifiers, m => SaveBytes.GetString(m.Raw, 0x38, 16) == "auto7");
                }
            }
        }

        [GameDataFact]
        public void PotionConstantsMatchOriginalImageData()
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
                string S(uint va) { return SaveBytes.GetString(At(va, 16), 0, 16); }
                Assert.Equal("auto7", S(0x36760a0)); Assert.Equal("auto8", S(0x36760cc));
                Assert.Equal("musha", S(0x3676560)); Assert.Equal("mushb", S(0x3676584));
                Assert.Equal("mushc", S(0x36765b0)); Assert.Equal("slow", S(0x3676914));
                Assert.Equal(3960f, F(0x3676150)); Assert.Equal(3960f, F(0x367655c));
                Assert.Equal(65535f, F(0x36765ec)); Assert.Equal(10f, F(0x36765f0));
                Assert.Equal(50f, F(0x3676108));
            }
        }
    }
}

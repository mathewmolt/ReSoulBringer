// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Progress;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // docs/mechanics/stats.md: the effective-stat model, its formulas, and every sample save recomputed.
    public class StatsTests
    {
        readonly ITestOutputHelper output;

        public StatsTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static Item Piece(string name, int type, int armour = 0, int cond = 100, int max = 100)
        {
            ItemDef d = new ItemDef { Name = name, BodySlot = type, Armour = armour, MaxCondition = max };
            return new Item { Def = d, Condition = cond };
        }

        [Fact]
        public void CarryLimitFormula()
        {
            Assert.Equal((9 * 9 + 9 + 110) / 2 + 100, HeroStats.CarryLimitOf(9));   // 200
            Assert.Equal(200, HeroStats.CarryLimitOf(9));
            Assert.Equal(155, HeroStats.CarryLimitOf(0));
            Assert.Equal((19 * 19 + 19 + 110) / 2 + 100, HeroStats.CarryLimitOf(19));   // 345
        }

        // The strength ring and the strength helm raise effective strength and so the carry limit; the helm also
        // costs 5 combat. Base is untouched.
        [Fact]
        public void StrengthEquipmentRaisesCarryLimit()
        {
            Inventory inv = new Inventory();
            inv.Stats.Base[HeroStats.Strength] = 9;
            inv.Stats.Base[HeroStats.Combat] = 9;
            Assert.Equal(200, inv.Stats.CarryLimit(inv));
            inv.Equip[9] = Piece("ring_strb", 1);
            Assert.Equal(19, inv.Stats.Effective(HeroStats.Strength, inv));
            Assert.Equal(HeroStats.CarryLimitOf(19), inv.Stats.CarryLimit(inv));
            // Giant Gauntlets of Strength (ar_plt_hd_str) are hands armour (type 4), but the original tests their
            // name only for type 5 (feet): worn, they change nothing (116 sample saves agree). OB-025 applies them.
            inv.Equip[3] = Piece("ar_plt_hd_str", 4, 25);
            inv.OriginalGiantGauntlets = true;
            Assert.Equal(19, inv.Stats.Effective(HeroStats.Strength, inv));
            Assert.Equal(9, inv.Stats.Effective(HeroStats.Combat, inv));
            inv.OriginalGiantGauntlets = false;
            Assert.Equal(29, inv.Stats.Effective(HeroStats.Strength, inv));
            Assert.Equal(4, inv.Stats.Effective(HeroStats.Combat, inv));
            Assert.Equal(HeroStats.CarryLimitOf(29), inv.Stats.CarryLimit(inv));
            // the original's type-5 branch: the same bonus, once
            inv.Equip[3] = Piece("ar_plt_hd_str", 5, 25);
            Assert.Equal(29, inv.Stats.Effective(HeroStats.Strength, inv));
            Assert.Equal(4, inv.Stats.Effective(HeroStats.Combat, inv));
            Assert.Equal(HeroStats.CarryLimitOf(29), inv.Stats.CarryLimit(inv));
            Assert.Equal(9, inv.Stats.Base[HeroStats.Strength]);
            // effective values are clamped at 0
            inv.Stats.Base[HeroStats.Combat] = 2;
            Assert.Equal(0, inv.Stats.Effective(HeroStats.Combat, inv));
        }

        [Fact]
        public void ModifiersAddToEffectiveAndArmour()
        {
            Inventory inv = new Inventory();
            byte[] raw = new byte[StatModifier.Size];
            raw[0] = (byte)'P';
            SaveBytes.SetUShort(raw, 0x10, 3);       // strength +3
            SaveBytes.SetUShort(raw, 0x12, -20);     // speed -20 (clamps)
            SaveBytes.SetUShort(raw, 0x1c, 4);       // torso armour +4 (counted twice)
            inv.Stats.Modifiers.Add(new StatModifier(raw));
            Assert.Equal(12, inv.Stats.Effective(HeroStats.Strength, inv));
            Assert.Equal(0, inv.Stats.Effective(HeroStats.Speed, inv));
            Assert.Equal(Armour.StatRating(0) * 5 + 8, inv.Stats.ArmourRating(inv));
        }

        [Fact]
        public void ArmourConditionNaNCountsFull()
        {
            Inventory inv = new Inventory();
            inv.Equip[1] = Piece("x", 8, 10, 0, 0);   // 0/0: the original's compare takes 1
            Assert.Equal(10, Armour.Compute(inv).Part[1]);
            inv.Equip[1] = Piece("x", 8, 10, 1, 3);   // 1/3 * 5 + 5 = 6.67 -> 6
            Assert.Equal(6, Armour.Compute(inv).Part[1]);
        }

        [Fact]
        public void LevelGainTable()
        {
            Assert.Equal(0, HeroStats.LevelGain(8));
            Assert.Equal(10, HeroStats.LevelGain(9));
            Assert.Equal(69, HeroStats.LevelGain(68));
            Assert.Equal(70, HeroStats.LevelGain(69));
            Assert.Equal(70, HeroStats.LevelGain(200));
        }

        [Fact]
        public void SpendingPoints()
        {
            WorldState w = new WorldState();
            w.StatPoints = 6;
            w.Hp = 80; w.HpMax = 100; w.Mana = 50; w.ManaMax = 50;
            w.Player.Equip[9] = Piece("ring_hlth", 1);   // effective health 14
            CharacterSheet c = new CharacterSheet(w);
            Assert.True(c.CanSpend);
            Assert.Equal(14, c.Work[3]);
            Assert.False(c.Adjust(3, -1));               // below the value at open
            Assert.True(c.Adjust(3, 1));                 // health 15: +16 hp and max
            Assert.Equal(15, c.Work[3]);
            Assert.Equal(10, w.Player.Stats.Base[HeroStats.Health]);
            Assert.Equal(96, w.Hp);
            Assert.Equal(116, w.HpMax);
            Assert.True(c.Adjust(3, -1));                // taken back: -16
            Assert.Equal(80, w.Hp);
            Assert.Equal(100, w.HpMax);
            Assert.True(c.Adjust(4, 1));                 // magic reads base (9 -> 10): +11 mana
            Assert.Equal(61, w.ManaMax);
            for (int i = 0; i < 5; i++)
                Assert.True(c.Adjust(0, 1));
            Assert.False(c.Adjust(0, 1));                // pool empty
            Assert.Equal(0, c.Pool);
            c.Close();
            Assert.Equal(0, w.StatPoints);
            CharacterSheet again = new CharacterSheet(w);
            Assert.False(again.CanSpend);
            Assert.False(again.Adjust(0, -1));
        }

        [Fact]
        public void HighValuesGainSeventy()
        {
            WorldState w = new WorldState();
            w.StatPoints = 2;
            w.Player.Stats.Base[HeroStats.Health] = 68;
            w.Hp = 500; w.HpMax = 500;
            CharacterSheet c = new CharacterSheet(w);
            Assert.True(c.Adjust(3, 1));    // 69: table bypassed, +70
            Assert.Equal(570, w.HpMax);
            Assert.True(c.Adjust(3, 1));    // 70
            Assert.Equal(640, w.HpMax);
            Assert.True(c.Adjust(3, -1));
            Assert.Equal(570, w.HpMax);
        }

        static int MaxFromPoints(int v)
        {
            int m = 100;
            for (int k = 10; k <= v; k++)
                m += k >= 69 ? 70 : HeroStats.LevelGain(k);
            return m;
        }

        // Every sample save: the effective attributes (+0x22..+0x2a) and the armour shorts (+0x3a.. and their
        // modifier copies +0x3c..) recomputed from base + equipment + modifiers equal what the original stored.
        [GameDataFact]
        public void SampleSavesRecompute()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            List<string> dirs = new List<string>();
            string lib = SampleSaves.Dir();
            if (Directory.Exists(lib))
                dirs.AddRange(Directory.GetDirectories(lib, "save*", SearchOption.AllDirectories));
            string install = Soulbringer.Formats.IO.InstallLocator.Find();
            if (install != null && Directory.Exists(Path.Combine(install, "data", "save")))
                dirs.AddRange(Directory.GetDirectories(Path.Combine(install, "data", "save"), "save*"));
            int checkedSaves = 0;
            List<string> bad = new List<string>();
            foreach (string d in dirs)
            {
                if (!File.Exists(Path.Combine(d, SaveGameFiles.MainName)))
                    continue;
                SaveGameFiles s;
                try { s = SaveGameFiles.ReadDirectory(d); }
                catch (Exception) { continue; }
                PersonRecord p = s.Main.Player();
                if (p == null)
                    continue;
                WorldState w = new WorldState();
                OriginalSave.Load(s, items, w);
                HeroStats st = w.Player.Stats;
                Armour a = Armour.Compute(w.Player, true);   // as the original stored it: OB-025 off
                string line = d.Substring(Math.Max(0, d.Length - 60)) + ":";
                bool ok = true;
                for (int i = 0; i < 5; i++)
                {
                    line += " " + p.Attr(i) + "/" + p.Attr(5 + i);
                    if (st.Effective(i, a) != p.Attr(5 + i)) { ok = false; line += "(calc " + st.Effective(i, a) + ")"; }
                }
                for (int k = 0; k < 4; k++)
                {
                    if (a.Part[k] != p.ArmourPart(k)) { ok = false; line += " part" + k + " " + p.ArmourPart(k) + " calc " + a.Part[k]; }
                    if (st.ArmourPart(k, a) != p.ArmourCopy(k)) { ok = false; line += " copy" + k + " " + p.ArmourCopy(k) + " calc " + st.ArmourPart(k, a); }
                }
                // hp / mana maxima: a new hero's 100 plus the gain of every point spent on health / magic from 9
                // (assumes no health/magic equipment while spending and no other max-raising source; holds for all
                // samples)
                // With a health ring worn the hp gains follow the effective value at spending time (the history is not
                // in the save): only the mana check applies then (magic always reads its base).
                bool ring = a.AttrBonus[5 + HeroStats.Health] != 0;
                if (ring)
                    line += " (health ring: hp max not derivable)";
                // A savecraft slot (savelib meta.json "source": "... (savecraft)") had hp/mana and the attributes written
                // directly (craft-gorgoyles-max: hp 999, attributes 200), so its maxima have no spending history either.
                bool crafted = CraftedSlot(d);
                if (crafted)
                    line += " (savecraft: hp/mana max not derivable)";
                if (!crafted && ((!ring && p.HpMax != MaxFromPoints(st.Base[HeroStats.Health])) || p.ManaMax != MaxFromPoints(st.Base[HeroStats.Magic])))
                {
                    ok = false;
                    line += " max calc " + MaxFromPoints(st.Base[HeroStats.Health]) + "/" + MaxFromPoints(st.Base[HeroStats.Magic]);
                }
                if (p.Hp > p.HpMax || p.Mana > p.ManaMax) { ok = false; line += " hp/mana over max"; }
                line += " hp " + p.Hp + "/" + p.HpMax + " mana " + p.Mana + "/" + p.ManaMax + " lvl " + p.Level + " pts " + w.StatPoints + " mods " + st.Modifiers.Count;
                foreach (Item e in w.Player.Equip)
                {
                    if (e != null && e.Def != null && (e.Def.BodySlot == 1 || e.Def.Name.Contains("_str") || e.Def.Name.Contains("_run")))
                        line += " [" + e.Def.Name + "]";
                }
                output.WriteLine((ok ? "ok  " : "BAD ") + line);
                if (!ok)
                    bad.Add(line);
                checkedSaves++;
            }
            output.WriteLine(checkedSaves + " saves, " + bad.Count + " mismatches");
            Assert.True(checkedSaves > 0);
            Assert.Empty(bad);
        }

        // True for the slot a savecraft edit wrote: savelib/<name>/save/<slot> whose meta.json source names savecraft
        // and whose "slot" is this one (the entry's other slots are unedited copies of the source save).
        static bool CraftedSlot(string slotDir)
        {
            try
            {
                string entry = Path.GetDirectoryName(Path.GetDirectoryName(slotDir));
                string meta = Path.Combine(entry, "meta.json");
                if (!File.Exists(meta))
                    return false;
                using (System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(meta)))
                {
                    System.Text.Json.JsonElement e;
                    string source = doc.RootElement.TryGetProperty("source", out e) && e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : "";
                    string slot = doc.RootElement.TryGetProperty("slot", out e) && e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : "";
                    return source.Contains("(savecraft)") && slot == Path.GetFileName(slotDir);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Every template the equipment recalculation names exists in obj.dat with the body type that triggers it.
        [GameDataFact]
        public void BonusItemsExist()
        {
            ItemCatalog items = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            string[] names = { "ring_spd", "ring_hlth", "ring_str", "ring_strb", "ring_spdb", "ring_mindb", "ring_hlthb", "ring_mind",
                "ar_ltr_ft_run", "ar_plt_hd_str", "ar_ltr_cl_wind", "ar_ltr_cl_ghst", "ar_ltr_cl_oil", "ar_ltr_bd_sala" };
            // ar_plt_hd_str is type 4 (hands): the original tests it only for type 5 (feet), so it never applies there (OB-025)
            int[] type = { 1, 1, 1, 1, 1, 1, 1, 1, 5, 4, 7, 7, 7, 8 };
            for (int i = 0; i < names.Length; i++)
            {
                ItemDef d = items.Find(names[i]);
                Assert.NotNull(d);
                output.WriteLine(names[i] + " type " + d.BodySlot + " armour " + d.Armour + " \"" + items.DisplayName(new Item { Def = d }) + "\"");
                Assert.Equal(type[i], d.BodySlot);
            }
        }

        // OB-025 is a run-time bonus: the save's effective attributes stay what the original computes, and the bonus is
        // there again after loading.
        [GameDataFact]
        public void OB025GauntletsBonusIsNotWrittenToTheSave()
        {
            string dir = Path.Combine(SampleSaves.Dir(), "after-getting-the-anvil", "save", "save1");
            if (!File.Exists(Path.Combine(dir, SaveGameFiles.MainName)))
                return;
            ItemCatalog items = ItemCatalog.Load(GameFileSystem.FromEnvironment());
            byte[] main = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.MainName));
            byte[] script = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.ScriptName));
            WorldState w = new WorldState();
            OriginalSave.Load(SaveGameFiles.Read(main, script, new byte[0]), items, w);
            // this save's hero wears the gauntlets
            Assert.Contains(w.Player.Equip, e => e != null && e.Def.Name == "ar_plt_hd_str");
            PersonRecord shipped = SaveGameFiles.Read(main, script, new byte[0]).Main.Player();
            short strength = shipped.Attr(5 + HeroStats.Strength), combat = shipped.Attr(5 + HeroStats.Combat);
            Assert.Equal(strength + 10, w.Player.Stats.Effective(HeroStats.Strength, w.Player));
            Assert.Equal(combat - 5, w.Player.Stats.Effective(HeroStats.Combat, w.Player));
            w.Player.Stats.SavedEffective = null;   // force the write
            SaveGameFiles t = SaveGameFiles.Read(main, script, new byte[0]);
            OriginalSave.Apply(w, t, null);
            SaveGameFiles read = SaveGameFiles.Read(t.Main.Write(), script, new byte[0]);
            for (int i = 0; i < 2 * HeroStats.Count; i++)
                Assert.Equal(shipped.Attr(i), read.Main.Player().Attr(i));
            WorldState r = new WorldState();
            OriginalSave.Load(read, items, r);
            Assert.Equal(strength + 10, r.Player.Stats.Effective(HeroStats.Strength, r.Player));
            Assert.Equal(combat - 5, r.Player.Stats.Effective(HeroStats.Combat, r.Player));
        }

        // Points spent on the character screen survive the original save: base attribute, recomputed effective value,
        // hp maxima and the unspent count (MACSTART) are written and read back.
        [GameDataFact]
        public void SpentPointsPersistThroughSave()
        {
            string dir = Path.Combine(SampleSaves.Dir(), "after-getting-the-anvil", "save", "save1");
            if (!File.Exists(Path.Combine(dir, SaveGameFiles.MainName)))
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            byte[] main = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.MainName));
            byte[] script = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.ScriptName));
            WorldState w = new WorldState();
            OriginalSave.Load(SaveGameFiles.Read(main, script, new byte[0]), items, w);
            Assert.Equal(6, w.StatPoints);
            int str = w.Player.Stats.Base[HeroStats.Strength], hpMax = w.HpMax;
            CharacterSheet c = new CharacterSheet(w);
            Assert.True(c.Adjust(0, 1));
            Assert.True(c.Adjust(3, 1));
            c.Close();
            SaveGameFiles t = SaveGameFiles.Read(main, script, new byte[0]);
            OriginalSave.Apply(w, t, null);
            WorldState r = new WorldState();
            OriginalSave.Load(SaveGameFiles.Read(t.Main.Write(), script, new byte[0]), items, r);
            Assert.Equal(4, r.StatPoints);
            Assert.Equal(str + 1, r.Player.Stats.Base[HeroStats.Strength]);
            Assert.Equal(w.HpMax, r.HpMax);
            Assert.True(r.HpMax > hpMax);
            PersonRecord p = SaveGameFiles.Read(t.Main.Write(), script, new byte[0]).Main.Player();
            Assert.Equal(r.Player.Stats.Effective(HeroStats.Strength, Armour.Compute(r.Player, true)), p.Attr(5));   // the save: OB-025 off
        }
    }
}

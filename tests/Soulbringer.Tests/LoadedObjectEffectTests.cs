// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Progress;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The object-effect queue (0x2092f68) and the stat modifiers (0x35559a4) after a load, as the original has them.
    // save_read_game_file 0x598190 calls level_load_cam_invis_models 0x598bf0 (its strcpy-"P" loops rename the
    // tables of the game being left) and only then save_load_world_sections 0x5998a0 -> save_read_misc_section
    // 0x59bad0, which reads the saved entries over them with their saved owner names; nothing after that renames
    // them (level_finish_load_and_init 0x58f810 is not called by a load). So every loaded entry stays its owner's;
    // the withdrawn OB-009 had assumed the opposite (docs/original-bug-fixes.md).
    //
    // No original save in the library or the fixtures has an effect entry of a person other than the hero, so these
    // tests put entries into an original save's MISCSTART queue in memory, laid out as fx_queue_object_effect_entry
    // 0x41ac00 makes them and save_write_misc 0x59bc70 writes them.
    public class LoadedObjectEffectTests
    {
        static string Sample(string entry, string slot)
        {
            string lib = SampleSaves.Dir();
            string d = Path.Combine(lib, entry, "save", slot);
            return File.Exists(Path.Combine(d, SaveGameFiles.MainName)) ? d : null;
        }

        static SaveService TempService()
        {
            SaveService svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-effects-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(svc.SaveDir);
            return svc;
        }

        static string SlotFile(SaveService svc, int slot)
        {
            return Path.Combine(svc.SaveDir, SaveSlotIndex.SlotDirectory(slot), SaveGameFiles.MainName);
        }

        static void CopySlot(string from, SaveService svc, int slot)
        {
            string to = Path.Combine(svc.SaveDir, SaveSlotIndex.SlotDirectory(slot));
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from))
                File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        }

        // `slot` loaded into a fresh session as the host does: LoadWorld, then (when `enter`) the save's level.
        static PlaySession Load(GameFileSystem fs, SaveService svc, int slot, bool enter)
        {
            SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, slot)));
            string level = m.LevelName();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            string err;
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.True(w != null, err);
            s.LoadWorld(w);
            if (enter)
                Enter(fs, s);
            return s;
        }

        static void Enter(GameFileSystem fs, PlaySession s)
        {
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
        }

        // Real time in 10 ms steps through the combat tick (the effect queue's gates count real milliseconds).
        static void Run(PlaySession s, double seconds)
        {
            int steps = (int)Math.Round(seconds * 100);
            for (int i = 0; i < steps; i++)
                s.Combat.Think(0.01f * PlaySession.GameTimeScale);
        }

        static Fighter LivingNpc(PlaySession s)
        {
            foreach (Fighter f in s.Combat.Npcs)
                if (f.Alive() && f.Profile != null && f.Name.Length < 14 && s.World.Alignments.ContainsKey(f.Name))
                    return f;
            return null;
        }

        // A person known to the save (CHARINFO) but not on the loaded level: no live person and no PSTART record
        // (g_obj_table, which the original's ticks search) of that name.
        static string AbsentPerson(PlaySession s)
        {
            HashSet<string> onLevel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PersonRecord p in s.World.Base.Main.Persons)
                onLevel.Add(p.Name);
            foreach (string name in s.World.Alignments.Keys)
                if (name.Length < 14 && name != "P" && s.Combat.Find(name) == null && !onLevel.Contains(name))
                    return name;
            return null;
        }

        // One queue entry as fx_queue_object_effect_entry (0x41ac00) fills it: strcpy'd name, +0x10 amount, +0x1c kind,
        // +0x20 float timer. Byte 15 is left over from an earlier entry of the slot (the name is strcpy'd, not
        // cleared), so a byte-identical round trip also proves that the bytes after the name's NUL are kept.
        static byte[] Entry(string owner, short amount, byte kind, float timer)
        {
            byte[] e = new byte[ObjectEffect.Size];
            byte[] n = System.Text.Encoding.Latin1.GetBytes(owner);
            Array.Copy(n, e, n.Length);
            if (n.Length < 14)
                e[15] = 0x5a;
            BitConverter.TryWriteBytes(new Span<byte>(e, 0x10, 2), amount);
            e[0x1c] = kind;
            BitConverter.TryWriteBytes(new Span<byte>(e, 0x20, 4), timer);
            return e;
        }

        // The sample copied to slot 6 with `queue` as its MISCSTART object-effect queue (nothing else changed).
        static void WriteWithQueue(string src, SaveService svc, List<byte[]> queue)
        {
            CopySlot(src, svc, 6);
            SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, 6)));
            HeroSave.WriteObjectEffects(m, queue);
            File.WriteAllBytes(SlotFile(svc, 6), m.Write());
        }

        // The queue of a slot as written: count, then count x 0x24 bytes.
        static byte[] QueueBytes(SaveService svc, int slot)
        {
            SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, slot)));
            int at = HeroSave.ObjectEffectOffset(m);
            Assert.True(at >= 0);
            return m.Misc.AsSpan(at, 4 + SaveBytes.GetInt(m.Misc, at) * ObjectEffect.Size).ToArray();
        }

        static byte[] QueueBytes(List<byte[]> queue)
        {
            byte[] b = new byte[4 + queue.Count * ObjectEffect.Size];
            SaveBytes.SetInt(b, 0, queue.Count);
            for (int i = 0; i < queue.Count; i++)
                Array.Copy(queue[i], 0, b, 4 + i * ObjectEffect.Size, ObjectEffect.Size);
            return b;
        }

        static void Hurt(Fighter f, int by)
        {
            f.Hp = Math.Max(1, f.HpMax - by);
        }

        static void HurtHero(PlaySession s, int by)
        {
            Hurt(s.Combat.Hero, by);
            s.World.Hp = s.Combat.Hero.Hp;
        }

        // The sample, its level's living person and a person not on that level, found by loading it once.
        static bool Pick(GameFileSystem fs, string src, out string npc, out string absent)
        {
            npc = absent = null;
            SaveService probe = TempService();
            try
            {
                CopySlot(src, probe, 5);
                PlaySession s = Load(fs, probe, 5, true);
                Fighter f = LivingNpc(s);
                npc = f != null ? f.Name : null;
                absent = AbsentPerson(s);
            }
            finally
            {
                Directory.Delete(probe.SaveDir, true);
            }
            return npc != null && absent != null;
        }

        // An original save with a person's poison and regeneration and an absent person's poison: during the load
        // (before the level arrives) no entry is the hero's and every name is the saved one; on the level the person's
        // entries are on that person, the absent one's waits under its name, and a save made straight away writes the
        // queue byte for byte. Ticking then hurts and heals the person, never the hero.
        [GameDataFact]
        public void OriginalSaveNpcEntriesStayOnTheirOwnersAndRoundTripUnchanged()
        {
            string src = Sample("start", "save0");
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string npcName, absent;
            if (src == null)
                return;
            Assert.True(Pick(fs, src, out npcName, out absent), "no living person / no absent person in the sample");
            SaveService svc = TempService();
            try
            {
                List<byte[]> queue = new List<byte[]> {
                    Entry(npcName, 4, 0, 600), Entry(npcName, -5, 0, 600), Entry(absent, 3, 1, 600) };
                WriteWithQueue(src, svc, queue);
                Assert.Equal(QueueBytes(queue), QueueBytes(svc, 6));

                // Between LoadWorld and the level: the loaded queue as saved, nothing on the hero.
                PlaySession s = Load(fs, svc, 6, false);
                Assert.Equal(3, s.Combat.ObjectEffects.Count);
                foreach (ObjectEffect e in s.Combat.ObjectEffects)
                {
                    Assert.Null(e.Target);
                    Assert.NotEqual("P", e.OwnerName);
                }
                Assert.Equal(queue, s.Combat.ExportObjectEffects());

                Enter(fs, s);
                Fighter npc = s.Combat.Find(npcName);
                Assert.NotNull(npc);
                Assert.Equal(2, s.Combat.ObjectEffects.FindAll(e => e.Target == npc).Count);
                ObjectEffect waiting = Assert.Single(s.Combat.ObjectEffects, e => e.Target == null);
                Assert.Equal(absent, waiting.OwnerName);
                Assert.DoesNotContain(s.Combat.ObjectEffects, e => e.Target == s.Combat.Hero);
                Assert.Equal(queue, s.Combat.ExportObjectEffects());

                // Saved again without a tick: the queue is written byte for byte.
                string err;
                Assert.True(svc.Save(s, 7, "same", out err), err);
                Assert.Equal(QueueBytes(queue), QueueBytes(svc, 7));

                // One 1000 ms gate: the person loses 4 and regains 5; the hero (hurt, so a heal would show) is untouched.
                npc.Ai = FighterAi.None;
                Hurt(npc, 20);
                int npcHp = npc.Hp;
                HurtHero(s, 20);
                int heroHp = s.Combat.Hero.Hp;
                Run(s, 1.05);
                Assert.Equal(npcHp + 1, npc.Hp);
                Assert.Equal(heroHp, s.Combat.Hero.Hp);
                Assert.Equal(heroHp, s.World.Hp);
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // A loaded person's poison ticks on that person at the original rate: +0x10 damage at every open 1000 ms gate
        // of kind 0 (0x58ac70 sets the gate when its counter passes 1000 ms, 0x5839d0 applies), until the +0x20 timer
        // (FX units, g_frame_dt) runs out and the entry is removed.
        [GameDataFact]
        public void LoadedNpcPoisonTicksOnTheNpcAtTheOriginalRate()
        {
            string src = Sample("start", "save0");
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string npcName, absent;
            if (src == null)
                return;
            Assert.True(Pick(fs, src, out npcName, out absent), "no living person / no absent person in the sample");
            SaveService svc = TempService();
            try
            {
                float timer = 3.5f * Projectile.UnitsPerSecond;   // 3.5 s
                WriteWithQueue(src, svc, new List<byte[]> { Entry(npcName, 4, 0, timer) });
                PlaySession s = Load(fs, svc, 6, true);
                Fighter npc = s.Combat.Find(npcName);
                Assert.Same(npc, Assert.Single(s.Combat.ObjectEffects).Target);
                npc.Ai = FighterAi.None;
                int hp = npc.Hp;
                int heroHp = s.Combat.Hero.Hp;
                Run(s, 1.05);   // gate at 1.01 s
                Assert.Equal(hp - 4, npc.Hp);
                Run(s, 1.0);    // 2.02 s
                Assert.Equal(hp - 8, npc.Hp);
                Run(s, 1.0);    // 3.03 s
                Assert.Equal(hp - 12, npc.Hp);
                Run(s, 0.5);    // the timer runs out at 3.5 s
                Assert.Empty(s.Combat.ObjectEffects);
                Run(s, 1.0);    // 4.04 s: nothing left to apply
                Assert.Equal(hp - 12, npc.Hp);
                Assert.Equal(heroHp, s.Combat.Hero.Hp);
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // An entry whose owner is not on the loaded level: 0x5839d0 decrements its timer every frame, skips it while its
        // kind's gate is shut and, at the first open gate, finds no object of that name and removes it (the same branch
        // as a dead owner). Until then it is applied to no one and every save writes it with its saved name and the
        // timer it has; after it, saves no longer have it.
        [GameDataFact]
        public void LoadedEntryOfAnAbsentOwnerWaitsUnappliedUntilItsGate()
        {
            string src = Sample("start", "save0");
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string npcName, absent;
            if (src == null)
                return;
            Assert.True(Pick(fs, src, out npcName, out absent), "no living person / no absent person in the sample");
            SaveService svc = TempService();
            try
            {
                List<byte[]> queue = new List<byte[]> { Entry(absent, 3, 1, 600), Entry(absent, 3, 0, 600) };
                WriteWithQueue(src, svc, queue);
                PlaySession s = Load(fs, svc, 6, true);
                Assert.All(s.Combat.ObjectEffects, e => Assert.Equal(absent, e.OwnerName));
                foreach (Fighter f in s.Combat.Npcs)
                    f.Ai = FighterAi.None;
                Dictionary<Fighter, int> hp = new Dictionary<Fighter, int>();
                foreach (Fighter f in s.Combat.Npcs)
                    hp[f] = f.Hp;
                int heroHp = s.Combat.Hero.Hp;
                string err;

                Run(s, 0.5);   // no gate yet
                Assert.True(svc.Save(s, 7, "waiting", out err), err);
                List<byte[]> saved = HeroSave.ReadObjectEffects(SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, 7))));
                Assert.Equal(2, saved.Count);
                for (int i = 0; i < 2; i++)
                {
                    Assert.Equal(queue[i].AsSpan(0, 0x20).ToArray(), saved[i].AsSpan(0, 0x20).ToArray());
                    Assert.Equal(600 - 0.5f * Projectile.UnitsPerSecond, BitConverter.ToSingle(saved[i], 0x20), 1);
                }

                Run(s, 0.6);   // the 1000 ms gate (1.01 s): the kind-0 entry finds nobody and goes
                ObjectEffect left = Assert.Single(s.Combat.ObjectEffects);
                Assert.Equal(1, left.Kind);
                Assert.True(svc.Save(s, 8, "one", out err), err);
                saved = HeroSave.ReadObjectEffects(SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, 8))));
                Assert.Equal(queue[0].AsSpan(0, 0x20).ToArray(), Assert.Single(saved).AsSpan(0, 0x20).ToArray());

                Run(s, 4.0);   // the 5000 ms gate (5.01 s): the kind-1 entry goes too
                Assert.Empty(s.Combat.ObjectEffects);
                Assert.True(svc.Save(s, 9, "none", out err), err);
                Assert.Equal(new byte[4], QueueBytes(svc, 9));

                Assert.Equal(heroHp, s.Combat.Hero.Hp);
                foreach (KeyValuePair<Fighter, int> p in hp)
                    Assert.Equal(p.Value, p.Key.Hp);
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // A level change after a load: level_unload_objects_to_limbo 0x58eec0 drops every entry not named "P" (the
        // person's and the absent owner's alike); the hero's poison crosses and keeps ticking on the hero.
        [GameDataFact]
        public void LevelChangeAfterALoadKeepsOnlyTheHerosEntries()
        {
            string src = Sample("start", "save0");
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string npcName, absent;
            if (src == null)
                return;
            Assert.True(Pick(fs, src, out npcName, out absent), "no living person / no absent person in the sample");
            SaveService svc = TempService();
            try
            {
                byte[] hero = Entry("P", 2, 0, 600);
                WriteWithQueue(src, svc, new List<byte[]> { Entry(npcName, 4, 0, 600), Entry(absent, 3, 0, 600), hero });
                PlaySession s = Load(fs, svc, 6, true);
                Assert.Equal(3, s.Combat.ObjectEffects.Count);
                Assert.Same(s.Combat.Hero, Assert.Single(s.Combat.ObjectEffects, e => e.Amount == 2).Target);

                string home = s.Level.Directory;
                s.EnterLevel(LevelLoader.Load(fs, home == "faith" ? "eriv" : "faith"),
                    LevelObjects.Load(fs, home == "faith" ? "eriv" : "faith", null), null);
                Assert.Same(s.Combat.Hero, Assert.Single(s.Combat.ObjectEffects).Target);

                foreach (Fighter f in s.Combat.Npcs)
                    f.Ai = FighterAi.None;
                int heroHp = s.Combat.Hero.Hp;
                Run(s, 1.05);
                Assert.Equal(heroHp - 2, s.Combat.Hero.Hp);
                string err;
                Assert.True(svc.Save(s, 7, "travelled", out err), err);
                byte[] q = QueueBytes(svc, 7);
                Assert.Equal(1, SaveBytes.GetInt(q, 0));
                Assert.Equal(hero.AsSpan(0, 0x20).ToArray(), q.AsSpan(4, 0x20).ToArray());
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // A person poisoned in the rebuild, saved, loaded: the entry is written under the person's name and comes back
        // on that person, not on the hero.
        [GameDataFact]
        public void NpcPoisonedInTheRebuildIsStillPoisonedOnTheNpcAfterSaveAndLoad()
        {
            string src = Sample("start", "save0");
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            if (src == null)
                return;
            SaveService svc = TempService();
            try
            {
                CopySlot(src, svc, 5);
                PlaySession s = Load(fs, svc, 5, true);
                Fighter f = LivingNpc(s);
                Assert.NotNull(f);
                s.Combat.QueueObjectEffect(f, 4, 600, 0);
                string err;
                Assert.True(svc.Save(s, 6, "poisoned", out err), err);
                List<byte[]> saved = HeroSave.ReadObjectEffects(SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, 6))));
                Assert.Equal(f.Name, SaveBytes.GetString(Assert.Single(saved), 0, 16));

                PlaySession t = Load(fs, svc, 6, true);
                Fighter g = t.Combat.Find(f.Name);
                Assert.NotNull(g);
                Assert.Same(g, Assert.Single(t.Combat.ObjectEffects).Target);
                g.Ai = FighterAi.None;
                int hp = g.Hp;
                HurtHero(t, 20);
                int heroHp = t.Combat.Hero.Hp;
                Run(t, 1.05);
                Assert.Equal(hp - 4, g.Hp);
                Assert.Equal(heroHp, t.Combat.Hero.Hp);
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // The stat modifiers (MISCSTART 0x35559a4) go through the same load order: 0x598bf0 renames the list of the
        // game being left, then 0x5998a0 reads the saved records with their owner names. A person's record comes back
        // on that person (CombatSystem.ImportNpcModifiers) and is written again unchanged; a record whose owner is not
        // on the level is gone after the first frame, where obj_stat_modifiers_tick_and_apply 0x46aa80 finds no object
        // of its name and removes it (the rebuild leaves it out at the load already; no save can come in between).
        [GameDataFact]
        public void LoadedModifiersKeepTheirOwnersAndAnAbsentOwnersRecordIsGoneAfterTheFirstFrame()
        {
            string src = Sample("start", "save0");
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            if (src == null)
                return;
            SaveService svc = TempService();
            try
            {
                CopySlot(src, svc, 5);
                PlaySession s = Load(fs, svc, 5, true);
                Fighter f = LivingNpc(s);
                string absent = AbsentPerson(s);
                Assert.NotNull(f);
                Assert.NotNull(absent);
                int strength = f.Strength;
                s.Combat.ItemModifier(f, "weaken", new short[] { -5, 0, 0, 0, 0 }, 5000);
                string err;
                Assert.True(svc.Save(s, 6, "weakened", out err), err);

                // slot 6 with a copy of the person's record for the absent person after it
                SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, 6)));
                StatModifier mine = OriginalSave.Modifiers(m).Find(r => r.Name == f.Name);
                Assert.NotNull(mine);
                byte[] other = (byte[])mine.Raw.Clone();
                Array.Clear(other, 0, 0x10);
                Array.Copy(System.Text.Encoding.Latin1.GetBytes(absent), other, absent.Length);
                int n = SaveBytes.GetInt(m.Misc, 10);
                int at = 14 + n * StatModifier.Size;
                byte[] misc = new byte[m.Misc.Length + StatModifier.Size];
                Array.Copy(m.Misc, misc, at);
                Array.Copy(other, 0, misc, at, StatModifier.Size);
                Array.Copy(m.Misc, at, misc, at + StatModifier.Size, m.Misc.Length - at);
                SaveBytes.SetInt(misc, 10, n + 1);
                m.Misc = misc;
                File.WriteAllBytes(SlotFile(svc, 6), m.Write());
                Assert.Contains(OriginalSave.Modifiers(SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, 6)))), r => r.Name == absent);

                PlaySession t = Load(fs, svc, 6, true);
                Fighter g = t.Combat.Find(f.Name);
                Assert.NotNull(g);
                Assert.Equal(mine.Raw, Assert.Single(g.SpellModifiers).Raw);
                Assert.Equal(Math.Max(0, strength - 5), g.Strength);
                Assert.DoesNotContain(t.World.Player.Stats.Modifiers, r => r.Name != "P");
                foreach (Fighter p in t.Combat.Npcs)
                    Assert.DoesNotContain(p.SpellModifiers, r => r.Name == absent);

                Run(t, 0.01);   // the first frame
                Assert.True(svc.Save(t, 7, "after", out err), err);
                List<StatModifier> written = OriginalSave.Modifiers(SaveMainFile.Read(File.ReadAllBytes(SlotFile(svc, 7))));
                Assert.DoesNotContain(written, r => r.Name == absent);
                StatModifier back = written.Find(r => r.Name == f.Name);
                Assert.NotNull(back);
                Assert.Equal(mine.Raw.AsSpan(0, 0x48).ToArray(), back.Raw.AsSpan(0, 0x48).ToArray());
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }
    }
}

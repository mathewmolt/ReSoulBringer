// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Fx;
using Soulbringer.Play;
using Soulbringer.Progress;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // State that has to outlive a save and a reload or a level change (docs/formats/savegame.md 6.2): the persons'
    // alignment (s_script CHARINFO +0x18), other persons' timed stat modifiers (MISCSTART 0x35559a4) and the effect
    // pool records the rebuild does not simulate (EMSTART).
    public class SaveContinuityTests
    {
        static string Library()
        {
            string lib = SampleSaves.Dir();
            return lib;
        }

        static string Sample(string entry, string slot)
        {
            string d = Path.Combine(Library(), entry, "save", slot);
            return File.Exists(Path.Combine(d, SaveGameFiles.MainName)) ? d : null;
        }

        static SaveService TempService()
        {
            SaveService svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-continuity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(svc.SaveDir);
            return svc;
        }

        static void CopySlot(string from, string toDir)
        {
            Directory.CreateDirectory(toDir);
            foreach (string f in Directory.GetFiles(from))
                File.Copy(f, Path.Combine(toDir, Path.GetFileName(f)), true);
        }

        // `slot` of svc loaded into a fresh session, its level entered as the host does.
        static PlaySession Load(GameFileSystem fs, SaveService svc, int slot, out ScriptWorld scripts)
        {
            SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(svc.SaveDir, SaveSlotIndex.SlotDirectory(slot), SaveGameFiles.MainName)));
            string level = m.LevelName();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            string err;
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.True(w != null, err);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }

        static void Travel(GameFileSystem fs, PlaySession s, string level)
        {
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
        }

        static Fighter LivingNpc(PlaySession s)
        {
            foreach (Fighter f in s.Combat.Npcs)
                if (f.Alive() && f.Profile != null && s.World.Alignments.ContainsKey(f.Name))
                    return f;
            return null;
        }

        // Every sample's CHARINFO reads to its count; writing the loaded alignments back changes nothing, and one
        // changed alignment is exactly one dword (+0x18 of that record).
        [GameDataFact]
        public void CharInfoReadsInEverySampleAndAlignmentIsWrittenInPlace()
        {
            int files = 0, records = 0;
            HashSet<string> seen = new HashSet<string>();
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                byte[] raw = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.ScriptName));
                if (!seen.Add(Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(raw))))
                    continue;
                SaveScriptFile sc = SaveScriptFile.Read(raw);
                List<SaveCharInfo> list = sc.CharInfos();
                if (list.Count == 0)
                    continue;
                files++;
                records += list.Count;
                Dictionary<string, bool> same = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (SaveCharInfo c in list)
                {
                    Assert.False(string.IsNullOrEmpty(c.Name));
                    Assert.InRange(c.Good, 0, 1);
                    same[c.Name] = c.Good != 0;
                }
                sc.SetCharAlignments(same);
                Assert.True(raw.AsSpan().SequenceEqual(sc.Write()), "unchanged alignments rewrote " + d);
                SaveCharInfo first = list[0];
                Dictionary<string, bool> flip = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                flip[first.Name] = first.Good == 0;
                sc.SetCharAlignments(flip);
                byte[] w = sc.Write();
                Assert.Equal(raw.Length, w.Length);
                int diff = 0;
                for (int i = 0; i < raw.Length; i++)
                    if (raw[i] != w[i]) diff++;
                Assert.Equal(1, diff);   // 0 <-> 1 in the low byte of +0x18
                Assert.Equal(first.Good == 0 ? 1 : 0, SaveScriptFile.Read(w).CharInfos()[0].Good);
            }
            Assert.True(files > 0);
            Assert.True(records > files * 100, records + " records");
        }

        // SetGoodBad is saved by name (CHARINFO +0x18, npc_set_alignment_by_name 0x5f6588), for a person on the
        // current level and for one parked on another; a reload gives both their changed side, where the rebuild
        // used to put the archetype's back (a betrayer such as ALKADATH turned friendly again).
        [GameDataFact]
        public void SetGoodBadSurvivesSaveAndReload()
        {
            string src = Sample("start", "save0");
            if (src == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = TempService();
            try
            {
                CopySlot(src, Path.Combine(svc.SaveDir, "save5"));
                ScriptWorld scripts;
                PlaySession s = Load(fs, svc, 5, out scripts);
                Fighter f = LivingNpc(s);
                Assert.NotNull(f);
                bool was = f.Good;
                // a parked person of another level in the files
                string away = null;
                foreach (SavedPerson p in s.World.Persons.Persons)
                {
                    if (!string.Equals(p.Level, s.Level.Directory, StringComparison.OrdinalIgnoreCase) && !p.Dead
                        && s.World.Alignments.ContainsKey(p.Name) && s.Combat.Find(p.Name) == null)
                    {
                        away = p.Name;
                        break;
                    }
                }
                Assert.NotNull(away);
                bool awayWas = s.World.Alignments[away];
                s.Combat.SetGoodBad(f.Name, !was);
                s.Combat.SetGoodBad(away, !awayWas);
                Assert.Equal(!was, f.Good);
                string err;
                Assert.True(svc.Save(s, 6, "goodbad", out err), err);

                SaveScriptFile sc = SaveScriptFile.Read(File.ReadAllBytes(Path.Combine(svc.SaveDir, "save6", SaveGameFiles.ScriptName)));
                foreach (SaveCharInfo c in sc.CharInfos())
                {
                    if (string.Equals(c.Name, f.Name, StringComparison.OrdinalIgnoreCase))
                        Assert.Equal(was ? 0 : 1, c.Good);
                    if (string.Equals(c.Name, away, StringComparison.OrdinalIgnoreCase))
                        Assert.Equal(awayWas ? 0 : 1, c.Good);
                }
                // only those two dwords differ from the unchanged file
                byte[] before = File.ReadAllBytes(Path.Combine(src, SaveGameFiles.ScriptName));
                SaveScriptFile orig = SaveScriptFile.Read(before);
                Assert.Equal(orig.Gap2.Length, sc.Gap2.Length);
                int diff = 0;
                for (int i = 0; i < orig.Gap2.Length; i++)
                    if (orig.Gap2[i] != sc.Gap2[i]) diff++;
                Assert.Equal(2, diff);

                ScriptWorld scripts2;
                PlaySession s2 = Load(fs, svc, 6, out scripts2);
                Fighter g = s2.Combat.Find(f.Name);
                Assert.NotNull(g);
                Assert.Equal(!was, g.Good);
                Assert.Equal(!awayWas, s2.World.Alignments[away]);
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // A person's buff or curse (MISCSTART stat modifier with its name) is saved and comes back on it after a
        // reload; leaving the level drops it, as level_unload_objects_to_limbo (0x58eec0) keeps only "P" records,
        // and a save made after that has no record of it.
        [GameDataFact]
        public void NpcModifierSurvivesReloadAndIsDroppedByALevelChange()
        {
            string src = Sample("start", "save0");
            if (src == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = TempService();
            try
            {
                CopySlot(src, Path.Combine(svc.SaveDir, "save5"));
                ScriptWorld scripts;
                PlaySession s = Load(fs, svc, 5, out scripts);
                string home = s.Level.Directory;
                Fighter f = LivingNpc(s);
                Assert.NotNull(f);
                int strength = f.Strength;
                s.Combat.ItemModifier(f, "weaken", new short[] { -5, 0, 0, 0, 0 }, 5000);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                Assert.Equal(Math.Max(0, strength - 5), f.Strength);
                string err;
                Assert.True(svc.Save(s, 6, "weakened", out err), err);
                SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(svc.SaveDir, "save6", SaveGameFiles.MainName)));
                StatModifier rec = OriginalSave.Modifiers(m).Find(r => string.Equals(r.Name, f.Name, StringComparison.OrdinalIgnoreCase));
                Assert.NotNull(rec);
                Assert.Equal(-5, rec.Attr(0));

                ScriptWorld scripts2;
                PlaySession s2 = Load(fs, svc, 6, out scripts2);
                Fighter g = s2.Combat.Find(f.Name);
                Assert.NotNull(g);
                Assert.Single(g.SpellModifiers);
                Assert.Equal(Math.Max(0, strength - 5), g.Strength);

                // across a level change: gone from the person and from the next save
                string other = home == "faith" ? "eriv" : "faith";
                Travel(fs, s2, other);
                Assert.Empty(g.SpellModifiers);
                Assert.Equal(strength, g.Strength);
                Assert.True(svc.Save(s2, 7, "travelled", out err), err);
                SaveMainFile m7 = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(svc.SaveDir, "save7", SaveGameFiles.MainName)));
                foreach (StatModifier r in OriginalSave.Modifiers(m7))
                    Assert.Equal("P", r.Name);
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // The one sample with another object's modifier (NF_HEX_SEEKER's Elemental Shield, auto4): it goes back on
        // the seeker after the load, and the save written straight after writes the modifier list byte for byte.
        [GameDataFact]
        public void LoadedNpcModifierIsBackOnItsOwnerAndWrittenUnchanged()
        {
            string src = Sample("at-madrigal-cave", "save4");
            if (src == null)
                return;
            SaveMainFile orig = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(src, SaveGameFiles.MainName)));
            StatModifier seeker = OriginalSave.Modifiers(orig).Find(r => r.Name == "NF_HEX_SEEKER");
            if (seeker == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = TempService();
            try
            {
                CopySlot(src, Path.Combine(svc.SaveDir, "save5"));
                ScriptWorld scripts;
                PlaySession s = Load(fs, svc, 5, out scripts);
                Fighter f = s.Combat.Find("NF_HEX_SEEKER");
                if (f != null && f.Profile != null)
                    Assert.Contains(f.SpellModifiers, r => SaveBytes.GetString(r.Raw, 0x38, 16) == "auto4");
                string err;
                Assert.True(svc.Save(s, 6, "same", out err), err);
                SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(svc.SaveDir, "save6", SaveGameFiles.MainName)));
                int n = SaveBytes.GetInt(orig.Misc, 10);
                Assert.Equal(n, SaveBytes.GetInt(m.Misc, 10));
                Assert.True(orig.Misc.AsSpan(10, 4 + n * StatModifier.Size).SequenceEqual(m.Misc.AsSpan(10, 4 + n * StatModifier.Size)));
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }

        // EMSTART records of effects the rebuild does not simulate stay in place while the save's level is played
        // (byte-identical round trip), and are dropped once a level was left: every level entry empties the pool
        // (fx_reset_state from level_finish_load_and_init 0x58f810), so the original would otherwise restore them on
        // the wrong level.
        [GameDataFact]
        public void UnsimulatedEmittersAreDroppedAfterALevelChange()
        {
            string src = null;
            int unsimulated = 0;
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                SaveMainFile sm = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName)));
                int n = 0;
                foreach (byte[] b in sm.Particles)
                    if (!GlowFountains.IsGlow(b) && !MineCarts.IsCartEmitter(b) && !FxEmitterSave.Handled(b)) n++;
                if (n > 0 && File.Exists(Path.Combine(d, SaveGameFiles.AiName)))
                {
                    src = d;
                    unsimulated = n;
                    break;
                }
            }
            if (src == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = TempService();
            try
            {
                CopySlot(src, Path.Combine(svc.SaveDir, "save5"));
                ScriptWorld scripts;
                PlaySession s = Load(fs, svc, 5, out scripts);
                string err;
                Assert.True(svc.Save(s, 6, "here", out err), err);
                SaveMainFile here = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(svc.SaveDir, "save6", SaveGameFiles.MainName)));
                int kept = 0;
                foreach (byte[] b in here.Particles)
                    if (!GlowFountains.IsGlow(b) && !MineCarts.IsCartEmitter(b) && !FxEmitterSave.Handled(b)) kept++;
                Assert.Equal(unsimulated, kept);

                string home = s.Level.Directory;
                Travel(fs, s, home == "faith" ? "eriv" : "faith");
                Assert.True(svc.Save(s, 7, "away", out err), err);
                SaveMainFile away = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(svc.SaveDir, "save7", SaveGameFiles.MainName)));
                foreach (byte[] b in away.Particles)
                    Assert.True(GlowFountains.IsGlow(b) || MineCarts.IsCartEmitter(b) || FxEmitterSave.Handled(b),
                        "stale record " + BitConverter.ToString(b, 0x28, 12));
            }
            finally
            {
                Directory.Delete(svc.SaveDir, true);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Persons first placed in the rebuild are real records of the original's save files (docs/formats/savegame.md 5.9):
    // s_main.sav's GameObj, s_script.sav's spawned mark, s_ai.sav's actor, on the level and away from it.
    public class PlacedPersonsSaveTests
    {
        readonly ITestOutputHelper output;
        public PlacedPersonsSaveTests(ITestOutputHelper output) { this.output = output; }

        internal static PlaySession Session(GameFileSystem fs)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            s.Invulnerable = true;
            return s;
        }

        // Time passes; a scene that runs is skipped.
        internal static void Ticks(PlaySession s, int n)
        {
            for (int i = 0; i < n; i++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (s.Script.Engine.Busy() && i % 10 == 5)
                    s.Script.Skip();
            }
        }

        // A new game that has been on each of the levels.
        internal static PlaySession Journey(GameFileSystem fs, params string[] levels)
        {
            PlaySession s = Session(fs);
            s.NewGame();
            s.EnterPendingLevel(fs);
            Ticks(s, 60);
            foreach (string l in levels)
            {
                s.EnterLevel(LevelLoader.Load(fs, l), LevelObjects.Load(fs, l, null), null);
                Ticks(s, 120);
            }
            return s;
        }

        internal class Saved
        {
            public SaveGameFiles Files;
            public AiSaveFile Ai;
            public SaveEntry Entry;
            public string Dir;

            // The actor of a person, its GameObj bytes, and the limbo group it waits in (null: it is on the save's level).
            public AiActorEntry Find(string name, out byte[] record, out string level)
            {
                int i = 0;
                foreach (PersonRecord r in Files.Main.Persons)
                {
                    if (r.Name == name)
                    {
                        record = r.Raw;
                        level = null;
                        return Ai.Actors[i];
                    }
                    i++;
                }
                for (int g = 0; g < Files.Main.LevelLimbo.Count; g++)
                    foreach (byte[] b in Files.Main.LevelLimbo[g])
                    {
                        LimboPersonRecord l = new LimboPersonRecord(b);
                        if (l.Name == name)
                        {
                            record = l.Raw;
                            level = g.ToString();
                            return Ai.Actors[i];
                        }
                        i++;
                    }
                record = null;
                level = null;
                return null;
            }
        }

        internal static Saved Save(GameFileSystem fs, PlaySession s, string dir, int slot)
        {
            SaveService service = new SaveService { SaveDir = dir, FallbackDir = fs.ResolveDirectory("data/save") };
            string error;
            Assert.True(service.Save(s, slot, "placed persons", out error), error);
            Saved r = new Saved { Dir = Path.Combine(dir, "save" + slot) };
            r.Files = SaveGameFiles.ReadDirectory(r.Dir);
            r.Entry = SaveService.ReadEntry(r.Dir);
            r.Ai = AiSaveReader.TryRead(r.Files.Ai, AiSaveLayout.FromGameData(fs, r.Files.Main), out error);
            Assert.True(r.Ai != null, error);
            Assert.Equal(AiSaveLayout.ActorsOf(r.Files.Main), r.Ai.Actors.Count);
            return r;
        }

        internal static PlaySession Load(GameFileSystem fs, PlaySession s, string dir, int slot)
        {
            SaveService service = new SaveService { SaveDir = dir, FallbackDir = fs.ResolveDirectory("data/save") };
            string error;
            WorldState w = service.Load(fs, s.Items, slot, out error);
            Assert.True(w != null, error);
            PlaySession t = Session(fs);
            t.LoadWorld(w);
            t.EnterPendingLevel(fs);
            return t;
        }

        internal static void InTemp(Action<string> run)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sb-placed-" + Guid.NewGuid().ToString("N"));
            try { run(dir); }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        static float Drawn(Fighter f)
        {
            return f.Mover.Heading + f.Anim.DrawnTurn();
        }

        static void SameAngle(float want, float got, string what)
        {
            Assert.True(Math.Abs(Math.IEEERemainder(want - got, 2 * Math.PI)) < 0.02, what + ": " + want + " / " + got);
        }

        // Every person of every level visited is in the files once, marked as spawned, with the renderer's away marks
        // (+0x0/+0x4) the original gives it: -1 on the level of the save, its level's slot when it waits alive on another
        // level (the original draws only those with 0 there), and nothing of it is left to the rebuild's own file.
        [GameDataFact]
        public void EveryPersonOfEveryLevelIsInTheOriginalsFiles()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                PlaySession s = Journey(fs, "nforest", "barrowin", "ravint1", "tert1");
                Saved v = Save(fs, s, dir, 6);
                Assert.DoesNotContain(v.Entry.Incomplete ?? new List<string>(), x => x.Contains("no record in the files"));
                List<string> slots = LevelSlotTable.Load(fs);
                List<SaveCharInfo> chars = v.Files.Script.CharInfos();
                int here = 0, away = 0;
                HashSet<string> seen = new HashSet<string>();
                foreach (SavedPerson p in s.World.Persons.Persons)
                {
                    byte[] r;
                    string level;
                    AiActorEntry a = v.Find(p.Name, out r, out level);
                    Assert.True(a != null, p.Name + " of " + p.Level + " is not in the files");
                    Assert.True(seen.Add(p.Name), p.Name + " twice");
                    int link = (int)a.Actor.U32("+0x0"), at = (int)a.Actor.U32("+0x4");
                    if (level == null)
                    {
                        here++;
                        Assert.Equal("tert1", p.Level, StringComparer.OrdinalIgnoreCase);
                        Assert.True(link == -1 && at == -1, p.Name + " " + link + " " + at);
                    }
                    else
                    {
                        away++;
                        int slot = p.Level[0] == '#' ? -1 : slots.FindIndex(l => string.Equals(l, p.Level, StringComparison.OrdinalIgnoreCase));
                        Assert.True(p.Dead ? link == 1 && at == -1 : link == 0 && at == slot, p.Name + " of " + p.Level + ": " + link + " " + at);
                        if (slot < 0)
                            Assert.False(AiActorForm.HasTask(a), p.Name);
                    }
                    SaveCharInfo c = chars.Find(x => x.Name == p.Name);
                    Assert.True(c == null || c.Spawned == 1, p.Name + " not marked as spawned");
                }
                output.WriteLine(here + " here, " + away + " away");
                Assert.True(here >= 5 && away > 20, here + " here, " + away + " away");
            });
        }

        // Bodies the scripts lay out: Horath on his bier, the adventurers and Credo, the church's skeletons (alive: they rise later), Elsbeth held
        // at the end of her capture (5000 health). The direction in the file is the one drawn, and again after a load.
        [GameDataTheory]
        [InlineData("barrowin", "HORATH", 1300, 0)]
        [InlineData("tert1", "DEAD_ADV_1", 60, 0)]
        [InlineData("tert1", "DEAD_ADV_4", 60, 0)]
        [InlineData("stemple", "SB_SKEL_1", 60, 75)]
        [InlineData("ravint1", "ELSBETH_BODY", 1300, 5000)]
        public void LaidOutBodiesKeepTheirDirection(string level, string name, int ticks, int hp)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                PlaySession s = Journey(fs, level);
                Ticks(s, ticks);
                Fighter f = s.Combat.Find(name);
                Assert.NotNull(f);
                float drawn = Drawn(f);
                string clip = f.Anim.Player.Current.Name;
                bool frozen = f.Frozen;
                for (int round = 0; round < 2; round++)   // the second save is made from the loaded first
                {
                    Saved v = Save(fs, s, dir, 6 + round);
                    byte[] r;
                    string where;
                    AiActorEntry a = v.Find(name, out r, out where);
                    Assert.Null(where);
                    SameAngle(drawn, a.Position.F32("+0x24"), name + " in the file, save " + round);
                    Assert.Equal(name == "ELSBETH_BODY" ? 5u : 0u, a.Actor.U32("+0x50"));
                    Assert.Equal(hp, SaveBytes.GetShort(r, 0x2c));
                    s = Load(fs, s, dir, 6 + round);
                    Ticks(s, 60);
                    f = s.Combat.Find(name);
                    SameAngle(drawn, Drawn(f), name + " after load " + round);
                    Assert.Equal(clip, f.Anim.Player.Current.Name);
                    Assert.Equal(frozen, f.Frozen);
                    Assert.Equal(hp <= 0, f.Dead);
                }
            });
        }

        // Killed in the session: the body lies as it fell, in the fall it died in, at the same direction after a load.
        [GameDataFact]
        public void AKilledPersonLiesAsItFell()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                PlaySession s = Journey(fs, "nforest");
                Fighter f = s.Combat.Npcs.Find(x => x.Alive() && x.Anim.Library.IsHumanoid);
                Assert.NotNull(f);
                string name = f.Name;
                s.Combat.Damage(f, f.Hp + 1000, s.Combat.Hero);
                Ticks(s, 300);
                Assert.InRange(f.Fall, 1, 8);
                float drawn = Drawn(f);
                int fall = f.Fall;
                Saved v = Save(fs, s, dir, 6);
                byte[] r;
                string where;
                AiActorEntry a = v.Find(name, out r, out where);
                Assert.Null(where);
                Assert.True(AiActorForm.IsDeadBody(a));
                Assert.Equal(fall, NewPersons.FallOf(v.Ai, a));
                SameAngle(drawn, a.Position.F32("+0x24"), name + " in the file");
                PlaySession t = Load(fs, s, dir, 6);
                Fighter g = t.Combat.Find(name);
                Assert.True(g.Dead);
                Assert.Equal(fall, g.Fall);
                SameAngle(drawn, Drawn(g), name + " after the load");
                Assert.InRange(g.Mover.X, f.Mover.X - 2, f.Mover.X + 2);
                Assert.InRange(g.Mover.Y, f.Mover.Y - 2, f.Mover.Y + 2);
            });
        }

        // The person after a load is the one that was saved: health, level, kit, held weapon, place.
        [GameDataFact]
        public void PlacedPersonsComeBackAsTheyWere()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                PlaySession s = Journey(fs, "nforest", "ravcar");
                Saved v = Save(fs, s, dir, 6);
                PlaySession t = Load(fs, s, dir, 6);
                Assert.Equal(s.Combat.Npcs.Count, t.Combat.Npcs.Count);
                foreach (SavedPerson p in s.World.Persons.Persons)
                {
                    SavedPerson q = t.World.Persons.Find(p.Level, p.Name);
                    Assert.True(q != null, p.Name);
                    Assert.True(p.Hp == q.Hp && p.Dead == q.Dead, p.Name + " health " + p.Hp + " / " + q.Hp);
                    Assert.InRange(q.X, p.X - 1, p.X + 1);
                    Assert.InRange(q.Y, p.Y - 1, p.Y + 1);
                }
                foreach (Fighter f in s.Combat.Npcs)
                {
                    Fighter g = t.Combat.Find(f.Name);
                    Assert.True(g != null, f.Name);
                    Assert.Equal(f.HpMax, g.HpMax);
                    Assert.Equal(f.Weapon == null ? null : f.Weapon.Def.Name, g.Weapon == null ? null : g.Weapon.Def.Name);
                }
            });
        }

        // The rebuild's own fixes to persons stay out of the original's files. OB-023 (the lowered bodies) and OB-004/OB-014
        // (Elsbeth's recollection) change only what the rebuild draws and does; the files are the same with them off.
        [GameDataTheory]
        [InlineData("tert1", "DEAD_ADV_1")]
        [InlineData("ravint1", "ELSBETH_BODY")]
        public void TheRebuildsOwnFixesStayOutOfTheFiles(string level, string name)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                byte[][] record = new byte[2][];
                List<string>[] actor = new List<string>[2];
                for (int off = 0; off < 2; off++)
                {
                    PlaySession s = Session(fs);
                    s.OriginalFloatingBodies = off == 1;
                    s.Combat.OriginalLivingRecollection = off == 1;
                    s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
                    Ticks(s, 1300);
                    if (level == "tert1")
                        Assert.Equal(off == 1, s.Combat.Find(name).Anim.HeldDrop == 0);
                    Saved v = Save(fs, s, dir, 6 + off);
                    byte[] r;
                    string where;
                    AiActorEntry a = v.Find(name, out r, out where);
                    record[off] = r;
                    actor[off] = Fields(a);
                }
                Assert.Equal(record[1], record[0]);
                Assert.Equal(actor[1], actor[0]);
            });
        }

        internal static List<string> Fields(AiActorEntry a)
        {
            AiRecord node = a.Actor;
            List<string> l = new List<string>();
            foreach (string k in new[] { "+0x0", "+0x4", "+0x1c", "+0x30", "+0x34", "+0x38", "+0x50", "+0x148", "+0x14", "+0x150", "+0x16c", "+0x170", "+0x174", "+0x168" })
                l.Add(k + "=" + node.U32(k));
            foreach (string k in new[] { "+0x24", "+0x28", "+0x2a" })
                l.Add("at" + k + "=" + a.Position.U32(k));
            return l;
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Text;
using Soulbringer.Interaction;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class NarrativeRecollectionTests
    {
        static string RepoRoot()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Soulbringer.sln"))) d = d.Parent;
            return d.FullName;
        }
        static PlaySession Session(string level)
        {
            var fs = GameFileSystem.FromEnvironment();
            var s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            s.Combat.Npcs.Clear();
            s.Collision = null;
            return s;
        }

        // Run the actual shipped handlers, keeping unrelated timed encounters out of this scenario.
        static void Scripts(PlaySession s, string file)
        {
            var script = new ScriptWorld(s);
            script.Dialogue = new DialogueSystem();
            string dialogue = Path.Combine(RepoRoot(), "assets/dialogue");
            script.Dialogue.Text = DialogueText.Load(dialogue, "english");
            script.Dialogue.Speakers = SpeakerTable.Load(dialogue);
            script.Engine.LoadFile("common.s");
            script.Engine.LoadFile(file);
            for (int i = script.Engine.Blocks.Count - 1; i >= 0; i--) {
                ScriptBlock b = script.Engine.Blocks[i];
                bool recollection = b.Condition != null && string.Join(" ", b.Condition).Contains("MSG-DR_");
                if (!recollection) script.Engine.Blocks.RemoveAt(i);
            }
        }

        static void Cast(PlaySession s, Fighter body)
        {
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            s.World.Mana = 1000;
            s.World.Player.Stats.Base[4] = 100;
            s.Hero.X = body.Mover.X - 300;
            s.Hero.Y = body.Mover.Y;
            // Complete any prior release clip before starting the next cast.
            for (int i = 0; i < 300; i++) {
                s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
            }
            var spell = s.Items.Actions.All.Find(a => a.Id == 301);
            Assert.True(s.Combat.HeroUseSpell(spell));
            var hit = Interactor.Pick(s, new Vec3(body.Mover.X - 300, body.Mover.Y, body.Mover.Z + 300), new Vec3(0.70710677f, 0, -0.70710677f));
            Assert.Same(body, hit.Fighter);
            Interactor.Activate(s, hit);
            for (int i = 0; i < 600 && s.World.Mana == 1000; i++) {
                s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
            }
            Assert.Equal(995, s.World.Mana);
            Assert.Contains("i_" + body.Profile.DeadReaction, s.Script.Engine.Messages.Queue);
        }

        static List<string> Finish(PlaySession s, int topic = 0)
        {
            var lines = new List<string>();
            bool pickedTopic = false;
            for (int i = 0; i < 3000; i++) {
                s.Script.Tick(0.03f, 0.045f);
                if (s.Script.Hero != null) {
                    var input = s.Script.Hero.Drive(0.045f);
                    s.Hero.Tick(0.045f, input, 0, s.Collision, s.Ground);
                }
                s.HeroAnim.Tick(0.045f, s.Hero);
                var d = s.Script.Dialogue;
                if (d.Speaking) {
                    lines.Add(d.LineId.ToLowerInvariant());
                    Assert.Equal("vo/english/" + d.LineId.ToLowerInvariant() + "a.wav", d.VoiceClip);
                    d.StopSpeech();
                }
                if (d.Choosing) {
                    int tag = !pickedTopic ? topic : 0;
                    int index = d.Choices.FindIndex(c => c.Tag == tag);
                    Assert.True(index >= 0);
                    d.Pick(index);
                    pickedTopic = true;
                }
                if (i > 2 && !s.Script.Engine.Busy() && s.Script.Engine.Messages.Queue.Count == 0) break;
            }
            Assert.False(s.Script.Engine.Busy());
            Assert.False(s.Script.Widescreen);
            return lines;
        }

        static PlaySession RoundTrip(PlaySession s, string file)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sb-recollection-" + Guid.NewGuid().ToString("N"));
            try {
                string latest = Path.Combine(RepoRoot(), "build/saves/stemple-mortan");
                if (s.World.Base == null && Directory.Exists(latest)) s.World.Base = SaveGameFiles.ReadDirectory(latest);
                var service = new SaveService { SaveDir = dir, FallbackDir = s.Files.ResolveDirectory("data/save") };
                string error;
                Assert.True(service.Save(s, 8, "recollection regression", out error), error);
                var w = service.Load((GameFileSystem)s.Files, s.Items, 8, out error);
                Assert.Null(error);
                var loaded = Session(w.Level);
                loaded.LoadWorld(w);
                loaded.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files, w.Level), LevelObjects.Load(s.Files, w.Level, null), null);
                loaded.Collision = null;
                Scripts(loaded, file);
                return loaded;
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        static void Narrative(string level, string person, string file, string flag, string first, string repeat, int topic = 0)
        {
            var s = Session(level);
            Scripts(s, file);
            Fighter body = s.Combat.Spawn(person, s.Combat.ProfileOfPerson(person), 10000, 10000, 0);
            if (body.Profile.Ints[0] == 3) { body.Hp = 0; body.Dead = true; } // authored corpse / invulnerable actor
            else s.Combat.Damage(body, body.Hp + 10000, null);
            Assert.False(body.Alive());
            string reaction = body.Profile.DeadReaction;
            // The first cast is on a restored corpse, exercising identity as well as HP/pose persistence.
            s = RoundTrip(s, file);
            body = s.Combat.Find(person);
            Assert.NotNull(body);
            Assert.True(body.Dead);
            Assert.Equal(reaction, body.Profile.DeadReaction);
            Cast(s, body);
            List<string> lines = Finish(s, topic);
            Assert.Contains(first, lines);
            if (person == "BISHOP") {
                Assert.Contains("bm0018", lines);
                Assert.Contains("bm0020", lines);
                Assert.True(s.World.Flags.Has("co_THEHEX"));
            }
            if (person == "HORATH") Assert.Equal(new[] { "ho0001", "hx219n", "ho0003", "ho0004", "hx219p", "ho0005" }, lines);
            if (flag != null) Assert.True(s.World.Flags.Has(flag));
            uint experience = s.World.Experience;
            s = RoundTrip(s, file);
            body = s.Combat.Find(person);
            Assert.True(body.Dead);
            if (flag != null) Assert.True(s.World.Flags.Has(flag));
            Cast(s, body);
            List<string> again = Finish(s);
            if (repeat == "generic") Assert.Contains(again, l => l == "hxdr01" || l == "hxdr03" || l == "hxdr12");
            else if (repeat != null) Assert.Contains(repeat, again);
            else Assert.Empty(again); // shipped RunS DR_GENERIC_FAIL names no vignette
            Assert.Equal(experience, s.World.Experience);
        }

        [GameDataFact] public void Mortan() { Narrative("stemple", "BISHOP", "stemple.s", "gt_DR_BISHOP", "bm016a", "generic", 2); }
        [GameDataFact] public void Horath() { Narrative("barrowin", "HORATH", "barrowin.s", "gt_DR_HORATH", "ho0001", "hxdr01"); }
        [GameDataFact] public void Gargos() { Narrative("barrowin", "GARGOS", "barrowin.s", null, "hx225a", "hx225a"); }
        [GameDataFact] public void GargosDemon() { Narrative("barrowin", "GARGOS_DEMON", "barrowin.s", null, "hx225a", "hx225a"); }
        [GameDataFact] public void Andrus() { Narrative("nforest", "ANDRUS", "nforest.s", "gt_PLAYED_DR_ANDRUS", "an0064", null); }
        [GameDataFact] public void Tamaran() { Narrative("nforest", "NF_HEX_SEEKER", "nforest.s", "gt_PLAYED_DR_NF_HEX_SEEKER", "hs0001", null); }
        [GameDataFact] public void Bart() { Narrative("faith", "BARTH", "faith.s", "gt_PLAYED_DR_BART", "bad401", null); }
        [GameDataFact] public void Mahoraz() { Narrative("wsoul1", "HS_MAHORAZ", "wsoul1.s", "gt_PLAYED_DR_HS_MAHORAZ", "mz0002", null); }
        [GameDataFact] public void Crux() { Narrative("manorint", "LORDCRUX", "manorint.s", "gt_PLAYED_DR_DRUX", "lc0007", "generic"); }
        [GameDataFact] public void Jalastor() { Narrative("msewer", "JALASTOR", "msewer.s", "gt_DR_JALASTOR", "js0001", null); }
        [GameDataFact] public void Kaldarath() { Narrative("extras", "HS_KALDARATH", "extras.s", "gt_PLAYED_DR_KALDARATH", "kd0002", "generic"); }
        [GameDataFact] public void Alkadath() { Narrative("jake", "ALKADATH", "jake.s", "gg_DR_ALKADATH", "lk0011", "generic"); }

        static void Stake(string level, string person, string file, string deathFlag)
        {
            var s = Session(level);
            Scripts(s, file);
            Fighter body = s.Combat.Spawn(person, s.Combat.ProfileOfPerson(person), 10000, 10000, 0);
            body.Profile.Ints[2] = 0;   // the story has released him (ChangeProfileToNotDestiny: Bart in msewer.s)
            s.Combat.Damage(body, body.Hp + 10000, null);
            s.World.Player.Backpack[0] = Soulbringer.Items.Item.Create(s.Items.Find("stake"), "", 1);
            Cast(s, body);
            Finish(s);
            Assert.True(s.World.Flags.Has(deathFlag));
            Assert.Equal(0, s.World.Player.Count("stake"));
            Assert.Contains(s.Sounds, r => r.Index == 0x281);
            Assert.Equal(110, s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x45ec3c).Count);
            Assert.Contains(s.Combat.Particles.Emitters, e => e.IsHexStake && e.Owner == body);
            Assert.NotNull(s.Script.Hero.Capture);
            Assert.EndsWith("moav1", s.Script.Hero.Capture.Name.ToLowerInvariant());
            s.Combat.Particles.Update(5, s.Ground);
            FxParticleCheck(s, body);
            s = RoundTrip(s, file);
            Assert.True(s.World.Flags.Has(deathFlag));
            Assert.Equal(0, s.World.Player.Count("stake"));
            Assert.True(s.Combat.Find(person).Dead);
        }

        static void FxParticleCheck(PlaySession s, Fighter body)
        {
            var spirit = Assert.Single(s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x4ed6c0));
            Assert.Equal(body.Mover.X, spirit.X);
            Assert.InRange(spirit.Destination.X - spirit.X, -256, 255);
            Assert.Equal(2048, spirit.Destination.Z - spirit.Height);
            s.Combat.Particles.Update(1, s.Ground);
            Assert.Contains(s.Combat.Particles.Particles, p => p.Definition.Address == 0x5711f4);
        }

        [GameDataFact] public void StakeTamaran() { Stake("nforest", "NF_HEX_SEEKER", "nforest.s", "f_TAMARAN_DEAD"); }
        [GameDataFact] public void StakeBart() { Stake("faith", "BARTH", "faith.s", "f_BART_DEAD"); }
        [GameDataFact] public void StakeMahoraz() { Stake("wsoul1", "HS_MAHORAZ", "wsoul1.s", "f_MAHORAZ_DEAD"); }
        [GameDataFact] public void StakeJalastor() { Stake("msewer", "JALASTOR", "msewer.s", "f_JALASTOR_DEAD"); }
        [GameDataFact] public void StakeKaldarath() { Stake("extras", "HS_KALDARATH", "extras.s", "f_KALDARATH_DEAD"); }

        [GameDataFact]
        public void StakingBloodLandsAndReplacedWorldClearsAllRecollectionEffects()
        {
            var s = Session("stemple");
            var body = s.Combat.Spawn("BISHOP", s.Combat.ProfileOfPerson("BISHOP"), 10000, 10000, 0);
            s.Combat.Damage(body, body.Hp + 10000, null);
            var pool = s.Combat.Particles;
            pool.HexStake(body, s.Skeleton, s.Ground);
            for (int i = 0; i < 400; i++) pool.Update(0.25f, s.Ground);
            Assert.NotEmpty(pool.GroundSprites);
            foreach (var p in pool.GroundSprites) {
                Assert.True(p.MinX < p.MaxX);
                Assert.True(p.MinY < p.MaxY);
                Assert.True(p.GrowTime <= 50);
            }
            pool.Recollect(s.Combat.Hero, body);
            s.LoadWorld(WorldState.NewGame(s.Files));
            Assert.NotSame(pool, s.Combat.Particles);
            Assert.Empty(s.Combat.Particles.Emitters);
            Assert.Empty(s.Combat.Particles.Particles);
            Assert.Empty(s.Combat.Particles.GroundSprites);
        }

        [GameDataFact]
        public void CatalogueCoversEveryShippedReactionAndHandler()
        {
            var fs = GameFileSystem.FromEnvironment();
            var reactions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int profiles = 0;
            foreach (CharacterProfile p in CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat"))) {
                if (p.DeadReaction == null) continue;
                reactions.Add(p.DeadReaction);
                profiles++;
            }
            Assert.Equal(13, profiles);
            Assert.Equal(12, reactions.Count);
            var handlers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in fs.ListFiles("data/script")) {
                if (!name.EndsWith(".s", StringComparison.OrdinalIgnoreCase)) continue;
                ScriptFile file = ScriptFile.Parse(fs.ReadAllBytes("data/script/" + name), name);
                foreach (ScriptBlock b in file.Blocks) {
                    if (b.Condition == null) continue;
                    foreach (string token in b.Condition)
                        if (token.StartsWith("MSG-DR_", StringComparison.OrdinalIgnoreCase)) handlers.Add(token.Substring(4));
                }
            }
            Assert.Equal(14, handlers.Count); // eleven matching, Elsbeth, generic and undead
            foreach (string reaction in reactions)
                Assert.Equal(reaction != "DR_ELSBTH_BODY", handlers.Contains(reaction));
        }

        [GameDataFact]
        public void RematchAliasesDoNotInventRecollectionsOnOtherLevels()
        {
            string[] levels = { "talen", "dhex2", "dhex2", "dhex2", "dhex2" };
            string[] people = { "GARGOS_DEMON", "JALASTOR", "MAHORAZ", "KALDARATH", "TAMARAN" };
            for (int i = 0; i < people.Length; i++) {
                var s = Session(levels[i]);
                Scripts(s, levels[i] + ".s");
                Fighter body = s.Combat.Spawn(people[i], s.Combat.ProfileOfPerson(people[i]), 10000, 10000, 0);
                s.Combat.Damage(body, body.Hp + 10000, null);
                Cast(s, body);
                Assert.Empty(Finish(s));
            }
        }

        [GameDataFact]
        public void SwappedBartModelKeepsIdentityAndRemovedBartDoesNotBecomeJalastor()
        {
            var s = Session("msewer");
            Scripts(s, "msewer.s");
            Fighter bart = s.Combat.Spawn("BARTH", s.Combat.ProfileOfPerson("BARTH"), 10000, 10000, 0);
            s.Script.Engine.ExecuteNow("SwapModel BARTH Barthelago5");
            Assert.Same(bart, s.Combat.Find("BARTH"));
            Assert.Equal("Barthelago5", bart.Model);
            Assert.Equal("DR_BART", bart.Profile.DeadReaction);
            s.Script.Engine.ExecuteNow("SwapModel BARTH nonexistent_model_gpt52");
            Assert.Equal("Barthelago5", bart.Model);
            s = RoundTrip(s, "msewer.s");
            bart = s.Combat.Find("BARTH");
            Assert.Equal("Barthelago5", bart.Model);
            Assert.Equal("DR_BART", bart.Profile.DeadReaction);
            s.Script.Engine.ExecuteNow("RemoveC BARTH");
            Assert.Null(s.Combat.Find("BARTH"));
            Fighter jalastor = s.Combat.Spawn("JALASTOR", s.Combat.ProfileOfPerson("JALASTOR"), 10000, 10000, 0);
            Assert.Equal("DR_JALASTOR", jalastor.Profile.DeadReaction);
            s.Combat.Damage(jalastor, jalastor.Hp + 10000, null);
            s = RoundTrip(s, "msewer.s");
            Assert.Null(s.Combat.Find("BARTH"));
            Cast(s, s.Combat.Find("JALASTOR"));
            Assert.Contains("js0001", Finish(s));
        }

        [GameDataFact]
        public void OB004ElsbethRecollectionReachesShippedHandlerAndPersists()
        {
            var s = Session("ravint1");
            Scripts(s, "ravint1.s");
            Fighter body = s.Combat.Spawn("ELSBETH_BODY", s.Combat.ProfileOfPerson("ELSBETH_BODY"), 10000, 10000, 0);
            body.Hp = 0; body.Dead = true;
            Assert.Equal("DR_ELSBETH_BODY", body.Profile.DeadReaction);
            s = RoundTrip(s, "ravint1.s");
            body = s.Combat.Find("ELSBETH_BODY");
            Assert.Equal("DR_ELSBETH_BODY", body.Profile.DeadReaction);
            Assert.False(s.World.Flags.Has("f_ELSBETH_FREED"));
            Cast(s, body);
            Assert.Equal(new[] { "hxdre1" }, Finish(s));
            Assert.True(s.World.Flags.Has("gt_DR_EL_BODY"));
            s = RoundTrip(s, "ravint1.s");
            Assert.True(s.World.Flags.Has("gt_DR_EL_BODY"));
            Cast(s, s.Combat.Find("ELSBETH_BODY"));
            Assert.Empty(Finish(s));
        }

        [GameDataFact]
        public void OB004FreedElsbethHasNoRecollectionSpeech()
        {
            var s = Session("ravint1");
            Scripts(s, "ravint1.s");
            Fighter body = s.Combat.Spawn("ELSBETH_BODY", s.Combat.ProfileOfPerson("ELSBETH_BODY"), 10000, 10000, 0);
            body.Hp = 0; body.Dead = true;
            s.World.Flags.Set("f_ELSBETH_FREED", 1);
            Cast(s, body);
            Assert.Empty(Finish(s));
            Assert.True(s.World.Flags.Has("gt_DR_EL_BODY"));
        }

        [GameDataFact]
        public void LatestMortanSaveDefeatAndRecollection()
        {
            string latest = Path.Combine(RepoRoot(), "build/saves/stemple-mortan");
            if (!Directory.Exists(latest)) return; // optional local save; synthetic cases above are mandatory
            var s = Session("stemple");
            var w = WorldState.NewGame(s.Files);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(latest), s.Items, w);
            SaveService.ReadControls(latest, w);
            Assert.Equal("stemple", w.Level);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files, w.Level), LevelObjects.Load(s.Files, w.Level, null), null);
            var script = new ScriptWorld(s);
            script.Dialogue = new DialogueSystem();
            script.Engine.LoadFile("common.s");
            script.EnterLevel();
            s.Collision = null;
            Fighter bishop = s.Combat.Find("BISHOP");
            Assert.NotNull(bishop);
            Assert.Equal("Rundead_Mortan", bishop.Profile.Name);
            Assert.False(w.Flags.Has("gt_DR_BISHOP"));
            if (bishop.Alive()) s.Combat.Damage(bishop, bishop.Hp + 10000, null);
            Assert.True(bishop.Dead);
            // Let the actual death vignette (FIVESEC) update the quest and shade flags.
            for (int i = 0; i < 220; i++) script.Tick(0.03f, 0.045f);
            Assert.True(w.Flags.Has("f_BISHOP_DEAD"));
            Assert.True(w.Flags.Has("gt_MEET_EL_SHADE"));
            Cast(s, bishop);
            List<string> lines = Finish(s, 2);
            Assert.Contains("bm016a", lines);
            Assert.Contains("bm0018", lines);
            Assert.Contains("bm0020", lines);
            Assert.True(w.Flags.Has("co_THEHEX"));
            s = RoundTrip(s, "stemple.s");
            Cast(s, s.Combat.Find("BISHOP"));
            Assert.Contains(Finish(s), l => l == "hxdr01" || l == "hxdr03" || l == "hxdr12");
        }
    }
}

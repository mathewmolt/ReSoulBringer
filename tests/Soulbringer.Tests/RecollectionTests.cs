// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Text;
using Soulbringer.Fx;
using Soulbringer.Play;
using Soulbringer.World;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    public class RecollectionTests
    {
        static PlaySession Session()
        {
            var fs = GameFileSystem.FromEnvironment();
            var s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear(); s.Collision = null;
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            s.World.Mana = 1000; s.World.Player.Stats.Base[4] = 100;
            var script = new ScriptWorld(s);
            script.Dialogue = new DialogueSystem();
            return s;
        }
        static CharacterProfile Profile(string name)
        {
            var fs = GameFileSystem.FromEnvironment();
            foreach (var p in CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat")))
                if (p.Name == name) return p;
            throw new Exception(name);
        }
        static Fighter Cast(PlaySession s, CharacterProfile profile, bool dead = true)
        {
            Fighter target = s.Combat.Spawn("CORPSE", profile, s.Hero.X + 300, s.Hero.Y, 0);
            target.Hp = dead ? 0 : 100; target.Dead = dead;
            ActionDef spell = null;
            foreach (var a in s.Items.Actions.All) if (a.Id == 301) spell = a;
            Assert.NotNull(spell);
            Assert.True(s.Combat.HeroUseSpell(spell));
            Assert.True(s.Combat.HeroAimSpell(target, 0, 0));
            for (int i = 0; i < 600 && s.World.Mana == 1000; i++) {
                s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
            }
            Assert.Equal(995, s.World.Mana);
            return target;
        }
        [GameDataFact]
        public void ShippedHorathReactionDispatchesAndRunsHisRecollectionScene()
        {
            var s = Session();
            s.Script.Engine.LoadFile("barrowin.s");
            Fighter corpse = Cast(s, Profile("Rcitizen_Horath"));
            Assert.Contains("i_DR_HORATH", s.Script.Engine.Messages.Queue);
            for (int i = 0; i < 120 && !s.Script.Dialogue.Speaking; i++) s.Script.Tick(0.03f, 0.045f);
            Assert.True(s.Script.Widescreen);
            Assert.True(s.World.Flags.Has("gt_DR_HORATH"));
            Assert.Equal("ho0001", s.Script.Dialogue.LineId);
            s.Script.Engine.Skipping = true;
            for (int i = 0; i < 120; i++) s.Script.Tick(0.03f, 0.045f);
            Assert.False(s.Script.Widescreen);
            Assert.False(s.Script.Engine.Busy());
            Assert.Equal(0, corpse.Hp);
        }
        [GameDataFact]
        public void UnscriptedCorpsesSpeakTheShippedGenericOrUndeadFailure()
        {
            foreach (bool undead in new[] { false, true }) {
                var s = Session(); s.Script.Engine.LoadFile("common.s");
                var profile = new CharacterProfile { Name = "unscripted" };
                profile.Ints[7] = undead ? 1 : 0;
                Fighter corpse = Cast(s, profile);
                Assert.Contains(undead ? "i_DR_UNDEAD_FAIL" : "i_DR_GENERIC_FAIL", s.Script.Engine.Messages.Queue);
                for (int i = 0; i < 120 && !s.Script.Dialogue.Speaking; i++) s.Script.Tick(0.03f, 0.045f);
                Assert.Contains(s.Script.Dialogue.LineId, undead ? new[] { "Hxdr19", "Hxdr23", "Hxdr26", "Hxdr28" } : new[] { "Hxdr01", "Hxdr03", "Hxdr12" });
                Assert.Equal(0, corpse.Hp);
            }
        }
        [GameDataFact]
        public void ReleaseSpawnsTargetSparksAndSpiritTrailsEvenForLivingTargets()
        {
            foreach (bool dead in new[] { false, true }) {
                var s = Session(); s.Combat.OriginalLivingRecollection = !dead; // OB-014 off: the original living cast
                Fighter target = Cast(s, new CharacterProfile { Name = "target" }, dead);
                var emitter = Assert.Single(s.Combat.Particles.Emitters.FindAll(e => e.RecollectionTarget != null));
                Assert.Same(target, emitter.RecollectionTarget);
                s.Combat.Particles.Update(5, s.Ground);
                var p = Assert.Single(s.Combat.Particles.Particles.FindAll(p => p.Definition.Address == 0x4ee160));
                Assert.Equal(target.Mover.X, p.X); Assert.Equal(target.Mover.Y, p.Y);
                Assert.Equal(69, p.Definition.Page); Assert.InRange(p.Size, 15, 39);
                s.Combat.Particles.Update(1, s.Ground);
                Assert.Contains(s.Combat.Particles.Particles, p => p.Definition.Address == 0x5711f4);
                if (!dead) Assert.Empty(s.Script.Engine.Messages.Queue);
            }
        }
        static ActionDef Recollection(PlaySession s)
        {
            foreach (var a in s.Items.Actions.All) if (a.Id == 301) return a;
            throw new Exception("301");
        }
        static void Run(PlaySession s, int frames)
        {
            for (int i = 0; i < frames; i++) { s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero(); }
        }
        // OB-014: a living person is not a valid target. No cast, no mana, no sparks; the cursor stays armed.
        [GameDataFact]
        public void OB014LivingPersonIsRefusedWithoutManaOrSparks()
        {
            var s = Session(); s.Script.Engine.LoadFile("common.s");
            Fighter living = s.Combat.Spawn("LIVING", new CharacterProfile { Name = "living" }, s.Hero.X + 300, s.Hero.Y, 0);
            living.Hp = 100;
            ActionDef spell = Recollection(s);
            Assert.True(s.Combat.HeroUseSpell(spell));
            Assert.False(s.Combat.HeroAimSpell(living, 0, 0));
            Assert.Same(spell, s.Combat.PendingSpell);
            Assert.Null(s.Combat.Hero.Casting);
            Run(s, 300);
            Assert.Equal(1000, s.World.Mana);
            Assert.Empty(s.Combat.Particles.Emitters.FindAll(e => e.RecollectionTarget != null));
            Assert.Empty(s.Script.Engine.Messages.Queue);
            // A selected living target does not cast straight from the HUD either; the spell is armed instead.
            s.Combat.PendingSpell = null; s.Combat.Hero.Target = living;
            Assert.True(s.Combat.HeroUseSpell(spell));
            Assert.Same(spell, s.Combat.PendingSpell);
            Assert.Null(s.Combat.Hero.Casting);
            // ...and the armed cursor still casts on a corpse.
            Fighter corpse = s.Combat.Spawn("CORPSE", new CharacterProfile { Name = "corpse" }, s.Hero.X + 300, s.Hero.Y, 0);
            corpse.Hp = 0; corpse.Dead = true;
            Assert.True(s.Combat.HeroAimSpell(corpse, 0, 0));
            for (int i = 0; i < 600 && s.World.Mana == 1000; i++) Run(s, 1);
            Assert.Equal(995, s.World.Mana);
            Assert.Contains("i_DR_GENERIC_FAIL", s.Script.Engine.Messages.Queue);
        }
        [GameDataFact]
        public void OB014ElsbethLivingBodyStillAcceptsTheSpell()
        {
            var s = Session();
            Fighter body = s.Combat.Spawn("ELSBETH_BODY", Profile("Rcitizen_ElsbethBody"), s.Hero.X + 300, s.Hero.Y, 0);
            body.Hp = 5000;
            Assert.True(s.Combat.HeroUseSpell(Recollection(s)));
            Assert.True(s.Combat.HeroAimSpell(body, 0, 0));
            for (int i = 0; i < 600 && s.World.Mana == 1000; i++) Run(s, 1);
            Assert.Equal(995, s.World.Mana);
            Assert.Single(s.Combat.Particles.Emitters.FindAll(e => e.RecollectionTarget == body));
            Assert.Single(s.Script.Engine.Messages.Queue, m => m.StartsWith("i_DR_ELS"));
        }
        [GameDataFact]
        public void OB014OffRestoresTheOriginalLivingCast()
        {
            var s = Session(); s.Combat.OriginalLivingRecollection = true;
            Fighter living = Cast(s, new CharacterProfile { Name = "living" }, false);
            Assert.Single(s.Combat.Particles.Emitters.FindAll(e => e.RecollectionTarget == living));
            Assert.Empty(s.Script.Engine.Messages.Queue);
            Assert.Equal(100, living.Hp);
        }
    }
}

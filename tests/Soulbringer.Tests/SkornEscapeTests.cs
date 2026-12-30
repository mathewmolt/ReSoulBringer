// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // dhex2.s: ChaseSkorn sends Skorn running to the pentagram (pSKORN2), where AttackDemo2 turns him on the hero.
    // Below hp_SKORN_HEX (2000 of his 3750) AmbushAtPentagram does `StopC P` and `MoveC SKORN pSKORN3 run`;
    // SkornLeaves (INAREA-SKORN-NEAR_EXIT) burns him away and sets gt_PURSUE_SKORN_TO_UPPERWELL, which the story
    // needs (wsoul1.s). No script handles his death there. He runs at the hero's own run speed (Speed 10, clip rate
    // 1: 552.6 x 1.5 units/s, animation.md A3), so at normal speed the hero cannot catch him. Playtest 2026-12-06
    // (save 82): the hero, sped up by the dev speed multiplier, killed him and the Well Keeper never let him on.
    // On the build after e422ba0 a hit during his flight made him fight back (he had acrimon in hand from his
    // macro) and he never left the pentagram; the original's hit call only pokes the go-to task, whose slot is a
    // no-op (CombatSystem.Damage, OnScriptedWalk).
    public class SkornEscapeTests
    {
        readonly ITestOutputHelper output;

        public SkornEscapeTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static string UserSave(string name)
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Soulbringer.sln"))) d = d.Parent;
            if (d == null) return null;
            string p = Path.Combine(d.FullName, "build/saves", name);
            return File.Exists(Path.Combine(p, "s_main.sav")) ? p : null;
        }

        // As the host's load (SaveService.Load, LoadWorld, the level change).
        static PlaySession Load(string dir, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "lilith"), LevelObjects.Load(fs, "lilith", null));
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            SaveGameFiles files = SaveGameFiles.ReadDirectory(dir);
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(files, s.Items, w);
            SaveService.ReadControls(dir, w, s.Items);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            scripts = s.Script;
            scripts.Dialogue = scripts.Dialogue ?? new DialogueSystem();
            return s;
        }

        static bool InArea(PlaySession s, string name, float x, float y)
        {
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (!string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (int[] q in r.Rects)
                    if (x >= q[0] && x < q[2] && y >= q[1] && y < q[3])
                        return true;
            }
            return false;
        }

        static void Attack(PlaySession s, Fighter target, List<ActionDef> moves)
        {
            s.Combat.SelectTarget(target);
            if (s.Combat.Hero.Queue.Count > 0)
                return;
            foreach (ActionDef a in moves)
                if (s.Combat.HeroUseMove(a))
                    return;
        }

        static float Distance(PlaySession s, Fighter f)
        {
            float dx = f.Mover.X - s.Hero.X, dy = f.Mover.Y - s.Hero.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        // The playtest save (slot 82: dhex2 before the chase, the hero with the messenger sword mess4), when this
        // checkout has it in build/saves/user-dhex2-82 (gitignored). The hero chases him at normal speed, fights him
        // at the pentagram, and keeps hitting and running after him when he flees.
        [GameDataFact]
        public void SkornEscapesThroughTheExitAtNormalSpeed()
        {
            string dir = UserSave("user-dhex2-82");
            if (dir == null)
                return;
            ScriptWorld scripts;
            PlaySession s = Load(dir, out scripts);
            PersonControlTests.Settle(s, scripts);
            PersonControlTests.Play(s, scripts, 5);
            Fighter skorn = s.Combat.Find("SKORN");
            Fighter hero = s.Combat.Hero;
            Assert.NotNull(skorn);
            Assert.Equal(1.0f, s.Hero.Params.SpeedMultiplier);
            s.Invulnerable = true;
            if (!hero.Drawn)
                s.Combat.HeroToggleDraw();
            // the chase to the pentagram: any carried weapon's first move (it hardly hurts him) and the hero kept
            // at his heels, until AttackDemo2 turns him on the hero
            List<ActionDef> anyMoves = new List<ActionDef>();
            List<ActionDef> messenger = new List<ActionDef>();
            foreach (ActionDef a in s.Items.Actions.All)
            {
                if (HudItems.KindOf(a) != HudActionKind.Move || s.Combat.Moves.Find(a.Id) == null)
                    continue;
                anyMoves.Add(a);
                if (string.Equals(a.Item, "mess4", StringComparison.OrdinalIgnoreCase))
                    messenger.Add(a);
            }
            Assert.NotEmpty(messenger);
            s.Teleport(skorn.Mover.X - 150, skorn.Mover.Y, 0);
            for (int i = 0; i < 60 * 60 && skorn.Ai != FighterAi.Attack; i++)
            {
                Attack(s, skorn, anyMoves);
                if (i % 30 == 0 && Distance(s, skorn) > 250)
                    s.Teleport(skorn.Mover.X - 150, skorn.Mover.Y, 0);
                if (scripts.Engine.Busy() && i % 20 == 5)
                    scripts.Skip();
                PersonControlTests.Play(s, scripts, 1);
            }
            Assert.True(s.World.Flags.Has("gt_CHASING_SKORN"));
            Assert.Equal(FighterAi.Attack, skorn.Ai);
            // worn down to just above hp_SKORN_HEX; the next messenger blow sets off the ambush
            s.Combat.Damage(skorn, skorn.Hp - 2010, hero);
            double ambush = -1, nearExit = -1;
            int hitsInFlight = 0, logFrom = s.Combat.Log.Count;
            bool foughtBack = false;
            for (int t = 0; t < 60 * 60 && !s.World.Flags.Has("gt_PURSUE_SKORN_TO_UPPERWELL") && skorn.Alive(); t++)
            {
                if (ambush < 0 && s.World.Flags.Has("gt_P_V_SEEKERS"))
                    ambush = t / 60.0;
                float d = Distance(s, skorn);
                if (d < 350)
                    Attack(s, skorn, messenger);
                else if (ambush >= 0 && t % 6 == 0 && hero.Current == null)
                    s.GroundClick.Set(s, skorn.Mover.X, skorn.Mover.Y, true);   // run after him
                if (scripts.Engine.Busy() && t % 20 == 5)
                    scripts.Skip();
                PersonControlTests.Play(s, scripts, 1);
                if (ambush >= 0 && skorn.Actor != null && skorn.Actor.WalkOwnsMover() && (skorn.Hostile || skorn.Ai == FighterAi.Attack))
                    foughtBack = true;
                if (nearExit < 0 && InArea(s, "NEAR_EXIT", skorn.Mover.X, skorn.Mover.Y))
                    nearExit = t / 60.0;
            }
            for (int i = logFrom; i < s.Combat.Log.Count; i++)
                if (s.Combat.Log[i].StartsWith("P ", StringComparison.Ordinal) && s.Combat.Log[i].Contains(" hits SKORN"))
                    hitsInFlight++;
            output.WriteLine("ambush at " + ambush.ToString("F1") + " s, NEAR_EXIT at " + nearExit.ToString("F1") + " s, " +
                hitsInFlight + " hits from the ambush blow on, hp " + skorn.Hp);
            Assert.True(ambush >= 0, "AmbushAtPentagram did not run");
            Assert.False(foughtBack, "struck on his MoveC walk, he turned to fight");
            Assert.True(skorn.Alive(), "the hero killed Skorn before he got away");
            Assert.True(nearExit > ambush, "Skorn never reached NEAR_EXIT");
            Assert.True(s.World.Flags.Has("gt_PURSUE_SKORN_TO_UPPERWELL"));
            Assert.True(skorn.Hp < 2000);
        }
    }
}

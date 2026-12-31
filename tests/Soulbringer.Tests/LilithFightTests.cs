// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // lilith.s MeetLilithAgain: the Ice Queen (cinfo Erev_Lilith: no held item "#", macro M_MESS4 = moves 572/573 of
    // mess4, mess4 as her first carried item, ability 319 Storms Offensive 250..2500 reuse 35) is given AttackDemo2
    // after DelayControl LILITH 3 2. Playtest (save79, before the fix): she cast one Storms and otherwise stood still,
    // because the rebuild only armed a person from cinfo's held item. In the original the macro row takes its item
    // from the backpack into her hand (host +0x114, game 0x532150), so she fights with the messenger sword, and casts
    // Storms whenever its reuse delay (35 ai-clock units = 35 / 1.5 s) has passed and the hero is 250..2500 away.
    public class LilithFightTests
    {
        readonly ITestOutputHelper output;

        public LilithFightTests(ITestOutputHelper output)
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

        // The hero walks into NEAR_LILITH; MeetLilithAgain runs (skipped through) to gt_P_V_LILITH_AGAIN.
        static void StartFight(PlaySession s, ScriptWorld scripts)
        {
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            bool placed = false;
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (string.Equals(r.Name, "NEAR_LILITH", StringComparison.OrdinalIgnoreCase))
                {
                    s.Teleport((r.Rects[0][0] + r.Rects[0][2]) * 0.5f, (r.Rects[0][1] + r.Rects[0][3]) * 0.5f, 0);
                    placed = true;
                }
            }
            Assert.True(placed, "no area NEAR_LILITH");
            for (int i = 0; i < 6000 && !s.World.Flags.Has("gt_P_V_LILITH_AGAIN"); i++)
            {
                if (scripts.Engine.Busy() && i % 20 == 5)
                    scripts.Skip();
                PersonControlTests.Play(s, scripts, 1);
            }
            Assert.True(s.World.Flags.Has("gt_P_V_LILITH_AGAIN"), "MeetLilithAgain did not run");
            for (int i = 0; i < 600 && scripts.Engine.Busy(); i++)
            {
                scripts.Skip();
                PersonControlTests.Play(s, scripts, 1);
            }
        }

        // MeetLilithAgain played out: DrawSword gives her nothing to hold; PlayChopCapture plays the first strike of the
        // COMB1 stance (her type's, FEMALE AHL6) with empty hands, once, while she says li0011 (the script does not wait for
        // it). Then the fight. Seen in the original on 2026-12-30.
        [GameDataFact]
        public void SheStrikesOnceWithEmptyHandsBeforeTheFight()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("lilith", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Invulnerable = true;
            foreach (AreaRecord r in s.Objects.Areas)
            {
                if (string.Equals(r.Name, "NEAR_LILITH", StringComparison.OrdinalIgnoreCase))
                    s.Teleport((r.Rects[0][0] + r.Rects[0][2]) * 0.5f, (r.Rects[0][1] + r.Rects[0][3]) * 0.5f, 0);
            }
            Fighter lilith = s.Combat.Find("LILITH");
            ScriptActor her = ScriptWorld.ActorOf(lilith);
            var clips = new System.Collections.Generic.List<Soulbringer.Animation.ClipRef>();
            bool said = false;
            for (int i = 0; i < 60 * 120 && !s.World.Flags.Has("gt_P_V_LILITH_AGAIN"); i++)
            {
                PersonControlTests.Play(s, scripts, 1);
                if (her.Task == ScriptTask.Capture)
                {
                    if (clips.Count == 0 || clips[clips.Count - 1] != her.Capture)
                        clips.Add(her.Capture);
                    Assert.Null(lilith.Weapon);
                }
                said |= clips.Count == 2 && scripts.Dialogue.Speaking && scripts.Dialogue.LineId == "li0011";
            }
            Assert.True(s.World.Flags.Has("gt_P_V_LILITH_AGAIN"));
            Assert.Equal("AHL6", new Soulbringer.Animation.MotionLibrary(s.Files, "female").FirstStrike("comb1"));
            Assert.Equal(3, clips.Count);   // into the stance, the strike, back
            Assert.True(said);
            Assert.Equal("norm", lilith.Anim.Stance);
            for (int i = 0; i < 60 * 30 && lilith.Current == null; i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.NotNull(lilith.Current);
            Assert.Equal("mess4", lilith.Weapon.Def.Name.ToLowerInvariant());
        }

        // From the fight start, 40 s with the hero held `distance` from where she stood: she casts Storms at once (the
        // hero is inside 250..2500), takes the messenger sword in hand and swings it at the hero within a few
        // seconds, walking up first when the hero is far, and casts Storms again once its reuse delay has passed.
        void Fight(PlaySession s, ScriptWorld scripts, float distance)
        {
            StartFight(s, scripts);
            Fighter lilith = s.Combat.Find("LILITH");
            Assert.NotNull(lilith);
            Assert.True(lilith.Alive());
            Assert.Null(lilith.Profile.HeldItem);
            Assert.Contains(lilith.Carried, it => string.Equals(it.Def.Name, "mess4", StringComparison.OrdinalIgnoreCase));
            float hx = lilith.Mover.X - distance, hy = lilith.Mover.Y;
            const int ticksPerSecond = 60;
            double firstSpell = -1, secondSpell = -1, firstSwing = -1;
            float nearest = float.MaxValue;
            int swings = 0, logFrom = s.Combat.Log.Count;
            object lastSwing = null, lastCast = null;
            for (int i = 0; i < 40 * ticksPerSecond; i++)
            {
                if (Math.Abs(s.Hero.X - hx) > 5 || Math.Abs(s.Hero.Y - hy) > 5)
                    s.Teleport(hx, hy, 0);
                PersonControlTests.Play(s, scripts, 1);
                double t = i / (double)ticksPerSecond;
                if (lilith.Casting != null && lilith.Casting != lastCast)
                {
                    Assert.Equal(319, lilith.Casting.Action.Id);
                    if (firstSpell < 0) firstSpell = t;
                    else if (secondSpell < 0) secondSpell = t;
                }
                lastCast = lilith.Casting;
                if (lilith.Current != null && lilith.Current != lastSwing)
                {
                    Assert.True(lilith.Current.Id == 572 || lilith.Current.Id == 573, "move " + lilith.Current.Id);
                    Assert.Same(s.Combat.Hero, lilith.Target);
                    swings++;
                    if (firstSwing < 0) firstSwing = t;
                }
                lastSwing = lilith.Current;
                float dx = lilith.Mover.X - s.Hero.X, dy = lilith.Mover.Y - s.Hero.Y;
                nearest = Math.Min(nearest, (float)Math.Sqrt(dx * dx + dy * dy));
            }
            int hits = 0;
            for (int i = logFrom; i < s.Combat.Log.Count; i++)
                if (s.Combat.Log[i].StartsWith("LILITH 57", StringComparison.Ordinal) && s.Combat.Log[i].Contains(" hits P"))
                    hits++;
            output.WriteLine("distance " + distance + ": spells at " + firstSpell.ToString("F1") + " / " + secondSpell.ToString("F1") +
                " s, first swing " + firstSwing.ToString("F1") + " s, " + swings + " swings, " + hits + " hits, nearest " + (int)nearest);
            Assert.True(firstSpell >= 0 && firstSpell < 2, "no Storms at the fight start");
            Assert.True(firstSwing >= 0 && firstSwing < 10, "she never swung the messenger sword");
            Assert.True(swings >= 10, "only " + swings + " swings in 40 s");
            Assert.True(hits > 0, "no swing reached the hero");
            Assert.NotNull(lilith.Weapon);
            Assert.Equal("mess4", lilith.Weapon.Def.Name);
            Assert.True(lilith.Drawn);
            // reuse 35 ai-clock units (1.5 x real time): about 23 s, plus the cast and the swing it waited for
            Assert.True(secondSpell > firstSpell + 35 / PlaySession.GameTimeScale - 0.5 && secondSpell < firstSpell + 30,
                "second Storms at " + secondSpell.ToString("F1") + " s");
            Assert.True(nearest < 600, "she never came up to the hero");
        }

        [GameDataTheory]
        [InlineData(300f)]
        [InlineData(1500f)]
        public void LilithFightsAfterANewEntry(float distance)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("lilith", out scripts);
            Fight(s, scripts, distance);
        }

        // The playtest save (slot 79, in lilith before the fight, the switch puzzle partly done), when this checkout
        // has it in build/saves/user-lilith-79 (gitignored).
        [GameDataTheory]
        [InlineData(300f)]
        [InlineData(1500f)]
        public void LilithFightsFromThePlaytestSave(float distance)
        {
            string dir = UserSave("user-lilith-79");
            if (dir == null)
                return;
            ScriptWorld scripts;
            PlaySession s = Load(dir, out scripts);
            Fight(s, scripts, distance);
        }

        // Her two messenger swords, as the original gives them: lilith.s SETUP `ResetStats LILITH` clears the npc
        // info's kit-given flag (+0x14), PlaceC spawns her with the cinfo kit (obj_spawn_npc_from_info 0x613ff0): the
        // first list's mess4 (count exact for the first list; cinfo +0x70 = 0 scales its condition, but mess4 has
        // none); then `AwardOb LILITH mess4 "stolen-sword"` adds a second (game_obj_checked_template_action
        // 0x53b3dc). Her macro takes the first from the backpack (0x53534c), and her death drops everything she
        // carries (inv_drop_all_items_at_person 0x469684): two messenger swords on the ground, as in the original.
        [GameDataFact]
        public void LilithCarriesTheKitSwordAndTheStolenSword()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("lilith", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter lilith = s.Combat.Find("LILITH");
            Assert.NotNull(lilith);
            System.Collections.Generic.List<Soulbringer.Items.Item> swords = new System.Collections.Generic.List<Soulbringer.Items.Item>();
            foreach (Soulbringer.Items.Item it in lilith.Carried)
                if (string.Equals(it.Def.Name, "mess4", StringComparison.OrdinalIgnoreCase)) swords.Add(it);
            Assert.Equal(2, swords.Count);
            Assert.Equal("stolen-sword", swords[1].Label);
        }

        // Her death drops the sword once: it is in her hand and still listed in her backpack.
        [GameDataFact]
        public void LilithDropsTheSwordOnce()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("lilith", out scripts);
            StartFight(s, scripts);
            Fighter lilith = s.Combat.Find("LILITH");
            for (int i = 0; i < 20 * 60 && !lilith.Drawn; i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.True(lilith.Drawn);
            int carried = 0;
            foreach (Soulbringer.Items.Item it in lilith.Carried)
                if (string.Equals(it.Def.Name, "mess4", StringComparison.OrdinalIgnoreCase)) carried++;
            int before = s.World.MapItems.Count;
            s.Combat.Damage(lilith, lilith.Hp, s.Combat.Hero);
            Assert.False(lilith.Alive());
            int dropped = 0;
            for (int i = before; i < s.World.MapItems.Count; i++)
                if (string.Equals(s.World.MapItems[i].Def.Name, "mess4", StringComparison.OrdinalIgnoreCase)) dropped++;
            Assert.Equal(carried, dropped);
        }
    }
}

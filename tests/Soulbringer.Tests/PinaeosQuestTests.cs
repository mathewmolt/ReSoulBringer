// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Pinaeos's archaeological site, quest ql302 (thard.s TalkToPinaeos, SETUP; well.s TalkToCerebella), headless:
    // Business gives ql302 (gt_PIN_BUSINESS 1); meeting Cerebella at Jaard's Well (the site, thard TD_SECRET -> well)
    // sets ce_CEREBELLA; the next entry to Thardolin moves the business on to 2 (thard.s:58); the new "Ghost of the
    // Empress" line completes ql302 for xp_PINAEOS_WORK and 500 gold and opens his next business (ql303, the bomb).
    public class PinaeosQuestTests
    {
        // Ticks with the dialogue clock running; an open menu is answered with the next tag of `picks` (0 = leave).
        // With picks, stops once no vignette runs.
        static void Play(PlaySession s, ScriptWorld scripts, int maxTicks, Queue<int> picks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                if (picks != null && i > 2 && !scripts.Engine.Busy())
                    break;
                if (scripts.Dialogue.Choosing)
                {
                    List<int> tags = scripts.Dialogue.Choices.ConvertAll(c => c.Tag);
                    int want = picks != null && picks.Count > 0 ? picks.Dequeue() : 0;
                    Assert.True(tags.IndexOf(want) >= 0, "choice " + want + " offered (" + string.Join(",", tags) + ")");
                    scripts.Dialogue.Pick(tags.IndexOf(want));
                }
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
        }

        static void Enter(PlaySession s, ScriptWorld scripts, string level)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
            scripts.EnterLevel();
            Play(s, scripts, 300, null);
        }

        static void Talk(PlaySession s, ScriptWorld scripts, string person, params int[] picks)
        {
            Assert.NotNull(s.Combat.Find(person));
            scripts.Engine.Messages.Post("i" + person);
            Play(s, scripts, 100000, new Queue<int>(picks));
        }

        static int Gold(PlaySession s)
        {
            int g = 0;
            foreach (Item it in s.World.Player.Backpack)
                if (it != null && it.Def.Name == Inventory.GoldName) g += it.Quantity;
            return g + s.World.Player.Gold;
        }

        [GameDataFact]
        public void ArchaeologicalSiteQuestCompletesAfterMeetingCerebella()
        {
            // a new game (setup.s: the xp table), then Thardolin
            ScriptWorld scripts;
            PlaySession s = QuestTests.NewGameEriv(out scripts);
            scripts.Dialogue = new DialogueSystem();
            Enter(s, scripts, "thard");

            // 1. Pinaeos: Business (9) -> pi0009, ql302.
            Talk(s, scripts, "PINAEOS", 9, 0);
            Assert.True(s.World.Flags.Has("ce_PINAEOS"));
            Assert.Equal(1, s.World.Flags.Get("gt_PIN_BUSINESS"));
            Assert.NotNull(s.World.Quests.Find("ql302"));
            Assert.Equal(1, s.World.Quests.Find("ql302").Active);

            // Asking again before the site changes nothing (IF !gt_PIN_BUSINESS=1), and the Ghost line is not offered.
            Talk(s, scripts, "PINAEOS", 9, 0);
            Assert.Equal(1, s.World.Flags.Get("gt_PIN_BUSINESS"));
            Assert.Equal(1, s.World.Quests.Find("ql302").Active);

            // Thardolin again without the site: still 1.
            Enter(s, scripts, "well");
            Enter(s, scripts, "thard");
            Assert.Equal(1, s.World.Flags.Get("gt_PIN_BUSINESS"));

            // 2. Jaard's Well: Cerebella (her guards aside) -> ce_CEREBELLA.
            Enter(s, scripts, "well");
            Talk(s, scripts, "CEREBELLA", 0);
            Assert.True(s.World.Flags.Has("ce_CEREBELLA"));

            // 3. Back in Thardolin: SETUP moves the business on.
            Enter(s, scripts, "thard");
            Assert.Equal(2, s.World.Flags.Get("gt_PIN_BUSINESS"));

            // 4. Pinaeos: Ghost of the Empress (7) completes ql302: xp_PINAEOS_WORK, 500 gold; then Business (9)
            // gives the bomb and ql303.
            uint xp = s.World.Experience;
            int gold = Gold(s);
            Talk(s, scripts, "PINAEOS", 7, 9);
            Assert.Equal(0, s.World.Quests.Find("ql302").Active);
            Assert.Equal(2000, s.World.Flags.Get("xp_PINAEOS_WORK"));   // xp.s
            Assert.Equal(xp + 2000u, s.World.Experience);
            Assert.Equal(gold + 500, Gold(s));
            Assert.Equal(4, s.World.Flags.Get("gt_PIN_BUSINESS"));
            Assert.True(s.World.Player.Has("bomb"));
            Assert.Equal(1, s.World.Quests.Find("ql303").Active);
        }
    }
}

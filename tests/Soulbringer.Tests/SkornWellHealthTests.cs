// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-044 (docs/new-features.md): Skorn waits in the well with his full health.
    public class SkornWellHealthTests
    {
        PlaySession s;
        ScriptWorld w;

        // Skorn comes down with 700 health; the hero follows.
        Fighter Enter(bool off)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s = PlaySession.Start(fs, LevelLoader.Load(fs, "wsoul1"), LevelObjects.Load(fs, "wsoul1", null));
            s.OriginalSkornWellHealth = off;
            w = new ScriptWorld(s);
            w.Dialogue = new DialogueSystem();
            w.Engine.Flags.Set("gt_PURSUE_SKORN_TO_UPPERWELL", 1);
            w.EnterLevel();
            s.Combat.Find("SKORN").Hp = 700;
            w.Engine.Flags.Set("gt_PURSUE_SKORN_TO_WSOUL", 1);
            s.RequestLevel("wsoul", null);
            s.EnterPendingLevel(fs);
            for (int i = 0; i < 60; i++) s.Tick(new MoveInput(), new CameraInput());
            Assert.True(w.Engine.Flags.Has("gt_PLACED_WSOUL"));
            return s.Combat.Find("SKORN");
        }

        [GameDataFact]
        public void HeHasHisFullHealthAgain()
        {
            Fighter skorn = Enter(false);
            Assert.Equal(3750, skorn.HpMax);
            Assert.Equal(skorn.HpMax, skorn.Hp);
        }

        [GameDataFact]
        public void HeIsHealedOnlyOnce()
        {
            Fighter skorn = Enter(false);
            skorn.Hp = 500;
            w.EnterLevel();   // the hero goes up and comes down again
            for (int i = 0; i < 60; i++) s.Tick(new MoveInput(), new CameraInput());
            Assert.Equal(500, s.Combat.Find("SKORN").Hp);
        }

        [GameDataFact]
        public void WithTheSwitchOffHeKeepsWhatHeFledWith()
        {
            Assert.Equal(700, Enter(true).Hp);
        }
    }
}

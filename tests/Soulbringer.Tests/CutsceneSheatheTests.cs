// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // A cutscene's letterbox (Widescreen TRUE) leaves the hero's drawn weapon in the hand, as the original does;
    // only the scripts' UnDrawSword / UnDrawSwordRemember put it away.
    public class CutsceneSheatheTests
    {
        static void Run(ScriptWorld scripts, params string[] words)
        {
            scripts.Engine.Commands.Find(words[0], words.Length).Handler(words);
        }

        static PlaySession DrawnHero(out ScriptWorld scripts)
        {
            Soulbringer.Formats.IO.GameFileSystem fs = Soulbringer.Formats.IO.GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, Soulbringer.World.LevelLoader.Load(fs, "eriv"),
                Soulbringer.Formats.Level.LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);   // no level scripts: only the command under test runs
            s.Combat.Hero.Weapon = Item.Create(s.Items.Find("knife"), "t", 1);
            s.World.Player.Equip[9] = s.Combat.Hero.Weapon;
            s.Combat.HeroToggleDraw();
            for (int i = 0; i < 60 * 10 && (s.Combat.Hero.Busy() || !s.Combat.Hero.Drawn); i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.True(s.Combat.Hero.Drawn);
            return s;
        }

        static void Ticks(PlaySession s, int n)
        {
            for (int i = 0; i < n; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
        }

        [GameDataFact]
        public void LetterboxLeavesTheWeaponDrawn()
        {
            ScriptWorld scripts;
            PlaySession s = DrawnHero(out scripts);
            Run(scripts, "Widescreen", "TRUE");
            Assert.True(scripts.Widescreen);
            Ticks(s, 60 * 5);
            Run(scripts, "Widescreen", "FALSE");
            Ticks(s, 60);
            Assert.True(s.Combat.Hero.Drawn);
            Assert.True(s.Combat.Hero.WeaponVisible);
        }

        [GameDataFact]
        public void SkippedCutsceneLeavesTheWeaponDrawn()
        {
            ScriptWorld scripts;
            PlaySession s = DrawnHero(out scripts);
            scripts.Engine.Skipping = true;
            Run(scripts, "Widescreen", "TRUE");
            scripts.Engine.Skipping = false;
            Assert.True(s.Combat.Hero.Drawn);
            Assert.True(s.Combat.Hero.WeaponVisible);
        }

        [GameDataFact]
        public void LetterboxEndsTheQueuedMovesAndTheCombo()
        {
            ScriptWorld scripts;
            PlaySession s = DrawnHero(out scripts);
            int move = s.Combat.Moves.ForWeapon("knife", 999)[0].Id;
            Assert.True(s.Combat.HeroCombo(new List<int> { move, move, move }, 0));
            Run(scripts, "Widescreen", "TRUE");
            Assert.Empty(s.Combat.Hero.Queue);
            Assert.False(s.Combat.HeroComboOn);
            Ticks(s, 60 * 5);
            Assert.Null(s.Combat.Hero.Current);
            Assert.True(s.Combat.Hero.Drawn);
        }

        // Scripts that want the weapon away say so, and give it back (moon.s, diamond.s, ash.s).
        [GameDataFact]
        public void ScriptsOwnSheathingStillWorksUnderTheLetterbox()
        {
            ScriptWorld scripts;
            PlaySession s = DrawnHero(out scripts);
            Run(scripts, "Widescreen", "TRUE");
            Run(scripts, "UnDrawSwordRemember");
            Ticks(s, 60 * 5);
            Assert.False(s.Combat.Hero.Drawn);
            Run(scripts, "DrawSwordRemember");
            Ticks(s, 60 * 5);
            Assert.True(s.Combat.Hero.Drawn);
        }
    }
}

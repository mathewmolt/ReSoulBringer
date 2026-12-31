// SPDX-License-Identifier: GPL-3.0-or-later
using System;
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
    // The death of a character of destiny (cinfo +0x28) ends the game: ui_destiny_character_killed (0x45fb54).
    public class EssentialDeathTests
    {
        PlaySession s;
        ScriptWorld w;

        // The Thardolin palace with the Empress, two guards and nobody's quest done.
        void Palace()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s = PlaySession.Start(fs, LevelLoader.Load(fs, "tpalace"), LevelObjects.Load(fs, "tpalace", null));
            w = new ScriptWorld(s);
            w.Dialogue = new DialogueSystem();
            w.EnterLevel();
            Run(30);
        }

        void Run(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                s.World.Hp = s.World.HpMax;
                s.Tick(new MoveInput(), new CameraInput());
            }
        }

        [GameDataFact]
        public void TheEmpressDyingByAnotherHandEndsTheGame()
        {
            Palace();
            Fighter empress = s.Combat.Find("CEREBELLA"), guard = s.Combat.Find("THARD_GUARD_5");
            s.Combat.Damage(empress, empress.Hp, guard);
            Assert.Equal(1, w.DeathScreen);
            Assert.True(w.Widescreen);
            Assert.True(w.InputLocked());
            Assert.Equal("GAME OVER", w.Epilogue.Banner);
            Assert.True(w.Drops.Shown);
            Run(2);
            string text = s.Messages.Current().Text;
            Assert.StartsWith("The character ", text);
            Assert.EndsWith(" died. She was essential to your quest.", text.TrimEnd());
            Assert.True(Math.Abs(s.Camera.Target.X - empress.Mover.X) + Math.Abs(s.Camera.Target.Y - empress.Mover.Y) < 100);
            Assert.Equal(SaveBlock.GameIsOver, SaveBlock.Reason(s));
        }

        [GameDataFact]
        public void TheScreenTurnsRedAndStays()
        {
            Palace();
            Fighter empress = s.Combat.Find("CEREBELLA");
            s.Combat.Damage(empress, empress.Hp, s.Combat.Hero);
            Run(60 * 20);
            Assert.True(Array.TrueForAll(w.Drops.Level, x => x == 1));
            Assert.Equal(1, w.DeathScreen);
            Assert.Equal("GAME OVER", w.Epilogue.Banner);
            Assert.False(w.GameOver || w.GameOverDue());                 // no way to the title but the player's own
            Assert.EndsWith("essential to your quest.", s.Messages.Current().Text.TrimEnd());    // none that asks for a click
            Assert.True(QuickSave.Allowed(s, null));                     // F9
            w.ResetForWorld();
            Assert.Null(w.Epilogue.Banner);
            Assert.False(w.Drops.Shown);
        }

        [GameDataFact]
        public void TheHeroDyingTintsThePictureAndNothingElse()
        {
            Palace();
            s.Combat.Damage(s.Combat.Hero, s.Combat.Hero.Hp, null);
            Assert.True(w.Drops.Shown);
            Assert.Equal("You have died.", s.Messages.Current().Text);
            for (int i = 0; i < 60 * 10; i++) s.Tick(new MoveInput(), new CameraInput());
            Assert.True(Array.TrueForAll(w.Drops.Level, x => x == 1));   // red, and it stays
            Assert.False(w.GameOver || w.GameOverDue() || w.Widescreen);
            Assert.Equal(0, w.DeathScreen);
            Assert.Null(w.Epilogue.Banner);
            w.ResetForWorld();                                           // a save is loaded
            Assert.False(w.Drops.Shown);
        }

        [GameDataFact]
        public void NoRedWithTheBloodOff()
        {
            Palace();
            s.Combat.Blood = CombatSystem.BloodOff;
            s.Combat.Damage(s.Combat.Hero, s.Combat.Hero.Hp, null);
            Assert.False(w.Drops.Shown);
        }

        [GameDataFact]
        public void ScriptsStopAndALoadedGameStartsClean()
        {
            Palace();
            w.Engine.RunBlock(ScriptFile.Parse("VIG Slow FALSE\rWait 100000\rEND\r", "test.s").Blocks[0]);
            Run(1);
            Assert.True(w.Engine.Busy());
            Fighter empress = s.Combat.Find("CEREBELLA");
            s.Combat.Damage(empress, empress.Hp, null);
            Run(3);
            Assert.False(w.Engine.Busy());
            int started = w.Engine.Vignettes;
            Run(120);                                    // DAMAGED-CEREBELLA would start her scene every half second
            Assert.Equal(started, w.Engine.Vignettes);
            w.ResetForWorld();
            Assert.Equal(0, w.DeathScreen);
            Assert.False(w.Widescreen || w.Engine.Aborted || w.Engine.Paused || w.InputLocked());
            Assert.Equal(0, s.Camera.Shake.RollGoal);
        }

        [GameDataFact]
        public void OthersAndPeopleTheStoryReleasedDieAsBefore()
        {
            Palace();
            Fighter guard = s.Combat.Find("THARD_GUARD_5"), empress = s.Combat.Find("CEREBELLA");
            s.Combat.Damage(guard, guard.Hp, s.Combat.Hero);
            Assert.False(guard.Alive());
            Assert.Equal(0, w.DeathScreen);
            s.Combat.FindProfile("Tcitizen_Cerebella").Ints[2] = 0;   // ChangeProfileToNotDestiny
            s.Combat.Damage(empress, empress.Hp, guard);
            Assert.False(empress.Alive());
            Assert.Equal(0, w.DeathScreen);
        }
    }
}

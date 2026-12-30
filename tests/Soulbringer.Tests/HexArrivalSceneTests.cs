// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // OB-030: a scene that starts right after a hex-stone arrival shows the hero (wsoul1.s SkornTauntsPlayer).
    public class HexArrivalSceneTests
    {
        static void Ticks(PlaySession s, int n)
        {
            for (int i = 0; i < n; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
        }

        static PlaySession HiddenHero(bool hexStone, out ScriptWorld scripts)
        {
            Soulbringer.Formats.IO.GameFileSystem fs = Soulbringer.Formats.IO.GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, Soulbringer.World.LevelLoader.Load(fs, "eriv"),
                Soulbringer.Formats.Level.LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);   // no level scripts yet
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            scripts.Engine.ExecuteNow("FX_Invisible P");
            Ticks(s, 90);
            Assert.True(scripts.HeroInvisible);
            if (hexStone)
                scripts.Engine.Flags.Add("gg_PLAYER_INVIS", 1);
            return s;
        }

        // Skorn's scene in the Palace of Souls starts on arrival.
        static ScriptWorld ArriveAtSkorn(bool original)
        {
            ScriptWorld scripts;
            PlaySession s = HiddenHero(true, out scripts);
            s.OriginalHexArrivalHidden = original;
            scripts.Engine.Flags.Add("gt_PURSUE_SKORN_TO_UPPERWELL", 1);
            s.RequestLevel("wsoul1", "RW_HEXSTONE");
            s.EnterPendingLevel(Soulbringer.Formats.IO.GameFileSystem.FromEnvironment());
            for (int i = 0; i < 60 && !scripts.Widescreen; i++)
                Ticks(s, 1);
            Assert.True(scripts.Widescreen);
            Ticks(s, 60);
            Assert.True(scripts.Widescreen);   // the scene is still on
            return scripts;
        }

        [GameDataFact]
        public void SkornsSceneShowsTheHero()
        {
            ScriptWorld scripts = ArriveAtSkorn(false);
            Assert.False(scripts.HeroInvisible);
            Assert.False(scripts.Engine.Flags.Has("gg_PLAYER_INVIS"));
            Assert.False(scripts.Engine.Flags.Has("gg_READY_FOR_VIS"));
        }

        [GameDataFact]
        public void OffSwitchKeepsTheOriginalsHiddenHero()
        {
            Assert.True(ArriveAtSkorn(true).HeroInvisible);
        }

        // Scripts that hide the hero for a scene of their own set no hex-stone flag (stemple.s, stemptop.s, barrowin.s).
        [GameDataFact]
        public void HeroHiddenByTheSceneItselfStaysHidden()
        {
            ScriptWorld scripts;
            PlaySession s = HiddenHero(false, out scripts);
            scripts.Engine.ExecuteNow("Widescreen TRUE");
            Ticks(s, 90);
            Assert.True(scripts.HeroInvisible);
        }
    }
}

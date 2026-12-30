// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/map.md B4: clicking the Madrigal (faith) hex stone runs hexstns.s ClickFaithHex /
    // ReachedFaithHex: before the festival (no mj_BEEN_TO_HEX) the hero points and shrugs; after it the stone is
    // attuned and the hero is sent to the hex room (t_NX_HEXSTONE).
    public class HexStoneClickTests
    {
        static PlaySession Faith(bool afterFestival, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
            scripts = new ScriptWorld(s);
            scripts.EnterLevel();
            scripts.Engine.LoadFile("hexstns.s");   // loaded by eriv's SETUP (setup.s InitialSetup) in a real game
            scripts.Engine.RunBlock(scripts.Engine.FindVig("InitHexStones"));
            if (afterFestival)
                s.World.Flags.Set("mj_BEEN_TO_HEX", 1);
            for (int i = 0; i < 100; i++)
            {
                if (scripts.Engine.Busy())
                    scripts.Skip();
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
            PointRecord p = s.FindPoint("pP_FAITH_HEX");
            s.Teleport(p.X + p.W / 2 + 150, p.Y + p.H / 2, p.Angle);   // next to the stone, as after the click's walk-to
            return s;
        }

        // The clip names the hero plays over `ticks` ticks after the stone's click command.
        static List<string> ClickStone(PlaySession s, int ticks)
        {
            List<string> clips = new List<string>();
            Interactor.RunCommand(s, "i_FAITH_HEXSTONE");
            for (int i = 0; i < ticks && s.PendingLevel == null; i++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                string n = s.HeroAnim.Player.Current != null ? s.HeroAnim.Player.Current.Name : null;
                if (n != null && (clips.Count == 0 || clips[clips.Count - 1] != n))
                    clips.Add(n);
            }
            return clips;
        }

        [GameDataFact]
        public void FxCommandsUseOriginalRampsSoundsAndDust()
        {
            ScriptWorld scripts;
            PlaySession play = Faith(false, out scripts);
            scripts.Engine.ExecuteNow("FX_Invisible P");
            Assert.False(scripts.HeroInvisible);
            Assert.Contains(play.Sounds, r => r.Index == 0x2d6);
            scripts.Tick(0.63f, 0);
            Assert.False(scripts.HeroInvisible);
            Assert.InRange(scripts.HexVanish.ShadeOffset, -66, -64);
            scripts.Tick(0.64f, 0);
            Assert.True(scripts.HeroInvisible);
            Assert.Equal(50, scripts.HexDust.Particles.Count);
            scripts.Engine.ExecuteNow("FX_Visible P");
            Assert.False(scripts.HeroInvisible);
            Assert.Equal(-127, scripts.HexVanish.ShadeOffset);
            Assert.Contains(play.Sounds, r => r.Index == 0x2e3);
            scripts.Tick(1.27f, 0);
            Assert.False(scripts.HeroInvisible);
            Assert.Equal(0, scripts.HexVanish.ShadeOffset);
        }

        [GameDataFact]
        public void StoneIsUsableAndItsWalkOnTeleportDisabled()
        {
            ScriptWorld scripts;
            PlaySession s = Faith(false, out scripts);
            bool usable = false;
            foreach (WorldThingMesh m in s.UsableObjects)
                usable |= m.Command == "i_FAITH_HEXSTONE";
            Assert.True(usable);
            PointRecord r = PointRecord.Find(s.Objects.Tele, "FS_HEXSTONE");
            Assert.Equal("txNX_HEXSTONE", r.Message);   // faith.s TempSetup: DisableTeleport FS_HEXSTONE
            Assert.False(TelePoints.IsTrigger(r));
        }

        [GameDataFact]
        public void BeforeTheFestivalTheHeroShrugs()
        {
            ScriptWorld scripts;
            PlaySession s = Faith(false, out scripts);
            List<string> clips = ClickStone(s, 600);
            string all = string.Join(" ", clips);
            // vigmcap.dat: cM_POINT = RS1mn1 (points at the stone), cM_SHRUG1 = MS2De1 (shrugs)
            int point = all.IndexOf("special/rs1mn1", StringComparison.OrdinalIgnoreCase);
            int shrug = all.IndexOf("special/ms2de1", StringComparison.OrdinalIgnoreCase);
            Assert.True(point >= 0 && shrug > point, all);
            Assert.Null(s.PendingLevel);
            Assert.False(s.World.HexStones.IsActive("FAITH"));
            Assert.False(scripts.HeroInvisible);
            Assert.False(scripts.Hero.Busy());
        }

        [GameDataFact]
        public void AfterTheFestivalTheStoneSendsTheHeroToTheHexRoom()
        {
            ScriptWorld scripts;
            PlaySession s = Faith(true, out scripts);
            int mana = s.World.Mana;
            ClickStone(s, 1200);
            Assert.Equal("newhex", s.PendingLevel);
            Assert.Equal("NX_HEXSTONE", s.PendingPoint);
            Assert.True(s.World.HexStones.IsActive("FAITH"));
            Assert.True(scripts.HeroInvisible);
            Assert.True(s.World.Mana >= mana);
        }
    }
}

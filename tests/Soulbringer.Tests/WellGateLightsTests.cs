// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Fx;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-043 (docs/new-features.md): white fire at the four gates of the well, only once Skorn is dead.
    public class WellGateLightsTests
    {
        PlaySession s;
        ScriptWorld w;

        void Enter(bool off)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s = PlaySession.Start(fs, LevelLoader.Load(fs, "wsoul"), LevelObjects.Load(fs, "wsoul", null));
            s.NoWellGateLights = off;
            w = new ScriptWorld(s);
            w.Dialogue = new DialogueSystem();
            w.EnterLevel();
            s.Teleport(6400, 5000, 0);
        }

        void Play(int ticks)
        {
            for (int i = 0; i < ticks; i++)
                s.Tick(new MoveInput(), new CameraInput());
        }

        bool Lit(string gate)
        {
            PointRecord p = s.FindPoint(gate);
            float x = p.X + p.W / 2, y = p.Y + p.H / 2;
            return s.World.GlowFountains.Particles.Any(g => Math.Abs(g.X - x) <= 100 && Math.Abs(g.Y - y) <= 100);
        }

        [GameDataFact]
        public void TheFourGatesAreLitOnceSkornIsDead()
        {
            Enter(false);
            Play(600);
            Assert.Empty(s.World.GlowFountains.Emitters);
            w.Engine.Flags.Set("mj_DEFEAT_SKORN", 1);
            Play(400);
            foreach (string gate in new[] { "WS_A_RW", "WS_B_RW", "WS_C_RW", "WS_D_RW" })
                Assert.True(Lit(gate), gate);
            // and they go on burning, without piling up
            Play(1800);
            Assert.True(Lit("WS_A_RW"));
            Assert.InRange(s.World.GlowFountains.Emitters.Count, 0, 16);
        }

        [GameDataFact]
        public void WithTheSwitchOffNothingIsLit()
        {
            Enter(true);
            w.Engine.Flags.Set("mj_DEFEAT_SKORN", 1);
            Play(600);
            Assert.Empty(s.World.GlowFountains.Emitters);
        }
    }
}

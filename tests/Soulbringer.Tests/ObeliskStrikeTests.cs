// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Atmosphere;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Fx;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // FX_Obelisk (fx_spawn_lightning_strike_at_named_rect 0x525134, docs/mechanics/doves.md E): the bolt's sparks are
    // the cart arcs' ones (size +0x44 = 40, timer +0x48 = 5 ticks, no motion), followed by three pairs of glow
    // emitters from ground + 500 to ground + 1000.
    public class ObeliskStrikeTests
    {
        [Fact]
        public void BoltSparksAreFortyUnitFiveTickArcSparks()
        {
            Assert.Equal(40.0f, LightningStrike.Size);
            Assert.Equal(5.0f, LightningStrike.Life);
            LightningStrike s = LightningStrike.At(1000, 2000, 50, new CrtRandom(7));
            Assert.True(s.Flash);
            Assert.True(s.Flashing);
            Assert.Equal(3050.0f, s.Points[0].Z);
            Assert.Equal(50.0f, s.Points[10].Z);
            Assert.True(s.Sparks.Count >= 50);   // 3000 units / 60, at least one per segment
            LightningStrike.Spark first = s.Sparks[0];
            Soulbringer.Maths.Vec3 at = first.Position;
            s.Update(4);
            Assert.False(s.Done);
            Assert.Equal(at.X, first.Position.X);   // +0x50 is the no-op 0x468f50: the sparks stay
            Assert.Equal(at.Z, first.Position.Z);
            s.Update(1);
            Assert.True(s.Done);

            // the same fill and jitter as the weather bolt (0x566410), only from 3000 instead of 2000
            LightningStrike a = LightningStrike.At(0, 0, 0, new CrtRandom(3));
            LightningStrike b = LightningStrike.WeatherBolt(0, 0, 1000, new CrtRandom(3));
            Assert.Equal(a.Points[5].X, b.Points[5].X);
            Assert.False(b.Flash);
        }

        [GameDataFact]
        public void FxObeliskAddsThreePairsOfGlowEmitters()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "obelisk"), LevelObjects.Load(fs, "obelisk", null));
            ScriptWorld scripts = new ScriptWorld(s);
            s.World.GlowFountains.Clear();
            s.Strikes.Clear();
            scripts.Engine.ExecuteNow("FX_Obelisk pEFFECT");
            Assert.Single(s.Strikes);
            Assert.True(s.Strikes[0].Flash);
            PointRecord p = s.FindPoint("pEFFECT");
            double cx = p.X + p.W * 0.5, cy = p.Y + p.H * 0.5;
            int ground = (int)s.Ground.GroundHeight((int)cx, (int)cy);
            Assert.Equal(6, s.World.GlowFountains.Emitters.Count);
            GlowColour[] colours = { GlowColour.Blue, GlowColour.Blue, GlowColour.Red, GlowColour.Red,
                GlowColour.White, GlowColour.White };
            for (int i = 0; i < 6; i++)
            {
                GlowEmitter e = s.World.GlowFountains.Emitters[i];
                int radius = i % 2 == 0 ? 100 : 30;
                Assert.Equal(colours[i], e.Colour);
                Assert.Equal((int)(cx - radius), (int)e.X);
                Assert.Equal((int)(cy + radius), (int)e.EndY);
                Assert.Equal(ground + 500, (int)e.Height);
                Assert.Equal(ground + 1000, (int)e.EndHeight);
                Assert.Equal(165.0f, e.Remaining);
            }
        }
    }
}

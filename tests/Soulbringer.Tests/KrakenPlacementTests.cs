// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Atmosphere;
using Soulbringer.Combat;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class KrakenPlacementTests
    {
        static Soulbringer.Play.PlaySession Dune(out ScriptWorld scripts)
        {
            var fs = Soulbringer.Formats.IO.GameFileSystem.FromEnvironment();
            var level = Soulbringer.World.LevelLoader.Load(fs, "dune");
            var play = Soulbringer.Play.PlaySession.Start(fs, level, Soulbringer.Formats.Level.LevelObjects.Load(fs, "dune", null));
            scripts = new ScriptWorld(play);
            scripts.Engine.ExecuteNow("PlaceKraken K1 pKRAKEN1");
            return play;
        }

        [GameDataFact]
        public void DunePlacesKrakenAndEightDeadTentacles()
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var p = play.FindPoint("pKRAKEN1");
            Assert.NotNull(p);
            var k = play.Combat.Find("K1");
            Assert.NotNull(k);
            Assert.Equal((ushort)(p.X + (p.W >> 1)), k.Mover.X);
            Assert.Equal(p.Angle, k.Mover.Heading);
            for (int i = 0; i < 8; i++)
            {
                var t = play.Combat.Find("K1" + i);
                Assert.NotNull(t);
                Assert.Equal(0, t.Hp); Assert.Equal(0, t.HpMax);
                Assert.Equal((float)(p.Angle + i * ScriptWorld.KrakenTentacleStep), t.Mover.Heading);
            }
            Assert.True(scripts.Krakens.ContainsKey("K1"));
            Assert.Same(scripts.Krakens["K1"], k.Kraken);
        }

        // c3-03: the body and the tentacles are posed by their own skeletons (KRAKEN 27 points: body + 8 claws; TENTACLE
        // 8 points: 4 segments), not by the male clips.
        [GameDataFact]
        public void KrakenAndTentaclesUseTheirOwnSkeletons()
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var k = play.Combat.Find("K1");
            Assert.True(k.Anim.Library.IsKraken);
            Assert.Equal(27, k.Anim.World.Length);
            Assert.Equal("norm/claw1", k.Anim.Player.Current.Name);
            Assert.Equal(9, k.Anim.Library.Limbs().Limbs.Count);
            var t = play.Combat.Find("K13");
            Assert.True(t.Anim.Library.IsTentacle);
            Assert.Equal(8, t.Anim.World.Length);
            Assert.Equal(4, t.Anim.Library.Limbs().Limbs.Count);
            Assert.Equal(new System.Collections.Generic.List<string> { "tmot3", "tmot4", "tmot5", "tmot6", "tmot7", "tmot8",
                "tmot9", "tmot10", "tmot11", "tmot12" }, t.Anim.Library.InfoClips("norm"));
            Assert.Equal(new System.Collections.Generic.List<string> { "claw1" }, k.Anim.Library.InfoClips("norm"));
            // the body loops claw1 (241 frames); a hit plays no humanoid reaction
            float before = k.Anim.Player.Time;
            k.Anim.Tick(0.5f, k.Mover);
            Assert.NotEqual(before, k.Anim.Player.Time);
            play.Combat.Damage(k, 5, play.Combat.Hero);
            Assert.False(k.Anim.Busy());
            Assert.Equal(1, k.Kraken.Hits);
        }

        // The controller runs: the hero at 1000 makes the coiled kraken unfurl its tentacles (tmot8) onto the sand.
        [GameDataFact]
        public void TentaclesUnfurlWhenTheHeroComesNear()
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var k = play.Combat.Find("K1");
            var t = play.Combat.Find("K10");
            play.Hero.X = k.Mover.X;
            play.Hero.Y = k.Mover.Y + 1000;
            scripts.TickKrakens(1.0f / 120);
            KrakenController c = k.Kraken;
            Assert.Equal(KrakenState.Unfurl, c.State);
            Assert.Equal("norm/tmot8", t.Anim.Player.Current.Name);
            t.Anim.Pose(t.Mover.X, t.Mover.Y, t.Mover.Heading, play.Ground);
            float ground = play.Ground.GroundHeight(t.Mover.X, t.Mover.Y);
            Assert.True(t.Anim.World[ScriptWorld.KrakenTipPoint].Y - ground > 400);   // raised
            // 2 s of AI time: unfurled (141 frames), then at 1000 the spread kraken ripples (tmot11, laid out)
            for (int i = 0; i < 80; i++)
                scripts.TickKrakens(1.5f / 60);
            Assert.Equal(KrakenState.Ripple, c.State);
            Assert.Equal("norm/tmot11", t.Anim.Player.Current.Name);
            Assert.Equal(c.TentacleFrame(0), (int)t.Anim.Player.Time);
            t.Anim.Pose(t.Mover.X, t.Mover.Y, t.Mover.Heading, play.Ground);
            var tip = t.Anim.World[ScriptWorld.KrakenTipPoint];
            float dx = tip.X - k.Mover.X, dy = tip.Z - k.Mover.Y;
            Assert.True(Math.Sqrt(dx * dx + dy * dy) > 550);     // laid out ~600 from the body
            Assert.True(tip.Y - ground < 100);                    // on the sand
            Assert.Equal(0, scripts.KrakenSpits);
        }

        // Counts the body blows (sound 746 at the kraken) in one real second with the hero against the body.
        static int BodyBlows(bool original, bool dead, out int lost)
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var k = play.Combat.Find("K1");
            play.OriginalKrakenContact = original;
            if (dead)
            {
                play.Combat.Damage(k, k.Hp, play.Combat.Hero);
                Assert.True(k.Dead);
                Assert.Equal(0, k.Hp);
            }
            play.Hero.X = k.Mover.X;
            play.Hero.Y = k.Mover.Y + 100;
            play.Invulnerable = false;
            play.World.Hp = play.World.HpMax = play.Combat.Hero.Hp = play.Combat.Hero.HpMax = 30000;
            int blows = 0;
            for (int i = 0; i < 59; i++)
            {
                // no slam in this test: only the body's own blow
                k.Kraken.State = dead ? KrakenState.Dying : KrakenState.Coiled;
                k.Kraken.Timer = 0;
                play.Sounds.Clear();
                scripts.TickKrakens(1.5f / 60);
                foreach (var s in play.Sounds)
                    if (s.Index == CombatSystem.KrakenHitSound)
                        blows++;
            }
            lost = 30000 - play.Combat.Hero.Hp;
            return blows;
        }

        // OB-029: the original's dead kraken keeps its controller and its body hits on every tick.
        [GameDataFact]
        public void ADeadKrakensBodyDoesNotHit()
        {
            int lost;
            Assert.Equal(0, BodyBlows(false, true, out lost));
            Assert.Equal(0, lost);
            Assert.Equal(59, BodyBlows(true, true, out lost));
        }

        // OB-029: a living kraken's body hits at once, then once a second (59 ticks here: the first blow only).
        [GameDataFact]
        public void ALivingKrakensBodyHitsOnceASecond()
        {
            int lost;
            Assert.Equal(1, BodyBlows(false, false, out lost));
            Assert.True(lost > 0);
            Assert.Equal(59, BodyBlows(true, false, out lost));
            Assert.True(OriginalBugFixes.KrakenBodyBlow(false, true, 1.5, 0));
            Assert.False(OriginalBugFixes.KrakenBodyBlow(false, true, 1.4, 0));
            Assert.False(OriginalBugFixes.KrakenBodyBlow(false, false, 100, 0));
        }

        // A slam next to the hero: two blows (2 x 50 before armour) and the tentacle sound 747 at the tip.
        [GameDataFact]
        public void StrikeHitsTheHeroNearTheTip()
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var k = play.Combat.Find("K1");
            KrakenController c = k.Kraken;
            c.State = KrakenState.Strike;
            c.Sector = 0;
            c.Choice = 0;
            c.Timer = 109.5f;
            // where tentacle 0's tip lands at frame 110 of tmot3
            var t = play.Combat.Find("K10");
            t.Anim.SetDrivenFrame(t.Anim.Library.Resolve("norm", "tmot3", false), 110);
            t.Anim.Pose(t.Mover.X, t.Mover.Y, t.Mover.Heading, play.Ground);
            var tip = t.Anim.World[ScriptWorld.KrakenTipPoint];
            play.Hero.X = tip.X;
            play.Hero.Y = tip.Z;
            play.Invulnerable = false;
            int hp = play.World.Hp;
            play.Combat.Hero.Hp = hp;
            play.Sounds.Clear();
            scripts.TickKrakens(1.0f / 120);
            Assert.True(play.Combat.Hero.Hp < hp);
            bool slam = false;
            foreach (var s in play.Sounds)
                slam |= s.Index == CombatSystem.KrakenSlamSound;
            Assert.True(slam);
        }

        // State 9 at frame 50 (ai 0x1002cfc0): every tip casts 0x148 at the hero +-35 through host +0x178 (0x533d60), two
        // ai rands per tip; the lobbed spit (0x4097f0) starts at the tip with sound 0x2e9, waits one update (+0x35) and
        // falls with gravity -2 until it hits: the Earth burst of 50 (0x57d4c0 -> 0x45902c) and the goo splat (0x4f5c60).
        [GameDataFact]
        public void TentaclesSpitAtTheHeroAndTheSpitHurts()
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var k = play.Combat.Find("K1");
            play.Hero.X = k.Mover.X;
            play.Hero.Y = k.Mover.Y + 1500;
            play.Invulnerable = false;
            play.Combat.Hero.Hp = play.World.Hp;
            KrakenController c = k.Kraken;
            c.State = KrakenState.Spit;
            c.Timer = 49.5f;
            play.Sounds.Clear();
            scripts.TickKrakens(1.0f / 120);
            Assert.Equal(8, scripts.KrakenSpits);
            Assert.Equal(8, play.Combat.KrakenMissiles.Count);
            int spitSounds = 0;
            foreach (var r in play.Sounds)
                if (r.Index == CombatSystem.KrakenSpitSound) spitSounds++;
            Assert.Equal(8, spitSounds);
            var p = play.Combat.KrakenMissiles[0];
            Assert.Equal(CombatSystem.KrakenSpitSpell, p.ActionId);
            Assert.Same(k, p.Owner);
            Assert.True(p.SkipFirstStep);
            Assert.Equal(-2.0f, p.Gravity);
            float x0 = p.X;
            int hp = play.Combat.Hero.Hp;
            for (int i = 0; i < 600 && play.Combat.KrakenMissiles.Count > 0; i++)
            {
                if (i == 0)
                {
                    play.Combat.Think(PlaySessionTick);
                    Assert.Equal(x0, p.X);          // the first update is skipped
                    continue;
                }
                play.Combat.Think(PlaySessionTick);
            }
            Assert.Empty(play.Combat.KrakenMissiles);
            Assert.True(play.Combat.Hero.Hp < hp, "the spit lands on the hero");
            Assert.True(play.Combat.SpiderEffects.Count >= 8, "each spit leaves its splat");
        }

        // State 7 at frames 70 / 85 / 100: every tip casts 0x149 outwards (angle i * 0.785315 + 0.1, 1000 out). The ring
        // (0x409a90) runs at 32 per unit on the bare ground + 32 (0x56ec50), lights 0x20 and leaves a copy of itself
        // each update (0x575410).
        [GameDataFact]
        public void TentaclesRingOutAlongTheGround()
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var k = play.Combat.Find("K1");
            play.Hero.X = k.Mover.X + 3000;
            play.Hero.Y = k.Mover.Y + 3000;
            KrakenController c = k.Kraken;
            c.State = KrakenState.Ring;
            c.Timer = 69.5f;
            scripts.TickKrakens(1.0f / 120);
            Assert.Equal(8, scripts.KrakenRings);
            Assert.Equal(8, play.Combat.KrakenMissiles.Count);
            var p = play.Combat.KrakenMissiles[0];
            Assert.Equal(CombatSystem.KrakenRingSpell, p.ActionId);
            double speed = Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy + p.Vz * p.Vz);
            Assert.InRange(speed, 31.99, 32.01);
            int before = play.Combat.Particles.Particles.Count;
            play.Combat.Think(PlaySessionTick);   // skipped (+0x35)
            play.Combat.Think(PlaySessionTick);
            int bare = Soulbringer.World.TerrainHeight.HeightAt(play.Level.Map, null, (int)p.X, (int)p.Y);
            if (play.Combat.KrakenMissiles.Contains(p))
                Assert.Equal(bare + 32.0f, p.Height);
            Assert.True(play.Combat.Particles.Particles.Count > before, "the ring leaves its copies");
            Assert.Same(CombatSystem.KrakenRingArt, play.Combat.Particles.Particles[play.Combat.Particles.Particles.Count - 1].Definition);
        }

        // The body's claw1 S_328 marker at frame 60 (and 70 for the close form) casts 0x148 at the hero from the
        // body's map position at ground + 300 (non-humanoid source, ai 0x10058e90).
        [GameDataFact]
        public void TheBodyCastsS328AtItsMarkers()
        {
            ScriptWorld scripts;
            var play = Dune(out scripts);
            var k = play.Combat.Find("K1");
            play.Hero.X = k.Mover.X;
            play.Hero.Y = k.Mover.Y + 1200;
            for (int i = play.Combat.Npcs.Count - 1; i >= 0; i--)
                if (play.Combat.Npcs[i] != k) play.Combat.Npcs.RemoveAt(i);   // the tentacles' own casts aside
            k.Kraken.CastClose = true;
            k.Anim.ActionRate = 0;
            k.Anim.PlayAction(k.Anim.Library.Resolve("norm", "claw1", false), CombatSystem.KrakenMarkerFrame, false);
            int casts = 0;
            for (int i = 0; i < 400 && casts < 2; i++)
            {
                int n = play.Combat.KrakenMissiles.Count;
                play.Combat.Think(PlaySessionTick);
                if (play.Combat.KrakenMissiles.Count > n)
                {
                    var p = play.Combat.KrakenMissiles[play.Combat.KrakenMissiles.Count - 1];
                    Assert.Equal(CombatSystem.KrakenSpitSpell, p.ActionId);
                    if (casts == 0)
                    {
                        Assert.Equal((float)(ushort)k.Mover.X, p.X);
                        Assert.Equal(play.Ground.GroundHeight((ushort)k.Mover.X, (ushort)k.Mover.Y) + 300.0f, p.Height);
                        Assert.InRange(k.Anim.Player.Frame(), 60, 62);
                    }
                    else
                        Assert.InRange(k.Anim.Player.Frame(), 70, 72);
                    casts++;
                }
            }
            Assert.Equal(2, casts);
        }

        const float PlaySessionTick = 1.0f / 60;
    }
}

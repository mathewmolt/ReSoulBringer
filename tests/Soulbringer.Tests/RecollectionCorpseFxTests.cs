// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Reflection;
using Soulbringer.Combat;
using Soulbringer.Fx;
using Soulbringer.Interaction;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
namespace Soulbringer.Tests
{
    // Death's Recollection on an ordinary corpse (2026-10-26 report: "only the souls-have-fled line"). 0x407450
    // spawns the 0x4ee160 emitter before, and regardless of, the dead-reaction message: sparks start at the body's
    // map position, ground + 50, and steer to a caster hand with Spirit trails for 66 FX units.
    public class RecollectionCorpseFxTests
    {
        static T Call<T>(string name, params object[] args)
        {
            return (T)typeof(LiveRecollectionTests).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
        }

        [GameDataFact]
        public void OrdinarySkeletonCorpseShowsSparksBetweenBodyAndCaster()
        {
            string dir = Call<string>("UserSave", "user-mortan");   // gitignored playtest save
            if (dir == null) return;
            object[] load = { dir, null };
            PlaySession s = Call<PlaySession>("Load", load);
            ScriptWorld scripts = (ScriptWorld)load[1];
            PersonControlTests.Play(s, scripts, 120);
            Fighter body = s.Combat.Find("SB_SKEL_3");
            Assert.False(body.Alive());
            Assert.Null(body.Profile.DeadReaction);
            s.Teleport(body.Mover.X - 300, body.Mover.Y, 0);
            PersonControlTests.Play(s, scripts, 60);
            s.World.Mana = 100;
            var spell = s.Items.Actions.All.Find(a => a.Id == 301);
            Assert.True(HudActions.Run(s, spell));
            Vec3 aim = Call<Vec3>("FarPoint", s, body);
            Vec3 eye = s.Camera.Eye, d = new Vec3(aim.X - eye.X, aim.Y - eye.Y, aim.Z - eye.Z);
            float len = (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            InteractTarget hit = Interactor.Pick(s, eye, new Vec3(d.X / len, d.Y / len, d.Z / len));
            Assert.Same(body, hit.Fighter);
            Interactor.Activate(s, hit);
            Fighter hero = s.Combat.Hero;
            float ground = s.Ground.GroundHeight(body.Mover.X, body.Mover.Y);
            int maxSparks = 0, between = 0, trails = 0;
            for (int i = 0; i < 900; i++)
            {
                PersonControlTests.Play(s, scripts, 1);
                int sparks = 0;
                foreach (FxParticle p in s.Combat.Particles.Particles)
                {
                    if (p.Definition.Address == 0x571774 || p.Definition == SpellFxTable.ElementTail[2]) trails++;
                    if (p.Definition.Address != 0x4ee160) continue;
                    sparks++;
                    Assert.True(p.Height >= ground, "spark under the floor");
                    float minX = Math.Min(body.Mover.X, hero.Mover.X) - 100, maxX = Math.Max(body.Mover.X, hero.Mover.X) + 100;
                    if (p.X >= minX && p.X <= maxX && p.Height > ground + 20) between++;
                }
                maxSparks = Math.Max(maxSparks, sparks);
            }
            Assert.True(maxSparks >= 10, "sparks " + maxSparks);   // 66 units at 0.2/unit
            Assert.True(between > 100, "between " + between);
            Assert.True(trails > 1000, "trails " + trails);
            Assert.Equal(0, body.Hp);
        }
    }
}

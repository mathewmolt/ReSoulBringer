// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Play;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // A blow shifts the struck person's upper body (ai_obj_update_frame_sweep_hit ai 0x10002490, faded by ai 0x10002660;
    // docs/mechanics/combat-melee.md A1.3).
    public class HitPushTests
    {
        readonly ITestOutputHelper output;
        public HitPushTests(ITestOutputHelper o) { output = o; }

        static float Length(Vec3 v) { return (float)Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z); }

        // The hero's first broadsword move against a standing target, up to the tick of the touch; null when it missed.
        static Fighter Struck(string profile, out PlaySession s)
        {
            s = HeroFacingTests.StartEriv();
            CombatSystem c = s.Combat;
            s.Invulnerable = true;
            HeroFacingTests.MoveToFlatGround(s);
            c.Hero.Weapon = Item.Create(s.Items.Find("broadsword"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            float h = s.Hero.Heading;
            Fighter t = c.Spawn("T", c.FindProfile(profile), s.Hero.X + 520 * (float)Math.Sin(h),
                s.Hero.Y + 520 * (float)Math.Cos(h), h + (float)Math.PI);
            t.Hp = t.HpMax = 30000;
            t.Frozen = true;   // stands still, and its push does not fade
            c.SelectTarget(t);
            foreach (MeleeMove m in c.Moves.ForWeapon("broadsword", 9998))
            {
                if (!m.Entry.Action.StartsWith("swingl"))
                    continue;   // the low swings reach every body
                Assert.True(c.HeroCombo(new List<int> { m.Id }));
                break;
            }
            for (int tick = 0; tick < 60 * 15 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
            {
                s.Tick(new MoveInput(), new Soulbringer.Camera.CameraInput());
                if (c.Hero.CurrentHit && c.Hero.Current != null)
                    return t;
            }
            return null;
        }

        [GameDataFact]
        public void TheUpperBodyGoesAlongWithTheBladeAndComesBack()
        {
            PlaySession s;
            Fighter t = Struck("Esoldier_MaceSoldier", out s);
            Assert.NotNull(t);
            Fighter a = s.Combat.Hero;
            Vec3 push = t.Anim.Push;
            output.WriteLine("push " + push.X + " " + push.Y + " " + push.Z + ", frames " + (a.PoseFrame - a.PoseFrameBefore));
            // A hundredth of the speed of the middle of the weapon (tip 29, grip 30), in units per second of clip time.
            float seconds = (a.PoseFrame - a.PoseFrameBefore) / 120.0f;
            Assert.True(seconds > 0);
            Func<Vec3, Vec3, Vec3, Vec3, Vec3> middle = (p, q, lp, lq) => new Vec3((p.X + q.X - lp.X - lq.X) / 2,
                (p.Y + q.Y - lp.Y - lq.Y) / 2, (p.Z + q.Z - lp.Z - lq.Z) / 2);
            Vec3 moved = middle(a.PoseNow[29], a.PoseNow[30], a.PoseBefore[29], a.PoseBefore[30]);
            Assert.Equal(moved.X / seconds * 0.01f, push.X, 2);
            Assert.Equal(moved.Y / seconds * 0.01f, push.Y, 2);
            Assert.Equal(moved.Z / seconds * 0.01f, push.Z, 2);
            Assert.InRange(Length(push), 1, 100);

            // Head and arms are drawn off their place, the pelvis and the legs are not.
            t.Anim.Pose(t.Mover.X, t.Mover.Y, t.Mover.Heading, s.Ground);
            Vec3[] pushed = (Vec3[])t.Anim.World.Clone();
            t.Anim.Push = new Vec3();
            t.Anim.Pose(t.Mover.X, t.Mover.Y, t.Mover.Heading, s.Ground);
            for (int i = 0; i < pushed.Length; i++)
            {
                bool upper = i <= 10 && i != 4 || i >= 21 && i <= 24 || i >= 29;
                Assert.Equal(upper ? push.X : 0, pushed[i].X - t.Anim.World[i].X, 1);
                Assert.Equal(upper ? push.Y : 0, pushed[i].Y - t.Anim.World[i].Y, 1);
                Assert.Equal(upper ? push.Z : 0, pushed[i].Z - t.Anim.World[i].Z, 1);
            }

            // Half is left after a second.
            t.Anim.Push = push;
            for (int i = 0; i < 60; i++)
                t.Anim.Tick(1 / 60.0f, t.Mover);
            Assert.Equal(push.X / 2, t.Anim.Push.X, 2);
            Assert.Equal(push.Y / 2, t.Anim.Push.Y, 2);
            Assert.Equal(push.Z / 2, t.Anim.Push.Z, 2);
        }

        [GameDataFact]
        public void OnlyHumanBodiesArePushed()
        {
            PlaySession s;
            Fighter spider = Struck("Mmonster_Spider", out s);
            Assert.NotNull(spider);
            Assert.True(spider.Hp < 30000);
            Assert.Equal(0, Length(spider.Anim.Push));
        }
    }
}

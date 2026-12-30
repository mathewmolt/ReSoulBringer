// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The hero's melee facing (docs/mechanics/combat-melee.md A1b): from any approach angle, any starting heading and
    // any camera yaw, each move starts at heading = bearing to the target + angle.txt (ai.dll: ai_group_get_value_at
    // ai 0x1005a7b0 -> +4 added to the target bearing in ai_goal_check_approach_slot_reachable 0x10025d40 and
    // ai_action_apply_path_pose_to_head_global 0x1002ac30), and its root step carries the blade onto the target.
    public class HeroFacingTests
    {
        readonly ITestOutputHelper output;
        public HeroFacingTests(ITestOutputHelper o) { output = o; }

        internal static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            return PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
        }

        // A spot near the start where the ground within 700 units is level (eriv's jetty start has a house and a
        // bank around it), so only the facing decides whether the blade reaches.
        internal static void MoveToFlatGround(PlaySession s)
        {
            float x0 = s.Hero.X, y0 = s.Hero.Y;
            for (int r = 0; r < 40; r++)
                for (int q = 0; q < 16; q++)
                {
                    float x = x0 + r * 250 * (float)Math.Sin(q * Math.PI / 8), y = y0 + r * 250 * (float)Math.Cos(q * Math.PI / 8);
                    float z = s.Ground.GroundHeight(x, y), worst = 0;
                    for (int k = 0; k < 24; k++)
                        for (int d = 100; d <= 700; d += 150)
                            worst = Math.Max(worst, Math.Abs(s.Ground.GroundHeight(x + d * (float)Math.Sin(k * Math.PI / 12), y + d * (float)Math.Cos(k * Math.PI / 12)) - z));
                    if (worst < 8)
                    {
                        s.Hero.X = x; s.Hero.Y = y; s.Hero.Z = z;
                        s.Hero.Params.NoClip = true;
                        return;
                    }
                }
            throw new Exception("no flat ground near the start");
        }

        [GameDataFact]
        public void HeroAttacksLandFromEveryApproachAngle()
        {
            int fails = 0;
            foreach (string w in new[] { "knife", "broadsword" })
            {
                for (int k = 0; k < 8; k++)
                for (int mi = 0; mi < 8; mi++)
                {
                    float approach = k * (float)Math.PI / 4;
                    PlaySession s = StartEriv();
                    CombatSystem c = s.Combat;
                    s.Invulnerable = true;
                    MoveToFlatGround(s);
                    c.Hero.Weapon = Item.Create(s.Items.Find(w), "t", 1);
                    s.World.Player.Equip[9] = c.Hero.Weapon;
                    List<MeleeMove> moves = c.Moves.ForWeapon(w, 9998);
                    if (mi >= moves.Count) continue;
                    int id = moves[mi].Id;
                    // the target at the combat distance on the approach bearing; the hero faces somewhere else and the
                    // camera is turned, so neither the old heading nor the camera frame may leak into the aim
                    float h = s.Hero.Heading + approach;
                    Fighter a = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 520 * (float)Math.Sin(h),
                        s.Hero.Y + 520 * (float)Math.Cos(h), h + (float)Math.PI);
                    a.Hp = a.HpMax = 1000;
                    s.Hero.Heading += 2.3f * k;
                    c.SelectTarget(a);
                    Assert.True(c.HeroCombo(new List<int> { id }));
                    Soulbringer.Camera.CameraInput cam = new Soulbringer.Camera.CameraInput();
                    cam.YawDelta = 0.7f * k;
                    s.Tick(new MoveInput(), cam);
                    float startDist = -1, startErr = float.NaN;
                    for (int tick = 0; tick < 60 * 15 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
                    {
                        s.Tick(new MoveInput(), new Soulbringer.Camera.CameraInput());
                        if (float.IsNaN(startErr) && c.Hero.Current != null && c.Hero.Current.Id == id)
                        {
                            float want = PlayerMover.HeadingOf(a.Mover.X - s.Hero.X, a.Mover.Y - s.Hero.Y) + c.StanceAngle(c.Hero);
                            startErr = PlayerMover.AngleDiff(want, s.Hero.Heading);
                            startDist = CombatSystem.Distance(c.Hero, a);
                        }
                    }
                    output.WriteLine(w + " " + id + " approach " + k * 45 + ": start heading error " + startErr.ToString("0.000")
                        + ", dist " + (int)startDist + " end " + (int)CombatSystem.Distance(c.Hero, a) + ", dz " + (int)(a.Mover.Z - s.Hero.Z) + ", hp " + a.Hp);
                    // overhead moves (SOH1, DSOH3: Info.txt "overhead") are left out: they reach over/past the body at the
                    // combat distance from every angle alike (a contact question, not a facing one)
                    bool overhead = moves[mi].Entry.Clip.ToUpperInvariant().Contains("SOH");
                    if (Math.Abs(startErr) > 0.05 || (!overhead && a.Hp >= 1000))
                        fails++;
                }
            }
            Assert.Equal(0, fails);
        }

        // Movement during a swing cancels it (combat-melee.md B3); a move opposite the facing is a turn in place, which
        // selects no clip, so the cancelled attack clip stayed current with its fixed-heading root step and
        // HeroAnimator put the heading back every tick: the hero never turned (remake REBUILD_ISSUES 2026-10-31).
        [GameDataFact]
        public void TurnInPlaceAfterCancelledSwingTurns()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            s.Invulnerable = true;
            MoveToFlatGround(s);
            c.Hero.Weapon = Item.Create(s.Items.Find("broadsword"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            Fighter a = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X, s.Hero.Y + 520, (float)Math.PI);
            a.Hp = a.HpMax = 1000;
            c.SelectTarget(a);
            Assert.True(c.HeroCombo(new List<int> { c.Moves.ForWeapon("broadsword", 9998)[0].Id }));
            for (int tick = 0; tick < 60 * 15 && c.Hero.Current == null; tick++)
                s.Tick(new MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.NotNull(c.Hero.Current);
            Assert.True(c.Hero.Anim.RootFixedHeading);
            for (int tick = 0; tick < 5; tick++)
                s.Tick(new MoveInput(), new Soulbringer.Camera.CameraInput());

            // the keyboard direction farthest from the facing (more than 90 degrees off: a turn in place)
            MoveInput turn = new MoveInput();
            float worst = -1, wish = 0;
            foreach (MoveInput m in new[] { new MoveInput { Forward = 1 }, new MoveInput { Forward = -1 }, new MoveInput { Right = 1 }, new MoveInput { Right = -1 } })
            {
                float wx, wy;
                PlayerMover.WishDirection(m, s.Camera.Yaw, out wx, out wy);
                float off = Math.Abs(PlayerMover.AngleDiff(PlayerMover.HeadingOf(wx, wy), s.Hero.Heading));
                if (off > worst) { worst = off; turn = m; wish = PlayerMover.HeadingOf(wx, wy); }
            }
            Assert.True(worst > Math.PI / 2);
            float start = s.Hero.Heading;
            s.Tick(turn, new Soulbringer.Camera.CameraInput());
            Assert.Null(c.Hero.Current);
            Assert.Null(c.Hero.Anim.RootMotionClip);
            Assert.False(c.Hero.Anim.RootFixedHeading);
            for (int tick = 0; tick < 90; tick++)
                s.Tick(turn, new Soulbringer.Camera.CameraInput());
            output.WriteLine("heading " + start.ToString("0.00") + " -> " + s.Hero.Heading.ToString("0.00") + ", wish " + wish.ToString("0.00"));
            Assert.True(Math.Abs(PlayerMover.AngleDiff(wish, s.Hero.Heading)) < 0.3f);
        }
    }
}

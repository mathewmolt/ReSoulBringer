// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The body part a blow lands on comes from the blade's sweep against the body's segments
    // (ai_segment_hit_query_visit_obj ai 0x100357b0), and selects the armour it meets (combat_apply_damage_to_obj
    // 0x41b4e0). Playtest 2026-12-12: twelve gargoyles never cost the hero a hit point, because every high swing was
    // booked on the helmet and every low one on the greaves, whatever it struck.
    public class BlowPartTests
    {
        readonly ITestOutputHelper output;
        public BlowPartTests(ITestOutputHelper o) { output = o; }

        // A figure standing at the origin: the limbs of mcap/MALE/SET.TY8 on a plain stick man, (x, height, y).
        static Vec3[] StickMan()
        {
            Vec3[] p = new Vec3[35];
            p[0] = new Vec3(0, 280, 0);      // head top
            p[3] = new Vec3(0, 240, 0);      // neck
            p[4] = new Vec3(0, 140, 0);      // pelvis
            p[5] = new Vec3(-30, 230, 0); p[6] = new Vec3(30, 230, 0);     // shoulders
            p[7] = new Vec3(-60, 180, 0); p[8] = new Vec3(60, 180, 0);     // elbows
            p[9] = new Vec3(-60, 130, 0); p[10] = new Vec3(60, 130, 0);    // hands
            p[12] = new Vec3(-20, 140, 0); p[13] = new Vec3(20, 140, 0);   // hips
            p[15] = new Vec3(-20, 80, 0); p[16] = new Vec3(20, 80, 0);     // knees
            p[17] = new Vec3(-20, 10, 0); p[18] = new Vec3(20, 10, 0);     // ankles
            p[19] = new Vec3(-20, 0, 20); p[20] = new Vec3(20, 0, 20);     // toes
            p[30] = new Vec3(-60, 125, 0); p[29] = new Vec3(-60, 125, 160);
            return p;
        }

        static LimbSkeleton Limbs()
        {
            int[,] ends = { { 0, 3 }, { 5, 7 }, { 7, 9 }, { 6, 8 }, { 8, 10 }, { 12, 15 }, { 15, 17 }, { 13, 16 }, { 16, 18 },
                { 17, 19 }, { 18, 20 }, { 3, 4 }, { 29, 30 }, { 32, 33 } };
            LimbSkeleton s = new LimbSkeleton();
            for (int i = 0; i < ends.GetLength(0); i++)
            {
                Limb l = new Limb();
                l.EndA = ends[i, 0];
                l.EndB = ends[i, 1];
                s.Limbs.Add(l);
            }
            return s;
        }

        // A level cut at `height`: the blade points along +x from grip x `from` to tip x `to` and moves from y -50 to 50.
        static int Cut(float height, float from, float to)
        {
            return Touched(StickMan(), StickMan(), new Vec3(to, height, -50), new Vec3(from, height, -50), new Vec3(to, height, 50), new Vec3(from, height, 50)).Part;
        }

        static BladeSweep Touched(Vec3[] now, Vec3[] before, Vec3 tip0, Vec3 grip0, Vec3 tip1, Vec3 grip1)
        {
            BladeSweep s = new BladeSweep();
            s.LastA = tip0;
            s.LastB = grip0;
            s.A = tip1;
            s.B = grip1;
            Assert.Equal(BodyContact.Touches(s, now, before, Limbs(), true), s.Part != BodyContact.None);
            return s;
        }

        static Vec3[] Moved(Vec3[] p, float x, float y)
        {
            Vec3[] m = new Vec3[p.Length];
            for (int i = 0; i < p.Length; i++)
                m[i] = new Vec3(p[i].X + x, p[i].Y, p[i].Z + y);
            return m;
        }

        [Fact]
        public void ALevelCutTouchesThePartAtItsHeight()
        {
            Assert.Equal(0, Cut(260, -100, 60));      // head
            Assert.Equal(1, Cut(200, -100, 60));      // through arm, spine and arm: the arm is tested before the spine
            Assert.Equal(3, Cut(200, 20, 180));       // the other arm alone
            Assert.Equal(11, Cut(200, -10, 10));      // between the arms: the spine
            Assert.Equal(5, Cut(100, -100, 60));      // upper leg
            Assert.Equal(8, Cut(40, 0, 160));         // the other lower leg
            Assert.Equal(BodyContact.None, Cut(300, -100, 60));
            Assert.Equal(2, CombatMath.KindOfPart(Cut(200, -100, 60)));
            Assert.Equal(1, CombatMath.KindOfPart(Cut(200, -10, 10)));
            Assert.Equal(3, CombatMath.KindOfPart(Cut(100, -100, 60)));
        }

        // A blade that stops short of the spine still touches it inside the capsule (2 x 0.2 x the spine's 100 units).
        [Fact]
        public void TheTorsoIsACapsule()
        {
            Vec3[] p = StickMan();
            Vec3 tip0 = new Vec3(0, 190, -90), grip0 = new Vec3(0, 190, -250);
            Assert.Equal(BodyContact.BodyLimb, Touched(p, p, tip0, grip0, new Vec3(0, 190, -39), new Vec3(0, 190, -199)).Part);
            Assert.Equal(BodyContact.None, Touched(p, p, tip0, grip0, new Vec3(0, 190, -41), new Vec3(0, 190, -201)).Part);
        }

        // The body's own move over the step counts: a blade that hardly moves cuts a leg that passes through it, near the
        // leg's lower end. The original's two triangles (now a, now b, before b) and (before a, before b, now b)
        // overlap there and leave the part by the upper end open (ai 0x100355d0); ported as it is.
        [Fact]
        public void ABodyMovingThroughAStillBladeIsTouched()
        {
            Vec3 tip0 = new Vec3(60, 20, 0), grip0 = new Vec3(-100, 20, 0), tip1 = new Vec3(60, 20, 1), grip1 = new Vec3(-100, 20, 1);
            Assert.Equal(BodyContact.None, Touched(Moved(StickMan(), 0, 40), Moved(StickMan(), 0, 40), tip0, grip0, tip1, grip1).Part);
            BladeSweep s = Touched(Moved(StickMan(), 0, 40), Moved(StickMan(), 0, -40), tip0, grip0, tip1, grip1);
            Assert.Equal(6, s.Part);   // the lower leg at that height
            Assert.InRange(s.Point.Y, 19, 21);
            Assert.InRange(s.Point.Z, 0, 1);
        }

        // The armour of the 2026-12-12 playtest: plate helmet and greaves, chain vest, leather arms.
        static void Dress(PlaySession s)
        {
            string[] worn = { "ar_chn_cl_kngt", "ar_plt_hd_merc", null, "ar_chn_bd_vest", null, null, "ar_ltr_am_vamb", "ar_ltr_hn_cure", "ar_plt_ft_thar" };
            for (int i = 0; i < worn.Length; i++)
                if (worn[i] != null)
                    s.World.Player.Equip[i] = Item.Create(s.Items.Find(worn[i]), "t", 1);
        }

        class Blow
        {
            public int Move, Loss, Kind, Part;
        }

        static List<Blow> Blows(PlaySession s, ref int from)
        {
            List<Blow> l = new List<Blow>();
            for (; from < s.Combat.Log.Count; from++)
            {
                Match m = Regex.Match(s.Combat.Log[from], "_GARG_\\d (\\d+) hits P (?:\\(not its target\\) )?for (\\d+) \\(total \\d+, kind (\\d), part (-?\\d+)");
                if (!m.Success)
                    continue;
                Blow b = new Blow();
                b.Move = int.Parse(m.Groups[1].Value);
                b.Loss = int.Parse(m.Groups[2].Value);
                b.Kind = int.Parse(m.Groups[3].Value);
                b.Part = int.Parse(m.Groups[4].Value);
                l.Add(b);
            }
            return l;
        }

        // ravint1 MeetElsbeth's gargoyles (club at 30 percent, M_CLUB 525 526 527) against a standing hero in that armour:
        // the low swing lands on the plated thigh, the high ones on the torso or an upper arm, never on the helmet; the
        // leather sleeve lets a blow through.
        [GameDataFact]
        public void GargoyleClubsHurtAnArmouredHero()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            PersonControlTests.Settle(s, scripts);
            Dress(s);
            Fighter g = s.Combat.Spawn("ELSBETH_GARG_1", s.Combat.FindProfile("rmonster_gargoyle"), s.Hero.X, s.Hero.Y, 0);
            s.Teleport(16686, 53400, 0);
            g.Mover.X = s.Hero.X;
            g.Mover.Y = s.Hero.Y - 420;
            g.Hostile = true;
            g.Ai = FighterAi.Attack;
            int from = s.Combat.Log.Count, lost = 0;
            List<Blow> blows = new List<Blow>();
            for (int i = 0; i < 60 * 60; i++)
            {
                s.World.Hp = s.World.HpMax = 1000;
                PersonControlTests.Play(s, scripts, 1);
                lost += 1000 - s.World.Hp;
                blows.AddRange(Blows(s, ref from));
            }
            int arm = 0, armLoss = 0;
            foreach (Blow b in blows)
            {
                output.WriteLine(b.Move + " part " + b.Part + " kind " + b.Kind + " loss " + b.Loss);
                Assert.Equal(CombatMath.KindOfPart(b.Part), b.Kind);
                if (b.Kind == 2)
                {
                    arm++;
                    armLoss += b.Loss;
                }
            }
            Assert.True(blows.Count >= 9, "blows " + blows.Count);
            Assert.True(arm >= 3, "arm blows " + arm);
            Assert.True(armLoss > 0, "club blows on a leather sleeve");
            Assert.True(lost > 0);
        }
    }
}

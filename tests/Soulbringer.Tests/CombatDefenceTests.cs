// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Play;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // What becomes of a swing (docs/mechanics/combat-melee.md A1.3, A4): the weapon's sweep touches a body, the arm
    // alone does, nobody is there, or the opponent answers it with a block or a dodge.
    public class CombatDefenceTests
    {
        readonly ITestOutputHelper output;
        public CombatDefenceTests(ITestOutputHelper o) { output = o; }

        static PlaySession Start(string weapon, int heroCombat)
        {
            PlaySession s = HeroFacingTests.StartEriv();
            HeroFacingTests.MoveToFlatGround(s);
            s.Invulnerable = true;
            s.World.Player.Stats.Base[Soulbringer.Progress.HeroStats.Combat] = (short)heroCombat;
            s.Combat.Hero.Weapon = Item.Create(s.Items.Find(weapon), "t", 1);
            s.World.Player.Equip[9] = s.Combat.Hero.Weapon;
            return s;
        }

        static void Tick(PlaySession s)
        {
            s.Tick(new MoveInput(), new CameraInput());
        }

        // A person at (forward, right) of the hero, who looks at him.
        static Fighter Place(PlaySession s, string name, string profile, float forward, float right)
        {
            float h = s.Hero.Heading, sn = (float)Math.Sin(h), cs = (float)Math.Cos(h);
            float x = s.Hero.X + forward * sn - right * cs, y = s.Hero.Y + forward * cs + right * sn;
            Fighter f = s.Combat.Spawn(name, s.Combat.FindProfile(profile), x, y, PlayerMover.HeadingOf(s.Hero.X - x, s.Hero.Y - y));
            f.Good = false;
            f.Hp = f.HpMax = 100000;
            f.Ai = FighterAi.None;
            return f;
        }

        static void Attack(Fighter f)
        {
            f.Hostile = true;
            f.Ai = FighterAi.Attack;
        }

        static int Lines(CombatSystem c, string start, string part)
        {
            int n = 0;
            foreach (string l in c.Log)
            {
                if (l.StartsWith(start, StringComparison.Ordinal) && l.Contains(part))
                    n++;
            }
            return n;
        }

        // ---- the sweep ----

        // ai_obj_angle_0_2pi (ai 0x10054700): the pose is turned by the clip's heading channel. With it the foot that
        // carries the body stays where it stands while the root steps; without it, it slides round the body.
        [GameDataTheory]
        [InlineData("staff", "ATM1")]
        [InlineData("staff", "AHR1")]
        [InlineData("comb1", "STR1")]
        [InlineData("comb2", "AHR1")]
        public void AnAttackClipTurnsTheBodyByItsHeadingChannel(string set, string name)
        {
            PlaySession s = Start("mace", 10);
            HeroAnimator a = new HeroAnimator(s.Motion);
            float turned = Slide(a, s.Motion.Resolve(set, name, false), true), still = Slide(a, s.Motion.Resolve(set, name, false), false);
            output.WriteLine(set + "/" + name + " slide " + turned + ", unturned " + still);
            Assert.True(turned * 3 < still * 2, "slide " + turned + " against " + still);
        }

        // How far the steadier foot moves over the clip, summed per frame.
        static float Slide(HeroAnimator a, ClipRef clip, bool yaw)
        {
            a.ResetForWorld();
            a.Player.InView = false;
            a.PlayAction(clip, -1, false);
            a.ActionYaw = yaw;
            Vec3[] last = null;
            float sum = 0;
            for (int f = 0; f < clip.FrameCount; f++)
            {
                a.Player.Time = f;
                float forward, side, turn;
                WeaponReach.Root(clip, f, out forward, out side, out turn);
                a.Pose(-side, forward, 0, null);
                if (last != null)
                    sum += Math.Min(Flat(a.World[17], last[17]), Flat(a.World[18], last[18]));
                last = (Vec3[])a.World.Clone();
            }
            return sum;
        }

        static float Flat(Vec3 a, Vec3 b)
        {
            return (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        }

        // The halberd's thrust (632 ATM1, root heading 1.35 rad at its hit frame) and cut go at the person in front.
        [GameDataFact]
        public void AHalberdierHitsAStandingHero()
        {
            PlaySession s = Start("mace", 10);
            CombatSystem c = s.Combat;
            Fighter f = Place(s, "E", "Msoldier_halberdier", 450, 0);
            Attack(f);
            for (int i = 0; i < 60 * 20; i++)
                Tick(s);
            int hits = Lines(c, "E ", " hits P "), misses = Lines(c, "E ", " misses P");
            output.WriteLine(hits + " hits, " + misses + " misses");
            Assert.True(hits >= 5 && hits > misses * 4, hits + " hits, " + misses + " misses");
        }

        // One knife cut at someone who has stepped out of its way by the time it comes: no reach or arc allowance.
        [GameDataTheory]
        [InlineData(0, true)]
        [InlineData(170, false)]   // 80 units beyond the blade: the old arc and slack allowance landed it
        public void ABladeThatTouchesNobodyMisses(float away, bool hit)
        {
            PlaySession s = Start("knife", 10);
            CombatSystem c = s.Combat;
            Fighter t = Place(s, "T", "Mbrigand_Wuss", 407, 0);
            c.SelectTarget(t);
            Assert.True(c.HeroCombo(new List<int> { 542 }));
            float x = t.Mover.X, y = t.Mover.Y, h = s.Hero.Heading;
            for (int i = 0; i < 600 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); i++)
            {
                if (c.Hero.Current != null)
                {
                    t.Mover.X = x + away * (float)Math.Sin(h);
                    t.Mover.Y = y + away * (float)Math.Cos(h);
                }
                Tick(s);
            }
            Tick(s);   // the ended swing is booked on the next tick
            output.WriteLine(string.Join(" / ", c.Log));
            Assert.Equal(hit ? 1 : 0, Lines(c, "P 542 ", " hits T "));
            Assert.Equal(hit ? 0 : 1, Lines(c, "P 542 ", " misses T "));
            Assert.Equal(hit, t.Hp < t.HpMax);
        }

        // ai 0x10053570: after a contact the attack plays back to its first frame; a miss plays out.
        [GameDataFact]
        public void AStruckBlowRecoils()
        {
            PlaySession s = Start("knife", 10);
            CombatSystem c = s.Combat;
            Fighter t = Place(s, "T", "Mbrigand_Wuss", 407, 0);
            c.SelectTarget(t);
            Assert.True(c.HeroCombo(new List<int> { 542 }));
            bool back = false;
            int last = 0;
            for (int i = 0; i < 600 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); i++)
            {
                Tick(s);
                if (c.Hero.Current == null)
                    continue;
                int frame = c.Hero.Anim.Player.Frame();
                if (c.Hero.CurrentHit)
                {
                    Assert.True(c.Hero.Anim.Player.Reverse);
                    Assert.True(!back || frame <= last);
                    back = true;
                }
                last = frame;
            }
            Assert.True(back);
            Assert.Equal(0, c.Hero.Anim.Player.Frame());
        }

        // ---- blocks and dodges ----

        [GameDataFact]
        public void KeywordsNameTheAnswersOfEachAttack()
        {
            DefenceKeywords k = Start("mace", 10).Combat.Moves.Keywords;
            Assert.True(k.Answer("swinghl", "blockhl"));
            Assert.True(k.Answer("swinghl", "dodgebackh"));
            Assert.False(k.Answer("swinghl", "blockll"));
            Assert.False(k.Answer("unblockable", "blockhl"));
            Assert.False(k.Answer("unblockable", "dodgeback"));
        }

        // The person P fights answers its blows by itself, in share with its combat attribute (1 - combat / 70 fails):
        // at 70 it tries between all its own moves, at 0 never. An answered blow costs nothing.
        [GameDataTheory]
        [InlineData(70, true)]
        [InlineData(0, false)]
        public void AnOpponentAnswersBlowsByItsCombatSkill(int combat, bool answers)
        {
            PlaySession s = Start("mace", 10);
            CombatSystem c = s.Combat;
            Fighter f = Place(s, "E", "Rundead_skel5", 407, 0);
            f.Combat = combat;
            Attack(f);
            c.SelectTarget(f);
            Fight(s, f, true);
            int tried = Lines(c, "E blocks P ", "") + Lines(c, "E dodges P ", "");
            int parried = Lines(c, "P ", " is parried by E"), dodged = Lines(c, "P ", " is dodged by E");
            output.WriteLine("tried " + tried + " parried " + parried + " dodged " + dodged + " landed " + Lines(c, "P ", " hits E "));
            if (!answers)
            {
                Assert.Equal(0, tried + parried + dodged);
                return;
            }
            Assert.True(parried > 0, "parried " + parried);
            Assert.True(dodged > 0, "dodged " + dodged);
            Assert.True(tried >= parried + dodged);
        }

        // The hero too, without any input of his own beyond his attacks. One who never attacked does not defend himself.
        [GameDataTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheHeroDefendsOnlyInAFightOfHisOwn(bool fights)
        {
            PlaySession s = Start("mace", 70);
            CombatSystem c = s.Combat;
            Fighter f = Place(s, "E", "Rundead_skel5", 407, 0);
            f.Combat = 0;
            Attack(f);
            c.SelectTarget(f);
            if (!fights)
                c.HeroToggleDraw();
            Fight(s, f, fights);
            int answered = Lines(c, "E ", " is parried by P") + Lines(c, "E ", " is dodged by P");
            output.WriteLine("answered " + answered + " landed " + Lines(c, "E ", " hits P "));
            Assert.Equal(fights, answered > 0);
        }

        // 40 s; an attacking hero clicks a move whenever the last one is done and half a second has passed.
        static void Fight(PlaySession s, Fighter f, bool attack)
        {
            CombatSystem c = s.Combat;
            int wait = 0;
            for (int i = 0; i < 60 * 40; i++)
            {
                if (attack && !c.Hero.Busy() && c.Hero.Queue.Count == 0 && ++wait > 30)
                {
                    List<MeleeMove> moves = c.Moves.ForWeapon(c.Hero.Weapon.Def.Name, 10);
                    c.HeroUseMove(moves[0].Def);
                    wait = 0;
                }
                c.Hero.Weapon.Condition = c.Hero.Weapon.Def.MaxCondition;
                Tick(s);
            }
        }

        // ai 0x10053b90 -> 0x45c8cc's clash: at the hit frame the weapons meet. No damage, no wear; sparks, the clash
        // sound of the two weapon classes, and the attack plays back.
        [GameDataFact]
        public void ABlockedBlowClashesAndCostsNothing()
        {
            PlaySession s = Start("mace", 10);
            CombatSystem c = s.Combat;
            Fighter f = Place(s, "E", "Rundead_skel5", 407, 0);
            c.SelectTarget(f);
            MeleeMove move = c.Moves.ForWeapon("mace", 10)[0];
            c.HeroUseMove(move.Def);
            int condition = c.Hero.Weapon.Condition;
            bool clashed = false;
            for (int i = 0; i < 600 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); i++)
            {
                if (c.Hero.Current != null)
                    c.Hero.Parrier = f;
                s.Sounds.Clear();
                int sparks = s.Combat.Particles.Particles.Count;
                Tick(s);
                if (clashed || !c.Hero.CurrentHit || c.Hero.Current == null)
                    continue;
                clashed = true;
                Assert.InRange(c.Hero.Anim.Player.Frame(), c.Hero.Current.Entry.Hit, c.Hero.Current.Entry.Hit + 6);
                Assert.True(c.Hero.Anim.Player.Reverse);
                Assert.Contains(s.Sounds, r => r.Index >= 0x265 && r.Index <= 0x27e);
                Assert.InRange(s.Combat.Particles.Particles.Count - sparks, 5, 9);
            }
            Assert.True(clashed);
            Assert.Equal(f.HpMax, f.Hp);
            Assert.Equal(condition, c.Hero.Weapon.Condition);
        }

        // ---- the place ----

        // ai slot +0x24 (0x1002ac30): attack clips end at the combat distance again, so blow after blow the fighters
        // neither close in nor drift apart.
        [GameDataFact]
        public void AFighterKeepsItsPlaceOverManyBlows()
        {
            PlaySession s = Start("mace", 10);
            Fighter f = Place(s, "E", "Rundead_skel5", 407, 0);
            f.Combat = 0;
            Attack(f);
            for (int i = 0; i < 60 * 40; i++)
            {
                Tick(s);
                if (i > 60 * 10 && !f.Busy() && !f.Approaching)
                {
                    float dx = f.Mover.X - s.Hero.X, dy = f.Mover.Y - s.Hero.Y;
                    Assert.InRange((float)Math.Sqrt(dx * dx + dy * dy), CombatSystem.CombatDistance - 40, CombatSystem.CombatDistance + 40);
                }
            }
        }
    }
}

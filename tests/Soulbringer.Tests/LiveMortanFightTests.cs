// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Death's Recollection on Mortan's corpse right after the fight, in the same session (docs/mechanics/
    // deaths-recollection.md "Live path"): a pre-fight save (or a fresh stemple entry), the actual fight to his
    // death with the hero's weapon moves, then the HUD spell and a mouse press held for a few frames, driven per
    // frame as TerrainViewer.UpdateInteraction does (Interactor.Pick hover, GroundClick.Pointer, ClickWorld on the
    // press edge). The old break: once the click had cast, the corpse was no longer pickable, the held press saw
    // ground and GroundClick walked, and the walk (HeroMoveInterrupt) cancelled the cast before its release.
    public class LiveMortanFightTests
    {
        static string UserSave(string name)
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Soulbringer.sln"))) d = d.Parent;
            if (d == null) return null;
            string p = Path.Combine(d.FullName, "build/saves", name);
            return File.Exists(Path.Combine(p, "s_main.sav")) ? p : null;
        }

        // As TerrainViewer's load: SaveService.Load's steps, LoadWorld, then the level change the host performs.
        static PlaySession Load(string dir, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }

        // A new stemple entry: the hero walks up to Mortan, his attack vignette raises the skeletons.
        static PlaySession Fresh(out ScriptWorld scripts)
        {
            PlaySession s = PersonControlTests.Enter("stemple", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter m = s.Combat.Find("BISHOP");
            s.Teleport(m.Mover.X - 600, m.Mover.Y, 0);
            PersonControlTests.Play(s, scripts, 200);
            Assert.True(s.World.Flags.Has("gt_MORTAN_ATTACKS"));
            PersonControlTests.Settle(s, scripts);
            s.World.Mana = 100;
            s.World.Flags.Set("f_ATTUNED_" + Spell(s).Group28.ToUpperInvariant(), 1);
            foreach (Fighter f in s.Combat.Npcs)
                if (f.Name.StartsWith("SB_SKEL_")) s.Combat.Damage(f, f.Hp + 100, s.Combat.Hero);
            return s;
        }

        static ActionDef Spell(PlaySession s)
        {
            return s.Items.Actions.All.Find(a => a.Id == 301);
        }

        // The hero fights him with the weapon's HUD moves until he falls. The hero's swings rarely land in a
        // headless run (no player steering), so every 40 ticks one of them also lands as a hit from the hero.
        static void FightToDeath(PlaySession s, ScriptWorld scripts, Fighter bishop)
        {
            Fighter hero = s.Combat.Hero;
            s.Invulnerable = true;
            s.Teleport(bishop.Mover.X - 150, bishop.Mover.Y, 0);
            PersonControlTests.Play(s, scripts, 5);
            if (!hero.Drawn) s.Combat.HeroToggleDraw();
            List<ActionDef> moves = new List<ActionDef>();
            foreach (ActionDef a in s.Items.Actions.All)
                if (HudItems.KindOf(a) == HudActionKind.Move && s.Combat.Moves.Find(a.Id) != null) moves.Add(a);
            for (int i = 0; i < 8000 && bishop.Alive(); i++)
            {
                s.Combat.SelectTarget(bishop);
                if (hero.Queue.Count == 0)
                    foreach (ActionDef a in moves)
                        if (s.Combat.HeroUseMove(a)) break;
                if (i > 300 && i % 40 == 0) s.Combat.Damage(bishop, 60, hero);
                if (i % 200 == 199)
                {
                    float dx = bishop.Mover.X - s.Hero.X, dy = bishop.Mover.Y - s.Hero.Y;
                    if (dx * dx + dy * dy > 300 * 300) s.Teleport(bishop.Mover.X - 150, bishop.Mover.Y, 0);
                }
                PersonControlTests.Play(s, scripts, 1);
            }
            Assert.True(bishop.Dead);
            Assert.Equal("Rundead_Mortan", bishop.Profile.Name);
            Assert.Contains(bishop, s.Combat.Npcs);
        }

        static Vec3 Ray(Vec3 o, Vec3 aim)
        {
            Vec3 d = new Vec3(aim.X - o.X, aim.Y - o.Y, aim.Z - o.Z);
            float len = (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            return new Vec3(d.X / len, d.Y / len, d.Z / len);
        }

        // A posed body point as (x, y, height): "end" the point farthest from his origin, "other" the point
        // farthest from that one (the opposite end of the lying body), "torso" limb point 11.
        static Vec3 BodyPoint(PlaySession s, Fighter f, string which)
        {
            f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, s.Ground);
            if (which == "torso")
            {
                Vec3 t = f.Anim.World[11];
                return new Vec3(t.X, t.Z, t.Y);
            }
            float ox = f.Mover.X, oy = f.Mover.Y;
            Vec3 best = f.Anim.World[0];
            for (int pass = which == "end" ? 1 : 2; pass > 0; pass--)
            {
                float bestD = -1;
                for (int i = 0; i < 29; i++)
                {
                    Vec3 p = f.Anim.World[i];   // (x, height, y)
                    float dx = p.X - ox, dy = p.Z - oy, dd = dx * dx + dy * dy;
                    if (dd > bestD) { bestD = dd; best = p; }
                }
                ox = best.X; oy = best.Z;
            }
            return new Vec3(best.X, best.Z, best.Y);
        }

        // One rendered frame of TerrainViewer.UpdateInteraction with the mouse over `aim`, then one session tick.
        static void Frame(PlaySession s, ScriptWorld scripts, Vec3 aim, bool left, ref bool lastLeft, ref double clock,
            List<string> said)
        {
            InteractTarget hover = Interactor.Pick(s, s.Camera.Eye, Ray(s.Camera.Eye, aim));
            bool worldInput = !scripts.WorldClicksLocked();
            s.GroundClick.Pointer(s, left, worldInput, hover, clock, false, false);
            if (left && !lastLeft && worldInput && !s.GroundClick.PressBlocked && !hover.IsNone() &&
                (hover.Kind != InteractKind.Ground || Interactor.CursorFor(s, hover) != CursorMode.Normal))
                Interactor.Activate(s, hover);
            lastLeft = left;
            clock += PlaySession.TickSeconds;
            foreach (string l in PersonControlTests.Play(s, scripts, 1))
                said.Add(l.ToLowerInvariant());
        }

        [GameDataTheory]
        [InlineData("fresh", "immediately", "torso")]
        [InlineData("fresh", "after scene", "end")]
        [InlineData("user-stemple-117", "immediately", "end")]
        [InlineData("user-stemple-117", "immediately", "torso")]
        [InlineData("user-stemple-117", "immediately", "other")]
        [InlineData("user-stemple-117", "after scene", "end")]
        [InlineData("user-stemple-117", "after scene", "torso")]
        [InlineData("user-stemple-117", "after scene", "other")]
        public void FightThenHeldClickOnCorpseStartsHisRecollection(string source, string when, string where)
        {
            ScriptWorld scripts;
            PlaySession s;
            if (source == "fresh")
                s = Fresh(out scripts);
            else
            {
                string dir = UserSave(source);   // playtest "stemple 00:38", Mortan at 197 hp (gitignored)
                if (dir == null) return;
                s = Load(dir, out scripts);
            }
            Fighter bishop = s.Combat.Find("BISHOP");
            Assert.True(bishop.Alive());
            Assert.False(s.World.Flags.Has("gt_DR_BISHOP"));
            FightToDeath(s, scripts, bishop);
            // The hero finishes the swing in progress; then the player turns to the spell.
            for (int i = 0; i < 600 && s.Combat.Hero.Busy(); i++) PersonControlTests.Play(s, scripts, 1);
            Assert.NotSame(bishop, s.Combat.Hero.Target);   // the dead target is dropped (KeepHeroTarget)
            if (when == "after scene")
            {
                PersonControlTests.Play(s, scripts, 400);   // BishopDead (FIVESEC): f_BISHOP_DEAD, ql014, shade
                Assert.True(s.World.Flags.Has("f_BISHOP_DEAD"));
                Assert.True(s.World.Flags.Has("gt_MEET_EL_SHADE"));
            }
            Assert.False(s.Combat.Hero.Busy());
            Assert.False(scripts.WorldClicksLocked());
            int mana = s.World.Mana;
            Assert.True(HudActions.Run(s, Spell(s)), "the HUD refused the spell");
            Assert.Same(Spell(s), s.Combat.PendingSpell);

            // The test is about the held press on the corpse, not about the view: turn the camera (as the
            // player would) to the first yaw, from the current one in 10 degree steps, from which the aimed
            // body point is actually picked as the bishop (the entry camera, NF-029, may have something else
            // in front of it).
            Vec3 aim = BodyPoint(s, bishop, where);
            Vec3 heroGround = new Vec3(s.Hero.X, s.Hero.Y, s.Hero.Z);
            float yaw0 = s.Camera.Yaw;
            bool seen = false;
            for (int k = 0; k < 36 && !seen; k++)
            {
                s.Camera.SnapTo(heroGround, yaw0 + k * (float)(Math.PI / 18), s.Ground);
                seen = Interactor.Pick(s, s.Camera.Eye, Ray(s.Camera.Eye, aim)).Fighter == bishop;
            }
            Assert.True(seen, "no camera yaw shows the aimed body point");
            List<string> said = new List<string>();
            bool lastLeft = false;
            double clock = 100;
            for (int i = 0; i < 4; i++) Frame(s, scripts, aim, false, ref lastLeft, ref clock, said);   // hover
            for (int i = 0; i < 8; i++)   // a normal click: the button stays down for several frames
            {
                Frame(s, scripts, aim, true, ref lastLeft, ref clock, said);
                Assert.Null(s.Combat.PendingSpell);
                Assert.False(s.GroundClick.Active, "the held press became a walk order");
                Assert.True(s.Combat.Hero.Casting != null || s.World.Mana == mana - 5, "the cast was cancelled");
            }
            for (int i = 0; i < 1500; i++)
            {
                Frame(s, scripts, aim, false, ref lastLeft, ref clock, said);
                if (i > 600 && !scripts.Engine.Busy()) break;
            }
            Assert.Equal(mana - 5, s.World.Mana);
            Assert.Contains("bm016a", said);
            Assert.True(s.World.Flags.Has("gt_DR_BISHOP"));
            Assert.True(bishop.Dead);
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Character;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    public class MortanTests
    {
        readonly ITestOutputHelper output;
        public MortanTests(ITestOutputHelper output) { this.output = output; }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "stemple"), LevelObjects.Load(fs, "stemple", null));
            s.Combat.Npcs.Clear();
            s.Ground = null; s.Collision = null;
            s.Hero.X = s.Hero.Y = 10000;
            s.World.Hp = s.Combat.Hero.Hp = 30000;
            s.World.HpMax = s.Combat.Hero.HpMax = 30000;
            new ScriptWorld(s);
            return s;
        }

        static Fighter Bishop(PlaySession s, float distance)
        {
            var profile = s.Combat.ProfileOfPerson("BISHOP");
            Assert.Equal("Rundead_Mortan", profile.Name);
            Fighter f = s.Combat.Spawn("BISHOP", profile, s.Hero.X + distance, s.Hero.Y, 0);
            ScriptWorld.ActorOf(f).SightGiven = ScriptWorld.GivenSightSeconds;   // he has just seen the hero
            f.Ai = FighterAi.Attack;
            return f;
        }

        static void Tick(PlaySession s)
        {
            float dt = PlaySession.GameTimeScale / 60;
            s.Combat.Think(dt);
            s.HeroAnim.Tick(dt, s.Hero);
            s.Combat.AfterHero();
        }

        static ActionDef Spell(PlaySession s, int id)
        {
            foreach (ActionDef action in s.Items.Actions.All)
                if (action.Id == id) return action;
            throw new Exception("Missing action " + id);
        }

        [GameDataFact]
        public void MortanCastsTheDataSelectedSpellWithinOneTickOfEngaging()
        {
            // game:0x644650 prepends the list, game:0x534280 exposes that order to ai:0x1002bfb0.
            foreach (int distance in new[] { 750, 1000, 1499, 1500, 2000, 3500, 10000 })
            {
                PlaySession s = Session();
                Fighter f = Bishop(s, distance);
                Assert.Equal(4, f.Profile.Abilities.Count);
                Tick(s);
                Assert.NotNull(f.Casting);
                int id = distance >= 1500 ? 0x104 : 0x113;
                Assert.Equal(id, f.Casting.Action.Id);
                Assert.Equal(id == 0x113 ? "MSP_OFF2" : "MSP_2LB1", f.Anim.Action.Name.Substring(8).ToUpperInvariant());
                Assert.Equal(id == 0x113 ? 573 : 397, f.Anim.ActionHit);
                // the reuse delay counts on the ai clock (game time, 1.5 x real): one tick has passed
                double deadline = f.AbilityNext[id == 0x113 ? 0 : 1];
                Assert.InRange(deadline, id == 0x113 ? 15 : 25, id == 0x113 ? 15.03 : 25.03);
                int mana = s.World.Mana;
                for (int i = 0; i < 240 && !f.Casting.Released; i++) Tick(s);
                Assert.True(f.Casting.Released);
                Assert.Equal(mana, s.World.Mana);
                Assert.Contains(s.Sounds, r => r.Index == SpellRules.Sound(id));
                Assert.True(id == 0x113 ? s.Combat.SpellEmitters.Count > 0 : s.Combat.MagicProjectiles.Count > 0);
            }
        }

        [GameDataFact]
        public void MortanHealingAndShieldRespectElsbethAndTheSixtyPercentThreshold()
        {
            foreach (bool freed in new[] { false, true })
            {
                PlaySession s = Session();
                Fighter f = Bishop(s, 500); // no offensive ability reaches below 750
                if (freed) s.World.Flags.Add("f_ELSBETH_FREED", 0); // existence, even zero, is true
                f.Hp = 599;
                Tick(s);
                if (freed)
                {
                    Assert.Null(f.Casting);
                    continue;
                }
                Assert.Equal(0x140, f.Casting.Action.Id);
                for (int i = 0; i < 600 && !f.Casting.Released; i++) Tick(s);
                Assert.Equal(624, f.Hp);
                f.Anim.Action = null;
                Tick(s);
                Assert.Equal(0x112, f.Casting.Action.Id);
            }
            PlaySession full = Session();
            Fighter bishop = Bishop(full, 500);
            bishop.Hp = 600;
            Tick(full);
            Assert.Equal(0x112, bishop.Casting.Action.Id);
        }

        [GameDataFact]
        public void KnivesWindupAndReleaseRequestDifferentOriginalSoundsWithDataDelay()
        {
            PlaySession s = Session();
            Fighter f = Bishop(s, 1000);
            Tick(s);
            Assert.DoesNotContain(s.Sounds, r => r.Index == 288);
            // wavs.dat: 288WAV_SA275 m-sp-c4.wav delay500; original subtracts
            // trunc(33 * g_frame_dt) via the remaining-delay integer each frame (0x590c00).
            for (int i = 0; i < 26; i++) Tick(s);
            Assert.DoesNotContain(s.Sounds, r => r.Index == 288);
            Tick(s);
            Assert.Contains(s.Sounds, r => r.Index == 288);
            Assert.DoesNotContain(s.Sounds, r => r.Index == 289);
            while (!f.Casting.Released) Tick(s);
            Assert.Contains(s.Sounds, r => r.Index == 289); // 289WAV_DA275 s-sp-t2.wav
        }

        [GameDataFact]
        public void MortanKnivesCooldownIsPerAbilityAndDoesNotDebitMana()
        {
            PlaySession s = Session();
            Fighter f = Bishop(s, 1000);
            s.World.Flags.Add("f_ELSBETH_FREED", 0);
            int mana = s.World.Mana;
            Tick(s);
            double ready = f.AbilityNext[0];
            int casts = 1;
            SpellCast previous = f.Casting;
            // reuse 15 on the ai clock (game time, 1.5 x real): 10 s of 60 Hz ticks
            for (int frame = 1; frame < (int)(15 / PlaySession.GameTimeScale * 60) - 1; frame++)
            {
                // Hold the test range while the normal combat loop runs clips, release and cooldowns.
                f.Mover.X = s.Hero.X + 1000; f.Mover.Y = s.Hero.Y;
                Tick(s);
                if (f.Casting != null && f.Casting != previous)
                {
                    previous = f.Casting;
                    casts++;
                }
            }
            Assert.Equal(1, casts);
            Assert.Equal(ready, f.AbilityNext[0]);
            for (int frame = 0; frame < 10; frame++)
            {
                f.Mover.X = s.Hero.X + 1000; f.Mover.Y = s.Hero.Y;
                Tick(s);
            }
            Assert.True(f.AbilityNext[0] > ready);
            Assert.Equal(mana, s.World.Mana);
        }

        [GameDataFact]
        public void OtherCastersShareTheChooserAndNewProjectileHandlers()
        {
            PlaySession s = Session();
            var profile = s.Combat.FindProfile("Rundead_Mortan");
            Fighter f = s.Combat.Spawn("OTHER_CASTER", profile, s.Hero.X + 2000, s.Hero.Y, 0);
            ScriptWorld.ActorOf(f).SightGiven = ScriptWorld.GivenSightSeconds;
            f.Ai = FighterAi.Attack;
            Tick(s);
            Assert.Equal(0x104, f.Casting.Action.Id);
            f.Anim.Action = null;
            Tick(s);
            Assert.Equal(0x113, f.Casting.Action.Id); // independent cooldowns, not one shared caster timer
        }

        [GameDataFact]
        public void ShippedNpcCastersUseTheirOwnProfilesWithoutBishopSpecialCases()
        {
            string[] profiles = { "Erev_Necronom", "Erev_Skorn", "Gdemon_Warlock_Air", "Gdemon_Warlock_Earth",
                "Gdemon_Warlock_Fire", "Gdemon_Warlock_Spirit", "Gdemon_Warlock_Water", "HRim_Brother",
                "Hwell_Mahoraz", "Rundead_BarrowKing" };
            foreach (string name in profiles)
            {
                PlaySession s = Session();
                var profile = s.Combat.FindProfile(name);
                Assert.NotNull(profile);
                float distance = name == "HRim_Brother" ? 500 : 1000;
                Fighter f = s.Combat.Spawn("CASTER", profile, s.Hero.X + distance, s.Hero.Y, 0);
                ScriptWorld.ActorOf(f).SightGiven = ScriptWorld.GivenSightSeconds;
                f.Ai = FighterAi.Attack;
                Tick(s);
                Assert.NotNull(f.Casting);
                Assert.True(f.Casting.Action.Id == 0x113 || f.Casting.Action.Id == 0x104, name);
                for (int i = 0; i < 600 && !f.Casting.Released; i++) Tick(s);
                Assert.True(f.Casting.Released, name);
            }
        }

        [GameDataFact]
        public void KnivesHitUsesSpiritFifteenAndOriginalImpactSoundsAndRing()
        {
            PlaySession s = Session();
            Fighter f = Bishop(s, 1000);
            f.Ai = FighterAi.None;
            s.World.ElementShares[SpellRules.Spirit] = 0;
            MagicProjectile p = new MagicProjectile();
            p.Owner = f; p.ActionId = 0x113;
            p.X = s.Hero.X; p.Y = s.Hero.Y; p.Height = 100;
            s.Combat.MagicProjectiles.Add(p);
            int hp = s.World.Hp;
            Tick(s);
            Assert.Empty(s.Combat.MagicProjectiles);
            Assert.InRange(hp - s.World.Hp, 33, 44); // 0x4f80e0 -> 0x458c0c -> Spirit +0x94, nominal 15
            Assert.Contains(s.Sounds, r => r.Index >= 0x304 && r.Index <= 0x307);
            Assert.Equal(32, s.Combat.SpiderEffects.Count);
            foreach (SpiderEffect ring in s.Combat.SpiderEffects) Assert.Equal(213, ring.RingU);
        }

        [GameDataFact]
        public void SecuboltUsesCasterAffinityStreamsAndMagicDamage()
        {
            PlaySession s = Session();
            Fighter f = Bishop(s, 2000);
            Tick(s);
            while (!f.Casting.Released) Tick(s);
            // Mortan (as in the original's saves, +0x90..): Fire 0, Spirit .75, Air .25, Earth .25, Water .25.
            Assert.Equal(7, s.Combat.MagicProjectiles.Count);
            int[] counts = new int[5];
            foreach (MagicProjectile p in s.Combat.MagicProjectiles)
            {
                Assert.Equal(0x104, p.ActionId);
                Assert.Equal(p.Magnitude, p.Damage); // magnitude * .02 * cinfo Magic 50
                Assert.InRange(p.Magnitude, 15, 75);
                if (p.Element != SpellRules.Spirit) Assert.Equal(25, p.Damage);
                counts[p.Element]++;
            }
            Assert.Equal(new[] { 1, 1, 4, 1, 0 }, counts);
            foreach (MagicProjectile p in s.Combat.MagicProjectiles) p.Lifetime = 0;
            int sounds = s.Sounds.Count;
            Tick(s);
            Assert.Empty(s.Combat.MagicProjectiles);
            Assert.Equal(sounds, s.Sounds.Count); // expiry is not a collision: original +0x60 is a no-op
        }

        [GameDataFact]
        public void RenderedGripMeshStaysAtHandForMortanAndHeroWeapons()
        {
            PlaySession s = Session();
            foreach (string name in new[] { "lore_staff", "knife", "broadsword" })
            {
                Fighter f = Bishop(s, 1000);
                f.Weapon = Item.Create(s.Items.Find(name), "grip_test", 1);
                f.IsHero = name != "lore_staff";
                f.WeaponVisible = f.Drawn = true;
                f.Set = f.Anim.Stance = s.Combat.Moves.SetOf(name);
                f.Anim.Player.StaffWeapon = f.Set == "staff";
                var mesh = s.Models.Get(f.Weapon.Def.Model);
                Assert.NotNull(mesh);
                // Actual longitudinal edges of the grip mesh, not the model origin.
                // Staff: rings x=140..300; knife: x=-22.28..-2.12; sword: -56.85..-7.46.
                int first = name == "lore_staff" ? 6 : name == "knife" ? 13 : 16;
                int second = name == "lore_staff" ? 11 : name == "knife" ? 23 : 21;
                List<ClipRef> clips = new List<ClipRef>();
                clips.Add(s.Motion.Resolve(f.Set, "draw", false));
                if (name == "lore_staff")
                {
                    foreach (int id in f.Macro.Moves)
                    {
                        var move = s.Combat.Moves.Find(id);
                        clips.Add(s.Motion.Resolve(move.Set, move.Entry.Clip, false));
                    }
                }
                else
                    foreach (var move in s.Combat.Moves.ForWeapon(name, 9999))
                        clips.Add(s.Motion.Resolve(move.Set, move.Entry.Clip, false));
                if (name == "lore_staff")
                    foreach (var ability in f.Profile.Abilities)
                        clips.Add(s.Motion.Special(Spell(s, ability.Id).Anim));
                float worst = 0;
                foreach (ClipRef clip in clips)
                {
                    Assert.NotNull(clip);
                    f.Anim.PlayAction(clip, -1, false);
                    float clipWorst = 0;
                    for (int i = 0; i < clip.FrameCount; i++)
                    {
                        f.Anim.Player.Time = i + 0.25f;
                        f.Anim.Pose(1000, 2000, 1.2f, null);
                        Assert.True(CombatSystem.WeaponFrame(f, out HeldItemFrame frame));
                        // Drawing intentionally carries the item on the back before the hand takes it.
                        if (clip == clips[0] && i < clip.FrameCount - 1) continue;
                        float distance = float.MaxValue;
                        for (int edge = 0; edge < 5; edge++)
                        {
                            var va = mesh.Vertices[first + edge];
                            var vb = mesh.Vertices[second + edge];
                            var a = MeshPoint(frame, va.X, va.Y, va.Z);
                            var b = MeshPoint(frame, vb.X, vb.Y, vb.Z);
                            var axis = VecMath.Sub(b, a);
                            float t = VecMath.Dot(VecMath.Sub(f.Anim.World[9], a), axis) / VecMath.Dot(axis, axis);
                            t = Math.Clamp(t, 0, 1);
                            float d = VecMath.Length(VecMath.Sub(f.Anim.World[9], VecMath.Add(a, VecMath.Scale(axis, t))));
                            distance = Math.Min(distance, d);
                        }
                        worst = Math.Max(worst, distance);
                        clipWorst = Math.Max(clipWorst, distance);
                        // Original captures have a finite hand-to-surface gap. These bounds
                        // cover their grip geometry, while the old staff origin snap is >=140.
                        Assert.True(distance < (name == "lore_staff" ? 42 : 30),
                            name + " " + clip.Name + " frame " + i + " grip mesh distance " + distance);
                    }
                    output.WriteLine(name + " " + clip.Name + " maximum " + clipWorst);
                }
                output.WriteLine(name + " maximum rendered grip-edge distance: " + worst);
            }
        }

        static Soulbringer.Maths.Vec3 MeshPoint(HeldItemFrame frame, float x, float y, float z)
        {
            float scale = PlaySession.ItemModelScale;
            return VecMath.Add(frame.Origin, VecMath.Add(VecMath.Scale(frame.X, x * scale),
                VecMath.Add(VecMath.Scale(frame.Y, y * scale), VecMath.Scale(frame.Z, z * scale))));
        }

        [GameDataFact]
        public void LocalMortanSavesRestoreHisProfileAndCastAfterEngaging()
        {
            string root = Soulbringer.Formats.IO.PlayerFolder.File("save");
            int checkedCount = 0;
            if (!Directory.Exists(root)) { output.WriteLine("No local save library available"); return; }
            foreach (string dir in Directory.GetDirectories(root))
            {
                string metadata = Path.Combine(dir, "entry.json");
                if (!File.Exists(metadata) || !File.ReadAllText(metadata).Contains("Mortan")) continue;
                SaveGameFiles files = SaveGameFiles.ReadDirectory(dir);
                if (files.Main.LevelName() != "stemple") continue;
                PlaySession s = Session();
                WorldState world = WorldState.NewGame(s.Files);
                OriginalSave.Load(files, s.Items, world);
                SaveService.ReadControls(dir, world);   // a rebuild save keeps the level's persons in s_rebuild.sav
                s.LoadWorld(world);
                s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files, "stemple"), LevelObjects.Load(s.Files, "stemple", null), world.EntryPoint);
                Fighter f = s.Combat.Find("BISHOP");
                Assert.NotNull(f);
                Assert.Equal("Rundead_Mortan", f.Profile.Name);
                if (!f.Alive()) continue;
                s.Ground = null; s.Collision = null;
                f.Frozen = false; f.Anim.Action = null; f.Hp = f.HpMax;
                s.Hero.X = f.Mover.X + 1000; s.Hero.Y = f.Mover.Y;
                f.Ai = FighterAi.Attack;
                Tick(s);
                Assert.NotNull(f.Casting);
                output.WriteLine(Path.GetFileName(dir) + " restored " + f.Name + " and selected " + f.Casting.Action.Id);
                checkedCount++;
            }
            output.WriteLine("Local living Mortan encounters checked: " + checkedCount);
        }
    }
}

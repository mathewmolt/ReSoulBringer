// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // docs/mechanics/combat-melee.md A1b spacing: the weapon tip at the hit frame sets the standoff.
    public class WeaponReachTests
    {
        readonly ITestOutputHelper output;
        public WeaponReachTests(ITestOutputHelper o) { output = o; }

        static void Load(out IFileSystem fs, out ItemCatalog cat, out MotionLibrary lib, out WeaponMoves moves, out ObModelCache models)
        {
            fs = GameFileSystem.FromEnvironment();
            cat = ItemCatalog.Load(fs);
            lib = new MotionLibrary(fs, "male");
            moves = WeaponMoves.Load(fs, cat.Actions, "male");
            models = new ObModelCache(fs, "market");
        }

        // The held model's grip -> tip length is its +x extent at item scale.
        [GameDataFact]
        public void ModelLengths()
        {
            IFileSystem fs; ItemCatalog cat; MotionLibrary lib; WeaponMoves moves; ObModelCache models;
            Load(out fs, out cat, out lib, out moves, out models);
            Assert.Equal(27.47f, WeaponReach.ModelLength(models.Get(cat.Find("knife").Model)), 2);
            Assert.Equal(183.9f, WeaponReach.ModelLength(models.Get(cat.Find("broadsword").Model)), 2);
            Assert.Equal(217.67f, WeaponReach.ModelLength(models.Get(cat.Find("greatsword").Model)), 2);
            Assert.Equal(69.53f, WeaponReach.ModelLength(models.Get(cat.Find("mace").Model)), 2);
        }

        // Longer weapons keep their opponents further off: knife < mace < broadsword < greatsword (furthest move).
        [GameDataFact]
        public void LongerWeaponsStandFurtherOff()
        {
            IFileSystem fs; ItemCatalog cat; MotionLibrary lib; WeaponMoves moves; ObModelCache models;
            Load(out fs, out cat, out lib, out moves, out models);
            Dictionary<string, float> far = new Dictionary<string, float>();
            foreach (string w in new[] { "knife", "mace", "broadsword", "greatsword" })
            {
                float len = WeaponReach.ModelLength(models.Get(cat.Find(w).Model));
                float best = 0;
                foreach (MeleeMove m in moves.ForWeapon(w, 9999))
                {
                    ClipRef c = lib.Resolve(m.Set, m.Entry.Clip, false);
                    float r = WeaponReach.Standoff(c, len, CombatSystem.TipContact, lib.StanceAngle(m.Set));
                    Assert.True(r > 2 * CombatSystem.BodyRadius);
                    best = Math.Max(best, r);
                    output.WriteLine(w + " " + m.Id + " " + m.Entry.Clip + " standoff " + (int)r);
                }
                far[w] = best;
            }
            // measured toward the target (stance angle), the clips' <turn> yaw applied (2026-10-23)
            Assert.True(far["knife"] < far["mace"]);
            Assert.True(far["mace"] < far["broadsword"]);
            Assert.True(far["greatsword"] > far["broadsword"] - 10);   // ATH1 361, SOH1 362
            Assert.InRange(far["knife"], 185, 205);        // AMR2 194
            Assert.InRange(far["greatsword"], 350, 372);   // ATH1 361
        }


        // From the original's 407 gap, facing target + angle.txt, each move's root step carries the attacker in and the
        // weapon tip comes near the target's body at some frame of the swing; the attacker's centre stays outside.
        [GameDataFact]
        public void StepsFromTheCombatDistanceReachTheTarget()
        {
            IFileSystem fs; ItemCatalog cat; MotionLibrary lib; WeaponMoves moves; ObModelCache models;
            Load(out fs, out cat, out lib, out moves, out models);
            foreach (string w in new[] { "knife", "broadsword", "greatsword", "mace" })
            {
                float len = WeaponReach.ModelLength(models.Get(cat.Find(w).Model));
                foreach (MeleeMove m in moves.ForWeapon(w, 9999))
                {
                    ClipRef c = lib.Resolve(m.Set, m.Entry.Clip, false);
                    float h = lib.StanceAngle(m.Set), sh = (float)Math.Sin(h), ch = (float)Math.Cos(h);
                    float tx = 0, ty = CombatSystem.CombatDistance;
                    float closestTip = float.MaxValue, closestBody = float.MaxValue, hitTip = 0;
                    for (int f = 0; f < c.FrameCount; f++)
                    {
                        float fw, sd, tu, px, pz;
                        WeaponReach.Root(c, f, out fw, out sd, out tu);
                        WeaponReach.Tip(c, f, len, out px, out pz);
                        float rx = fw * sh - sd * ch, ry = fw * ch + sd * sh;
                        float wx = rx + px * sh - pz * ch, wy = ry + px * ch + pz * sh;
                        float dt = (float)Math.Sqrt((wx - tx) * (wx - tx) + (wy - ty) * (wy - ty));
                        float db = (float)Math.Sqrt((rx - tx) * (rx - tx) + (ry - ty) * (ry - ty));
                        closestTip = Math.Min(closestTip, dt);
                        closestBody = Math.Min(closestBody, db);
                        if (f == Math.Min(m.Entry.Hit, c.FrameCount - 1))
                            hitTip = dt;
                    }
                    Assert.True(closestBody > 2 * CombatSystem.BodyRadius);   // the step never runs into the target
                    Assert.True(closestTip < 185);                              // the swing comes to the target's body
                    output.WriteLine(w + " " + m.Id + " " + m.Entry.Clip + ": tip closest " + (int)closestTip + " at hit " + (int)hitTip + ", body closest " + (int)closestBody);
                }
            }
        }
    }
}

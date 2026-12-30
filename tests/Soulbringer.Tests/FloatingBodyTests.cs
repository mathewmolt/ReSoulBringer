// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // OB-023: the corpses PlaceC'd "mcap" in cM_V5_GET_OFF_BED1 frame 1 (DEAD_ADV_1..5 in tert1, DEAD_CREDO in efens)
    // hold a lying-on-a-bed frame 37.6 above the floor; the rebuild lowers their held pose onto it. HORATH keeps it.
    public class FloatingBodyTests
    {
        const float LowestPoint = 37.58f;   // Mv5k1 frame 1: point 12, the lowest of the body points 0..28
        const float Tolerance = 0.01f;

        static readonly string[] Tert1Bodies = { "DEAD_ADV_1", "DEAD_ADV_2", "DEAD_ADV_3", "DEAD_ADV_4", "DEAD_ADV_5" };

        static PlaySession Enter(string level)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter(level, out scripts);
            PersonControlTests.Settle(s, scripts);
            PersonControlTests.Play(s, scripts, 60);
            return s;
        }

        // The held frame's lowest body point, straight from the clip (no animator).
        static float ClipLowest(Fighter f, out int point)
        {
            float[] raw = new float[MotionLibrary.HumanoidPoints * 3];
            AnimationPlayer.SampleRaw(f.McapClip, f.Mcap.Frame, raw);
            float lowest = float.MaxValue;
            point = -1;
            for (int i = 0; i < OriginalBugFixes.FloatingBodyPoints; i++)
                if (raw[i * 3 + 1] < lowest) { lowest = raw[i * 3 + 1]; point = i; }
            return lowest;
        }

        // The posed body's lowest point above the ground under it (body points 0..28), and its posed points.
        static float Clearance(PlaySession s, Fighter f, out Vec3[] posed)
        {
            f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, s.Ground);
            posed = (Vec3[])f.Anim.World.Clone();
            float low = float.MaxValue;
            for (int i = 0; i < OriginalBugFixes.FloatingBodyPoints; i++)
                low = Math.Min(low, posed[i].Y - s.Ground.GroundHeight(posed[i].X, posed[i].Z));
            return low;
        }

        static void Repose(PlaySession s, Fighter f, bool original)
        {
            // a fresh animator, as a new placement or a load has (playing the capture again over the held one would
            // add the clip's turn to the body's sway)
            s.OriginalFloatingBodies = original;
            f.Anim.ResetForWorld();
            Assert.True(s.Combat.PoseMcap(f));
        }

        // Fixed: down by exactly the held frame's lowest body point, every point by the same amount, the lowest one on
        // the ground and none under it. Switch on: the original pose, LowestPoint above the ground.
        static void CheckBody(PlaySession s, string name)
        {
            Fighter f = s.Combat.Find(name);
            Assert.True(f != null, name + " not placed");
            Assert.True(f.InMcap() && f.Anim.Held, name + " does not hold its capture");
            Assert.Equal("cM_V5_GET_OFF_BED1", f.Mcap.Capture);
            Assert.Equal(1, f.Mcap.Frame);
            Assert.False(f.Mcap.Run);
            Assert.True(OriginalBugFixes.IsFloatingBody(f.Name, f.Mcap));
            int point;
            float lowest = ClipLowest(f, out point);
            Assert.Equal(12, point);
            Assert.InRange(lowest, LowestPoint - Tolerance, LowestPoint + Tolerance);

            // as placed by the level script
            Vec3[] placed, fixedPose, originalPose;
            Assert.InRange(f.Anim.HeldDrop, lowest - Tolerance, lowest + Tolerance);
            Assert.InRange(Clearance(s, f, out placed), -Tolerance, Tolerance);

            // posed again with the fix and with the switch: the same pose, only lower
            Repose(s, f, false);
            Assert.InRange(Clearance(s, f, out fixedPose), -Tolerance, Tolerance);
            Repose(s, f, true);
            Assert.Equal(0f, f.Anim.HeldDrop);
            Assert.InRange(Clearance(s, f, out originalPose), LowestPoint - Tolerance, LowestPoint + Tolerance);
            for (int i = 0; i < fixedPose.Length; i++)
            {
                string at = name + " point " + i;
                // (the foot length fix-up rescales the toes from the posed points: float rounding only)
                Assert.True(Math.Abs(fixedPose[i].X - originalPose[i].X) <= Tolerance, at);
                Assert.True(Math.Abs(fixedPose[i].Z - originalPose[i].Z) <= Tolerance, at);
                Assert.True(Math.Abs(originalPose[i].Y - fixedPose[i].Y - lowest) <= Tolerance, at);
            }
            Repose(s, f, false);
        }

        [GameDataFact]
        public void OB023Tert1BodiesRestOnTheFloor()
        {
            PlaySession s = Enter("tert1");
            foreach (string name in Tert1Bodies)
            {
                CheckBody(s, name);
                // tert1's basement floor under them is flat at 448: the fixed body reaches down to it exactly
                Fighter f = s.Combat.Find(name);
                Assert.Equal(448f, s.Ground.GroundHeight(f.Mover.X, f.Mover.Y));
            }
        }

        [GameDataFact]
        public void OB023CredoRestsOnTheGround()
        {
            PlaySession s = Enter("efens");
            CheckBody(s, "DEAD_CREDO");
        }

        // HORATH holds the same frame on his raised slab in barrowin: left as in the original.
        [GameDataFact]
        public void OB023LeavesHorathOnHisSlab()
        {
            PlaySession s = Enter("barrowin");
            Fighter f = s.Combat.Find("HORATH");
            Assert.NotNull(f);
            Assert.True(f.InMcap() && f.Anim.Held);
            Assert.Equal("cM_V5_GET_OFF_BED1", f.Mcap.Capture);
            Assert.False(OriginalBugFixes.IsFloatingBody(f.Name, f.Mcap));
            Assert.Equal(0f, f.Anim.HeldDrop);
            Vec3[] posed;
            Assert.InRange(Clearance(s, f, out posed), LowestPoint - Tolerance, LowestPoint + Tolerance);
        }

        // Only the shipped signature: the listed names in cM_V5_GET_OFF_BED1 frame 1 "freeze".
        [Fact]
        public void OB023MatchesOnlyTheShippedSignature()
        {
            PersonMcap shipped = new PersonMcap { Capture = "cM_V5_GET_OFF_BED1", Frame = 1, Run = false };
            foreach (string name in OriginalBugFixes.FloatingBodies)
                Assert.True(OriginalBugFixes.IsFloatingBody(name, shipped), name);
            Assert.Equal(6, OriginalBugFixes.FloatingBodies.Length);
            Assert.False(OriginalBugFixes.IsFloatingBody("HORATH", shipped));
            Assert.False(OriginalBugFixes.IsFloatingBody("SB_SKEL_1", shipped));
            Assert.False(OriginalBugFixes.IsFloatingBody("DEAD_ADV_1", new PersonMcap { Capture = "cM_V5_GET_OFF_BED1", Frame = 2, Run = false }));
            Assert.False(OriginalBugFixes.IsFloatingBody("DEAD_ADV_1", new PersonMcap { Capture = "cM_V5_GET_OFF_BED1", Frame = 1, Run = true }));
            Assert.False(OriginalBugFixes.IsFloatingBody("DEAD_ADV_1", new PersonMcap { Capture = "cM_RISE_LIKE_ZOMBIE3", Frame = 1, Run = false }));
            Assert.False(OriginalBugFixes.IsFloatingBody("DEAD_ADV_1", null));
            Assert.Equal(0f, OriginalBugFixes.FloatingBodyDrop(false, "DEAD_ADV_1", shipped, null));
        }

        // A body that leaves its held capture (any other action) is drawn at its own height again.
        [GameDataFact]
        public void OB023DropEndsWithTheHeldCapture()
        {
            PlaySession s = Enter("tert1");
            Fighter f = s.Combat.Find("DEAD_ADV_5");
            Assert.True(f.Anim.HeldDrop > 0);
            f.Anim.PlayAction(f.McapClip, -1, true);   // the capture played on, not held
            f.Anim.Player.Time = 1;
            Assert.Equal(0f, f.Anim.HeldDrop);
            Vec3[] posed;
            Assert.InRange(Clearance(s, f, out posed), LowestPoint - Tolerance, LowestPoint + Tolerance);
        }

        // The drop is never saved: after a save and load the bodies are posed again from chars.s, lowered with the fix
        // and floating with the switch on, from the same files.
        [GameDataFact]
        public void OB023IsPoseTimeOnlyAcrossSaveAndLoad()
        {
            PlaySession s = Enter("tert1");
            string dir = Path.Combine(Path.GetTempPath(), "sb-ob023-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = new SaveService { SaveDir = dir, FallbackDir = s.Files.ResolveDirectory("data/save") };
                string error;
                Assert.True(service.Save(s, 8, "ob023", out error), error);
                foreach (bool original in new[] { false, true })
                {
                    GameFileSystem fs = (GameFileSystem)s.Files;
                    WorldState w = service.Load(fs, s.Items, 8, out error);
                    Assert.Null(error);
                    PlaySession loaded = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
                    loaded.OriginalFloatingBodies = original;
                    ScriptWorld scripts = new ScriptWorld(loaded);
                    scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
                    loaded.LoadWorld(w);
                    loaded.EnterLevel(LevelLoader.Load(fs, loaded.PendingLevel), LevelObjects.Load(fs, loaded.PendingLevel, null), loaded.PendingPoint);
                    Assert.Equal("tert1", loaded.Level.Directory, StringComparer.OrdinalIgnoreCase);
                    foreach (string name in Tert1Bodies)
                    {
                        Fighter f = loaded.Combat.Find(name);
                        Assert.True(f != null && f.InMcap(), name + " not lying after load");
                        Vec3[] posed;
                        float want = original ? LowestPoint : 0;
                        Assert.InRange(Clearance(loaded, f, out posed), want - Tolerance, want + Tolerance);
                    }
                }
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}

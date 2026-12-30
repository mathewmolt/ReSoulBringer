// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // OB-033 (docs/original-bug-fixes.md): meeting Skorn in the well, both are seen over the walls.
    public class WellSceneCameraTests
    {
        readonly ITestOutputHelper output;
        PlaySession s;
        ScriptWorld w;

        public WellSceneCameraTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        void Play(int ticks, MoveInput move)
        {
            for (int i = 0; i < ticks; i++)
            {
                s.World.Hp = s.World.HpMax;
                s.Combat.Hero.Hp = s.World.Hp;
                s.Tick(move, new CameraInput());
                w.Dialogue.StopSpeech();
            }
        }

        void Enter(bool original)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelObjects objects = LevelObjects.Load(fs, "wsoul", null);
            s = PlaySession.Start(fs, LevelLoader.Load(fs, "wsoul"), objects);
            s.OriginalWellSceneCamera = original;
            w = new ScriptWorld(s);
            w.Dialogue = new DialogueSystem();
            w.Engine.Flags.Set("gt_PURSUE_SKORN_TO_WSOUL", 1);
            w.EnterLevel();
            ObjectMesh models = ObjectMeshBuilder.Build(s.Level, objects, new ObModelCache(fs, "wsoul"), 0);
            s.Occluders.SetGeometry(TerrainMeshBuilder.Build(s.Level, 0), models.OneSided, models.TwoSided);
            Play(30, new MoveInput());
        }

        bool Meeting { get { return w.Widescreen && w.Engine.RunningBlock() != null && w.Engine.RunningBlock().Name == "FinalCombat"; } }

        // From outside a gate, straight in with the camera behind, until the scene starts.
        void WalkIn(float x, float y, float dx, float dy, float yawOffset)
        {
            float yaw = (float)Math.Atan2(-dx, -dy) + yawOffset;   // the eye's side of the hero
            s.Teleport(x, y, 0);
            for (int i = 0; i < 1500 && !Meeting; i++)
            {
                s.Camera.Yaw = s.Camera.GoalYaw = yaw;
                float side = yawOffset;
                MoveInput m = new MoveInput();
                m.Forward = (float)Math.Cos(side);
                m.Right = (float)Math.Sin(side);
                m.Run = true;
                Play(1, m);
            }
            Assert.True(Meeting, "the scene did not start; hero at " + s.Hero.X + "," + s.Hero.Y);
        }

        bool Sees(float x, float y, float z)
        {
            Vec3 eye = s.Camera.Eye;
            float dx = x - eye.X, dy = y - eye.Y, dz = z - eye.Z;
            int n = (int)(Math.Sqrt(dx * dx + dy * dy) / 16);
            for (int k = 1; k < n - 4; k++)
            {
                float f = k / (float)n, px = eye.X + dx * f, py = eye.Y + dy * f;
                int cell = ((int)py / 256) * s.Level.Map.Width + (int)px / 256;
                if (s.Ground.GroundHeight(px, py) > eye.Z + dz * f && !s.Occluders.IsFaded(OccluderFade.FeatureId(cell)))
                    return false;
            }
            return true;
        }

        // Ticks of the scene after its first second in which the hero / Skorn are hidden by a wall.
        void Watch(out int ticks, out int heroHidden, out int skornHidden)
        {
            ticks = heroHidden = skornHidden = 0;
            Play(60, new MoveInput());
            Fighter skorn = s.Combat.Find("SKORN");
            for (; Meeting && ticks < 1800; ticks++)
            {
                if (!Sees(s.Hero.X, s.Hero.Y, s.Hero.Z + 120)) heroHidden++;
                if (!Sees(skorn.Mover.X, skorn.Mover.Y, skorn.Mover.Z + 120)) skornHidden++;
                Play(1, new MoveInput());
            }
            output.WriteLine("hero " + (int)s.Hero.X + "," + (int)s.Hero.Y + " scene " + ticks + " hidden: hero " + heroHidden + " skorn " + skornHidden);
        }

        [GameDataTheory]
        [InlineData(7680, 3000, 0, 1, 0)]
        [InlineData(7680, 3000, 0, 1, 0.5f)]
        [InlineData(7680, 3000, 0, 1, -0.5f)]
        [InlineData(7680, 9600, 0, -1, 0)]
        [InlineData(4300, 6300, 1, 0, 0)]
        [InlineData(11000, 6300, -1, 0, 0)]
        public void BothAreSeenThroughTheScene(float x, float y, float dx, float dy, float yawOffset)
        {
            Enter(false);
            WalkIn(x, y, dx, dy, yawOffset);
            int ticks, hero, skorn;
            Watch(out ticks, out hero, out skorn);
            Assert.True(ticks > 60);
            Assert.Equal(0, hero);
            Assert.Equal(0, skorn);
            Play(90, new MoveInput());
            Assert.Equal(CameraSettings.DefaultPitch, s.Camera.Pitch, 2);   // the fight has the usual view
        }

        [GameDataFact]
        public void WithTheSwitchOffTheWallHidesSkorn()
        {
            Enter(true);
            WalkIn(7680, 3000, 0, 1, 0);
            int ticks, hero, skorn;
            Watch(out ticks, out hero, out skorn);
            Assert.Equal(CameraSettings.DefaultPitch, s.Camera.GoalPitch);
            Assert.True(skorn > ticks / 2);
        }

        [Fact]
        public void OnlyThatSceneIsChanged()
        {
            Assert.True(OriginalBugFixes.WellSceneFromAbove(false, "wsoul", "FinalCombat"));
            Assert.False(OriginalBugFixes.WellSceneFromAbove(true, "wsoul", "FinalCombat"));
            Assert.False(OriginalBugFixes.WellSceneFromAbove(false, "wsoul", "SkornDead"));
            Assert.False(OriginalBugFixes.WellSceneFromAbove(false, "wsoul1", "FinalCombat"));
        }
    }
}

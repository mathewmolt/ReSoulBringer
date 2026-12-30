// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // CamPan / CamCut / CamCentre <person>: the original searches the person table first and points the follow
    // camera at that person (g_camera_target_obj_id; 0x44e094 smoothed, 0x44e254 cut), so rockpass's
    // HR_Brig_04_Nasty (`Campan HR_FARMER_5`) pans from the hero onto the farmer at the follow distance. The rebuild
    // only knew cam.dat nodes and left the view on the hero ("camera target not found"; playtest round 2).
    public class ScriptCameraFollowTests
    {
        static void Run(ScriptWorld scripts, params string[] words)
        {
            scripts.Engine.Commands.Find(words[0], words.Length).Handler(words);
        }

        static PlaySession Session(out ScriptWorld scripts, out Fighter person)
        {
            Soulbringer.Formats.IO.GameFileSystem fs = Soulbringer.Formats.IO.GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, Soulbringer.World.LevelLoader.Load(fs, "eriv"),
                Soulbringer.Formats.Level.LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);   // no level scripts: only the commands under test run
            person = s.Combat.Spawn("CAM_TEST", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X + 1500, s.Hero.Y - 1500, 1.0f);
            for (int i = 0; i < 30; i++)
                Tick(s);
            return s;
        }

        static void Tick(PlaySession s)
        {
            s.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput());
        }

        static Vec3 LookAt(Fighter f)
        {
            return new Vec3(f.Mover.X, f.Mover.Y, f.Mover.Z + CameraSettings.TargetHeight);
        }

        static float Dist(Vec3 a, Vec3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        static float HeroDist(PlaySession s)
        {
            return Dist(s.Camera.Target, new Vec3(s.Hero.X, s.Hero.Y, s.Hero.Z + CameraSettings.TargetHeight));
        }

        [GameDataFact]
        public void CamPanToAPersonPansTheFollowCameraOntoThem()
        {
            ScriptWorld scripts;
            Fighter person;
            PlaySession s = Session(out scripts, out person);
            Assert.True(HeroDist(s) < 50);
            float yaw = s.Camera.Yaw;
            Run(scripts, "Widescreen", "TRUE");
            Run(scripts, "CamPan", "CAM_TEST");
            Assert.False(scripts.Camera.Active);   // the follow camera, not a cam.dat shot
            Assert.Same(person, scripts.Camera.Follow);
            Tick(s);
            Assert.True(Dist(s.Camera.Target, LookAt(person)) > 1000);   // a pan, not a cut
            for (int i = 0; i < 60 * 5; i++)
                Tick(s);
            Assert.True(Dist(s.Camera.Target, LookAt(person)) < 5);
            // at the follow distance and the yaw the camera had (focus_on_named_target leaves CAM_YAW as it is)
            Assert.InRange(Dist(s.Camera.Eye, s.Camera.Target), CameraSettings.BaseDistance - 2, CameraSettings.BaseDistance + 2);
            Assert.Equal(yaw, s.Camera.Yaw, 3);

            // the person dying does not hand the view back: the original's person table keeps the dead
            person.Hp = 0;
            person.Dead = true;
            Tick(s);
            Assert.True(Dist(s.Camera.Target, LookAt(person)) < 5);

            Run(scripts, "CamCut", "P");
            Assert.Null(scripts.Camera.Follow);
            Assert.True(HeroDist(s) < 1);
        }

        [GameDataFact]
        public void CamCutToAPersonJumpsThere()
        {
            ScriptWorld scripts;
            Fighter person;
            PlaySession s = Session(out scripts, out person);
            Run(scripts, "CamCut", "CAM_TEST");
            Assert.True(Dist(s.Camera.Target, LookAt(person)) < 1);
            Assert.InRange(Dist(s.Camera.Eye, s.Camera.Target), CameraSettings.BaseDistance - 2, CameraSettings.BaseDistance + 2);

            // CamCut name deg: the eye at the person's heading + deg (0x44dda8)
            Run(scripts, "CamCut", "CAM_TEST", "90");
            Assert.Equal(person.Mover.Heading + 90 * ScriptWorld.DegreesToRadians, s.Camera.Yaw, 4);

            Run(scripts, "CamCentre", "P");
            Assert.Null(scripts.Camera.Follow);
            Assert.True(HeroDist(s) < 1);
        }

        [GameDataFact]
        public void APersonNoLongerPlacedHandsTheViewBackToTheHero()
        {
            ScriptWorld scripts;
            Fighter person;
            PlaySession s = Session(out scripts, out person);
            Run(scripts, "CamCut", "CAM_TEST");
            s.Combat.Npcs.Remove(person);
            for (int i = 0; i < 60 * 5; i++)
                Tick(s);
            Assert.True(HeroDist(s) < 5);
        }
    }
}

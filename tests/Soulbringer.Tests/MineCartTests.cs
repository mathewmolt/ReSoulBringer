// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Maths;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    public class MineCartTests
    {
        readonly ITestOutputHelper output;
        public MineCartTests(ITestOutputHelper output) { this.output = output; }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            return PlaySession.Start(fs, LevelLoader.Load(fs, "diamond"), LevelObjects.Load(fs, "diamond", null));
        }

        class AudioDevice : Soulbringer.Audio.IAudio
        {
            public int Starts, Sets, Stops;
            public bool Loop, Playing;
            public float Gain, Pan;
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan)
            { Starts++; Loop=loop; Playing=true; Gain=volume; Pan=pan; return Starts; }
            public void Set(int voice,float volume,float pan) { Sets++; Gain=volume; Pan=pan; }
            public void Stop(int voice) { Stops++; Playing=false; }
            public bool IsPlaying(int voice) { return Playing; }
            public void PlayMusic(string name,bool loop,float volume) { }
            public void SetMusicVolume(float volume) { }
            public void StopMusic() { }
            public bool MusicPlaying() { return false; }
        }

        [GameDataFact]
        public void WalkingIntoCartRequiresDebugToggleButSwitchStillMovesIt()
        {
            PlaySession s = Session();
            MineCart cart = s.World.MineCarts.Carts[0];
            float x = cart.X, y = cart.Y;
            Soulbringer.DevTools.DevConsole console = new Soulbringer.DevTools.DevConsole();
            Soulbringer.DevTools.GameCommands.Register(console, s, null, new Soulbringer.DevTools.DevOptions());
            for (int mode = 0; mode < 3; mode++)
            {
                if (mode == 1) console.Submit("cartpush on");
                if (mode == 2) console.Submit("cartpush off");
                float before = cart.Y;
                s.Hero.X = cart.X + (cart.Left+cart.Right)/2;
                s.Hero.Y = cart.Y + cart.Bottom + s.Hero.Params.Radius - 8;
                float oldY = s.Hero.Y + 16;
                s.World.MineCarts.ResolveHero(s, s.Hero.X, oldY);
                Assert.Equal(x, cart.X);
                if (mode == 1) Assert.True(cart.Y < before);
                else Assert.Equal(before, cart.Y);
                Assert.False(s.World.MineCarts.Collision.Overlaps(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius-0.1f));
            }
            s.World.MineCarts.Move(s, 1, "s");
            AdvanceCarts(s, 60);
            Assert.True(cart.Y > y);
        }

        [Fact]
        public void CartSoundKeepsOneLoopAndUpdatesThreeDimensionalPlacement()
        {
            AudioDevice device = new AudioDevice();
            Soulbringer.Audio.LevelAudio audio = new Soulbringer.Audio.LevelAudio(device,
                new Soulbringer.Audio.AudioSettings(), null,null,null,null,null);
            Assert.True(audio.MoveLoop("crak1.wav",100,100));
            Assert.True(device.Loop); Assert.Equal(1,device.Starts);
            float near = device.Gain;
            Assert.True(audio.MoveLoop("CRAK1.WAV",10000,100));
            Assert.Equal(1,device.Starts); Assert.Equal(1,device.Sets); Assert.True(device.Gain < near);
            audio.StopSounds(); Assert.Equal(1,device.Stops);
            audio.MoveLoop("crak1.wav",100,100); Assert.Equal(2,device.Starts);
        }

        [GameDataFact]
        public void LeavingAndRevisitingMinesKeepsCartsWithoutCollisionOnOtherMaps()
        {
            PlaySession s = Session();
            s.World.MineCarts.Move(s,1,"s"); AdvanceCarts(s,300);
            int y = s.World.MineCarts.Carts[0].Pose.Y;
            float speed = s.World.MineCarts.Carts[0].Speed;
            s.Paused = true;
            s.Update(1,new Soulbringer.Actors.MoveInput(),new Soulbringer.Camera.CameraInput());
            Assert.Equal(y,s.World.MineCarts.Carts[0].Pose.Y);
            s.Paused = false;
            s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files,"eriv"),LevelObjects.Load(s.Files,"eriv",null),null);
            Assert.Empty(s.World.MineCarts.Carts); Assert.Empty(s.World.MineCarts.Collision.Polygons);
            byte[] otherLevel = new byte[220];
            for (int i = 168; i < 216; i++) otherLevel[i] = (byte)i;
            byte[] saved = s.World.MineCarts.Save(otherLevel);
            Assert.Equal(y,SaveBytes.GetInt(saved,12));
            Assert.Equal(172+s.Objects.Placements.Count*8,saved.Length);
            s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files,"diamond"),LevelObjects.Load(s.Files,"diamond",null),null);
            Assert.Equal(y,s.World.MineCarts.Carts[0].Pose.Y);
            Assert.Equal(speed,s.World.MineCarts.Carts[0].Speed);
            Assert.Equal(4,s.World.MineCarts.Carts[0].Direction);
        }

        [Fact]
        public void FirstVisitFlagIgnoresTemplateCartPositions()
        {
            MineCarts carts = new MineCarts();
            byte[] template = new byte[196];
            for (int i = 0; i < template.Length; i++) template[i] = 45;
            byte[] fresh = carts.Save(template);
            for (int i = 0; i < 168; i++) Assert.Equal(0,fresh[i]);
            Assert.Equal(1,SaveBytes.GetInt(fresh,fresh.Length-4));
            for (int i = 168; i < fresh.Length-4; i++) Assert.Equal(template[i],fresh[i]);
        }

        [Fact]
        public void SweptCartBodyStopsAtWallAndCanReverse()
        {
            CollisionWorld world = new CollisionWorld();
            world.AddPolygon(new float[] { 500,0, 600,0, 600,1000, 500,1000 });
            Assert.Equal(0.4f, world.SweepBox(0, 500, 100, 200, 1000, 0), 5);
            Assert.Equal(0, world.SweepBox(400, 500, 100, 200, 10, 0));
            Assert.Equal(1, world.SweepBox(400, 500, 100, 200, -10, 0));
            Assert.Equal(1, world.SweepBox(0, 1500, 100, 200, 1000, 0));
        }

        [Fact]
        public void ElectricArcUsesOriginalEndpointsJitterAndFiveTickLifeWithoutScreenFlash()
        {
            LightningStrike a = LightningStrike.CartArc(new Vec3(1,2,3), new Vec3(1000,2000,30), new Soulbringer.Atmosphere.CrtRandom(1));
            Assert.Equal(1, a.Points[0].X); Assert.Equal(30, a.Points[10].Z);
            Assert.False(a.Flashing); Assert.NotEmpty(a.Sparks);
            foreach (LightningStrike.Spark spark in a.Sparks) Assert.InRange(spark.Variant, 0, 7);
            a.Update(4.99f); Assert.False(a.Done);
            a.Update(0.02f); Assert.True(a.Done);
        }

        [GameDataFact]
        public void SessionAgesCartSparksOnRealClockAndPausesThem()
        {
            PlaySession s = Session();
            LightningStrike arc = LightningStrike.CartArc(new Vec3(1,2,3), new Vec3(1000,2000,30), s.FxRandom);
            s.Strikes.Add(arc);
            for (int i = 0; i < 8; i++)
                s.Update(PlaySession.TickSeconds, new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Contains(arc, s.Strikes); // 133 ms: the 1.5x gameplay clock would have expired it.
            Assert.InRange(arc.Age, 4.44f, 4.45f);
            s.Paused = true;
            s.Update(1, new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.InRange(arc.Age, 4.44f, 4.45f);
            s.Paused = false;
            for (int i = 0; i < 2; i++)
                s.Update(PlaySession.TickSeconds, new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.DoesNotContain(arc, s.Strikes);
        }

        [GameDataFact]
        public void ReversingCartDeceleratesThroughZeroAndEveryTriggerRectangleIsActive()
        {
            PlaySession s = Session();
            ScriptWorld script = new ScriptWorld(s);
            script.Engine.LoadFile("diamond.s");
            int rectangles = 0;
            foreach (AreaRecord area in s.Objects.Areas)
            {
                if (!area.Name.StartsWith("cart", StringComparison.Ordinal) || area.Name.Length != 6) continue;
                int number = area.Name[4]-'0';
                byte expected;
                switch (area.Name[5])
                {
                    case 'n': expected = 1; break;
                    case 'e': expected = 2; break;
                    case 's': expected = 4; break;
                    case 'w': expected = 8; break;
                    default: continue;
                }
                foreach (int[] rect in area.Rects)
                {
                    s.World.MineCarts.Saved = null;
                    s.World.MineCarts.Bind(s);
                    s.Hero.X = (rect[0]+rect[2])/2;
                    s.Hero.Y = (rect[1]+rect[3])/2;
                    script.Engine.RunBlock(script.Engine.FindVig("cart-logic"));
                    Assert.Equal(expected, s.World.MineCarts.Carts[number-1].Direction);
                    rectangles++;
                }
            }
            Assert.True(rectangles > 12); // Includes all disjoint rectangles of carts 2, 3 and 6.
            s.World.MineCarts.Saved = null;
            s.World.MineCarts.Bind(s);
            s.World.MineCarts.Move(s,1,"s");
            AdvanceCarts(s,120);
            MineCart cart = s.World.MineCarts.Carts[0];
            float speed = cart.Speed, y = cart.Y;
            s.World.MineCarts.Move(s,1,"n");
            Assert.Equal(speed, cart.Speed);
            s.World.MineCarts.Update(s,PlaySession.TickSeconds);
            Assert.True(cart.Speed > 0 && cart.Speed < speed);
            Assert.True(cart.Y > y);
            AdvanceCarts(s,240);
            Assert.True(cart.Speed < 0);
        }

        [GameDataFact]
        public void AllTwelveShippedFloorTriggersCommandTheirCartAndReachTrackEnds()
        {
            PlaySession s = Session();
            Assert.Equal(7, s.World.MineCarts.Carts.Count);
            ScriptWorld script = new ScriptWorld(s);
            script.Engine.LoadFile("diamond.s");
            int[] numbers = { 1, 2, 3, 4, 6, 7 };
            string shippedObjects = s.Objects.ToJson();
            float[] ends = { 696,16355,4350,10214,4332,2573,31404,10168,31153,12525,11012,14362.072f };
            int endpoint = 0;
            foreach (int number in numbers)
            {
                string dirs = number == 1 || number == 2 || number == 7 ? "ns" : "ew";
                foreach (char dir in dirs)
                {
                    s.World.MineCarts.Saved = null;
                    s.World.MineCarts.Bind(s);
                    MineCart cart = s.World.MineCarts.Carts[number-1];
                    Assert.NotNull(cart.Pose); Assert.NotNull(cart.Body); Assert.True(cart.Body.CanMove);
                    AreaRecord area = s.Objects.Areas.Find(a => a.Name == "cart" + number + dir);
                    Assert.NotNull(area);
                    int[] rect = area.Rects[0];
                    s.Hero.X = (rect[0]+rect[2])/2; s.Hero.Y = (rect[1]+rect[3])/2;
                    s.Sounds.Clear(); s.Strikes.Clear();
                    script.Engine.RunBlock(script.Engine.FindVig("cart-logic"));
                    script.Engine.Tick(0.5,0.75);
                    byte expected = dir == 'n' ? (byte)1 : dir == 'e' ? (byte)2 : dir == 's' ? (byte)4 : (byte)8;
                    Assert.Equal(expected, cart.Direction);
                    Assert.Equal(2, s.Strikes.Count);
                    // diamond's VIG Throb also starts the slaver stone's PlayLoopSFXArea loop on the trigger pass
                    Assert.Single(s.Sounds, r => !r.Loop);
                    s.World.MineCarts.Move(s,number,dir.ToString());
                    Assert.Equal(2,s.Strikes.Count); Assert.Single(s.Sounds, r => !r.Loop);
                    float x = cart.X, y = cart.Y;
                    // North/east can begin against an endpoint; reverse directions must travel the full track.
                    for (int i = 0; i < 18000; i++)
                    {
                        s.World.MineCarts.Update(s, PlaySession.TickSeconds);
                        s.Sounds.Clear(); s.Strikes.Clear();
                    }
                    output.WriteLine("cart {0} {1}: {2},{3} -> {4},{5}", number, dir, x,y,cart.X,cart.Y);
                    Assert.InRange(Math.Abs(cart.Speed), 255.9f,256);
                    if (dir == 's' || dir == 'w') Assert.True(Math.Abs(cart.X-x)+Math.Abs(cart.Y-y)>100);
                    if (dirs == "ns") Assert.Equal(x, cart.X); else Assert.Equal(y, cart.Y);
                    Assert.InRange(dirs == "ns" ? cart.Y : cart.X, ends[endpoint]-2, ends[endpoint]+2);
                    endpoint++;
                    float endX = cart.X, endY = cart.Y;
                    for (int i = 0; i < 60; i++) s.World.MineCarts.Update(s, PlaySession.TickSeconds);
                    Assert.InRange(Math.Abs(cart.X-endX)+Math.Abs(cart.Y-endY),0,0.01f);
                }
            }
            Assert.Equal(shippedObjects,s.Objects.ToJson());
        }

        static void AdvanceCarts(PlaySession s, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                s.World.MineCarts.Update(s, PlaySession.TickSeconds);
                s.Sounds.Clear(); s.Strikes.Clear();
            }
        }

        [GameDataFact]
        public void CartInterlocksReleaseTheStoneAndOpenTheSecretDoorThroughShippedVignettes()
        {
            PlaySession s = Session();
            ScriptWorld script = new ScriptWorld(s);
            script.Engine.LoadFile("diamond.s");
            MineCarts carts = s.World.MineCarts;
            carts.Move(s,4,"w"); AdvanceCarts(s,6000);
            output.WriteLine("pushed free cart5 to " + carts.Carts[4].X);
            Assert.True(carts.Carts[4].X < 15500);
            carts.Move(s,1,"s"); AdvanceCarts(s,8000);
            output.WriteLine("stone cart1 at " + carts.Carts[0].X + "," + carts.Carts[0].Y);
            bool known;
            Assert.True(script.Query("CARTINAREA-0-slaver_stone", out known)); Assert.True(known);
            script.Engine.RunBlock(script.Engine.FindVig("WatchTheStone"));
            Assert.True(script.Engine.Flags.Has("gd_SHOWING_STONE"));
            script.Engine.Skipping = true;
            script.Engine.RunBlock(script.Engine.FindVig("SmashTheStone"));
            for (int i = 0; i < 100; i++) { script.FastForward(); script.Engine.Tick(0.1,0.15); }
            Assert.True(script.Engine.Flags.Has("gg_SMASHED_STONE"));
            Assert.True(script.Engine.Flags.Has("mj_FREED_FARMERS"));
            script.Engine.DropRunning();
            carts.Move(s,4,"w"); carts.Move(s,6,"w"); AdvanceCarts(s,6000);
            // dcart is the key-locked gate, not the free cart5. Unlock/open it using the normal door state.
            s.SetDoorsByName("dcart", Soulbringer.Interaction.DoorState.Open);
            carts.Move(s,7,"s"); AdvanceCarts(s,8000);
            output.WriteLine("idol cart7 at " + carts.Carts[6].Y);
            Assert.True(script.Query("CARTINAREA-6-idol_door", out known));
            script.Engine.Skipping = true;
            script.Engine.RunBlock(script.Engine.FindVig("WatchTheOpening"));
            for (int i = 0; i < 100; i++) { script.FastForward(); script.Engine.Tick(0.1,0.15); }
            Assert.True(script.Engine.Flags.Has("gd_OPENED_SECRET"));
            Assert.True(s.Doors.Find("didol").IsOpen());
        }

        [GameDataFact]
        public void SaveServiceResumesMovingCartsEffectsAndPuzzleFlagsInOriginalFiles()
        {
            PlaySession s = Session();
            SaveGameFiles sample = null;
            SaveGameFiles fallback = null;
            foreach (string dir in SaveFormatTests.SampleDirs())
            {
                SaveGameFiles candidate = SaveGameFiles.ReadDirectory(dir);
                if (fallback == null) fallback = candidate;
                if (!string.Equals(candidate.Main.LevelName(), "diamond", StringComparison.OrdinalIgnoreCase)) continue;
                sample = candidate; break;
            }
            if (sample != null)
            {
                WorldState loaded = WorldState.NewGame(s.Files);
                OriginalSave.Load(sample, s.Items, loaded);
                s.LoadWorld(loaded); s.EnterPendingLevel((GameFileSystem)s.Files);
                Assert.Equal(sample.Main.Mines, s.World.MineCarts.Save(sample.Main.Mines));
            }
            else
            {
                Assert.NotNull(fallback);
                s.World.Base = fallback;
            }
            MineCarts carts = s.World.MineCarts;
            // Start from the shipped layout to exercise a save in motion rather than an endpoint.
            carts.Saved = null; carts.Bind(s);
            carts.Move(s,1,"s"); AdvanceCarts(s,300);
            carts.Effects();
            s.World.Flags.Add("gd_SHOWING_STONE", 0);
            string tmp = Path.Combine(Path.GetTempPath(), "sb-carts-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService service = new SaveService { SaveDir = tmp };
                string error;
                Assert.True(service.Save(s,5,"minecart in motion",out error), error);
                SaveGameFiles written = SaveGameFiles.ReadDirectory(Path.Combine(tmp,"save5"));
                Assert.Equal(172+s.Objects.Placements.Count*8,written.Main.Mines.Length);
                Assert.Contains(written.Main.Particles, MineCarts.IsCartEmitter);
                WorldState w = service.Load(s.Files,s.Items,5,out error);
                Assert.NotNull(w);
                PlaySession fresh = Session(); fresh.LoadWorld(w); fresh.EnterPendingLevel((GameFileSystem)fresh.Files);
                Assert.True(fresh.World.Flags.Has("gd_SHOWING_STONE"));
                MineCart a = carts.Carts[0], b = fresh.World.MineCarts.Carts[0];
                Assert.Equal(a.Pose.Y,b.Pose.Y); Assert.Equal(a.Speed,b.Speed); Assert.Equal(a.Direction,b.Direction);
                Assert.NotEmpty(fresh.World.MineCarts.Emitters);
                float before = b.Y;
                for (int i = 0; i < 4; i++) fresh.World.MineCarts.Update(fresh,PlaySession.TickSeconds);
                Assert.True(b.Y > before);
                Assert.NotEmpty(fresh.Strikes);
            }
            finally { if (Directory.Exists(tmp)) Directory.Delete(tmp,true); }
        }

        [GameDataFact]
        public void CartBodyPushesAndHurtsHeroButDoesNotCarryHim()
        {
            PlaySession s = Session(); MineCart cart = s.World.MineCarts.Carts[0];
            s.Invulnerable = false; s.Combat.BypassArmour = true;
            s.Hero.X = cart.X + (cart.Left+cart.Right)/2;
            s.Hero.Y = cart.Y + cart.Bottom + s.Hero.Params.Radius - 2;
            s.Hero.Z = s.Ground.GroundHeight(s.Hero.X,s.Hero.Y);
            float z = s.Hero.Z, y = s.Hero.Y;
            cart.Moving = true;
            s.World.MineCarts.ResolveHero(s,s.Hero.X,s.Hero.Y);
            Assert.Equal(70,s.Combat.Hero.Hp);
            Assert.True(s.Hero.Y > y);
            Assert.Equal(z,s.Hero.Z);
        }

        // 0x5344b0 -> 0x45ac40 -> 0x45ce20 with armour kind 1 (0x45ac40 pushes the constant 1 for every caller): the
        // chest piece (Equip[3]) takes the 18/20 wear and the robe 2/20; the helmet (kind 0, the rebuild's old choice)
        // is untouched.
        [GameDataFact]
        public void CartContactUsesTheChestArmour()
        {
            PlaySession s = Session();
            s.Invulnerable = false;
            Soulbringer.Items.Inventory inv = s.World.Player;
            Soulbringer.Items.Item helm = new Soulbringer.Items.Item { Def = new Soulbringer.Formats.Items.ItemDef
                { Name = "helm", BodySlot = 6, Armour = 40, MaxCondition = 1000,
                Resist = new float[] { 1, 1, 1 } }, Condition = 1000 };
            Soulbringer.Items.Item chest = new Soulbringer.Items.Item { Def = new Soulbringer.Formats.Items.ItemDef
                { Name = "chest", BodySlot = 8, Armour = 40, MaxCondition = 1000,
                Resist = new float[] { 1, 1, 1 } }, Condition = 1000 };
            inv.Equip[1] = helm;
            inv.Equip[3] = chest;
            Assert.Equal(1, Soulbringer.Combat.CombatSystem.CartHitArmourKind);
            for (int i = 0; i < 10; i++)
            {
                s.Combat.Hero.Hp = s.World.Hp = 70;
                s.Combat.CartHit(s.Combat.Hero);
            }
            Assert.Equal(1000, helm.Condition);
            Assert.True(chest.Condition < 1000, "the chest piece wears");
        }

        [GameDataFact]
        public void ActiveCartEffectsUseModelVerticesAndPersistDirectionSpeedAndPosition()
        {
            PlaySession s = Session();
            MineCarts carts = s.World.MineCarts;
            carts.Move(s, 1, "s");
            for (int i = 0; i < 300; i++) { carts.Update(s, PlaySession.TickSeconds); s.Sounds.Clear(); }
            s.Strikes.Clear(); carts.Effects();
            for (int i = 0; i < 4; i++) carts.Update(s, PlaySession.TickSeconds);
            Assert.Single(s.Strikes);
            Assert.False(s.Strikes[0].Flash);
            byte[] originalTail = new byte[220];
            for (int i = 168; i < originalTail.Length-4; i++) originalTail[i] = (byte)i;
            byte[] saved = carts.Save(originalTail);
            Assert.Equal(4, saved[2]);
            Assert.Equal(carts.Carts[0].Speed, SaveBytes.GetFloat(saved,4));
            Assert.Equal(172+s.Objects.Placements.Count*8,saved.Length);
            // cart placement collision centres, not the template level's unrelated words
            MineCart cart = carts.Carts[0];
            Assert.Equal(cart.Body.CentreX,SaveBytes.GetInt(saved,168+cart.Placement*8));
            Assert.Equal(cart.Body.CentreY,SaveBytes.GetInt(saved,172+cart.Placement*8));
            PlaySession restored = Session();
            restored.World.MineCarts.Saved = saved;
            restored.World.MineCarts.Bind(restored);
            MineCart c = restored.World.MineCarts.Carts[0];
            Assert.Equal(carts.Carts[0].Pose.Y, c.Pose.Y);
            Assert.Equal(carts.Carts[0].Direction, c.Direction);
            Assert.Equal(carts.Carts[0].Speed, c.Speed);
            Assert.Equal(saved, restored.World.MineCarts.Save(saved));
            var particles = new System.Collections.Generic.List<byte[]>();
            carts.StoreEffects(particles);
            Assert.Single(particles); Assert.True(MineCarts.IsCartEmitter(particles[0]));
            restored.World.MineCarts.LoadEffects(particles);
            restored.World.MineCarts.StoreEffects(particles);
            Assert.Equal(carts.Emitters[0], particles[0]);
            float before = c.Y;
            restored.World.MineCarts.Update(restored, PlaySession.TickSeconds);
            Assert.True(c.Y > before);
        }
    }
}

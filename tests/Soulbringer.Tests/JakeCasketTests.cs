// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class JakeCasketTests
    {
        static void Tick(PlaySession play, ScriptWorld scripts)
        {
            scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
            play.Tick(new MoveInput(), new CameraInput());
        }

        class FlatGround : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 100; }
        }

        [Fact]
        public void CarranRisesStopsAndExplodesOnceIntoThirtyTwoParticles()
        {
            Soulbringer.Fx.CarranEffect effect = new Soulbringer.Fx.CarranEffect();
            effect.Appear(200, 300, 100);
            Assert.Equal(150, effect.Height);
            for (int i = 0; i < 600; i++) effect.Update(0.03f, new FlatGround());
            Assert.Equal(400, effect.Height);
            float heading = effect.Heading;
            effect.Update(0.3f, new FlatGround());
            Assert.Equal(heading, effect.Heading);
            effect.Explode();
            Assert.False(effect.Visible);
            int count = 0;
            foreach (Soulbringer.Fx.CarranParticle particle in effect.Particles)
                if (particle.TextureRow == 1) count++;
            Assert.Equal(32, count);
            effect.Explode();
            int after = 0;
            foreach (Soulbringer.Fx.CarranParticle particle in effect.Particles)
                if (particle.TextureRow == 1) after++;
            Assert.Equal(count, after);
            for (int i = 0; i < 200; i++) effect.Update(0.03f, new FlatGround());
            Assert.Empty(effect.Particles);
        }

        [SampleSaveFact("start/save/save2")]
        public void AuthoredOpeningPlacesCasketRevealsHeadAwardsKeyAndPersists()
        {
            Opening(false);
        }

        [SampleSaveFact("start/save/save2")]
        public void SkippingOpeningStillConsumesCasketAndPersistsReward()
        {
            Opening(true);
        }

        static void Opening(bool skip)
        {
            ScriptWorld scripts;
            PlaySession play = PersonControlTests.Enter("jake", out scripts, "ce_JAKE");
            PersonControlTests.Settle(play, scripts);
            play.World.Flags.Set("gt_JAKE_SEEN_CASKET", 1);
            Assert.True(play.World.Player.Give(Item.Create(play.Items.Find("casket"), "casket", 1)));
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string saveDir = Path.Combine(SampleSaves.Dir(), "start", "save", "save2");
            SaveGameFiles files = SaveGameFiles.ReadDirectory(saveDir);
            // Save while still owned, then overwrite those same records after the opening.
            OriginalSave.Apply(play.World, files, null);
            int casketIndex = -1;
            foreach (Item item in play.World.Player.Backpack)
                if (item != null && item.Def.Name == "casket") casketIndex = item.SaveIndex;
            Assert.True(casketIndex >= 0);
            List<string> commands = new List<string>();
            bool sound = false;
            // Observe the real handlers, including the frame notification's nested DropCasket block.
            string[] observed = { "SetObjInLeftHand", "Capture", "SetNoObjInLeftHand", "DeleteObjectsInBackpackWithID",
                "Reveal", "FX_Carran_head_appears", "DeleteObjectsInWorldWithID", "FX_Carran_head_explodes", "AwardOb" };
            foreach (string name in observed)
                foreach (ScriptCommand command in scripts.Engine.Commands.Commands[name])
                {
                    ScriptHandler original = command.Handler;
                    command.Handler = words => {
                        commands.Add(string.Join(" ", words));
                        ScriptWait result = original(words);
                        foreach (SoundRequest request in play.Sounds)
                            if (request.Index == 0x2d0) sound = true;
                        return result;
                    };
                }
            scripts.Engine.RunBlock(scripts.Engine.FindVig("TalkToJake"));
            bool captured = false, held = false, removedAtNotify = false, head = false, burst = false;
            for (int i = 0; i < 16000; i++)
            {
                if (scripts.Dialogue.Choosing)
                {
                    int pick = 0;
                    for (int j = 0; j < scripts.Dialogue.Choices.Count; j++)
                        if (scripts.Dialogue.Choices[j].Tag == 2) pick = j;
                    scripts.Dialogue.Pick(pick);
                }
                if (skip && held) scripts.Skip();
                Tick(play, scripts);
                if (scripts.Hero != null && scripts.Hero.Capture == scripts.CaptureClip("cM_OBJ_FROM_BKPK_2H_TABLE_PLACE") &&
                    scripts.Hero.Task == ScriptTask.Capture)
                {
                    captured = true;
                    if (scripts.Hero.LeftHand != null)
                    {
                        held = true;
                        Assert.True(play.World.Player.Has("casket"));
                        Assert.True(play.HeroAnim.Player.Time < 553, "time=" + play.HeroAnim.Player.Time + " commands=" + string.Join("; ", commands) + " LOG=" + string.Join("; ", scripts.Engine.Log));
                    }
                    else if (!play.World.Player.Has("casket")) removedAtNotify = true;
                }
                if (!play.World.Player.Has("casket") && held) removedAtNotify = true;
                if (scripts.Carran.Visible) head = true;
                foreach (Soulbringer.Fx.CarranParticle particle in scripts.Carran.Particles)
                    if (particle.TextureRow == 1) burst = true;
                foreach (SoundRequest request in play.Sounds)
                    if (request.Index == 0x2d0) sound = true;
                if (play.World.Flags.Has("f_JAKE_DEAD") && !scripts.Engine.Busy()) break;
            }
            Assert.True(captured, "capture: " + string.Join("; ", commands) + " LOG " + string.Join("; ", scripts.Engine.Log)); Assert.True(held, "held"); Assert.True(removedAtNotify, "notify");
            if (!skip) { Assert.True(head); Assert.True(burst); }
            Assert.True(sound);
            Assert.False(play.World.Player.Has("casket"));
            Assert.True(play.World.Player.Has("jakes_key"));
            Assert.True(play.World.Flags.Has("f_JAKE_DEAD"));
            Assert.Null(scripts.Hero.LeftHand);
            CasketPaperDollTests.AssertDoll(play.World.Player, play.Items);
            string[] opening = {
                "SetObjInLeftHand P casket", "Capture P cM_OBJ_FROM_BKPK_2H_TABLE_PLACE notify 550 DropCasket",
                "SetNoObjInLeftHand P", "DeleteObjectsInBackpackWithID P casket", "Reveal casket casket",
                "FX_Carran_head_appears pCARRAN", "DeleteObjectsInWorldWithID casket",
                "FX_carran_head_explodes pCARRAN", "AwardOb P jakes_key Jakes key" };
            int previous = -1;
            foreach (string command in opening)
            {
                int index = commands.IndexOf(command);
                Assert.True(index > previous, command + " missing or out of order: " + string.Join("; ", commands));
                previous = index;
            }
            Assert.Single(commands.FindAll(c => c == "DeleteObjectsInBackpackWithID P casket"));
            foreach (Item item in play.World.MapItems)
                Assert.False(item.Def.Name == "casket");

            OriginalSave.Apply(play.World, files, null);
            WorldState restored = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai), play.Items, restored);
            Assert.False(restored.Player.Has("casket"));
            Assert.True(restored.Player.Has("jakes_key"));
            Assert.True(restored.Flags.Has("f_JAKE_DEAD"));
            CasketPaperDollTests.AssertDoll(restored.Player, play.Items);
            foreach (Item item in restored.MapItems) Assert.False(item.Def.Name == "casket");
        }
    }
}

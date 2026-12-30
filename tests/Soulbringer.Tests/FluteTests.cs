// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The flute (actions 43, 60..64) and the read screen's script hook (contract, flutescroll).
    // Spec: docs/mechanics/hud-actions.md A3, docs/mechanics/scrolls.md (text-only papers).
    public class FluteTests
    {
        static PlaySession Session(string level = "eriv")
        {
            var fs = GameFileSystem.FromEnvironment();
            var s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            s.Combat.Npcs.Clear();
            return s;
        }

        static ActionDef Action(PlaySession s, int id)
        {
            foreach (var a in s.Items.Actions.All) if (a.Id == id) return a;
            throw new Exception("Missing action " + id);
        }

        static void TickCast(PlaySession s, int ticks = 600)
        {
            for (int i = 0; i < ticks; i++) {
                s.Combat.Think(1f / 60); s.HeroAnim.Tick(1f / 60, s.Hero); s.Combat.AfterHero();
            }
        }

        static void Give(PlaySession s, string template, int slot = 0)
        {
            s.World.Player.Backpack[slot] = Item.Create(s.Items.Find(template), "", 1);
        }

        static ScriptWorld CommonScripts(PlaySession s)
        {
            var script = new ScriptWorld(s);
            Assert.NotNull(script.Engine.LoadFile("common.s"));
            return script;
        }

        static bool HasSound(PlaySession s, int index)
        {
            foreach (SoundRequest r in s.Sounds) if (r.Index == index) return true;
            return false;
        }

        [GameDataFact]
        public void FluteLinesAreTheShippedTunesWithTheirClips()
        {
            var s = Session();
            int[] ids = { 43, 60, 61, 62, 63, 64 };
            string[] labels = { "act089", "act089", "act029", "act096", "act075", "act055" };
            string[] clips = { "RNmedc1", "RNmedc1", "RNmedc2", "RNmedc2", "RNmedb1", "RNmedc2" };
            for (int i = 0; i < ids.Length; i++) {
                ActionDef a = Action(s, ids[i]);
                Assert.Equal(ids[i] == 43 ? "dummyflute" : "flute", a.Item);
                Assert.Equal(labels[i], a.LabelKey);
                Assert.Equal(clips[i], a.Anim);
                Assert.Equal(160, a.Word1C);
                Assert.Equal(0, a.TargetMode);
                Assert.Equal(0, a.Cost);
                Assert.Equal(HudActionKind.Flute, HudItems.KindOf(a));
                Assert.Null(KeyUse.DoorOf(a.Id));
            }
            Assert.Equal(5, s.Items.Actions.ForItem("flute").Count);
        }

        [GameDataFact]
        public void EachFluteTunePlaysItsSoundAndPostsItsMessageAtTheRelease()
        {
            string[] messages = { null, null, "FLUTE1", "FLUTE2", "FLUTE3", "FLUTE4" };
            int[] ids = { 43, 60, 61, 62, 63, 64 };
            for (int i = 0; i < ids.Length; i++) {
                int id = ids[i];
                var s = Session(); new ScriptWorld(s);
                Give(s, Action(s, id).Item);
                Assert.True(HudActions.Run(s, Action(s, id)), "flute action " + id);
                // the tune starts with the clip: wavs.dat WAV_SA<id> = 0x32 + 2 * id (flute1..flute5.wav)
                Assert.True(HasSound(s, 0x32 + 2 * id), "tune sound of " + id);
                Assert.Empty(s.Script.Engine.Messages.Queue);   // nothing before the release frame
                TickCast(s);
                if (messages[i] == null)
                    Assert.Empty(s.Script.Engine.Messages.Queue);
                else
                    Assert.Equal(new[] { messages[i] }, s.Script.Engine.Messages.Queue.ToArray());
                Assert.Equal(1, s.World.Player.Count(Action(s, id).Item));   // never consumed
                Assert.False(HasSound(s, 0x33 + 2 * id));   // no release sound past id 0x31 (0x41a878)
            }
        }

        // B_ at frame 0 (0x4180c0 -> 0x41bbec) puts the flute in the hero's second hand (+0x17c, the SetObjInLeftHand
        // slot); the clip's end flushes E_ (0x418060 -> 0x41bb44) and puts it away.
        [GameDataFact]
        public void TheFluteIsInHandForTheTuneAndPutAwayAfter()
        {
            var s = Session(); var scripts = new ScriptWorld(s);
            Give(s, "flute", 3);
            Item flute = s.World.Player.Backpack[3];
            Assert.True(scripts.Hero == null || scripts.Hero.LeftHand == null);
            Assert.True(HudActions.Run(s, Action(s, 62)));
            Assert.Same(flute, scripts.Hero.LeftHand);
            TickCast(s, 60);
            Assert.NotNull(s.Combat.Hero.Casting);
            Assert.Same(flute, scripts.Hero.LeftHand);   // still playing
            TickCast(s);
            Assert.Null(s.Combat.Hero.Casting);
            Assert.Null(scripts.Hero.LeftHand);

            // lost mid-tune: detaching the held item clears the slot (0x48a9e8)
            Assert.True(HudActions.Run(s, Action(s, 62)));
            Assert.Same(flute, scripts.Hero.LeftHand);
            s.World.Player.Backpack[3] = null;
            TickCast(s, 1);
            Assert.Null(scripts.Hero.LeftHand);
        }

        [GameDataFact]
        public void FluteNeedsTheFluteCarriedAndAnIdleLivingHero()
        {
            var s = Session(); new ScriptWorld(s);
            Assert.False(HudActions.Run(s, Action(s, 62)));
            Give(s, "flute");
            Assert.True(HudActions.Run(s, Action(s, 62)));
            Assert.False(HudActions.Run(s, Action(s, 63)));   // still playing the first tune
            s.World.Player.Backpack[0] = null;   // lost before the release frame: no message
            TickCast(s);
            Assert.Empty(s.Script.Engine.Messages.Queue);
        }

        [GameDataFact]
        public void ReadingTheContractAddsWarnAshOnce()
        {
            var s = Session(); CommonScripts(s);
            Give(s, "contract");
            Item contract = s.World.Player.Backpack[0];
            Assert.Equal("ReadAboutContract", ReadScreen.VignetteFor("contract"));
            Assert.True(ReadScreen.Open(s, contract));
            Assert.NotNull(s.World.Quests.Find("ql024"));
            Assert.True(s.World.Flags.Has("gt_READ_ASSASSIN_DOC"));
            Assert.Single(s.World.Quests.Entries);
            s.World.Quests.Delete("ql024");
            Assert.True(ReadScreen.Open(s, contract));   // the screen runs it every time; the VIG guards itself
            Assert.Null(s.World.Quests.Find("ql024"));
        }

        [GameDataFact]
        public void ReadingTheContractAfterWarningAshAddsNothing()
        {
            var s = Session(); CommonScripts(s);
            s.World.Flags.Add("f_ASH_WARNED", 0);
            Give(s, "contract");
            Assert.True(ReadScreen.Open(s, s.World.Player.Backpack[0]));
            Assert.Null(s.World.Quests.Find("ql024"));
            Assert.False(s.World.Flags.Has("gt_READ_ASSASSIN_DOC"));
        }

        [GameDataFact]
        public void ReadingTheFluteScrollSwapsTheDummyFluteForTheFlute()
        {
            var s = Session(); CommonScripts(s);
            Give(s, "flutescroll", 0);
            Item scroll = s.World.Player.Backpack[0];
            // without the dummy flute: nothing, and the flag stays clear for a later read
            Assert.True(ReadScreen.Open(s, scroll));
            Assert.Equal(0, s.World.Player.Count("flute"));
            Assert.False(s.World.Flags.Has("gt_READ_FLUTE_DOC"));
            Give(s, "dummyflute", 1);
            Assert.True(ReadScreen.Open(s, scroll));
            Assert.Equal(0, s.World.Player.Count("dummyflute"));
            Assert.Equal(1, s.World.Player.Count("flute"));
            Assert.Equal(1, s.World.Player.Count("flutescroll"));   // the paper stays
            Assert.True(s.World.Flags.Has("gt_READ_FLUTE_DOC"));
            Give(s, "dummyflute", 2);
            Assert.True(ReadScreen.Open(s, scroll));   // once only
            Assert.Equal(1, s.World.Player.Count("dummyflute"));
            Assert.Equal(1, s.World.Player.Count("flute"));
        }

        // A right click on the contract in the inventory opens its info screen and runs the hook (UiFlow wires it to
        // ReadScreen.Open in the host, as ui_gfx_cmd_click_dispatch 0x62fba0 -> 0x62fe14).
        [GameDataFact]
        public void OpeningTheInfoScreenInTheInventoryReadsTheContract()
        {
            var s = Session(); CommonScripts(s);
            Give(s, "contract");
            var inv = new Soulbringer.Ui.InventoryScreen(s.World.Player, s.Items);
            Item opened = null;
            inv.InfoOpened = delegate(Item it) { opened = it; ReadScreen.Open(s, it); };
            Soulbringer.Ui.UiRect r = Soulbringer.Ui.InventoryScreen.Cell(0);
            var right = new Soulbringer.Ui.UiInput();
            right.PointerX = (r.X0 + r.X1) / 2;
            right.PointerY = (r.Y0 + r.Y1) / 2;
            right.RightClick = true;
            inv.Handle(right);
            Assert.NotNull(inv.Info);
            Assert.Same(s.World.Player.Backpack[0], opened);
            Assert.NotNull(s.World.Quests.Find("ql024"));
        }

        [GameDataFact]
        public void OtherPapersRunNoVignette()
        {
            var s = Session(); CommonScripts(s);
            Give(s, "journal4");
            Assert.Null(ReadScreen.VignetteFor("journal4"));
            Assert.False(ReadScreen.Open(s, s.World.Player.Backpack[0]));
        }

        [GameDataFact]
        public void TheSecondTuneAtTheWellSummonsTheChimera()
        {
            var s = Session("well");
            var script = new ScriptWorld(s); script.EnterLevel(); script.Engine.DropRunning();
            s.World.Flags.Remove("gt_CUE_CULTIST_ATTACK");   // the cultists' ambush (MeetCultists) is over
            Give(s, "flute");
            // away from the well the message is posted and read by nobody
            s.Teleport(1000, 1000, 0);
            Assert.True(HudActions.Run(s, Action(s, 62))); TickCast(s);
            for (int i = 0; i < 10; i++) script.Tick(.03f, .045f);
            Assert.False(s.World.Flags.Has("gt_PLAYED_FLUTE_TUNE_2"));
            Assert.Empty(script.Engine.Messages.Queue);
            // at the well: FluteTune_2 -> SummonChimera
            AreaRecord near = null;
            foreach (AreaRecord r in s.Objects.Areas)
                if (string.Equals(r.Name, "NEAR_WELL", StringComparison.OrdinalIgnoreCase)) near = r;
            Assert.NotNull(near);
            int[] q = near.Rects[0];
            s.Teleport((q[0] + q[2]) * 0.5f, (q[1] + q[3]) * 0.5f, 0);
            Assert.True(HudActions.Run(s, Action(s, 62))); TickCast(s);
            script.Engine.Skipping = true;
            for (int i = 0; i < 600; i++) script.Tick(.03f, .045f);
            Assert.True(s.World.Flags.Has("gt_PLAYED_FLUTE_TUNE_2"));
            Assert.True(s.World.Flags.Has("gt_PLAYED_FLUTE_TUNE_3"));
            Assert.True(s.World.Flags.Has("gt_P_V_CHIMERA"));
            Assert.True(s.World.Flags.Has("f_CHIMERA_AT_WELL"));
            Fighter chimera = null;
            foreach (Fighter f in s.Combat.Npcs)
                if (string.Equals(f.Name, "CHIMERA", StringComparison.OrdinalIgnoreCase)) chimera = f;
            Assert.NotNull(chimera);
            Assert.Equal(1250, chimera.Hp);
        }

        // OB-017: the hero on Jaard's Well platform (where the playtest hero stood, 2026-12-06: cell 103 x 22, the
        // platform ring west of the shaft) plays tune 2. Fixed, the platform is NEAR_WELL: FluteTune_2 -> SummonChimera.
        // Off, as in the original, the message is read by nobody. Either way the shaft stays solid.
        const float PlatformX = 26591, PlatformY = 5879;

        static Fighter PlayTune2OnThePlatform(PlaySession s, ScriptWorld script, bool expectNearWell)
        {
            s.World.Flags.Remove("gt_CUE_CULTIST_ATTACK");   // the cultists' ambush (MeetCultists) is over
            Give(s, "flute");
            s.Teleport(PlatformX, PlatformY, 0);
            bool known;
            Assert.Equal(expectNearWell, script.Query("INAREA-P-NEAR_WELL", out known));
            Assert.True(known);
            Assert.True(HudActions.Run(s, Action(s, 62))); TickCast(s);
            Assert.InRange(s.Hero.X, 26368, 27391);   // still on the platform when the tune ends
            Assert.InRange(s.Hero.Y, 5376, 6399);
            Assert.Equal(expectNearWell, script.Query("INAREA-P-NEAR_WELL", out known));
            script.Engine.Skipping = true;
            for (int i = 0; i < 600; i++) script.Tick(.03f, .045f);
            Fighter chimera = null;
            foreach (Fighter f in s.Combat.Npcs)
                if (string.Equals(f.Name, "CHIMERA", StringComparison.OrdinalIgnoreCase)) chimera = f;
            return chimera;
        }

        static void ShaftIsSolid(PlaySession s)
        {
            const float R = 32;
            // east from the platform's west side: stops at the shaft's west wall (x 26624)
            float x = 26368 + 128, y = 5632 + 178;
            s.Collision.MoveAndSlide(ref x, ref y, R, 1000, 0);
            Assert.InRange(x, 26624 - R - 1, 26624 - R + 0.01f);
            // south from the platform's north side: stops at the shaft's north wall (y 5632)
            x = 26624 + 178; y = 5376 + 128;
            s.Collision.MoveAndSlide(ref x, ref y, R, 0, 1000);
            Assert.InRange(y, 5632 - R - 1, 5632 - R + 0.01f);
        }

        [GameDataFact]
        public void OB017FluteOnTheWellPlatformSummonsTheChimera()
        {
            var s = Session("well");
            var script = new ScriptWorld(s); script.EnterLevel(); script.Engine.DropRunning();
            // the runtime NEAR_WELL has the cell-aligned 4x4 block added; the loaded areas.dat record is unchanged
            AreaRecord shipped = s.Objects.Areas.Find(a => a.Name == "NEAR_WELL");
            AreaRecord near = s.ScriptAreas().Find(a => a.Name == "NEAR_WELL");
            Assert.Equal(27, shipped.Rects.Length);
            Assert.False(shipped.Contains((int)PlatformX, (int)PlatformY));
            Assert.Equal(28, near.Rects.Length);
            Assert.Equal(new[] { 26368, 5376, 27392, 6400 }, near.Rects[27]);
            for (int k = 0; k < 27; k++) Assert.Same(shipped.Rects[k], near.Rects[k]);
            Assert.True(near.Contains((int)PlatformX, (int)PlatformY));
            ShaftIsSolid(s);

            Fighter chimera = PlayTune2OnThePlatform(s, script, true);
            Assert.True(s.World.Flags.Has("gt_PLAYED_FLUTE_TUNE_2"));
            Assert.True(s.World.Flags.Has("gt_P_V_CHIMERA"));
            Assert.True(s.World.Flags.Has("f_CHIMERA_AT_WELL"));
            Assert.NotNull(chimera);
            Assert.Equal(1250, chimera.Hp);
        }

        [GameDataFact]
        public void OB017OffTheWellPlatformPlaysNothing()
        {
            var s = Session("well");
            s.OriginalNearWellArea = true;
            var script = new ScriptWorld(s); script.EnterLevel(); script.Engine.DropRunning();
            Assert.Same(s.Objects.Areas, s.ScriptAreas());
            ShaftIsSolid(s);

            Fighter chimera = PlayTune2OnThePlatform(s, script, false);
            Assert.False(s.World.Flags.Has("gt_PLAYED_FLUTE_TUNE_2"));
            Assert.False(s.World.Flags.Has("gt_P_V_CHIMERA"));
            Assert.False(s.World.Flags.Has("f_CHIMERA_AT_WELL"));
            Assert.Null(chimera);
        }

        // ISEQUIPED counts the drawn weapon (+0x178), as inv_person_has_equipped_item_named (0x581ec8) does: the
        // Messenger held in hand when the Chimera dies is upgraded (well.s ChimeraDead). Sheathed, it is not.
        [GameDataFact]
        public void IsEquipedCountsTheDrawnWeaponButNotASheathedOne()
        {
            PlaySession s = Session();
            var script = new ScriptWorld(s);
            Item mess = Item.Create(s.Items.Find("mess2"), "t", 1);
            s.World.Player.Backpack[0] = mess;
            s.Combat.Hero.Weapon = mess;
            s.Combat.Hero.Drawn = false;
            bool known;
            Assert.False(script.Query("ISEQUIPED-P-mess2", out known));
            Assert.True(known);
            s.Combat.Hero.Drawn = true;
            Assert.True(script.Query("ISEQUIPED-P-mess2", out known));
            Assert.False(script.Query("ISEQUIPED-P-mess3", out known));
            // an equipment slot still counts on its own (the guild ring)
            s.World.Player.Equip[5] = Item.Create(s.Items.Find("guild_ring"), "t", 1);
            Assert.True(script.Query("ISEQUIPED-P-guild_ring", out known));
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The hero's state through the original save files (docs/formats/savegame.md 6.1).
    public class HeroSaveTests
    {
        static ItemCatalog catalog;
        static ItemCatalog Catalog(GameFileSystem fs) { return catalog ??= ItemCatalog.Load(fs); }

        static string Lib(string rel)
        {
            string d = Path.Combine(SampleSaves.Dir(), rel);
            return Directory.Exists(d) ? d : null;
        }

        // Every sample: the loaded hero equals the values decoded straight from the file.
        [GameDataFact]
        public void LoadedHeroMatchesTheFile()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                SaveMainFile m = s.Main;
                PersonRecord p = m.Player();
                if (p == null) continue;
                WorldState w = WorldState.NewGame(fs);
                OriginalSave.Load(s, Catalog(fs), w);
                Assert.Equal(p.Hp, w.Hp); Assert.Equal(p.HpMax, w.HpMax);
                Assert.Equal(p.Mana, w.Mana); Assert.Equal(p.ManaMax, w.ManaMax);
                Assert.Equal(p.Gold, w.Player.Gold);
                Assert.Equal((uint)p.Experience, w.Experience);
                Assert.Equal(p.Level, w.PlayerLevel);
                for (int i = 0; i < 5; i++) Assert.Equal(p.Attr(i), w.Player.Stats.Base[i]);
                Assert.Equal(SaveBytes.GetUShort(m.Macros, OriginalSave.StatPointsOffset), w.StatPoints);
                Assert.Equal(BitConverter.ToDouble(m.Misc, HeroSave.GameTimeOffset(m)), w.GameTime);
                Assert.Equal((uint)SaveBytes.GetInt(s.Script.Head, 21), w.RememberedExperience);
                for (int k = 0; k < 10; k++)
                {
                    int b = HeroSave.SequenceBase + k * HeroSave.SequenceSize;
                    Assert.Equal(SaveBytes.GetInt(m.Macros, b + 0x204), w.Combos[k].Count);
                    for (int j = 0; j < w.Combos[k].Count; j++) Assert.Equal(SaveBytes.GetInt(m.Macros, b + 0x208 + j * 4), w.Combos[k][j]);
                }
                Assert.Equal(SaveBytes.GetInt(m.Ad, 4), w.HudItems.Mode);
                for (int i = 0; i < 25; i++)
                    Assert.Equal(p.Item(i) >= 0 && !m.Entities[p.Item(i)].IsFree(), w.Player.Backpack[i] != null);
                for (int i = 0; i < 19; i++)
                {
                    Item e = w.Player.Equip[i];
                    Assert.Equal(p.Equip(i), e != null ? e.SaveIndex : -1);
                    if (e != null)
                    {
                        MapEntityRecord r = m.Entities[p.Equip(i)];
                        Assert.Equal(r.Condition, e.Condition); Assert.Equal(r.Flags, e.Flags); Assert.Equal(r.Quantity, e.Quantity);
                    }
                }
                Assert.Equal(p.HeldItem, w.Player.Held != null ? w.Player.Held.SaveIndex : -1);
            }
        }

        // Change every hero field in the WorldState, write it over the file set, read it back.
        [GameDataFact]
        public void EveryHeroFieldRoundTrips()
        {
            string dir = Lib("start/save/save2");
            if (dir == null) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), Catalog(fs), w);
            w.Hp = 33; w.HpMax = 201; w.Mana = 12; w.ManaMax = 77;
            w.Experience = 999; w.PlayerLevel = 7; w.StatPoints = 4; w.RememberedExperience = 900;
            for (int i = 0; i < 5; i++) w.Player.Stats.Base[i] = (short)(11 + i);
            w.Player.Gold = 1234;
            w.GameTime = 20000.5;
            w.Heading = 1.25f;
            w.Combos[0].Clear(); w.Combos[0].AddRange(new[] { 555, 554 });
            w.Combos[5].AddRange(new[] { 553, 553, 556 });
            Item a = Item.Create(Catalog(fs).Find("knife"), "test-knife", 1);
            a.Condition = 5; a.Flags = 1;   // unidentified
            int aSlot = Array.IndexOf(w.Player.Backpack, null);
            if (aSlot < 0) aSlot = 24;
            w.Player.Backpack[aSlot] = a;
            Item held = null;
            foreach (Item it in w.Player.Backpack) if (it != null && it.Def.Kind == 3) held = it;
            w.Player.Held = held;
            w.HudItems.Mode = 0; w.HudItems.Slot[0] = 2;
            w.Quests.Add("ql900", "qlt900", "qlb900");
            w.Flags.Values["zz_test"] = 5;

            SaveGameFiles t = SaveGameFiles.ReadDirectory(dir);
            OriginalSave.Apply(w, t, null);
            WorldState r = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.Read(t.Main.Write(), t.Script.Write(), t.Ai), Catalog(fs), r);
            Assert.Equal(33, r.Hp); Assert.Equal(201, r.HpMax); Assert.Equal(12, r.Mana); Assert.Equal(77, r.ManaMax);
            Assert.Equal(999u, r.Experience); Assert.Equal(7, r.PlayerLevel); Assert.Equal(4, r.StatPoints);
            Assert.Equal(900u, r.RememberedExperience);
            for (int i = 0; i < 5; i++) Assert.Equal(11 + i, r.Player.Stats.Base[i]);
            Assert.Equal(1234, r.Player.Gold);
            Assert.Equal(20000.5, r.GameTime);
            Assert.InRange(r.Heading, 1.2499f, 1.2501f);
            Assert.Equal(new[] { 555, 554 }, r.Combos[0]);
            Assert.Equal(new[] { 553, 553, 556 }, r.Combos[5]);
            Item ra = r.Player.Backpack[aSlot];
            Assert.Equal("knife", ra.Def.Name); Assert.Equal("test-knife", ra.Label); Assert.Equal(5, ra.Condition); Assert.Equal(1, ra.Flags);
            Assert.NotNull(r.Player.Held);
            Assert.Equal(held.Def, r.Player.Held.Def);
            Assert.Equal(0, r.HudItems.Mode); Assert.Equal(2, r.HudItems.Slot[0]);
            Assert.NotNull(r.Quests.Find("ql900"));
            Assert.Equal(5, r.Flags.Values["zz_test"]);
            for (int i = 0; i < 25; i++) Assert.Equal(w.Player.Backpack[i]?.Def, r.Player.Backpack[i]?.Def);
            for (int i = 0; i < 19; i++) Assert.Equal(w.Player.Equip[i]?.Def, r.Player.Equip[i]?.Def);

            // sheathing writes an empty hand (+0x174 and +0x178)
            r.Player.Held = null;
            SaveGameFiles u = SaveGameFiles.Read(t.Main.Write(), t.Script.Write(), t.Ai);
            OriginalSave.Apply(r, u, null);
            Assert.Equal(-1, u.Main.Player().HeldItem);
            Assert.Equal(-1, SaveBytes.GetInt(u.Main.Player().Raw, 0x178));
        }

        // Through a live session: load, change, save via SaveService, load into a fresh session.
        [GameDataFact]
        public void SessionSaveLoadKeepsTheHero()
        {
            string lib = Lib("start/save");
            if (lib == null || !Directory.Exists(Path.Combine(lib, "save2"))) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-hero-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = lib };
                PlaySession s = Session(fs, svc, 2);
                Assert.Equal(s.World.Player.Held, s.Combat.Hero.Weapon);   // the save's drawn weapon is in hand
                Assert.Equal(s.World.Player.Held != null, s.Combat.Hero.Drawn);
                new Soulbringer.Scripting.ScriptWorld(s);
                s.Script.Engine.GameTime += 100;
                double gt = s.Script.Engine.GameTime;
                s.World.Hp = 50; s.World.Mana = 20; s.World.Player.Gold += 3;
                s.Combat.Hero.Drawn = false;   // sheathed
                s.Hero.Heading = 2.0f;
                s.World.HudItems.Mode = 0;
                s.Combat.Combos[3].Add(553);
                float x = s.Hero.X, y = s.Hero.Y;
                s.Combat.Hero.Dead = true;   // died in the old game, then loads
                string err;
                Assert.True(svc.Save(s, 3, "hero", out err), err);

                PlaySession f = Session(fs, svc, 3);
                Assert.False(f.Combat.Hero.Dead);
                Assert.Equal(50, f.World.Hp); Assert.Equal(20, f.World.Mana);
                Assert.Equal(s.World.Player.Gold, f.World.Player.Gold);
                Assert.Null(f.World.Player.Held);
                Assert.False(f.Combat.Hero.Drawn);
                Assert.InRange(f.Hero.X, x - 1, x + 1); Assert.InRange(f.Hero.Y, y - 1, y + 1);
                Assert.InRange(f.Hero.Heading, 1.999f, 2.001f);
                Assert.Equal(0, f.World.HudItems.Mode);
                Assert.Equal(new[] { 553 }, f.Combat.Combos[3]);
                new Soulbringer.Scripting.ScriptWorld(f);
                Assert.Equal(gt, f.Script.Engine.GameTime);

                // loading over a dead hero in the same session revives him
                s.Combat.Hero.Dead = true;
                string e2;
                s.LoadWorld(svc.Load(fs, s.Items, 3, out e2));
                Assert.True(s.Combat.Hero.Alive());
                Assert.Equal(50, s.Combat.Hero.Hp);
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        [GameDataFact]
        public void DeathThenNewGameThenSavedWorldUsesCleanHostEntry()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            new Soulbringer.Scripting.ScriptWorld(s);
            s.Script.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            // Save a healthy standing hero, using the same service as the host's menu.
            string tmp = Path.Combine(Path.GetTempPath(), "sb-revive-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = Path.Combine(fs.GameDir, "data", "save") };
                s.World.Hp = s.World.HpMax;
                int hp = s.World.Hp;
                string error;
                Assert.True(svc.Save(s, 0, "alive", out error), error);
                for (int pass = 0; pass < 2; pass++)
                {
                    s.Combat.Damage(s.Combat.Hero, 100000, null);
                    Assert.False(s.Combat.Hero.Alive());
                    Assert.True(s.HeroAnim.HoldLast);
                    s.HeroAnim.Player.Time = s.HeroAnim.Player.Current.FrameCount - 1;
                    s.HeroAnim.Player.Ended = true;
                    s.HeroAnim.ActionYaw = s.HeroAnim.RootFixedHeading = true;
                    s.HeroAnim.RootMotionClip = s.HeroAnim.Action;
                    s.Combat.Hero.Frozen = true;
                    Soulbringer.Combat.Fighter oldNpc = new Soulbringer.Combat.Fighter { Name = "sb-old-world" };
                    s.Combat.Npcs.Add(oldNpc);
                    Soulbringer.World.DoveFlock oldDoves = s.Doves;
                    s.Strikes.Add(new LightningStrike());
                    s.Combat.SpiderEffects.Add(new Soulbringer.Magic.SpiderEffect());
                    s.Hero.Speed = 100;
                    s.Hero.State = Soulbringer.Actors.MoveState.Run;
                    s.Script.HeroInvisible = s.Script.Widescreen = true;
                    s.Script.FadeAlpha = 1;
                    s.Script.Engine.Paused = s.Script.Engine.Aborted = true;
                    s.Script.Engine.Messages.Post("sb-old-world");
                    s.Script.Dialogue.Choosing = true;
                    s.Script.Dialogue.SubtitleShown = true;
                    if (pass == 0) s.NewGame();
                    else
                    {
                        WorldState loaded = svc.Load(fs, s.Items, 0, out error);
                        Assert.NotNull(loaded);
                        s.LoadWorld(loaded);
                    }
                    // TerrainViewer calls this exact method before rebuilding its renderers.
                    s.EnterPendingLevel(fs);
                    Assert.True(s.Combat.Hero.Alive());
                    Assert.Equal(s.World.Hp, s.Combat.Hero.Hp);
                    if (pass == 1) Assert.Equal(hp, s.World.Hp);
                    Assert.Null(s.HeroAnim.Action);
                    Assert.Null(s.HeroAnim.RootMotionClip);
                    Assert.False(s.HeroAnim.ActionYaw);
                    Assert.False(s.HeroAnim.RootFixedHeading);
                    Assert.False(s.HeroAnim.HoldLast);
                    Assert.False(s.HeroAnim.Player.Blend.Active);
                    Assert.Same(s.Motion.Resolve("norm", "stopl", false), s.HeroAnim.Player.Current);
                    Assert.Equal(s.HeroAnim.Player.Current.FrameCount - 1, s.HeroAnim.Player.Time);
                    Assert.Equal(Soulbringer.Actors.MoveState.Idle, s.Hero.State);
                    Assert.Equal(0, s.Hero.Speed);
                    Assert.False(s.Combat.HeroLocked());
                    Assert.False(s.Script.HeroInvisible);
                    Assert.False(s.Script.Engine.Paused);
                    Assert.False(s.Script.Engine.Aborted);
                    Assert.DoesNotContain("sb-old-world", s.Script.Engine.Messages.Queue);
                    Assert.False(s.Script.Dialogue.Choosing);
                    Assert.False(s.Script.Dialogue.SubtitleShown);
                    Assert.DoesNotContain(oldNpc, s.Combat.Npcs);
                    Assert.NotSame(oldDoves, s.Doves);
                    Assert.Empty(s.Combat.SpiderEffects);
                    Assert.Empty(s.Strikes);
                    // Let the new world's authored entry vignette finish before testing player input.
                    for (int i = 0; i < 20; i++)
                    {
                        PersonControlTests.Play(s, s.Script, 5);
                        PersonControlTests.Settle(s, s.Script);
                    }
                    AfterCutsceneControlTests.AssertKeysWalk(s, s.Script, "after death/reload " + pass);
                }
            }
            finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }
        }

        static PlaySession Session(GameFileSystem fs, SaveService svc, int slot)
        {
            string err;
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.Null(err);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }
    }
}

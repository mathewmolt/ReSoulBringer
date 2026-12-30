// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-037: no saving while an enemy fights the hero or a boss is near (decided 2026-11-03).
    public class SaveBlockTests
    {
        static Fighter Find(PlaySession s, string name)
        {
            Fighter f = s.Combat.Npcs.Find(n => n.Name == name);
            Assert.NotNull(f);
            return f;
        }

        [GameDataFact]
        public void AnEnemyFightingTheHeroBlocksSaving()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("emoors", out scripts);
            Fighter brig = s.Combat.Npcs.Find(n => !n.Good && n.Alive() && System.Array.IndexOf(SaveBlock.Bosses, n.Name) < 0);
            Assert.NotNull(brig);
            Assert.Null(SaveBlock.Reason(s));
            brig.Ai = FighterAi.Attack;
            brig.Target = s.Combat.Hero;
            Assert.Equal(SaveBlock.InFight, SaveBlock.Reason(s));
            Assert.True(QuickSave.Allowed(s, new UiFlow()));
            Assert.Equal(SaveBlock.InFight, QuickSave.Save(new SaveService(), s, new UiFlow()));   // refused before any file is touched
            brig.Hp = 0;
            Assert.Null(SaveBlock.Reason(s));
        }

        // Saving over the quicksave after dying would leave only a dead hero to load (decided 2026-12-13).
        [GameDataFact]
        public void ADeadHeroCannotSave()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("emoors", out scripts);
            string tmp = Path.Combine(Path.GetTempPath(), "sb-dead-" + System.Guid.NewGuid().ToString("N"));
            SaveService svc = new SaveService { SaveDir = tmp };
            try
            {
                s.Combat.Damage(s.Combat.Hero, s.Combat.Hero.Hp + 1000, null);
                Assert.False(s.Combat.Hero.Alive());
                Assert.Equal(SaveBlock.HeroDead, SaveBlock.Reason(s));
                Assert.Equal(SaveBlock.HeroDead, QuickSave.Save(svc, s, new UiFlow()));
                Assert.False(Directory.Exists(tmp));
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        [GameDataFact]
        public void MortanNearbyBlocksSaving()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("stemple", out scripts);
            Fighter mortan = Find(s, "BISHOP");
            s.Teleport(mortan.Mover.X + SaveBlock.BossRadius + 200, mortan.Mover.Y, 0);
            Assert.Null(SaveBlock.Reason(s));
            s.Teleport(mortan.Mover.X + SaveBlock.BossRadius - 200, mortan.Mover.Y, 0);
            Assert.Equal(SaveBlock.NearBoss, SaveBlock.Reason(s));
        }

        [Fact]
        public void BlockedSaveButtonIsDimmedAndPostsTheReason()
        {
            List<string> posted = new List<string>();
            UiFlow flow = new UiFlow();
            flow.World = new WorldState();
            flow.Inventory = flow.World.Player;
            flow.PostMessage = posted.Add;
            flow.SaveUnavailable = () => SaveBlock.InFight;
            flow.Open(UiScreen.Options);
            MenuItem save = flow.Menu.Items.Find(m => m.Id == "save");
            Assert.True(save.Dimmed);
            float x = (OptionsMenu.SaveRect.X0 + OptionsMenu.SaveRect.X1) / 2, y = (OptionsMenu.SaveRect.Y0 + OptionsMenu.SaveRect.Y1) / 2;
            flow.Update(new UiInput { PointerX = x, PointerY = y, PointerDown = true, Click = true });
            flow.Update(new UiInput { PointerX = x, PointerY = y });
            Assert.Equal(UiScreen.Game, flow.Screen);
            Assert.Equal(new[] { SaveBlock.InFight }, posted.ToArray());

            flow.SaveUnavailable = () => null;
            flow.Open(UiScreen.Options);
            Assert.False(flow.Menu.Items.Find(m => m.Id == "save").Dimmed);
            flow.Update(new UiInput { PointerX = x, PointerY = y, PointerDown = true, Click = true });
            flow.Update(new UiInput { PointerX = x, PointerY = y });
            Assert.Equal(UiScreen.Save, flow.Screen);
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Items;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    // The combo rows that are not weapon moves: spells, item specials, missiles and item actions. Each runs when it
    // reaches the head of the hero's queue, through the cast, shot and item code the HUD's action slots use.
    // Spec: docs/mechanics/combo-screen.md A5b.
    public partial class CombatSystem
    {
        ushort[] heroComboItems;   // the running combo's rows: group, record of the item each was dragged from (null: none known)
        int heroComboRows;         // how many rows it has; the queue always holds the last ones
        bool heroComboAims;        // the targeting cursor is up for the combo's row. was: 0x359f4f8
        bool heroComboRan;         // a row has started since the list last wrapped

        SpellCast heroSpecial;     // a clicked weapon special that waits until its weapon is in the hand

        // The clicked special goes on: the next clip of the draw, or the special itself. A target that died meanwhile
        // ends it. True when a clip starts.
        bool HeroSpecialStarts()
        {
            SpellCast next = heroSpecial;
            heroSpecial = null;
            return next != null && StartSpell(Hero, next.Action, next.Target, next.X, next.Y);
        }

        // Actions 0..0x1ff: the kinds 2, 4, 8, 0x10, 0x20 and 0x40 of the original's action records.
        static bool IsCastRow(int id)
        {
            return id >= 0 && id < ActionsDat.MoveFirst;
        }

        // Where the running combo's rows came from (+0x244 group, +0x254 record): a missile row names its launcher so.
        void HeroComboItems(int slot)
        {
            ComboBook book = Play.World.ComboBook;
            if (book == null)
                return;
            heroComboItems = new ushort[heroComboRows * 2];
            for (int i = 0; i < heroComboRows && i < ComboBook.Rows; i++)
            {
                heroComboItems[i * 2] = (ushort)book.Group(slot, i);
                heroComboItems[i * 2 + 1] = (ushort)book.Record(slot, i);
            }
        }

        // A combo row waits for the player's click: the hero stands still meanwhile, he neither turns nor steps in.
        bool HeroComboAwaitsClick()
        {
            return heroComboAims && (PendingSpell != null || Play.ArmedAction != null);
        }

        // The combo ends or is replaced: its cursor goes with it.
        void HeroComboRowsEnd()
        {
            if (heroComboAims)
            {
                PendingSpell = null;
                Play.ArmedAction = null;
            }
            heroComboAims = false;
            heroComboItems = null;
            heroComboRows = 0;
            heroComboRan = false;
        }

        // The combo's head row when it is not a weapon move. The row is checked again every tick until its clip starts:
        // one that cannot be done (no mana, the item gone) is passed over, one row a tick. The hero stands in NORM for
        // it, his weapon still in the hand, and casts from where he is: no range is checked and nothing is walked.
        // True when the tick is spent on such a row.
        // was: ai_script_player_step_start_next_entry (ai 0x1004ecf0), ai_action55_update_build_approach_step_lists
        // (ai 0x10029940)
        bool HeroCastRow()
        {
            if (!HeroComboOn || Hero.Queue.Count == 0 || !IsCastRow(Hero.Queue[0]))
                return false;
            ActionDef action = SpellDef(Hero.Queue[0]);
            if (action != null && ItemSpecials.Supported(action.Id))
                action = ItemSpecials.AsSpell(action);
            HudActionKind kind = action != null ? HudItems.KindOf(action) : HudActionKind.Other;
            Item launcher = kind == HudActionKind.Ranged ? CastRowLauncher(action) : null;
            if (!CastRowReady(action, kind, launcher))
            {
                PassCastRow();
                return true;
            }
            if (PreparesCastRow(action, launcher))
                return true;
            if (kind == HudActionKind.Key || (kind == HudActionKind.Spell && CastRowAims(action)))
            {
                heroComboAims = true;
                if (PendingSpell == null && PendingRanged == null && Play.ArmedAction == null)
                {
                    if (kind == HudActionKind.Key)
                        HudActions.Run(Play, action);
                    else
                        PendingSpell = action;
                }
                return true;
            }
            bool started;
            if (kind == HudActionKind.Consume)
                started = HudActions.Run(Play, action);
            else if (kind == HudActionKind.Ranged)
            {
                TakeLauncher(launcher);
                started = Hero.Target != null && StartRanged(Hero, action.Id, Hero.Target, 0, 0);
            }
            else if (action.TargetMode == 9)
                started = CastAtComboPoint(action);
            else if (action.TargetMode == 0 || action.TargetMode == 1 || action.TargetMode == 7)
                started = StartSpell(Hero, action, Hero, 0, 0);
            else   // no target: only a list from the dev console
                started = Hero.Target != null && StartSpell(Hero, action, Hero.Target, 0, 0);
            PassCastRow();
            heroComboRan |= started;
            return true;
        }

        void PassCastRow()
        {
            Hero.Queue.RemoveAt(0);
            heroComboAims = false;
        }

        // was: the row's item carried (host +0x118, 0x532170) and spell_can_cast (host +0x138, 0x533530 -> 0x418f18)
        bool CastRowReady(ActionDef action, HudActionKind kind, Item launcher)
        {
            switch (kind)
            {
                case HudActionKind.Spell:
                case HudActionKind.Scroll:
                case HudActionKind.Flute:
                case HudActionKind.Wand:
                    return CanCast(Hero, action);
                case HudActionKind.Ranged:
                    return launcher != null && RangedActions.Count(Play.World.Player, RangedActions.AmmoName(action.Id, action)) > 0;
                case HudActionKind.Key:
                case HudActionKind.Consume:
                    return action.Item != null && Play.World.Player.Count(action.Item) > 0;
            }
            return false;   // no handler in the rebuild
        }

        // The bow or crossbow the row was dragged from; without a record the first carried one of the missile's kind.
        // A bomb is its own launcher.
        Item CastRowLauncher(ActionDef action)
        {
            if (action.Id < ActionsDat.ItemActionLimit)
                return HeroItemForRanged(action.Item);
            if (heroComboItems == null)
                return RangedActions.FindLauncher(Play.World.Player.Equip, action.Id) ?? RangedActions.FindLauncher(Play.World.Player.Backpack, action.Id);
            int row = heroComboRows - Hero.Queue.Count;
            ItemDef def = Play.Items.Defs.Get(heroComboItems[row * 2], heroComboItems[row * 2 + 1]);
            Item item = def != null ? HeroItemForRanged(def.Name) : null;
            return RangedActions.Matches(item, action.Id) ? item : null;
        }

        // Hands and stance before the row's clip, or a clicked special's: an item special's weapon is drawn, a drawn weapon goes away for a bow,
        // and a combat stance goes back to NORM. True while one of those clips has to play first.
        // was: host +0x114 (0x532150), the wanted weapon and stance of ai 0x10029940 (ai 0x100566b0, ai 0x10056540)
        bool PreparesCastRow(ActionDef action, Item launcher)
        {
            if (action.SpecialId != 0)
            {
                Item item = HeroItemFor(action.Item);
                if (item == null)
                    return false;
                if (Hero.Weapon == null || !string.Equals(Hero.Weapon.Def.Name, item.Def.Name, StringComparison.OrdinalIgnoreCase))
                    Hero.Weapon = item;
                if (ChangesWeapon(Hero))
                    return true;
            }
            if (!Hero.Drawn)
                return false;
            if (launcher != null && action.Id >= ActionsDat.ItemActionLimit)
            {
                PutWeaponAway(Hero);
                return true;
            }
            if (Hero.Anim.Stance == "norm")
                return false;
            ChangeStance(Hero, "norm");
            return true;
        }

        // The weapon the next row needs comes into the hand. True when a clip of the change starts.
        bool ChangesWeapon(Fighter f)
        {
            if (f.Drawn && f.Set == Moves.SetOf(f.Weapon.Def.Name))
                return false;
            if (f.Drawn)
                PutWeaponAway(f);
            else
                StartDraw(f);
            return true;
        }

        // After a cast the hero stands in NORM with the weapon in his hand: he takes its stance again before the undraw.
        void PutWeaponAway(Fighter f)
        {
            if (!TakesStanceAgain(f))
                StartUndraw(f);
        }

        // A weapon move after a cast row: from NORM back into the drawn weapon's stance. True when the clip starts.
        bool TakesStanceAgain(Fighter f)
        {
            if (!f.IsHero || !f.Drawn || f.Anim.Stance != "norm" || f.Set == "norm")
                return false;
            ChangeStance(f, f.Set);
            return true;
        }

        // The direct change from one stance to another, the weapon staying in the hand: mcap/<from>/<to>, the "direct"
        // lines of Info.txt. It plays in place, as the draw clips do.
        // was: ai_motion_slot_select_transition (ai 0x10063b10)
        void ChangeStance(Fighter f, string to)
        {
            string from = f.Anim.Stance;
            f.Anim.Stance = to;
            f.Anim.ActionRate = 0;
            f.Anim.PlayAction(Motion.Resolve(from, to, false), -1, false);
        }

        // Target modes 3 and 9 need the player's cursor. A point once clicked for a combo serves every later mode 9 row,
        // also of other combos and after a load: nothing in the original clears it (flag 0x36710dc).
        // Rebuild: Death's Recollection (mode 3) always asks for its body; the original would take the stored point's x as
        // the person's number.
        // was: host +0x110 (0x531ef0)
        bool CastRowAims(ActionDef action)
        {
            return action.TargetMode == 3 || (action.TargetMode == 9 && Play.World.ComboPointSet == 0);
        }

        // The click for a waiting mode 9 row: the point is kept and the combo casts there on its next update.
        // was: gfx_renderer_face_and_start_ground_action (0x4174bc) with 0x359f4f8 set
        bool ComboTakesPoint(Fighter target, float x, float y)
        {
            if (target != null)
            {
                x = target.Mover.X;
                y = target.Mover.Y;
            }
            Play.World.ComboPointX = (ushort)(int)x;
            Play.World.ComboPointY = (ushort)(int)y;
            Play.World.ComboPointSet = 1;
            PendingSpell = null;
            heroComboAims = false;
            return true;
        }

        // He turns to the point only when it is farther than 30 units (ai 0x1007df8c: 900).
        bool CastAtComboPoint(ActionDef action)
        {
            float heading = Hero.Mover.Heading;
            float dx = Play.World.ComboPointX - Hero.Mover.X, dy = Play.World.ComboPointY - Hero.Mover.Y;
            bool started = StartSpell(Hero, action, null, Play.World.ComboPointX, Play.World.ComboPointY);
            if (started && dx * dx + dy * dy <= 900)
                Hero.Mover.Heading = heading;
            return started;
        }

        // A bomb is the item in hand while it is thrown. The last one gone does not end the combo.
        bool ComboBombThrown()
        {
            return HeroComboOn && Hero.Ranged != null && Hero.Ranged.Action.Id < ActionsDat.ItemActionLimit;
        }
    }
}

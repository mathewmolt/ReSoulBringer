// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The in-game HUD: the original frame (HudLayout), the hp/mana/target bars eased like the original, the action
    // column labels, hover highlight and click commands. Spec: docs/mechanics/hud.md.
    public class Hud
    {
        // was: ui_bar_ratio_approach_target (0x4235f8): rising bars move 0.005 per 30 ms tick, falling ones snap.
        public const float RisePerTick = 0.005f;
        public const float SnapEpsilon = 0.001f;
        public const float TickSeconds = 0.03f;

        public HudVitals Vitals = new HudVitals();
        public Compass Compass;
        public float ShownMana = 1.0f;
        public float ShownHp = 1.0f;
        public float ShownTarget = 1.0f;
        public List<HudPiece> Pieces = HudLayout.Pieces();
        public bool ToolTips = true;
        float pointerX, pointerY;
        public int Hover = -1;          // index into Pieces under the pointer, -1 none
        public int SelectedSlot = 1;    // g_ui_selected_action_slot starts at 1 (hud_rebuild_base_gfx_cmds)
        public string[] SlotLabels = new string[5];   // fixed labels (tests); the item's entries take precedence
        // The item selector and action column (docs/mechanics/hud-actions.md). Bound by the host; null = empty.
        public Soulbringer.Items.HudItems Items = new Soulbringer.Items.HudItems();
        public Soulbringer.Items.Inventory Inv;
        public Soulbringer.Items.ItemCatalog Catalog;
        public Soulbringer.Scripting.ScriptFlags Flags;
        public ItemIcons Icons;
        public int Mana = int.MaxValue;                 // the hero's mana: spells it cannot pay are dimmed
        public System.Func<Soulbringer.Formats.Items.ActionDef, bool> Run;   // executes a chosen action (host)
        public System.Action Cancel;                    // cancels an armed action (host)
        public bool ActionArmed;                         // an action waits for its target (the slot stays lit)
        // The ten sequence (combo) records shown in slots 6..15 and the host's runner (CombatSystem.HeroRunCombo);
        // docs/mechanics/combo-screen.md. Null: the slots show "-" and do nothing.
        public Soulbringer.Combat.ComboBook Combos;
        public System.Func<int, bool> RunCombo;

        public static float Approach(float current, float target, float ticks)
        {
            float v;
            if (!(current >= target))
            {
                v = current + RisePerTick * ticks;
                if (v > target)
                    v = target;
            }
            else
                v = target;
            float d = v - target;
            if (d < 0) d = -d;
            if (!(d >= SnapEpsilon))
                v = target;
            if (!(v <= 1.0f))
                v = 1.0f;
            else if (v < 0.0f)
                v = 0.0f;
            return v;
        }

        static float Ratio(int value, int max)
        {
            if (max <= 0)
                return 0;
            return (float)value / max;
        }

        // seconds of game time (the 1.5x clock, movement.md); the original eases per 30 ms tick.
        public void Update(float seconds)
        {
            float ticks = seconds / TickSeconds;
            ShownMana = Approach(ShownMana, Ratio(Vitals.Mana, Vitals.ManaMax), ticks);
            ShownHp = Approach(ShownHp, Ratio(Vitals.Hp, Vitals.HpMax), ticks);
            if (Vitals.HasTarget)
                ShownTarget = Approach(ShownTarget, Ratio(Vitals.TargetHp, Vitals.TargetHpMax), ticks);
        }

        public int HitTest(float x, float y)
        {
            for (int i = Pieces.Count - 1; i >= 0; i--)
            {
                if (Pieces[i].Command != HudCommand.None && Pieces[i].Dst.Contains(x, y))
                    return i;
            }
            return -1;
        }

        // Pointer at (x, y) in virtual space; returns the command clicked (None when not clicked / nothing hit).
        public HudPiece Pointer(float x, float y, bool clicked)
        {
            pointerX = x; pointerY = y;
            Hover = HitTest(x, y);
            Refresh();
            if (!clicked || Hover < 0)
                return null;
            HudPiece p = Pieces[Hover];
            switch (p.Command)
            {
                case HudCommand.PrevItem:
                    Items.Step(-1, Inv, Catalog, Flags);
                    break;
                case HudCommand.NextItem:
                    Items.Step(1, Inv, Catalog, Flags);
                    break;
                case HudCommand.ListMode:
                    Items.SwitchMode(HudLayout.CommandIndex(p), Inv, Catalog, Flags);
                    break;
                case HudCommand.ActionSlot:
                    Activate(HudLayout.CommandIndex(p));
                    break;
                case HudCommand.Sequence:
                    Activate(5 + HudLayout.CommandIndex(p));
                    break;
            }
            return p;
        }

        // Rebuilds the current list and entries from the inventory (it changes under the HUD: eating, pick-ups).
        public void Refresh()
        {
            if (Inv == null || Catalog == null)
                return;
            Items.Refresh(Inv, Catalog, Flags);
            foreach (Soulbringer.Items.HudEntry e in Items.Entries)
            {
                if (Soulbringer.Items.HudItems.KindOf(e.Action) == Soulbringer.Items.HudActionKind.Spell && Mana < e.Action.Cost)
                    e.Disabled = true;
            }
            SelectedSlot = Items.Slot[Items.Mode];
        }

        // Action slot i (0..4) clicked or its key pressed: selects it and runs its entry
        // (cmds 16..20: ui_activate_menu_entry + ui_try_select_slot).
        public bool Activate(int slot)
        {
            if (slot >= 5)
                return ActivateSequence(slot - 5);
            // ui_try_select_slot: only an available (enabled) entry becomes the selected slot
            Soulbringer.Items.HudEntry e = Items.EntryAt(slot);
            if (e == null || e.Disabled)
                return false;
            Items.Slot[Items.Mode] = slot;
            SelectedSlot = slot;
            if (Run == null)
                return false;
            bool done = Run(e.Action);
            Refresh();
            return done;
        }

        // Sequence slot k clicked or its key pressed (cmds 0x16..0x1f, hud_hotkey_slot 5..14): runs it
        // (spell_cast_sequence_slot), then selects it when it holds moves (ui_try_select_slot 0x422434: count != 0).
        public bool ActivateSequence(int k)
        {
            if (k < 0 || k >= Soulbringer.Combat.ComboBook.Slots)
                return false;
            bool done = RunCombo != null && RunCombo(k);
            if (Combos != null && Combos.Count(k) != 0)
            {
                Items.Slot[Items.Mode] = 5 + k;
                SelectedSlot = 5 + k;
            }
            return done;
        }

        // The label of HUD slot 6 + k: the record's name when it holds moves, else pan190 ("-")
        // (hud_rebuild_base_gfx_cmds 0x68a3a0).
        public string SequenceLabel(int k, UiText text)
        {
            if (Combos != null && Combos.Count(k) != 0)
                return Combos.Name(k);
            return text.Get("pan190");
        }

        // True when (x, y) is on the frame (not the 3D view): clicks there belong to the HUD.
        public static bool OnFrame(float x, float y)
        {
            return y >= HudLayout.BarTop || x >= HudLayout.ViewWidth;
        }

        public void Build(UiDrawList list, HudMode mode, float leftEdge, UiFonts fonts, UiText text)
        {
            Build(list, mode, leftEdge, 0, fonts, text);
        }

        // leftEdge / topEdge: virtual x / y of the screen's left / top edge (negative where the widescreen HUD
        // leaves a gap, VirtualScreen.LeftEdge()/TopEdge()).
        public void Build(UiDrawList list, HudMode mode, float leftEdge, float topEdge, UiFonts fonts, UiText text)
        {
            list.RightAnchored = mode == HudMode.Widescreen;
            if (mode == HudMode.Widescreen)
                BuildFillers(list, leftEdge, topEdge);
            for (int i = 0; i < Pieces.Count; i++)
            {
                HudPiece p = Pieces[i];
                if (p.Image == null)
                    continue;
                list.Image(p.Image, p.U, p.V, p.W, p.H, p.Dst);
            }
            // bar fills: width = trunc(bar width * ratio), U end interpolated (hud_draw_bar_fill 0x423bc0)
            Bar(list, HudLayout.HpBar, ShownHp, HudLayout.HpFillU, HudLayout.HpFillV);
            Bar(list, HudLayout.ManaBar, ShownMana, HudLayout.ManaFillU, HudLayout.ManaFillV);
            if (Vitals.HasTarget)
                Bar(list, HudLayout.TargetBar, ShownTarget, HudLayout.HpFillU, HudLayout.HpFillV);
            // the current list's icon is lit (the original adds 0xc0 to that command's colour byte)
            HudPiece icon = Find("list_" + Items.Mode);
            if (icon != null)
                list.Fill(icon.Dst, new Color32(255, 220, 120, 110));
            BuildHeldItem(list);
            if (Hover >= 0 && Pieces[Hover].Image != null)
                list.Fill(Pieces[Hover].Dst, new Color32(255, 230, 150, 48));

            if (Compass != null) Compass.Build(list);
            Labels(list, fonts, text);
            BuildTooltip(list, fonts);
        }

        // was: ui_get_tooltip_text(0) (0x557078), ui_label_place_near_point (0x556de0).
        void BuildTooltip(UiDrawList list, UiFonts fonts)
        {
            Soulbringer.Items.Item item = Items.Current();
            UiFont font = fonts.Get(UiFonts.Button);
            if (!ToolTips || Hover < 0 || Pieces[Hover].Command != HudCommand.HeldItem ||
                item == null || Catalog == null || font == null) return;
            string name = Catalog.DisplayName(item);
            int savedGap = font.UnpairedGap;
            font.UnpairedGap = 1;
            int width = font.Measure(name) + 1;
            int py = (int)pointerY;
            int y = py <= 240 ? py + 32 - font.LineHeight : py - 26;
            // ui_widget_get_final_rect (0x549fc4) moves the label back inside its screen clip.
            int x = System.Math.Clamp((int)pointerX, 0, System.Math.Max(0, 640 - width));
            y = System.Math.Clamp(y, 0, System.Math.Max(0, 480 - font.LineHeight));
            list.TooltipBackdrop(new UiRect(x, y, x + width, y + font.LineHeight));
            font.Draw(list, name, x, y, new Color32(255, 255, 255, 255));
            font.UnpairedGap = savedGap;
        }

        HudPiece Find(string name)
        {
            foreach (HudPiece p in Pieces)
            {
                if (p.Name == name)
                    return p;
            }
            return null;
        }

        // The selected item in the top frame: its 3D model like an inventory slot (gfx_queue_rect_cmd_centered with
        // the item, radius 22/768 of the width), the stack count under it.
        void BuildHeldItem(UiDrawList list)
        {
            Soulbringer.Items.Item it = Items.Current();
            if (it == null || Icons == null)
                return;
            ItemIconMesh mesh = Icons.Get(it, false);
            if (mesh != null)
                list.Mesh(mesh, new UiRect(HudLayout.HeldX - 18.333f, HudLayout.HeldY - 18.333f, HudLayout.HeldX + 18.333f, HudLayout.HeldY + 18.333f));
        }

        static void Bar(UiDrawList list, UiRect r, float ratio, int u, int v)
        {
            int width = (int)((r.X1 - r.X0) * ratio);
            if (width <= 0)
                return;
            int u1 = (int)(u + HudLayout.FillW * ratio);
            list.Image(HudLayout.Fills, u, v, u1 - u, HudLayout.FillH, new UiRect(r.X0, r.Y0, r.X0 + width, r.Y1));
        }

        void Labels(UiDrawList list, UiFonts fonts, UiText text)
        {
            UiFont small = fonts.Get(UiFonts.Hud);
            if (small == null)
                return;
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 lit = new Color32(255, 255, 160, 255);
            Color32 dim = new Color32(140, 140, 140, 255);
            Color32 armed = new Color32(255, 140, 90, 255);
            for (int i = 0; i < 16; i++)
            {
                string s = null;
                bool disabled = false;
                if (i < 5)
                {
                    Soulbringer.Items.HudEntry e = Items.EntryAt(i);
                    s = e != null ? e.Label : SlotLabels[i];
                    disabled = e != null && e.Disabled;
                }
                else if (i == 5)
                    s = text.Get("pan189");
                else
                    s = SequenceLabel(i - 6, text);
                if (string.IsNullOrEmpty(s))
                    continue;
                UiRect r = HudLayout.Slot(i);
                bool selected = (i < 5 && i == SelectedSlot) || (i >= 6 && i - 1 == SelectedSlot);
                Color32 c = disabled ? dim : selected ? (ActionArmed ? armed : lit) : white;
                small.DrawCentred(list, s, r, c);
            }
            Soulbringer.Items.Item cur = Items.Current();
            if (cur != null && cur.Quantity > 1)
                small.Draw(list, cur.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture), HudLayout.HeldX + 10, HudLayout.HeldY + 10, white);
            if (Vitals.HasTarget && Vitals.TargetName.Length > 0)
                small.DrawCentred(list, Vitals.TargetName, HudLayout.TargetName, white);
            if (Vitals.Placeholder)
            {
                UiFont red = fonts.Get(UiFonts.Hud);
                if (red != null)
                {
                    red.Draw(list, "placeholder", HudLayout.HpBar.X0 + 2, HudLayout.HpBar.Y0 + 2, white);
                    red.Draw(list, "placeholder", HudLayout.ManaBar.X0 + 2, HudLayout.ManaBar.Y0 + 2, white);
                }
            }
        }

        // Widescreen: closes the gaps between the frame and the screen's left / top edge with HudLayout.Fillers().
        static void BuildFillers(UiDrawList list, float leftEdge, float topEdge)
        {
            foreach (HudFill f in HudLayout.Fillers())
            {
                float edge = f.Vertical ? topEdge : leftEdge;
                if (edge >= 0)
                    continue;
                if (f.Cap)
                {
                    FillTile(list, f, edge, edge + f.Length, f.Vertical ? f.H : f.W, true);
                    continue;
                }
                float pos = 0;
                while (pos > edge)
                {
                    float p0 = pos - f.Length;
                    int full = f.Vertical ? f.H : f.W;
                    int tex = full;
                    if (p0 < edge)
                    {
                        tex = (int)(full * (pos - edge) / f.Length + 0.999f);
                        p0 = edge;
                    }
                    FillTile(list, f, p0, pos, tex, false);
                    pos = p0;
                }
            }
        }

        // One tile from p0 to p1 along the fill direction; a cut tile keeps the texels next to the frame (fromStart:
        // the cap keeps its first texels instead).
        static void FillTile(UiDrawList list, HudFill f, float p0, float p1, int tex, bool fromStart)
        {
            if (f.Vertical)
            {
                int v = fromStart ? f.V : f.V + f.H - tex;
                list.Image(f.Image, f.U, v, f.W, tex, new UiRect(f.Cross0, p0, f.Cross1, p1));
            }
            else
            {
                int u = fromStart ? f.U : f.U + f.W - tex;
                list.Image(f.Image, u, f.V, tex, f.H, new UiRect(p0, f.Cross0, p1, f.Cross1));
            }
        }
    }
}

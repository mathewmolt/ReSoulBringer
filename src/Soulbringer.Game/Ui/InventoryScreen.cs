// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Items;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The inventory screen (ui_run_inventory_screen 0x429160 / ui_build_inventory_screen 0x660990) over the
    // original's inv_u art (768x512): the 5x5 backpack grid on the right (cell i at x 456+60c, y 20+55r, 52x47,
    // constants 0x36a39f0..), the body's nine equipment rects and the two hand discs on the left, the gold disc
    // top right of the body, "Encumbrance" (pan016) with the carried weight. Items in slots are their 3D models
    // (ItemIcons); worn body items dress the figure as 2D pictures (PaperDoll). A click on a backpack
    // item selects it; a click on an equipment slot then swaps it in. A click on a container (a sack picked up from
    // the world) opens it in the grid, as the original does (inv_screen_poll_input_and_dispatch 0x42bad0 sets the
    // shown container 0x1e4cf6c); there a click on an item takes it into the backpack (the original drags it), and
    // the backpack button goes back to the backpack. Esc or either bottom exit button closes.
    // docs/mechanics/inventory.md 4.
    public class InventoryScreen : MenuScreen
    {
        public Inventory Inv;
        public ItemCatalog Catalog;
        public int Hover = -1;          // 0..24 grid, 100+i equipment
        public Item Open;               // the container shown in the grid; null = the backpack
        UiFonts fontsNow;               // the fonts of the current Build (InvText)
        public int CarryMax;            // the carry limit shown after the weight ("179/200"); 0 = weight only
        public int[] Fig = PaperDoll.Shipped;   // data/fig.dat paper-doll rects by slot (host may load the file)
        // NF-028: the hovered figure slot is outlined (the worn picture's silhouette; rings / no picture / empty:
        // the region's box). Null outlines: boxes only. RectHighlight = true restores the earlier filled rect.
        public PaperDollOutline Outlines;
        public bool RectHighlight;

        // Equipment hit regions in art space (x0, y0, x1, y1), in the original's gfx command order: cmd 8
        // (0x36a3760, the whole figure) then the nine body rects (0x36a3780 + i*0x20, cmds 9..17) and the two hand
        // discs (0x36a38a0 / 0x36a38e0, cmds 18/19). ui_get_player_stat 0x6347a4 maps cmd 8..19 to the worn refs
        // +0x180 +0x184 +0x198 +0x18c +0x190 +0x194 +0x1a0 +0x1a0 +0x19c +0x19c +0x1a4 +0x1a8, i.e. slots below
        // (cloak, head, arms, chest, belt, legs, feet x2, hands x2, rings). The regions overlap; the hit test scans
        // the commands last to first (hud_hover_stat_tooltip 0x631da0, gfx_cmd_poll_mouse_hit 0x44cb30), so a later
        // region wins: the cloak's whole-figure rect only catches what no other region covers. Slot 2 has no
        // region (no body type equips there). Slots 11..18 have no region on this page.
        public static readonly float[] EquipRects = {
            90, 100, 245, 350,
            156, 81, 185, 110,   116, 110, 226, 200,   143, 110, 200, 195,   143, 195, 200, 204,   132, 204, 210, 324,
            128, 324, 151, 355,  193, 324, 216, 355,   120, 200, 140, 230,   204, 200, 224, 230,
            47, 225, 96, 274,    247, 225, 296, 274,
        };
        // true: the original's hit test (the topmost region wins even when its slot is empty); false: OB-007
        public bool OriginalDollHits;
        public static readonly int[] EquipSlotOfRect = { 0, 1, 6, 3, 4, 5, 8, 8, 7, 7, 9, 10 };

        // The first hit region of an equipment slot, null for a slot without one.
        public static UiRect? SlotRect(int slot)
        {
            for (int k = 0; k < EquipSlotOfRect.Length; k++)
            {
                if (EquipSlotOfRect[k] == slot)
                    return EquipRect(k);
            }
            return null;
        }

        // rebuild: gold, encumbrance and stack counts drawn at 55% (the panel font reads too large here)
        // Inventory text is Cinzel (TrueType, native resolution), not the original bitmap fonts (decided
        // 2026-10-22, docs/design.md). Sizes are line heights in virtual px.
        const float LabelSize = 12f, WeightSize = 10.5f, CountSize = 10f, NameSize = 9f, HoverSize = 13f;
        static readonly Color32 CountColour = new Color32(255, 230, 120, 255);
        static readonly float[] GoldDisc = { 232, 8, 312, 92 };
        static readonly float[] ShieldDisc = { 30, 8, 112, 92 };   // the armour disc (round button, top left)
        static readonly float[] CloseButton = { 471, 331, 532, 392 };   // the backpack button

        public InventoryScreen(Inventory inv, ItemCatalog items)
        {
            Inv = inv;
            Catalog = items;
            Background = "screens/inv_u";
            Pressed = "screens/inv_d";
        }

        public static UiRect Cell(int i)
        {
            int r = i / 5, c = i % 5;
            return UiRect.FromArt(456 + 60 * c, 20 + 55 * r, 508 + 60 * c, 67 + 55 * r);
        }

        public static UiRect EquipRect(int k)
        {
            return UiRect.FromArt(EquipRects[k * 4], EquipRects[k * 4 + 1], EquipRects[k * 4 + 2], EquipRects[k * 4 + 3]);
        }

        static UiRect Art(float[] a)
        {
            return UiRect.FromArt(a[0], a[1], a[2], a[3]);
        }

        // Hit codes: 0..24 grid cells, 100 + slot equipment, 200 + i breadcrumbs, BackpackButton, DropButton, HexButton.
        public const int BackpackButton = 300, DropButton = 301;
        static readonly float[] DropButtonRect = { 671, 331, 732, 392 };   // cmd 4: drop on the ground
        public const int HexButton = 305;
        static readonly float[] HexButtonRect = { 571, 331, 632, 392 };    // cmd 5 (0x6b88c0): send to the Hex
        // cmds 0 and 1 close the screen (inv_screen_poll_input_and_dispatch 0x42bad0): the bottom bar's left button
        // (.14583...22396 x .875..1, constants 0x36a3660) and its middle round button (.45833...54167, 0x36a3680).
        public const int CloseLeft = 302, CloseMiddle = 303, CharacterButton = 304;
        PanelButtons navigation = new PanelButtons();

        // Breadcrumb slot i (0x660240 / 0x660990): x 371..421, y 275 - 55 i .. + 45 in art space.
        public static UiRect Crumb(int i)
        {
            float y = 275 - 55 * i;
            return UiRect.FromArt(371, y, 421, y + 45);
        }

        // The hit code under a point (grid, equipment regions, breadcrumbs, buttons), -1 for none.
        public int HitAt(float x, float y)
        {
            return HitItem(x, y);
        }

        int HitItem(float x, float y)
        {
            int cells = Open == null ? Inventory.BackpackSlots : Open.Contents.Count;
            for (int i = 0; i < cells; i++)
            {
                if (Cell(i).Contains(x, y))
                    return i;
            }
            // last command first: later regions win where they overlap (hud_hover_stat_tooltip 0x631da0)
            int bodyHit = -1;
            for (int k = EquipSlotOfRect.Length - 1; k >= 0; k--)
            {
                if (!EquipRect(k).Contains(x, y))
                    continue;
                int slot = EquipSlotOfRect[k];
                if (bodyHit < 0)
                    bodyHit = 100 + slot;
                // OB-007: an empty region does not hide a worn piece's region under it
                if (!World.OriginalBugFixes.DollSkipsEmptyRegion(OriginalDollHits, Inv != null && slot < Inv.Equip.Length ? Inv.Equip[slot] : null))
                    return 100 + slot;
            }
            if (bodyHit >= 0)
                return bodyHit;
            List<Item> path = Path();
            for (int i = 0; i < 4 && i < path.Count; i++)
            {
                if (Crumb(i).Contains(x, y))
                    return 200 + i;
            }
            if (Art(CloseButton).Contains(x, y))
                return BackpackButton;
            if (Art(DropButtonRect).Contains(x, y))
                return DropButton;
            if (Art(HexButtonRect).Contains(x, y))
                return HexButton;
            if (PanelButtons.Contains(PanelButtons.Inventory, x, y))
                return CloseLeft;
            if (PanelButtons.Contains(PanelButtons.Close, x, y))
                return CloseMiddle;
            if (PanelButtons.Contains(PanelButtons.Character, x, y))
                return CharacterButton;
            return -1;
        }

        // ---- drag and drop (gfx_cmd_poll_mouse_hit 0x44cb30 / ui_track_click_target 0x62c794) ----
        public Item Dragging;           // the item on the cursor (DRAG_ITEM 0x1e4ae68)
        public int DragFrom = -1;       // its hit code; -1 = split off a stack (the HELD widget 0x6b88c8)
        int pressAt = -1;
        float pressX, pressY, pressSeconds;
        public float PointerX, PointerY;
        // Hooks set by the host: a UI sound (sound table id), dropping an item on the ground at the hero.
        public System.Action<int> Sound;
        public System.Action<Item> DropToGround;
        public System.Func<bool> HexOpen;           // items can be sent to the Hex (mj_BEEN_TO_HEX)
        public System.Func<Item, bool> SendToHex;   // into Malkuth's store; false = it did not go
        public ItemIcons Icons;         // item models (null: names)

        public const int SndPick = 0x1ba, SndGround = 0x1b6, SndIntoContainer = 0x1b7, SndPlace = 0x1b9, SndRefuse = 0x1ca, SndHex = 0x1ce;
        public const float DragPixels = 5.0f;     // 0x36a0010
        public const float DragSeconds = 0.25f;   // 0xfa ms

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        // The item info screen over this one (right click on an item), and the host's hook that uses an item action
        // on the hero (true = done: the screens close and the game resumes, as the original's result -2).
        public ItemInfoScreen Info;
        public System.Func<Soulbringer.Formats.Items.ActionDef, bool> UseAction;
        // The host's hook run when the info screen opens on an item (ui_show_item_read_screen 0x62fe14: the
        // contract's and the flute scroll's vignettes, Interaction.ReadScreen).
        public System.Action<Item> InfoOpened;

        MenuEvent HandleInfo(UiInput input)
        {
            MenuEvent e = Info.Handle(input);
            if (e.Kind == MenuEventKind.Back)
            {
                if (input.Escape)
                    Play(ItemInfoScreen.SndClose);
                Info = null;
                return new MenuEvent();
            }
            if (e.Item != null)
            {
                Info = null;
                return e;   // the character screen
            }
            if (e.Kind == MenuEventKind.Activate && Info.Chosen >= 0 && Info.Chosen < Info.Actions.Count)
            {
                if (UseAction != null && UseAction(Info.Actions[Info.Chosen]))
                {
                    Info = null;
                    return new MenuEvent(MenuEventKind.Back, null);
                }
            }
            return new MenuEvent();
        }

        public override MenuEvent Handle(UiInput input)
        {
            PointerX = input.PointerX;
            PointerY = input.PointerY;
            if (Info != null)
                return HandleInfo(input);
            int panelClick = navigation.Handle(input);
            if (input.Escape || input.Enter)
            {
                Play(0x1cd);
                CancelDrag();
                return new MenuEvent(MenuEventKind.Back, null);
            }
            Hover = HitItem(input.PointerX, input.PointerY);
            if (panelClick >= 0 && Dragging == null)
            {
                pressAt = -1;
                return ClickOn(panelClick == 0 ? CloseLeft : (panelClick == 1 ? CloseMiddle : CharacterButton));
            }
            if (Inv == null)
                return new MenuEvent();
            pressSeconds += input.Seconds;
            if (Icons != null)
                Icons.Update(Dragging, input.Seconds);
            // Right click on an item (grid or worn), nothing on the cursor: its info screen
            // (inv_screen_poll_input_and_dispatch 0x42bad0 -> ui_gfx_cmd_click_dispatch 0x62fba0 / hud_hover_stat_tooltip).
            if (input.RightClick && Dragging == null && !input.PointerDown)
            {
                Item it = Hover >= 0 && Hover < 100 + Inventory.EquipSlots ? ItemAt(Hover) : null;
                if (it != null && (Hover >= 100 || Hover < (Open == null ? Inventory.BackpackSlots : Open.Contents.Count)))
                {
                    Info = new ItemInfoScreen(it, Catalog);
                    if (InfoOpened != null)
                        InfoOpened(it);
                    return new MenuEvent();
                }
            }
            if (input.Click)
            {
                pressAt = Hover;
                pressX = input.PointerX;
                pressY = input.PointerY;
                pressSeconds = 0;
                // Shift on a stack: one unit splits off onto the cursor at once (0x42bad0, map_entity_alloc).
                Item it = ItemAt(Hover);
                if (input.Shift && it != null && Hover < 100 && it.Quantity > 1)
                {
                    Item one = Item.Create(it.Def, it.Label, 1);
                    one.Condition = it.Condition;
                    one.Charges = it.Charges;
                    one.Flags = it.Flags;
                    it.Quantity--;
                    Dragging = one;
                    DragFrom = -1;
                    pressAt = -1;
                    Play(SndPick);
                }
                return new MenuEvent();
            }
            if (input.PointerDown && pressAt >= 0 && Dragging == null)
            {
                float dx = input.PointerX - pressX, dy = input.PointerY - pressY;
                bool moved = dx * dx + dy * dy > DragPixels * DragPixels;
                Item it = ItemAt(pressAt);
                if ((moved || pressSeconds > DragSeconds) && it != null && (pressAt < 100 || (pressAt >= 100 && pressAt < 200)))
                {
                    Dragging = it;
                    DragFrom = pressAt;
                    Play(SndPick);
                }
                return new MenuEvent();
            }
            if (!input.PointerDown)
            {
                if (Dragging != null)
                {
                    int dst = Hover;
                    if (dst < 0 && InGridPanel(input.PointerX, input.PointerY))
                        dst = NearestCell(input.PointerX, input.PointerY);   // ui_drag_release_off_widget 0x62c8d4
                    Drop(dst);
                    Dragging = null;
                    DragFrom = -1;
                    pressAt = -1;
                    return new MenuEvent();
                }
                if (pressAt >= 0)
                {
                    int at = pressAt;
                    pressAt = -1;
                    if (at == Hover)
                        return ClickOn(at);
                }
            }
            return new MenuEvent();
        }

        // A short click (CLICKED): open a container, follow a breadcrumb, the backpack button.
        MenuEvent ClickOn(int at)
        {
            if (at == CloseLeft || at == CloseMiddle)
                return new MenuEvent(MenuEventKind.Back, null);
            if (at == CharacterButton)
                return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("character", "", PanelButtons.Character));
            if (at == BackpackButton)
            {
                Open = null;
                return new MenuEvent();
            }
            if (at >= 200 && at < 204)
            {
                OpenContainer(Path()[at - 200]);
                return new MenuEvent();
            }
            Item it = ItemAt(at);
            if (at < 100 && it != null && it.Contents != null)
                OpenContainer(it);
            return new MenuEvent();
        }

        static bool InGridPanel(float x, float y)
        {
            return UiRect.FromArt(366, 11, 756, 427).Contains(x, y);
        }

        int NearestCell(float x, float y)
        {
            int cells = Open == null ? Inventory.BackpackSlots : Open.Contents.Count;
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < cells; i++)
            {
                UiRect r = Cell(i);
                float cx = (r.X0 + r.X1) * 0.5f - x, cy = (r.Y0 + r.Y1) * 0.5f - y;
                float d = cx * cx + cy * cy;
                if (d < bd)
                {
                    bd = d;
                    best = i;
                }
            }
            return best;
        }

        // The item shown at a hit code (grid of the open container, equipment, breadcrumb).
        public Item ItemAt(int hit)
        {
            if (hit < 0)
                return null;
            if (hit < 100)
                return GridItem(hit);
            if (hit < 100 + Inventory.EquipSlots)
                return Inv.Equip[hit - 100];
            if (hit >= 200 && hit < 204)
            {
                List<Item> p = Path();
                return hit - 200 < p.Count ? p[hit - 200] : null;
            }
            return null;
        }

        IList<Item> Grid()
        {
            return Open == null ? (IList<Item>)Inv.Backpack : Open.Contents;
        }

        // Takes the dragged item out of where it came from.
        void Detach()
        {
            if (DragFrom >= 0 && DragFrom < 100)
                Grid()[DragFrom] = null;
            else if (DragFrom >= 100 && DragFrom < 100 + Inventory.EquipSlots)
                Inv.Equip[DragFrom - 100] = null;
            if (Inv.Held == Dragging)
                Inv.Held = null;
        }

        // A split-off unit that found no place goes back to the shown container (inv_commit_pending_item 0x62aa50).
        void CancelDrag()
        {
            if (Dragging != null && DragFrom == -1)
                Inventory.AddTo(Grid(), Dragging);
            Dragging = null;
            DragFrom = -1;
            pressAt = -1;
        }

        // was: inv_screen_handle_item_drop (0x62d638), in its order of checks.
        public void Drop(int dst)
        {
            Item it = Dragging;
            if (it == null)
                return;
            if (dst == DragFrom || dst < 0)
            {
                CancelDrag();
                return;
            }
            if (dst == DropButton)
            {
                // inv_drop_dragged_item_on_ground (0x633334): quest items (shop_item_sellable) silently stay.
                if (!Inventory.Droppable(it) || DropToGround == null)
                {
                    CancelDrag();
                    return;
                }
                Detach();
                it.Flags &= ~Item.FlagInContainer;
                DropToGround(it);
                Play(SndGround);
                return;
            }
            if (dst == HexButton)
            {
                // Before the hero has been to the Hex nothing happens; the quest items are refused with a sound.
                if (HexOpen == null || SendToHex == null || !HexOpen())
                {
                    CancelDrag();
                    return;
                }
                if (!Inventory.Droppable(it) || !SendToHex(it))
                {
                    Play(SndRefuse);
                    CancelDrag();
                    return;
                }
                Detach();
                Play(SndHex);
                return;
            }
            Item target = ItemAt(dst);
            // grid to grid: merge stacks of one template (no sound)
            if (dst < 100 && target != null && it.StacksWith(target))
            {
                Detach();
                target.Quantity += it.Quantity;
                return;
            }
            // onto a container (a bag in the grid or a breadcrumb): into it, nested containers included
            if ((dst < 100 || dst >= 200 && dst < 204) && target != null && target.Contents != null)
            {
                if (target == it || Inventory.Inside(it, target))
                {
                    CancelDrag();   // rebuild fix: the original has no guard and loses the bag
                    return;
                }
                Detach();
                if (Inventory.AddInto(target, it))
                    Play(SndIntoContainer);
                else
                    Reattach(it);
                return;
            }
            if (dst < 100 && target != null)
            {
                // an occupied cell: no swap; an item from elsewhere joins the shown container
                if (DragFrom >= 0 && DragFrom < 100)
                    return;
                Detach();
                if (!Inventory.AddTo(Grid(), it))
                    Reattach(it);
                return;
            }
            if (dst == BackpackButton)
            {
                if (Open == null && DragFrom >= 0 && DragFrom < 100)
                {
                    Play(SndIntoContainer);
                    return;
                }
                Detach();
                if (Inventory.AddTo(Inv.Backpack, it))
                    Play(SndIntoContainer);
                else
                    Reattach(it);
                return;
            }
            if (dst >= 100 && dst < 100 + Inventory.EquipSlots)
            {
                int slot = Inventory.EquipSlotFor(it.Def.BodySlot, dst - 100, Inv.Equip);
                if (slot < 0)
                {
                    CancelDrag();
                    return;
                }
                if (Inv.Equip[slot] == it)
                    return;
                Detach();
                Item old = Inv.Equip[slot];
                Inv.Equip[slot] = null;
                if (old != null && !Inventory.AddTo(Grid(), old))
                    Inventory.AddTo(Inv.Backpack, old);
                Inv.Equip[slot] = it;
                Play(SndPlace);
                return;
            }
            if (dst < 100 && target == null)
            {
                Detach();
                it.Flags |= Item.FlagInContainer;
                Grid()[dst] = it;
                Play(SndPlace);
                return;
            }
            CancelDrag();
        }

        // Puts an item that could not move back where it was.
        void Reattach(Item it)
        {
            if (DragFrom >= 0 && DragFrom < 100 && Grid()[DragFrom] == null)
                Grid()[DragFrom] = it;
            else if (DragFrom >= 100 && DragFrom < 100 + Inventory.EquipSlots && Inv.Equip[DragFrom - 100] == null)
                Inv.Equip[DragFrom - 100] = it;
            else
                Inventory.AddTo(Grid(), it);
        }

        // The breadcrumb path to the open container: the top-level backpack item holding it first, then deeper
        // parents, then the open container itself (inv_find_item_path_2 0x64541c). Empty for the backpack.
        public List<Item> Path()
        {
            List<Item> path = new List<Item>();
            if (Open != null && Inv != null)
                Inventory.FindPath(Inv.Backpack, Open, path);
            // more than four: squeezed so the deepest land in the last slot
            while (path.Count > 4)
                path.RemoveAt(3);
            return path;
        }

        // The item in grid cell i of the shown container (the backpack or Open).
        public Item GridItem(int i)
        {
            if (Open == null)
                return Inv.Backpack[i];
            return i < Open.Contents.Count ? Open.Contents[i] : null;
        }

        public void OpenContainer(Item c)
        {
            Open = c;
            Inventory.Pad(c);
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            if (Info != null)
            {
                Info.Build(list, fonts, text);
                return;
            }
            base.Build(list, fonts, text);
            navigation.Build(list, Pressed);
            fontsNow = fonts;
            IUiVectorFont small = InvText.Measurer(fonts);
            if (Inv == null)
                return;
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 lit = new Color32(255, 255, 160, 255);
            int cells = Open == null ? Inventory.BackpackSlots : Open.Contents.Count;
            for (int i = 0; i < cells; i++)
            {
                UiRect r = Cell(i);
                if (i == DragFrom && Dragging != null)
                    list.Fill(r, new Color32(255, 200, 80, 90));
                else if (i == Hover)
                    list.Fill(r, new Color32(255, 220, 140, 40));
                DrawItem(list, small, GridItem(i), r, i == DragFrom && Dragging != null ? lit : white);
            }
            // the dressed figure: worn items' pictures over the fig.dat rects, back to front (PaperDoll)
            foreach (int slot in PaperDoll.DrawOrder(Inv.Equip, Dragging))
                list.Image(PaperDoll.Image(Inv.Equip[slot]), 0, 0, 256, 256, PaperDoll.Rect(Fig, slot));
            for (int k = 0; k < EquipSlotOfRect.Length; k++)
            {
                int slot = EquipSlotOfRect[k];
                UiRect r = EquipRect(k);
                if (Hover == 100 + slot && RectHighlight)
                    list.Fill(r, new Color32(255, 220, 140, 40));
                Item worn = Inv.Equip[slot];
                // body slots show the picture above; the hand discs (and items without a picture) their model,
                // once per slot (feet and hands have two regions)
                if ((slot >= PaperDoll.Slots || PaperDoll.Image(worn) == null) && EquipSlotOfRect[k] != (k > 0 ? EquipSlotOfRect[k - 1] : -1))
                    DrawItem(list, small, worn, r, white);
            }
            if (!RectHighlight && Hover >= 100 && Hover < 100 + Inventory.EquipSlots)
                DrawSlotOutline(list, Hover - 100);
            List<Item> path = Path();
            for (int i = 0; i < 4; i++)
            {
                UiRect r = Crumb(i);
                if (i < path.Count)
                {
                    list.Fill(r, new Color32(0, 0, 0, Hover == 200 + i ? (byte)120 : (byte)70));
                    DrawItem(list, small, path[i], r, path[i] == Open ? lit : white);
                }
            }
            if (Dragging != null && small != null)
            {
                UiRect g = new UiRect(PointerX - 22, PointerY - 20, PointerX + 22, PointerY + 20);
                DrawItem(list, small, Dragging, g, lit, true);
            }
            InvText.Draw(list, fontsNow, Inv.Gold.ToString(System.Globalization.CultureInfo.InvariantCulture), LabelSize, UiRect.FromArt(GoldDisc[0], 56, GoldDisc[2], 72), white, UiAlign.Centre);
            // the armour number under the shield, always shown (hud_set_player_stat_and_gold_text_b 0x62abe0: art x 80
            // vs gold's 280, both 8 px right of their disc's centre, same y)
            int armour = Inv.Stats.ArmourRating(Inv);
            InvText.Draw(list, fontsNow, armour.ToString(System.Globalization.CultureInfo.InvariantCulture), LabelSize, UiRect.FromArt(ShieldDisc[0], 56, ShieldDisc[2], 72), white, UiAlign.Centre);
            InvText.Draw(list, fontsNow, text.Get("pan016") + " " + Inv.Weight() + (CarryMax > 0 ? "/" + CarryMax : ""), WeightSize, UiRect.FromArt(456, 407, 756, 427), white, UiAlign.Centre);
            // the hovered item's full name under the grid
            // buttons (300+) and breadcrumbs (200+) are not equipment slots
            Item h = Hover >= 0 && Hover < 100 && Hover >= cells ? null : ItemAt(Hover);
            if (h != null && Catalog != null)
                InvText.DrawTooltip(list, fontsNow, Catalog.DisplayName(h), HoverSize, UiRect.FromArt(456, 300, 756, 322), lit);
        }

        // NF-028: the hovered slot's worn picture silhouette (not the dragged item, which is off the figure), else
        // a box around each of the slot's regions.
        void DrawSlotOutline(UiDrawList list, int slot)
        {
            Item worn = slot < Inv.Equip.Length ? Inv.Equip[slot] : null;
            if (worn != null && worn != Dragging && slot < PaperDoll.Slots && Outlines != null)
            {
                List<PaperDollOutline.Run> runs = Outlines.Edges(PaperDoll.Image(worn));
                if (runs != null && runs.Count > 0)
                {
                    PaperDollOutline.Draw(list, runs, PaperDoll.Rect(Fig, slot), PaperDollOutline.Colour);
                    return;
                }
            }
            for (int k = 0; k < EquipSlotOfRect.Length; k++)
            {
                if (EquipSlotOfRect[k] == slot)
                    PaperDollOutline.Box(list, EquipRect(k), PaperDollOutline.Colour);
            }
        }

        void DrawItem(UiDrawList list, IUiVectorFont font, Item it, UiRect r, Color32 c)
        {
            DrawItem(list, font, it, r, c, false);
        }

        void DrawItem(UiDrawList list, IUiVectorFont font, Item it, UiRect r, Color32 c, bool held)
        {
            if (it == null || font == null)
                return;
            ItemIconMesh mesh = Icons != null ? Icons.Get(it, held) : null;
            if (mesh != null)
            {
                list.Mesh(mesh, r);
                if (it.Quantity > 1 && !held)
                {
                    // the count at (centre x - 18, centre y + 15.667) art (ui_container_queue_grid_slot_cmds)
                    string q = it.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    float cx = (r.X0 + r.X1) * 0.5f, cy = (r.Y0 + r.Y1) * 0.5f;
                    if (InvText.Vector)
                        InvText.Draw(list, fontsNow, q, CountSize, new UiRect(r.X0 + 2, r.Y1 - CountSize - 1, r.X1 - 2, r.Y1 - 1), CountColour, UiAlign.Left);
                    else
                    {
                        // the pen at (centre x - 18, centre y + 15.667) art, the line's bottom there
                        float px = cx - 18 * UiRect.ArtScaleX, py = cy + 15.667f * UiRect.ArtScaleY;
                        float clh = InvText.LineHeight(fontsNow, CountSize);
                        InvText.Draw(list, fontsNow, q, CountSize, new UiRect(px, py - clh, px + 40, py), CountColour, UiAlign.Left);
                    }
                }
                return;
            }
            string name = Catalog != null ? Catalog.DisplayName(it) : it.Def.Name;
            // up to two lines of the name, cut to the cell width
            string a = Fit(font, NameSize, name, r.Width - 2), rest = name.Length > a.Length ? name.Substring(a.Length).TrimStart() : "";
            string b = Fit(font, NameSize, rest, r.Width - 2);
            float lh = InvText.LineHeight(fontsNow, NameSize) + 1;
            float y = r.Y0 + 3;
            InvText.Draw(list, fontsNow, a, NameSize, new UiRect(r.X0, y, r.X1, y + NameSize), c, UiAlign.Centre);
            if (b.Length > 0)
                InvText.Draw(list, fontsNow, b, NameSize, new UiRect(r.X0, y + lh, r.X1, y + lh + NameSize), c, UiAlign.Centre);
            if (it.Quantity > 1)
                InvText.Draw(list, fontsNow, "x" + it.Quantity, CountSize, new UiRect(r.X0 + 2, r.Y1 - CountSize - 1, r.X1 - 2, r.Y1 - 1), CountColour, UiAlign.Right);
        }

        // The longest prefix of s (cut at a space when possible) that fits width.
        // (bitmap font; the shop screen keeps the original fonts)
        public static string Fit(UiFont font, string s, float width)
        {
            if (font.Measure(s) <= width)
                return s;
            // the longest prefix that fits, grown from the front: shrinking from the whole string measured a
            // 1300-character book description ~1300 times per line, every frame (200 ms frames on the item screen)
            int n = 1;
            while (n < s.Length && font.Measure(s.Substring(0, n + 1)) <= width)
                n++;
            int sp = s.LastIndexOf(' ', n - 1);
            if (sp > 0 && sp < n)
                n = sp;
            return s.Substring(0, n);
        }

        public static string Fit(IUiVectorFont font, float size, string s, float width)
        {
            if (font.Measure(s, size) <= width)
                return s;
            // the longest prefix that fits, grown from the front: shrinking from the whole string measured a
            // 1300-character book description ~1300 times per line, every frame (200 ms frames on the item screen)
            int n = 1;
            while (n < s.Length && font.Measure(s.Substring(0, n + 1), size) <= width)
                n++;
            int sp = s.LastIndexOf(' ', n - 1);
            if (sp > 0 && sp < n)
                n = sp;
            return s.Substring(0, n);
        }
    }
}

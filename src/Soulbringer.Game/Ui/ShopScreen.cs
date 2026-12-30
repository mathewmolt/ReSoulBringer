// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Items;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The trade screen (ui_run_shop_screen 0x435650, shop_ui_create_screen 0x6460b0) on the original trd_u art:
    // the merchant's portrait (mirrored) in the ring on the left, the gold under it, four tab buttons below
    // (shop_ui_set_mode 0x63e324), four container-path slots and the bag button in the middle, the 5x5 item grid with
    // scroll arrows on the right (shop_ui_build_item_list 0x63e910) and "Encumbrance carried/max" under it
    // (shop_ui_create_gold_and_weight_text 0x641b10). A click on a cell runs the mode's action
    // (shop_dispatch_item_action 0x63e0b4). Every text position, font and anchor is the original's at 640x480, in
    // whole screen pixels; docs/mechanics/shops.md 5.
    public class ShopScreen : MenuScreen
    {
        public Shop Shop;
        public Inventory Inv;
        public ItemCatalog Catalog;
        public string Npc;
        public string Portrait;       // the merchant's portrait stem (assets/textures/ports), null = none
        public int Mode;              // g_shop_mode: 2 buy/sell entry, 7 buy, 9 sell, 3 identify, 4/13 repair, 5 recharge, 6 give/take entry, 8 give, 10 take
        public int Mask;              // shop_get_item_type_mask
        public Item Browse;           // g_shop_src_container: the hero's container shown in sell/give (null = backpack)
        public int Scroll;            // first stock entry (0x1e4668c), by rows of five
        public int Hover = -1;        // the hovered grid cell with an item (0x6b84ec)
        public int CarryMax;          // the carry limit after the weight ("179/200"); 0 = weight only
        public bool ToolTips = true;  // options "Tool Tips" (0x6b80f4): the hovered item's name at the pointer
        public List<Item> List = new List<Item>();
        // Host hooks: can the hero carry this item, post a message (red), play a sound.
        public System.Predicate<Item> CanCarry;
        public System.Action<string> Post;
        public System.Action<int> Sound;
        public UiText Text;
        public ItemIcons Icons;
        public ItemInfoScreen Info;   // right click on an item: its info screen over this one (result 0xd)

        public const int SndBuy = 0x1c9, SndRefuse = 0x1ca, SndRepair = 0x1c8, SndRecharge = 0x1c7, SndTab = 0x1cd;
        int[] tabMode = new int[4];
        string[] tabKey = new string[4];
        bool[] tabLit = new bool[4];  // hud_set_slot_color_by_state 1: the 5pxx font (else 5pxy)

        public ShopScreen(Shop shop, Inventory inv, ItemCatalog items, string npc, int mode)
        {
            Shop = shop;
            Inv = inv;
            Catalog = items;
            Npc = npc;
            Background = "screens/trd_u";
            Pressed = "screens/trd_d";
            Mask = ShopTable.Mask(shop.Name);
            SetMode(mode);
        }

        // ---- layout: the original's constants at 640x480, truncated to whole pixels as it does ----

        const int W = VirtualScreen.Width, H = VirtualScreen.Height;
        const double PxX = W / 768.0, PxY = H / 512.0;   // 0x36a1340 / 0x36a1348 (1/768, 1/512) x screen size

        static int Tw(double k) { return (int)(k * W); }
        static int Th(double k) { return (int)(k * H); }

        // Grid cell centre in art space (shop_ui_build_item_list: x = 60c + 26 + 446, y = 55r + 23.5 + 69, truncated).
        public static int CellArtX(int i) { return 472 + 60 * (i % 5); }
        public static int CellArtY(int i) { return (int)(55f * (i / 5) + 23.5f + 69f); }

        // The cell's command rect (the model, the hover and click area): 52 x 47 art around the centre, in pixels.
        public static UiRect Cell(int i)
        {
            int w = (int)(PxX * 52.0), h = (int)(PxY * 47.0);
            int x = (int)(CellArtX(i) * PxX) - w / 2, y = (int)(CellArtY(i) * PxY) - h / 2;
            return new UiRect(x, y, x + w, y + h);
        }

        // The dark backdrop of a priced cell the hero cannot take (ui_run_shop_screen's grid pass, 0x3679138..):
        // art x 446 + 60c .. + 52, y 69 + 55r .. + 47.
        public static UiRect ShadeRect(int i)
        {
            int c = i % 5, r = i / 5;
            return new UiRect((int)((446 + 60 * c) * PxX), (int)((69 + 55 * r) * PxY),
                (int)((52 + 60 * c + 446) * PxX), (int)((47 + 55 * r + 69) * PxY));
        }

        // Tab slots (0x36a1a38..): x .14323...32161, y .65039 + .04297 i .. + .03906.
        static readonly double[] TabY = { 0.650390625, 0.693359375, 0.736328125, 0.779296875 };
        static readonly double[] TabY1 = { 0.689453125, 0.732421875, 0.775390625, 0.818359375 };
        public static UiRect Tab(int i)
        {
            return new UiRect(Tw(0.14322916666666666), Th(TabY[i]), Tw(0.3216145833333333), Th(TabY1[i]));
        }

        // Container-path slot i (shop_ui_queue_container_path_slots 0x63c0c0): art y 258 - 55 i .. + 43, x .46875..52734.
        public static UiRect Crumb(int i)
        {
            int y = 258 - 55 * i;
            return new UiRect(Tw(0.46875), (int)(y * PxY), Tw(0.52734375), (int)((y + 43) * PxY));
        }

        // The item in a path slot: centred at (.49740 W, (y + 21) art), .05859 W x .08398 H.
        static UiRect CrumbIcon(int i)
        {
            int y = 258 - 55 * i;
            int cx = Tw(0.4973958333333333), cy = (int)((y + 21) * PxY);
            int w = Tw(0.05859375), h = Th(0.083984375);
            return new UiRect(cx - w / 2, cy - h / 2, cx - w / 2 + w, cy - h / 2 + h);
        }

        public static readonly UiRect ScrollUp = new UiRect(Tw(0.75), Th(0.06640625), Tw(0.7916666666666666), Th(0.119140625));
        public static readonly UiRect ScrollDown = new UiRect(Tw(0.75), Th(0.671875), Tw(0.7916666666666666), Th(0.724609375));
        // The bag button (0x1e4c250): x unrounded, the others stored as floats.
        public static readonly UiRect BagButton = new UiRect((float)(W * 0.4622395833333333), (float)(0.625 * H), (float)(0.5403645833333333 * W), (float)(H * 0.74609375));
        // The merchant portrait (0x1e46690): (.12370 W, .16602 H), .225 W x .3 H.
        public static readonly UiRect PortraitRect = new UiRect(Tw(0.12369791666666666), Th(0.166015625),
            Tw(0.12369791666666666) + Tw(0.225), Th(0.166015625) + Th(0.3));
        // The bottom bar's middle button (0x36a1978..): back to the game (result 0). Its left and right buttons
        // (results 1 inventory, 2 character) are not wired here.
        public static readonly UiRect BarMiddle = new UiRect(Tw(0.4583333333333333), Th(0.875), Tw(0.5416666666666666), Th(1.0));

        // Text pens (shop_ui_create_gold_and_weight_text): gold (.234375 W, .5625 H), the weight (.81120 W, .80469 H)
        // and its caption pan016 (.703125 W, .80469 H), all centred on the pen (anchor 1).
        public static readonly int GoldX = Tw(0.234375), GoldY = Th(0.5625);
        public static readonly int WeightX = Tw(0.8111979166666666), WeightY = Th(0.8046875);
        public static readonly int CaptionX = Tw(0.703125), CaptionY = Th(0.8046875);

        // The price label's pen (left edge, vertical centre; anchor 3): (centre x - 26 + 5, centre y - 15.667) art, 2 px up.
        public static int PriceX(int i) { return (int)(PxX * ((CellArtX(i) - 26f) + 5f)); }
        public static int PriceY(int i) { return (int)((CellArtY(i) - 15.666667f) * PxY - 2.0); }
        // The "X n" stack count (and recharge's "C n/max") pen: (centre x - 21, centre y + 15.667) art, the count 2 px down.
        public static int CountY(int i, bool count) { return (int)((CellArtY(i) + 15.666667f) * PxY + (count ? 2.0 : 0.0)); }

        // shop_ui_set_mode (0x63e324): tab labels and their fonts; slot 3 is Exit (pan164).
        public void SetMode(int mode)
        {
            Mode = mode;
            Scroll = 0;
            for (int i = 0; i < 4; i++)
            {
                tabKey[i] = null;
                tabMode[i] = -1;
                tabLit[i] = false;
            }
            bool exit = true;
            switch (mode)
            {
                case 2:
                case 7: Pair(1, "pan161", 7, true, 2, true, "pan162", 9, false); break;
                case 9: Pair(1, "pan161", 7, false, 2, false, "pan162", 9, true); break;
                case 6:
                case 8: Pair(2, "pan169", 8, true, 1, false, "pan170", 10, false); break;
                case 10: Pair(2, "pan169", 8, false, 1, false, "pan170", 10, true); break;
                case 3: Single("pan163", 11); break;
                case 4:
                case 13: Single("pan165", 13); break;
                case 5: Single("pan168", 12); break;
                default: exit = false; break;   // the slots stay cleared
            }
            if (exit)
            {
                tabKey[3] = "pan164";
                tabMode[3] = 1;
            }
            Rebuild();
        }

        void Single(string key, int target)
        {
            tabKey[0] = key;
            tabMode[0] = target;
            tabLit[0] = true;
        }

        // Two labels gated by the shop's flag bits (+0x22): the first bit's into slot 0, the second's into the next.
        void Pair(int bit1, string k1, int m1, bool lit1, int bit2, bool maskCheck, string k2, int m2, bool lit2)
        {
            int slot = 0;
            if ((Shop.Flags22 & bit1) != 0)
            {
                tabKey[0] = k1;
                tabMode[0] = m1;
                tabLit[0] = lit1;
                slot = 1;
            }
            if ((Shop.Flags22 & bit2) != 0 && (!maskCheck || Mask != 0x1000))
            {
                tabKey[slot] = k2;
                tabMode[slot] = m2;
                tabLit[slot] = lit2;
            }
        }

        bool StockMode { get { return Mode == 2 || Mode == 7 || Mode == 10; } }
        bool ListMode { get { return Mode == 2 || Mode == 7 || Mode == 9; } }
        bool Recharge { get { return Mode == 5 || Mode == 12; } }

        // shop_ui_refresh / shop_collect_container_items (0x63bc78): what the grid lists in this mode.
        public void Rebuild()
        {
            List.Clear();
            if (StockMode)
            {
                for (int i = 0; i < Shop.Items.Count; i++)
                    List.Add(Shop.Items[i]);
                return;
            }
            IList<Item> src = Browse != null ? Browse.Contents : (IList<Item>)Inv.Backpack;
            bool flatten = Mode == 4 || Mode == 11 || Mode == 13 || Mode == 3;
            // NF-042: a smith also takes what the hero wears and wields. First, as the grid shows only 25 entries.
            if ((Mode == 4 || Mode == 13) && Browse == null && !Inv.OriginalRepairList)
            {
                foreach (Item worn in Inv.Equip)
                {
                    if (worn != null && Lists(worn) && !List.Contains(worn))
                        List.Add(worn);
                }
            }
            Collect(src, flatten);
        }

        void Collect(IList<Item> src, bool flatten)
        {
            for (int i = 0; i < src.Count; i++)
            {
                Item it = src[i];
                if (it == null)
                    continue;
                if (Lists(it))
                    List.Add(it);
                if (flatten && it.Contents != null)
                    Collect(it.Contents, true);
            }
        }

        bool Lists(Item it)
        {
            switch (Mode)
            {
                case 9: return true;
                case 6:
                case 8: return (it.Def.UseFlags[0] & Mask) != 0 || it.Contents != null;
                case 3:
                case 11: return (it.Def.UseFlags[2] & Mask) != 0 && (it.Flags & Item.FlagIdentified) == 0;
                case 5:
                case 12: return (it.Def.UseFlags[3] & Mask) != 0 && it.Charges < it.Def.MaxCharges;
                case 4:
                case 13: return (it.Def.UseFlags[3] & Mask) != 0 && it.Condition < it.Def.MaxCondition;
            }
            return false;
        }

        // The first list entry shown: the stock scrolls, the hero's lists show their first 25.
        int First { get { return StockMode ? Scroll : 0; } }

        // The item in grid cell i, or null.
        public Item CellItem(int i)
        {
            int k = First + i;
            return i >= 0 && i < 25 && k < List.Count ? List[k] : null;
        }

        // The price of an item in this mode, or -1.
        public int Price(Item it)
        {
            switch (Mode)
            {
                case 2:
                case 7: return ShopPrices.Buy(it, Shop.BuyMult);
                case 9: return ShopPrices.Sell(it, Shop.SellMult);
                case 3:
                case 11: return ShopPrices.Identify(it);
                case 4:
                case 13: return ShopPrices.Repair(it, Shop.BuyMult);
                case 5:
                case 12: return ShopPrices.Recharge(it);
            }
            return -1;
        }

        // shop_ui_build_item_list's per-cell flags: priced (+0) and affordable (+4), and the price label ("G n ",
        // none for 0). A priced cell that is not affordable gets the dark backdrop; buy mode never sets "priced"
        // (original), so its cells are never darkened. Sell: not bought by this shop, or a container with
        // something in it, is unaffordable and unpriced.
        public void CellState(Item it, out bool priced, out bool affordable, out int price)
        {
            priced = false;
            affordable = true;
            price = 0;
            switch (Mode)
            {
                case 2:
                case 7:
                    price = ShopPrices.Buy(it, Shop.BuyMult);
                    break;
                case 9:
                    priced = true;
                    if ((it.Def.UseFlags[0] & Mask) == 0 || (it.Contents != null && Contents(it)))
                        affordable = false;
                    price = affordable ? ShopPrices.Sell(it, Shop.SellMult) : 0;
                    break;
                case 5:
                case 12:
                    priced = true;
                    price = ShopPrices.Recharge(it);
                    affordable = price <= Inv.Gold;
                    break;
                case 4:
                case 13:
                    priced = true;
                    price = it.Contents != null ? 0 : ShopPrices.Repair(it, Shop.BuyMult);
                    affordable = price <= Inv.Gold;
                    break;
                case 3:
                    priced = true;
                    price = it.Contents != null ? 0 : ShopPrices.Identify(it);
                    affordable = price <= Inv.Gold;
                    break;
            }
        }

        int HitCell(float x, float y)
        {
            for (int i = 0; i < 25; i++)
            {
                if (Cell(i).Contains(x, y))
                    return i;
            }
            return -1;
        }

        int pressTab = -1;            // the tab under a held button (0x6b8884): drawn pressed, its label 1 px down
        bool pointerDown;
        float pointerX, pointerY;
        // The bought / sold item rising out of or sinking into the bag (0x1e46788, radius step 0x6b89d8: buy and take
        // grow 5 -> 28, sell and give shrink 28 -> 5, one step per frame of the original's ~30 fps loop).
        public Item AnimItem;
        public float AnimStep;
        int animDir;
        public const float AnimStepsPerSecond = 30f;

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        void StartAnim(Item it, bool grow)
        {
            AnimItem = it;
            animDir = grow ? 1 : -1;
            AnimStep = grow ? 5 : 0x1c;
        }

        void StepAnim(float seconds)
        {
            if (AnimItem == null)
                return;
            AnimStep += animDir * seconds * AnimStepsPerSecond;
            if ((animDir > 0 && AnimStep >= 0x1c) || (animDir < 0 && AnimStep <= 5))
                AnimItem = null;
        }

        MenuEvent HandleInfo(UiInput input)
        {
            MenuEvent e = Info.Handle(input);
            if (e.Kind == MenuEventKind.Back || e.Item != null)   // the character button too: back to the shop
            {
                if (input.Escape)
                    Play(ItemInfoScreen.SndClose);
                Info = null;
            }
            return new MenuEvent();
        }

        public override MenuEvent Handle(UiInput input)
        {
            pointerX = input.PointerX;
            pointerY = input.PointerY;
            pointerDown = input.PointerDown;
            if (Info != null)
                return HandleInfo(input);
            StepAnim(input.Seconds);
            if (input.Escape)
            {
                Play(SndTab);   // shop_ui_poll_input_and_dispatch: Esc plays 0x1cd and closes
                return new MenuEvent(MenuEventKind.Back, null);
            }
            Hover = HitCell(input.PointerX, input.PointerY);
            if (Hover >= 0 && CellItem(Hover) == null)
                Hover = -1;
            if (Icons != null)
                Icons.Update(Hover >= 0 ? CellItem(Hover) : null, input.Seconds);
            if (!input.PointerDown)
                pressTab = -1;
            if (input.RightClick && Hover >= 0)
            {
                Info = new ItemInfoScreen(CellItem(Hover), Catalog);
                return new MenuEvent();
            }
            if (!input.Click)
                return new MenuEvent();
            if (BarMiddle.Contains(input.PointerX, input.PointerY))
                return new MenuEvent(MenuEventKind.Back, null);
            for (int i = 0; i < 4; i++)
            {
                if (tabKey[i] != null && Tab(i).Contains(input.PointerX, input.PointerY))
                {
                    pressTab = i;
                    return TabClick(tabMode[i]);
                }
            }
            if (ScrollUp.Contains(input.PointerX, input.PointerY))
            {
                if (Scroll > 0)
                    Scroll -= 5;
                if (Scroll < 0)
                    Scroll = 0;
            }
            else if (ScrollDown.Contains(input.PointerX, input.PointerY))
            {
                // only with more than 25 entries, and at least 15 stay in view
                if (Shop.Items.Count > 25 && Shop.Items.Count - (Scroll + 5) >= 15)
                    Scroll += 5;
            }
            else if (BagButton.Contains(input.PointerX, input.PointerY))
            {
                Browse = null;
                Rebuild();
            }
            else if (ShowsPath)
            {
                List<Item> path = Path();
                for (int i = 0; i < 4 && i < path.Count; i++)
                {
                    if (Crumb(i).Contains(input.PointerX, input.PointerY) && path[i] != Browse)
                    {
                        Browse = path[i];
                        Rebuild();
                    }
                }
            }
            if (Hover >= 0)
            {
                Act(CellItem(Hover));
                Rebuild();
                Hover = -1;
            }
            return new MenuEvent();
        }

        // shop_ui_handle_tab_click (0x63e144): Exit closes; a tab of the other half switches mode (sound 0x1cd,
        // back to the backpack); the single-tab modes' own tab does nothing.
        MenuEvent TabClick(int target)
        {
            if (target == 1)
                return new MenuEvent(MenuEventKind.Back, null);
            bool switches = false;
            switch (Mode)
            {
                case 2: switches = target == 7 || target == 9; break;
                case 6:
                case 8:
                case 10: switches = target == 8 || target == 10; break;
                case 7: switches = target == 9; break;
                case 9: switches = target == 7; break;
            }
            if (switches)
            {
                Play(SndTab);
                Browse = null;
                SetMode(target);
            }
            return new MenuEvent();
        }

        // The path slots show only in sell, identify and recharge (0x63c0c0: modes 9, 11, 12).
        bool ShowsPath { get { return Mode == 9 || Mode == 11 || Mode == 12; } }

        public List<Item> Path()
        {
            List<Item> path = new List<Item>();
            if (Browse != null)
                Inventory.FindPath(Inv.Backpack, Browse, path);
            while (path.Count > 4)
                path.RemoveAt(3);
            return path;
        }

        void Say(string key, string fallback)
        {
            if (Post == null)
                return;
            string t = Text != null ? Text.Get(key) : null;
            Post(string.IsNullOrEmpty(t) || t == key ? fallback : t);
        }

        // shop_dispatch_item_action (0x63e0b4)
        public void Act(Item it)
        {
            switch (Mode)
            {
                case 2:
                case 7: BuyOne(it); break;
                case 9: SellOne(it); break;
                case 6:
                case 8: Give(it); break;
                case 10: Take(it); break;
                case 3:
                case 11: Service(it, ShopPrices.Identify(it), 0); break;
                case 4:
                case 13: Service(it, ShopPrices.Repair(it, Shop.BuyMult), 1); break;
                case 12: Service(it, ShopPrices.Recharge(it), 2); break;
            }
        }

        static Item OneOf(Item it)
        {
            Item one = Item.Create(it.Def, it.Label, 1);
            one.Condition = it.Condition;
            one.Charges = it.Charges;
            one.Flags = it.Flags;
            return one;
        }

        // shop_action_buy_item (0x63d104): gold (trad01), carry (trad00), both refused with 0x1ca; one unit to the
        // hero, 0x1c9. The rising item shows only while the stock entry remains (original).
        void BuyOne(Item it)
        {
            int cost = ShopPrices.Buy(it, Shop.BuyMult);
            if (Inv.Gold < cost)
            {
                Say("trad01", "You have insufficient funds");
                Play(SndRefuse);
                return;
            }
            Item one = it.Quantity > 1 ? OneOf(it) : it;
            if (CanCarry != null && !CanCarry(one))
            {
                Say("trad00", "Too heavy");
                Play(SndRefuse);
                return;
            }
            if (!Inventory.AddTo(Inv.Backpack, one))
            {
                Say("trad05", "You do not have enough space");
                Play(SndRefuse);
                return;
            }
            Inv.Gold -= cost;
            if (one == it)
                Shop.Items.Remove(it);
            else
            {
                it.Quantity--;
                StartAnim(it, true);
            }
            Shop.Dirty = true;
            Play(SndBuy);
        }

        // shop_action_sell_item (0x63cb04): a non-empty container is browsed into; the shop must buy the kind
        // (trad02, 0x1ca); one unit sold at a time, 0x1c9, the item sinks into the bag.
        void SellOne(Item it)
        {
            if (it.Contents != null && Contents(it))
            {
                Browse = it;
                return;
            }
            if ((it.Def.UseFlags[0] & Mask) == 0 || !Inventory.Droppable(it))
            {
                Say("trad02", "I do not buy that item");
                Play(SndRefuse);
                return;
            }
            Inv.Gold += ShopPrices.Sell(it, Shop.SellMult);
            Item sold;
            if (it.Quantity > 1)
            {
                it.Quantity--;
                sold = OneOf(it);
            }
            else
            {
                Detach(it);
                sold = it;
            }
            Shop.Add(sold);
            StartAnim(sold, false);
            Play(SndBuy);
        }

        static bool Contents(Item c)
        {
            for (int i = 0; i < c.Contents.Count; i++)
            {
                if (c.Contents[i] != null)
                    return true;
            }
            return false;
        }

        // shop_action_store_item (0x63ccd4): the whole item to the shop / chest, no payment, 0x1c9.
        void Give(Item it)
        {
            if (it.Contents != null && Contents(it))
            {
                Browse = it;
                return;
            }
            if ((it.Def.UseFlags[0] & Mask) == 0)
            {
                Say("trad02", "I do not buy that item");
                Play(SndRefuse);
                return;
            }
            Detach(it);
            Shop.Add(it);
            StartAnim(it, false);
            Play(SndBuy);
        }

        // shop_action_take_item (0x63d284): carry check (trad00, 0x1ca), no cost, 0x1c9.
        void Take(Item it)
        {
            if (CanCarry != null && !CanCarry(it))
            {
                Say("trad00", "Too heavy");
                Play(SndRefuse);
                return;
            }
            if (!Inventory.AddTo(Inv.Backpack, it))
                return;
            Shop.Items.Remove(it);
            Shop.Dirty = true;
            StartAnim(it, true);
            Play(SndBuy);
        }

        // Identify (0), repair (1), recharge (2): gold check (trad01, 0x1ca), pay, apply.
        void Service(Item it, int cost, int kind)
        {
            if (Inv.Gold < cost)
            {
                Say("trad01", "You have insufficient funds");
                Play(SndRefuse);
                return;
            }
            Inv.Gold -= cost;
            if (kind == 0)
            {
                it.Flags |= Item.FlagIdentified;
                Play(SndBuy);
            }
            else if (kind == 1)
            {
                it.Condition = it.Def.MaxCondition;
                Play(SndRepair);
            }
            else
            {
                it.Charges = it.Def.MaxCharges;
                Play(SndRecharge);
            }
        }

        // Takes an item out of wherever it is in the hero's belongings.
        void Detach(Item it)
        {
            if (Remove(Inv.Backpack, it))
                return;
            for (int i = 0; i < Inv.Equip.Length; i++)
            {
                if (Inv.Equip[i] == it)
                    Inv.Equip[i] = null;
            }
            if (Inv.Held == it)
                Inv.Held = null;
        }

        static bool Remove(IList<Item> slots, Item it)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] == it)
                {
                    slots[i] = null;
                    return true;
                }
                if (slots[i] != null && slots[i].Contents != null && Remove(slots[i].Contents, it))
                    return true;
            }
            return false;
        }

        // ---- drawing ----

        // A widget's text at pen (x, y) by anchor (ui_widget_compute_anchor_offset 0x621774): 1 centred,
        // 3 left edge and vertical centre, 6 top left, 7 bottom left. The line is measured as the original's widget
        // text (ui_widget_refresh_layout 0x411634): a 1-pixel gap after unpaired characters, the last glyph's
        // included. Untinted glyphs, 1:1 pixels. Returns the text's rect.
        public static UiRect DrawAt(UiDrawList list, UiFont f, string s, int x, int y, int anchor)
        {
            int saved = f.UnpairedGap;
            f.UnpairedGap = 1;
            int w = s.Length == 0 ? 0 : (int)f.Measure(s, 1f) + 1, h = f.LineHeight;
            int left = x, top = y;
            if (anchor == 1)
            {
                left = x - (int)(w * 0.5);
                top = y - (int)(h * 0.5);
            }
            else if (anchor == 3)
                top = y - (int)(h * 0.5);
            else if (anchor == 7)
                top = y - h;
            f.Draw(list, s, left, top, White);
            f.UnpairedGap = saved;
            return new UiRect(left, top, left + w, top + h);
        }

        static readonly Color32 White = new Color32(255, 255, 255, 255);
        public static readonly Color32 Shade = new Color32(0, 0, 0, 160);

        static string Num(int n)
        {
            return n.ToString(CultureInfo.InvariantCulture);
        }

        static string T(UiText text, string key, string fallback)
        {
            string s = text != null ? text.Get(key) : null;
            return string.IsNullOrEmpty(s) || s == key ? fallback : s;
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            if (Info != null)
            {
                Info.Build(list, fonts, text);
                return;
            }
            base.Build(list, fonts, text);
            Text = text;
            UiFont small = fonts.Get(UiFonts.Hud);         // 5pxy: the widgets' default font
            UiFont lit = fonts.Get(UiFonts.HudLit);        // 5pxx: the selected tab
            UiFont count = fonts.Get(UiFonts.HudCount);    // 5pxb: stack counts
            UiFont tip = fonts.Get(UiFonts.Button);        // hbut: the hover label (0x213acf4)
            if (lit == null)
                lit = small;
            if (count == null)
                count = small;

            // the merchant's portrait, mirrored (ui_run_shop_screen swaps each u pair of the 256x256 quad)
            if (Portrait != null)
            {
                list.Image(Soulbringer.Dialogue.DialogueView.PortraitImage(Portrait), 0, 0, 256, 256, PortraitRect);
                list.Cmds[list.Cmds.Count - 1].FlipX = true;
            }
            // a held tab and the bottom bar's middle button show the trd_d art
            if (pressTab >= 0 && pointerDown && tabKey[pressTab] != null && Tab(pressTab).Contains(pointerX, pointerY))
                PressedImage(list, Pressed, Tab(pressTab));
            if (pointerDown && BarMiddle.Contains(pointerX, pointerY))
                PressedImage(list, Pressed, BarMiddle);
            // the bag button shows the backpack (trd_d, page 0x64 uv 96,64 63x62) in sell and give
            if (Mode == 8 || Mode == 9)
                list.Image(Pressed, 352, 320, 63, 62, BagButton);

            for (int i = 0; i < 25; i++)
            {
                Item it = CellItem(i);
                if (it == null)
                    continue;
                UiRect r = Cell(i);
                bool priced, affordable;
                int price;
                CellState(it, out priced, out affordable, out price);
                if (priced && !affordable)
                    list.Fill(ShadeRect(i), Shade);
                else if (i == Hover)
                    list.Fill(r, new Color32(255, 220, 140, 40));
                ItemIconMesh mesh = Icons != null ? Icons.Get(it, i == Hover) : null;
                if (mesh != null)
                    list.Mesh(mesh, r);
                else if (small != null)
                    DrawName(list, small, it, r);
                if (small == null)
                    continue;
                if (Mode != 3 && Mode != 4 && Mode != 5 && it.Quantity > 1)
                    DrawAt(list, count, T(text, "panmul", "X ") + Num(it.Quantity) + T(text, "pangpt", " "), PriceX(i), CountY(i, true), 3);
                if (Recharge)
                    DrawAt(list, small, T(text, "pancha", "C ") + Num(it.Charges) + T(text, "panhps", "/") + Num(it.Def.MaxCharges), PriceX(i), CountY(i, false), 3);
                if (price > 0)
                    DrawAt(list, small, T(text, "pangld", "G ") + Num(price) + T(text, "pangpt", " "), PriceX(i), PriceY(i), 3);
            }

            if (ShowsPath)
            {
                List<Item> path = Path();
                for (int i = 0; i < 4 && i < path.Count; i++)
                {
                    ItemIconMesh mesh = Icons != null ? Icons.Get(path[i], false) : null;
                    if (mesh != null)
                        list.Mesh(mesh, CrumbIcon(i));
                    else if (small != null)
                        DrawName(list, small, path[i], Crumb(i));
                }
            }

            if (AnimItem != null && Icons != null)
            {
                // at (.49740 W, H - .68359 H): the bag button's centre; radius = the step (22 = a grid icon)
                ItemIconMesh mesh = Icons.Get(AnimItem, false);
                if (mesh != null)
                {
                    float cx = Tw(0.4973958333333333), cy = H - (int)(H - 0.68359375 * H);
                    list.Mesh(Scaled(mesh, AnimStep / ItemIcons.RadiusPixels), new UiRect(cx - 1, cy - 1, cx + 1, cy + 1));
                }
            }

            if (small == null)
                return;
            for (int i = 0; i < 4; i++)
            {
                if (tabKey[i] == null)
                    continue;
                UiRect r = Tab(i);
                int x = (int)r.X0 + (int)r.Width / 2, y = (int)r.Y0 + (int)r.Height / 2;
                if (i == pressTab && pointerDown && r.Contains(pointerX, pointerY))
                    y++;
                DrawAt(list, tabLit[i] ? lit : small, T(text, tabKey[i], tabKey[i]), x, y, 1);
            }
            DrawAt(list, small, Num(Inv.Gold), GoldX, GoldY, 1);
            if (ListMode)
            {
                DrawAt(list, small, Num(Inv.Weight()) + (CarryMax > 0 ? "/" + Num(CarryMax) : ""), WeightX, WeightY, 1);
                DrawAt(list, small, T(text, "pan016", "Encumbrance"), CaptionX, CaptionY, 1);
            }

            // the hovered item's name at the pointer (hud_update_hover_tooltip_items 0x437b20, ui_label_place_near_point
            // 0x556de0): bottom-left 32 px below the pointer in the top half, top-left 26 px above it in the bottom
            // half, on a dark pad of W/200 x H/154 (ui_draw_focused_widget_outline 0x554b30)
            Item h = Hover >= 0 ? CellItem(Hover) : null;
            if (ToolTips && h != null && Catalog != null && tip != null)
            {
                int px = (int)pointerX, py = (int)pointerY;
                bool below = py <= H / 2;
                UiDrawList glyphs = new UiDrawList();
                UiRect tr = DrawAt(glyphs, tip, Catalog.DisplayName(h), px, below ? py + 0x20 : py - 0x1a, below ? 7 : 6);
                list.TooltipBackdrop(tr);
                list.Cmds.AddRange(glyphs.Cmds);
            }
        }

        // Without a model: the item's name in up to two lines (rebuild fallback).
        void DrawName(UiDrawList list, UiFont f, Item it, UiRect r)
        {
            string name = Catalog != null ? Catalog.DisplayName(it) : it.Def.Name;
            string a = InventoryScreen.Fit(f, name, r.Width - 2);
            string rest = name.Length > a.Length ? name.Substring(a.Length).TrimStart() : "";
            string b = InventoryScreen.Fit(f, rest, r.Width - 2);
            f.Draw(list, a, (int)(r.X0 + (r.Width - f.Measure(a)) * 0.5f), (int)r.Y0 + 9, White);
            if (b.Length > 0)
                f.Draw(list, b, (int)(r.X0 + (r.Width - f.Measure(b)) * 0.5f), (int)r.Y0 + 10 + f.LineHeight, White);
        }

        static ItemIconMesh Scaled(ItemIconMesh m, float s)
        {
            ItemIconMesh o = new ItemIconMesh();
            for (int i = 0; i < m.Vertices.Count; i++)
            {
                ItemIconMesh.Vertex v = m.Vertices[i];
                v.X *= s;
                v.Y *= s;
                o.Vertices.Add(v);
            }
            o.Pages.AddRange(m.Pages);
            o.Shades.AddRange(m.Shades);
            return o;
        }
    }
}

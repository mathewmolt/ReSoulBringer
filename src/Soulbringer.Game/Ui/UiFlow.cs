// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The screen flow: title -> game; Esc or the HUD's options button in game -> the options screen, which in game is
    // the original's game menu (Load / Save / Quit / Resume, OptionsMenu); save/load from it, back with Esc.
    // The game is paused whenever a menu is up (IsPaused). Engine independent: the platform feeds UiInput
    // and draws the UiDrawList that Build fills. Spec: docs/mechanics/hud.md.
    public class UiFlow
    {
        public UiScreen Screen = UiScreen.Game;
        public GameSettings Settings = new GameSettings();
        public Hud Hud = new Hud();
        public UiFonts Fonts = new UiFonts();
        public UiText Text = new UiText();
        public MenuScreen Menu;     // the current menu (null in game)
        List<UiScreen> back = new List<UiScreen>();
        public HudCommand LastHudCommand;
        // Game data the inventory and save screens show (set by the host; null = empty screens).
        public Soulbringer.Items.Inventory Inventory;
        public Soulbringer.World.WorldState World;                    // the hero's stats for the character screen (host)
        public Soulbringer.Items.ItemCatalog Items;
        public Soulbringer.Formats.Save.SaveSlotIndex Slots;
        public List<Soulbringer.World.SaveEntry> SaveEntries;
        public int NextSaveSlot = 5;
        public int LoadTab;   // NF-022: the load screen's Saves / Library tab, kept for the session only
        public string DefaultSaveName = "";
        public string PendingSaveName = "";
        public bool IsEditingSaveName()
        {
            SaveLoadMenu saves = Menu as SaveLoadMenu;
            ComboScreen combo = Menu as ComboScreen;
            return (saves != null && saves.Editing) || (combo != null && combo.Editing);
        }
        // The combo screen's start tab (0x357dc0c: set by a right click on a HUD sequence slot, kept otherwise) and
        // the move damage table for its icons (host).
        public int ComboTab;
        public Soulbringer.Formats.Items.DamDat ComboDamage;

        // Binds the HUD's sequence slots to the world's records (docs/mechanics/combo-screen.md).
        void BindCombos()
        {
            Hud.Combos = World != null ? World.Book() : null;
        }

        // Opens the combo screen on a tab (HUD right click on sequence slot `tab`), or on the last one (-1).
        public void OpenCombo(int tab)
        {
            if (tab >= 0)
                ComboTab = tab;
            Open(UiScreen.Combo);
        }
        public int PendingSlot = -1;     // the slot of the last SaveGame / LoadGame action
        public MessageQueue Messages;
        public System.Action<int> InventorySound;
        public System.Predicate<Soulbringer.Items.Item> CanCarry;      // the trade screen's carry check (host)
        public System.Action<string> PostMessage;                     // a red message line text (host)
        public System.Func<Soulbringer.Formats.Items.ActionDef, bool> UseItemAction;   // item info actions (host)
        public System.Action<Soulbringer.Items.Item> ItemInfoOpened;   // the inventory's info screen opened (host: ReadScreen)
        public System.Func<int> CarryLimit;                           // the hero's carry limit (host)
        public PaperDollOutline DollOutlines;                         // NF-028 figure hover outlines (host; null = boxes)
        public int[] Fig;                                             // data/fig.dat paper-doll rects (host; null = shipped values)
        ShopScreen nextShop;
        int spellSchool;
        public System.Func<string, string> ShopPortrait;              // the merchant's portrait stem by NPC name (host)
        public System.Func<string, string> QuestText;                 // qltext.uni lookup for the journal (host)
        public System.Action<MapScreen> MapSetup;                     // fills the map's hero marker, place names, level (host)
        public string MapTravel;                                      // a stone chosen on the travel map ("t_FS_HEXSTONE"); the host takes it
        string nextMapStone;
        public ItemIcons Icons;                                       // item models in slots (host; null = names only)                     // drag and drop sounds (host)
        public System.Action<Soulbringer.Items.Item> InventoryDrop;   // drop button: the item to the ground at the hero    // the game's message line (null = none), drawn over the game screen
        public System.Func<bool> HexStoreOpen;                        // the inventory's Hex button works (mj_BEEN_TO_HEX)
        public System.Func<Soulbringer.Items.Item, bool> SendToHexStore;   // Hex button: the item into Malkuth's store

        // NF-034 the credits menu's host hooks: why the intro movie cannot play (null = it can), the original roll
        // from the game files; TrailerPlaying is set by its Opening Cinematic button (UiAction.PlayTrailer) until TrailerDone.
        public System.Func<string> TrailerUnavailable;
        public System.Func<string> SaveUnavailable;                   // NF-037: why the game cannot be saved now (null = it can)
        public System.Func<Soulbringer.Dialogue.Epilogue> OriginalCredits;
        public bool TrailerPlaying;

        public void TrailerDone()
        {
            TrailerPlaying = false;
        }

        // NF-035: a frontend screen is up (the title or a screen opened from it), where the menu music plays.
        public bool InFrontend()
        {
            return Screen != UiScreen.Game && !InGame();
        }

        public bool IsPaused()
        {
            return Screen != UiScreen.Game;
        }

        public void Open(UiScreen s)
        {
            if (Screen != s)
                back.Add(Screen);
            Show(s);
        }

        void Show(UiScreen s)
        {
            UiScreen previous = Screen;
            Screen = s;
            if (s != previous && s != UiScreen.Game)
                Soulbringer.Play.PlayEvents.Emit("menu", s.ToString().ToLowerInvariant());   // playtest log
            switch (s)
            {
                case UiScreen.Title:
                    TitleMenu title = new TitleMenu();
                    title.Settings = Settings;
                    Menu = title;
                    back.Clear();
                    break;
                case UiScreen.Credits:
                    CreditsMenu credits = new CreditsMenu();
                    credits.Sound = InventorySound;
                    credits.TrailerUnavailable = TrailerUnavailable;
                    credits.OriginalCredits = OriginalCredits;
                    Menu = credits;
                    break;
                case UiScreen.Options:
                    OptionsMenu om = new OptionsMenu(Settings, InGame());
                    om.Sound = InventorySound;
                    MenuItem saveItem = om.Items.Find(m => m.Id == "save");
                    if (saveItem != null)
                        saveItem.Dimmed = SaveUnavailable != null && SaveUnavailable() != null;
                    Menu = om;
                    break;
                case UiScreen.Save:
                case UiScreen.Load:
                    SaveLoadMenu saves = new SaveLoadMenu(s == UiScreen.Save, Slots, SaveEntries, NextSaveSlot, LoadTab);
                    saves.TabChanged = t => LoadTab = t;
                    saves.Sound = InventorySound;
                    Menu = saves;
                    break;
                case UiScreen.Inventory:
                    if (InventorySound != null) InventorySound(0x1cb);
                    InventoryScreen inv = new InventoryScreen(Inventory, Items);
                    inv.Sound = InventorySound;
                    inv.DropToGround = InventoryDrop;
                    inv.HexOpen = HexStoreOpen;
                    inv.SendToHex = SendToHexStore;
                    inv.Icons = Icons;
                    inv.Outlines = DollOutlines;
                    if (Fig != null)
                        inv.Fig = Fig;
                    inv.UseAction = UseItemAction;
                    inv.InfoOpened = ItemInfoOpened;
                    Menu = inv;
                    break;
                case UiScreen.Shop: Menu = nextShop; break;
                case UiScreen.Combo:
                    if (InventorySound != null) InventorySound(0x1cb);   // ui_run_ingame_screen_loop case 12
                    BindCombos();
                    ComboScreen cs = new ComboScreen(Hud.Combos, Hud, ComboTab, Text.Get("pan189"));
                    cs.Sound = InventorySound;
                    cs.Damage = ComboDamage;
                    cs.Icons = Icons;
                    Menu = cs;
                    break;
                case UiScreen.SpellBook:
                    if (InventorySound != null) InventorySound(SpellBookScreen.SndOpen);
                    SpellBookScreen book = new SpellBookScreen(Items, spellSchool);
                    book.Sound = InventorySound;
                    Menu = book;
                    break;
                case UiScreen.Character:
                    CharacterScreen ch = new CharacterScreen(World, Items != null ? Items.Actions : null);
                    ch.Sound = InventorySound;
                    ch.ToolTips = Settings.ToolTips;
                    // ui_run_character_screen (0x42cb10) suppresses its entry sound from journal (screen 5).
                    if (InventorySound != null && previous != UiScreen.Journal)
                        InventorySound(CharacterScreen.SndOpen);
                    Menu = ch;
                    break;
                case UiScreen.Journal:
                    QuestScreen q = new QuestScreen(World != null ? World.Quests : null);
                    q.Sound = InventorySound;
                    q.QuestText = QuestText;
                    if (InventorySound != null)
                        InventorySound(0x1cc);
                    Menu = q;
                    break;
                case UiScreen.Map:
                    if (InventorySound != null) InventorySound(0x1cb);
                    MapScreen map = new MapScreen(World != null ? World.HexStones : null, nextMapStone);
                    nextMapStone = null;
                    map.Sound = InventorySound;
                    map.GargosDefeated = World != null && World.Flags.Has("mj_DEFEAT_GARGOS_2");
                    if (MapSetup != null)
                        MapSetup(map);
                    Menu = map;
                    break;
                default: Menu = null; back.Clear(); break;
            }
        }

        // The in-game options screen = the original's game menu (HUD options button, Esc).
        public void OpenGameMenu()
        {
            if (InventorySound != null)
                InventorySound(0x1cb);    // ui_run_ingame_screen_loop case 15
            Open(UiScreen.Options);
        }

        // Back to the game from a menu; ui_run_ingame_screen_loop plays 0x1cb on the way out.
        void CloseToGame()
        {
            if (InventorySound != null)
                InventorySound(0x1cb);
            Show(UiScreen.Game);
        }

        public void OpenSpellBook(int school)
        {
            spellSchool = school;
            Open(UiScreen.SpellBook);
        }

        // Opens the trade screen for a shop (ShopPanel).
        public void OpenShop(Soulbringer.Items.Shop shop, string npc, int mode)
        {
            nextShop = new ShopScreen(shop, Inventory, Items, npc, mode);
            nextShop.CanCarry = CanCarry;
            nextShop.Post = PostMessage;
            nextShop.Sound = InventorySound;
            nextShop.Text = Text;
            nextShop.Icons = Icons;
            nextShop.ToolTips = Settings.ToolTips;
            if (CarryLimit != null)
                nextShop.CarryMax = CarryLimit();
            if (ShopPortrait != null)
                nextShop.Portrait = ShopPortrait(npc);
            Open(UiScreen.Shop);
        }

        // Opens the map: at a hex stone (DoHexStone, travel) or, with null, the world map (M).
        public void OpenMap(string atStone)
        {
            nextMapStone = atStone;
            Open(UiScreen.Map);
        }

        // The front-end menu, as the game menu's Quit does and as the epilogue's GameOver does when its vignette ends
        // (misc_reset_camera_fade_state 0x455eb0 -> ui_run_screen_state_loop 0x457830, state 0xe).
        public void ShowTitle()
        {
            Show(UiScreen.Title);
        }

        // True when the menus were reached from a running game (not from the title).
        public bool InGame()
        {
            for (int i = 0; i < back.Count; i++)
            {
                if (back[i] == UiScreen.Title)
                    return false;
            }
            return Screen != UiScreen.Title;
        }

        bool swallowUntilUp;

        // The current mouse press was consumed by the UI (a screen/popup was up, or the HUD took it): the world must
        // not see it, even after the screen closed on that press or release. Cleared when the button is up.
        public bool PointerCaptured;

        public void Back()
        {
            // These are screen codes in one loop, not a history stack (0x4248c4).
            if (Screen == UiScreen.Inventory || Screen == UiScreen.Character || Screen == UiScreen.SpellBook
                || Screen == UiScreen.Journal || Screen == UiScreen.Map || Screen == UiScreen.Combo)
            {
                CloseToGame();
                return;
            }
            if (back.Count == 0)
            {
                Show(UiScreen.Game);
                return;
            }
            UiScreen s = back[back.Count - 1];
            back.RemoveAt(back.Count - 1);
            List<UiScreen> keep = new List<UiScreen>(back);
            Show(s);
            back = keep;
        }

        public UiAction Update(UiInput input)
        {
            SaveLoadMenu saveMenu = Menu as SaveLoadMenu;
            if (saveMenu != null)
            {
                saveMenu.DefaultName = DefaultSaveName;
                saveMenu.EditFont = Fonts != null ? Fonts.Get(UiFonts.Menu) : null;
            }
            // The shown inventory follows the current hero (a load replaces the inventory object).
            InventoryScreen shown = Menu as InventoryScreen;
            if (shown != null)
            {
                shown.Icons = Icons;
                shown.Sound = InventorySound;
                shown.DropToGround = InventoryDrop;
                shown.HexOpen = HexStoreOpen;
                shown.SendToHex = SendToHexStore;
                shown.UseAction = UseItemAction;
                shown.InfoOpened = ItemInfoOpened;
                if (Items != null)
                    shown.Catalog = Items;
                if (CarryLimit != null)
                    shown.CarryMax = CarryLimit();
            }
            if (shown != null && shown.Inv != Inventory)
            {
                shown.Inv = Inventory;
                shown.Open = null;
            }
            LastHudCommand = HudCommand.None;
            BindCombos();
            if (!input.PointerDown && !input.Click)
                PointerCaptured = false;
            else if (Screen != UiScreen.Game)
                PointerCaptured = true;
            if (Screen == UiScreen.Game)
            {
                // Esc (binding 0x202f52d) opens the options screen like the HUD button: ui_run_ingame_screen_loop(0xf),
                // which plays 0x1cb on the way in.
                if (input.Escape)
                {
                    OpenGameMenu();
                    return UiAction.None;
                }
                // A right click on a sequence slot opens the combo screen on that tab (hud_process_button_and_hotkey_input:
                // the right-button command 0x16..0x1f sets 0x357dc0c and runs screen 0xc).
                if (input.RightClick)
                {
                    int rh = Hud.HitTest(input.PointerX, input.PointerY);
                    if (rh >= 0 && Hud.Pieces[rh].Command == HudCommand.Sequence)
                    {
                        PointerCaptured = true;
                        OpenCombo(HudLayout.CommandIndex(Hud.Pieces[rh]));
                        return UiAction.None;
                    }
                }
                HudPiece p = Hud.Pointer(input.PointerX, input.PointerY, input.Click);
                if (p != null)
                {
                    LastHudCommand = p.Command;
                    // The HUD acts on the press; the screen it opens must not take that button's release
                    // (the HUD inventory/character buttons sit where the screens' own bottom bar buttons are).
                    swallowUntilUp = input.PointerDown || input.Click;
                    PointerCaptured = true;
                    if (p.Command == HudCommand.Compass && Hud.Compass != null)
                    {
                        Hud.Compass.Click();
                        if (InventorySound != null) InventorySound(0x1cd);
                    }
                    if (p.Command == HudCommand.Options)
                        OpenGameMenu();
                    if (p.Command == HudCommand.Inventory)
                        Open(UiScreen.Inventory);
                    if (p.Command == HudCommand.Combo)
                        OpenCombo(-1);   // cmd 0x15: ui_run_ingame_screen_loop(0xc)
                    if (p.Command == HudCommand.HeldItem && World != null && World.HudItems.Mode == Soulbringer.Items.HudItems.SpellbookMode)
                    {
                        Soulbringer.Items.Item selected = World.HudItems.Current();
                        if (selected != null)
                        {
                            string school = Soulbringer.Items.HudItems.SchoolOf(selected);
                            int index = System.Array.IndexOf(Soulbringer.Items.HudItems.Schools, school);
                            if (index >= 0) OpenSpellBook(index);
                        }
                    }
                    if (p.Command == HudCommand.Screen2)
                        Open(UiScreen.Character);
                }
                return UiAction.None;
            }
            if (swallowUntilUp)
            {
                if (!input.PointerDown)
                    swallowUntilUp = false;
                return UiAction.None;
            }
            MenuEvent e = Menu.Handle(input);
            MapScreen shownMap = Menu as MapScreen;
            if (shownMap != null && shownMap.Travel != null)
            {
                MapTravel = shownMap.Travel;
                shownMap.Travel = null;
            }
            if (e.Kind == MenuEventKind.Back)
            {
                if (Screen == UiScreen.Title)
                    return UiAction.None;
                if (Screen == UiScreen.Options && InGame())
                {
                    CloseToGame();
                    return UiAction.None;
                }
                Back();
                return UiAction.None;
            }
            if (e.Kind == MenuEventKind.Changed)
                return UiAction.SettingsChanged;
            if (e.Kind != MenuEventKind.Activate)
                return UiAction.None;
            switch (e.Item.Id)
            {
                case "new": Show(UiScreen.Game); return UiAction.NewGame;
                case "resume": CloseToGame(); return UiAction.None;
                case "quit_yes": return UiAction.QuitGame;
                case "quit_title": Show(UiScreen.Title); return UiAction.None;   // game menu Quit -> Yes: the frontend (0xe)
                case "options": Open(UiScreen.Options); return UiAction.None;
                case "save":
                    string why = SaveUnavailable != null ? SaveUnavailable() : null;
                    if (why != null)
                    {
                        // NF-037: back to the game with the reason on the message line
                        CloseToGame();
                        if (PostMessage != null) PostMessage(why);
                        return UiAction.None;
                    }
                    Open(UiScreen.Save);
                    return UiAction.None;
                case "load": Open(UiScreen.Load); return UiAction.None;
                case "menu": Show(UiScreen.Title); return UiAction.None;
                case "back": Back(); return UiAction.None;
                case "credits":
                    if (InventorySound != null) InventorySound(CreditsMenu.SndClick);   // 0x425f10 entry 3
                    Open(UiScreen.Credits);
                    return UiAction.None;
                case "music_toggle":
                    Settings.MenuMusic = !Settings.MenuMusic;
                    if (InventorySound != null) InventorySound(CreditsMenu.SndClick);
                    return UiAction.SettingsChanged;
                case "cinematic":
                    CreditsMenu cm = Menu as CreditsMenu;
                    if (cm == null || !cm.WantTrailer)
                        return UiAction.None;
                    cm.WantTrailer = false;
                    TrailerPlaying = true;
                    return UiAction.PlayTrailer;
                // character screen / journal: their buttons switch screens (results 1, 2, 5)
                case "inventory": Show(UiScreen.Inventory); return UiAction.None;
                case "journal": Show(UiScreen.Journal); return UiAction.None;
                case "character": Show(UiScreen.Character); return UiAction.None;
            }
            if (e.Item.Id.StartsWith("slot", System.StringComparison.Ordinal) && (Screen == UiScreen.Save || Screen == UiScreen.Load))
            {
                PendingSlot = int.Parse(e.Item.Id.Substring(4), System.Globalization.CultureInfo.InvariantCulture);
                bool saving = Screen == UiScreen.Save;
                if (saving) PendingSaveName = ((SaveLoadMenu)Menu).EditName;
                Show(UiScreen.Game);
                back.Clear();
                return saving ? UiAction.SaveGame : UiAction.LoadGame;
            }
            return UiAction.None;
        }

        public void Build(UiDrawList list, float leftEdge)
        {
            Build(list, leftEdge, 0);
        }

        // leftEdge / topEdge: virtual x / y of the screen's left / top edge under the HUD placement
        // (VirtualScreen.LeftEdge() / TopEdge()).
        public void Build(UiDrawList list, float leftEdge, float topEdge)
        {
            list.Clear();
            BindCombos();
            if (Screen == UiScreen.Game)
            {
                Hud.Build(list, Settings.Hud, leftEdge, topEdge, Fonts, Text);
                BuildMessage(list);
                return;
            }
            Menu.Build(list, Fonts, Text);
            if (Hud.Compass != null && (Screen == UiScreen.Inventory || Screen == UiScreen.Shop || Screen == UiScreen.Combo
                || Screen == UiScreen.Character || Screen == UiScreen.Journal || Screen == UiScreen.Map))
                Hud.Compass.Build(list);
        }

        // The current message, bottom-centred on the play area: anchor x = (W/2) * 646/768, bottom y = 7H/8 - H/32
        // (269, 405 in the 640x480 space), wrapped to the play area's width, on a dark backdrop padded by W/200,
        // H/154. Green = mgrn.fnt, red = mred.fnt. was: gfx_viewport_set_cinematic (0x61dc54, the non-cinematic
        // rect), ui_font_panel_rebuild (0x6746f0), ui_text_list_draw_padded_backdrop (0x617020)
        // With the HUD hidden (cutscene letterbox, --togglehud off) the line is centred on the whole width: the original
        // keeps posting and drawing messages during vignettes (the ferry's "Gained object: Allis's Key").
        public bool MessageFullWidth;

        public void BuildMessage(UiDrawList list)
        {
            MessageQueue.Entry e = Messages != null ? Messages.Current() : null;
            if (e == null || e.ShownMs < 0)
                return;
            UiFont font = Fonts.Get(e.Green ? "mgrn" : "mred");
            if (font == null)
                return;
            const int width = VirtualScreen.Width * 646 / 768;
            List<string> lines = Wrap(font, e.Text, width);
            int w = 0;
            foreach (string l in lines)
                w = System.Math.Max(w, font.Measure(l));
            int h = lines.Count * font.LineHeight;
            float cx = MessageFullWidth ? VirtualScreen.Width / 2 : (VirtualScreen.Width / 2) * 646 / 768;
            float bottom = VirtualScreen.Height * 7 / 8 - VirtualScreen.Height / 32;
            float left = cx - w / 2, top = bottom - h;
            float padX = VirtualScreen.Width / 200.0f, padY = VirtualScreen.Height / 154.0f;
            list.Fill(new UiRect(left - padX, top - padY, left + w + padX, bottom + padY), new Color32(0, 0, 0, 160));
            for (int i = 0; i < lines.Count; i++)
            {
                float lx = cx - font.Measure(lines[i]) / 2;
                font.Draw(list, lines[i], lx, top + i * font.LineHeight, new Color32(255, 255, 255, 255));
            }
        }

        public static List<string> Wrap(UiFont font, string text, int width)
        {
            List<string> lines = new List<string>();
            string cur = "";
            foreach (string word in text.Split(' '))
            {
                string next = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && font.Measure(next) > width)
                {
                    lines.Add(cur);
                    cur = word;
                }
                else
                    cur = next;
            }
            lines.Add(cur);
            return lines;
        }
    }
}

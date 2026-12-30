// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.World;
using Soulbringer.Formats.Save;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The save / load screen on the original's ls_u art: five visible rows (x 174..594, y 55+75i..105+75i) showing the
    // save.dat headers (name, "Level" pan194 + the player's level), and the bottom-middle back orb. A click on a slot saves into it
    // (saving) or loads it (loading, used slots only); the host does the file work (UiAction.SaveGame/LoadGame).
    // was: save_menu_run (0x4493d0), save_menu_queue_slot_text (0x645564). Typed slot names are
    // restored below, with cursor navigation added for the rebuild.
    public class SaveLoadMenu : MenuScreen
    {
        public List<SaveEntry> Entries;      // the rows of the current tab (NF-022), plus "New save" when saving
        public List<SaveEntry> AllEntries;   // every listed slot, unfiltered
        // NF-022: the load list's two tabs, the player's own saves (incl. the quicksave and entry-less slots) and the
        // library imports (entry.json Library). The save screen lists own saves only, never library slots to overwrite.
        public const int TabSaves = 0, TabLibrary = 1;
        public int Tab;
        public System.Action<int> TabChanged;   // UiFlow keeps the tab for the session
        public static readonly UiRect SavesTab = UiRect.FromArt(196, 20, 300, 42);
        public static readonly UiRect LibraryTab = UiRect.FromArt(468, 20, 572, 42);
        public bool ShowTabs { get { return !Saving && AllEntries != null && Count(TabLibrary) > 0; } }   // no library: no tabs
        public int First;
        public int Selected;
        bool dragging;
        public static readonly UiRect UpArrow = UiRect.FromArt(604, 55, 636, 82);
        public static readonly UiRect DownArrow = UiRect.FromArt(604, 378, 636, 405);
        public static readonly UiRect Track = UiRect.FromArt(604, 82, 636, 378);
        public bool Saving;
        public bool Editing;
        public string DefaultName = "";
        public string EditName = "";
        public int Caret;
        public const int EditLimit = 32;
        public UiFont EditFont;
        int editRow;
        float blink;

        void BeginEdit()
        {
            editRow = Focus;
            int slot = int.Parse(Items[editRow].Id.Substring(4), System.Globalization.CultureInfo.InvariantCulture);
            bool used = slot < 5 ? !Slots.Slots[slot].IsEmpty() : Entries != null && First + editRow < Entries.Count - 1;
            EditName = used ? (Entries != null ? Entries[First + editRow].Name : Slots.Slots[slot].Name) : DefaultName;
            EditName = SaveSlotIndex.LimitName(EditName, EditLimit);
            Caret = EditName.Length;
            Editing = true;
            blink = 0;
        }

        MenuEvent Edit(UiInput input)
        {
            blink += input.Seconds;
            if (input.Escape || (input.Click && BackRect.Contains(input.PointerX, input.PointerY)))
            {
                Editing = false;
                return new MenuEvent();
            }
            if (input.Home) Caret = 0;
            if (input.End) Caret = EditName.Length;
            if (input.Left && Caret > 0) Caret--;
            if (input.Right && Caret < EditName.Length) Caret++;
            if (input.Backspace && Caret > 0) EditName = EditName.Remove(--Caret, 1);
            if (input.Delete && Caret < EditName.Length) EditName = EditName.Remove(Caret, 1);
            if (input.Text != null)
                foreach (char c in input.Text)
                {
                    // Original ToAsciiEx output widened to UTF-16; reject controls and unsupported Unicode.
                    if (c < 0x20 || c > 0xff || char.IsControl(c) || (c == ' ' && Caret == 0) || EditName.Length >= EditLimit) continue;
                    string candidate = EditName.Insert(Caret, c.ToString());
                    if (EditFont != null && EditFont.Measure(candidate + "|") >= Items[editRow].Rect.Width - 8) continue;
                    EditName = candidate;
                    Caret++;
                }
            if (input.Left || input.Right || input.Home || input.End || input.Backspace || input.Delete || !string.IsNullOrEmpty(input.Text)) blink = 0;
            if (!input.Enter) return new MenuEvent();
            if (EditName.Length == 0) EditName = SaveSlotIndex.LimitName(DefaultName, EditLimit);
            Editing = false;
            return new MenuEvent(MenuEventKind.Activate, Items[editRow]);
        }
        public SaveSlotIndex Slots;
        public System.Action<int> Sound;
        public const int SndBack = 0x1cd;
        public const int SndTab = 0x1cb;   // the inventory open click, as on other screen switches
        // ui_build_save_menu_screen (0x65dfd0), first command: constants 0x36a3300..318.
        public static readonly UiRect BackRect = UiRect.FromArt(350, 452, 415, 511);

        public SaveLoadMenu(bool saving, SaveSlotIndex slots)
        {
            Saving = saving;
            Slots = slots != null ? slots : new SaveSlotIndex();
            Background = "screens/ls_u";
            Pressed = "screens/ls_d";
            for (int i = 0; i < SaveSlotIndex.SlotCount; i++)
            {
                SaveSlotHeader h = Slots.Slots[i];
                MenuItem slot = MenuItem.Button("slot" + i, h.IsEmpty() ? "Empty" : h.Name,
                    UiRect.FromArt(174, 55 + 75 * i, 594, 105 + 75 * i));
                slot.Enabled = saving || !h.IsEmpty();
                Items.Add(slot);
            }
            MenuItem back = MenuItem.Button("back", "", BackRect);
            back.ArtOnly = true;
            Items.Add(back);
            Focus = 0;
        }

        public SaveLoadMenu(bool saving, SaveSlotIndex slots, List<SaveEntry> entries, int nextSlot) : this(saving, slots, entries, nextSlot, TabSaves)
        {
        }

        public SaveLoadMenu(bool saving, SaveSlotIndex slots, List<SaveEntry> entries, int nextSlot, int tab) : this(saving, slots)
        {
            if (entries == null)
            {
                AllEntries = new List<SaveEntry>();
                for (int i = 0; i < 5; i++) AllEntries.Add(new SaveEntry { Id = i, Name = Slots.Slots[i].IsEmpty() ? "Empty" : Slots.Slots[i].Name });
            }
            else AllEntries = new List<SaveEntry>(entries);
            this.nextSlot = nextSlot;
            Tab = saving || Count(TabLibrary) == 0 ? TabSaves : tab;
            Filter();
        }

        int nextSlot;

        // True for the rows a tab shows: library imports on the Library tab, everything else on Saves.
        public static bool InTab(SaveEntry e, int tab)
        {
            return tab == TabLibrary ? e.Library && !e.Quick : !e.Library || e.Quick;
        }

        public static List<SaveEntry> FilterTab(List<SaveEntry> entries, int tab)
        {
            List<SaveEntry> shown = new List<SaveEntry>();
            foreach (SaveEntry e in entries) if (InTab(e, tab)) shown.Add(e);
            return shown;
        }

        public int Count(int tab)
        {
            return AllEntries == null ? 0 : FilterTab(AllEntries, tab).Count;
        }

        void Filter()
        {
            Entries = FilterTab(AllEntries, Tab);
            if (Saving) Entries.Add(new SaveEntry { Id = nextSlot, Name = "New save" });
            First = 0;
            Selected = 0;
            Focus = Entries.Count > 0 ? 0 : 5;
            Refresh();
        }

        public void SetTab(int tab)
        {
            if (!ShowTabs || tab == Tab || (tab != TabSaves && tab != TabLibrary)) return;
            Tab = tab;
            Filter();
            if (TabChanged != null) TabChanged(Tab);
        }

        void Refresh()
        {
            if (Entries == null) return;
            First = Math.Clamp(First, 0, Math.Max(0, Entries.Count - 5));
            for (int row = 0; row < 5; row++)
            {
                MenuItem item = Items[row];
                int index = First + row;
                item.Enabled = index < Entries.Count;
                item.Label = "";
                if (!item.Enabled) continue;
                SaveEntry e = Entries[index];
                item.Id = "slot" + e.Id;
                item.Label = e.Quick ? (e.Name == SaveService.QuickSaveName ? e.Name : SaveService.QuickSaveName + ": " + e.Name)
                    : (e.Library ? "Library: " : "") + e.Name;
                item.Enabled = Saving || e.Id >= 5 || !Slots.Slots[e.Id].IsEmpty();
            }
        }

        public override MenuEvent Handle(UiInput input)
        {
            if (Editing) return Edit(input);
            if (ShowTabs)
            {
                // Left / Right or a click on a tab switches; rows are plain buttons, so the keys are otherwise unused.
                int want = input.Left ? TabSaves : input.Right ? TabLibrary : -1;
                if (input.Click && SavesTab.Contains(input.PointerX, input.PointerY)) want = TabSaves;
                if (input.Click && LibraryTab.Contains(input.PointerX, input.PointerY)) want = TabLibrary;
                if (want >= 0)
                {
                    if (want != Tab && Sound != null) Sound(SndTab);
                    SetTab(want);
                    input.Left = input.Right = false;
                    if (input.Click && (SavesTab.Contains(input.PointerX, input.PointerY) || LibraryTab.Contains(input.PointerX, input.PointerY)))
                        return new MenuEvent();
                }
            }
            MenuEvent result = HandleList(input);
            if (Saving && result.Kind == MenuEventKind.Activate && result.Item.Id.StartsWith("slot", StringComparison.Ordinal))
            {
                BeginEdit();
                return new MenuEvent();
            }
            // save_menu_poll_input_and_dispatch (0x44b0a0): command 0 returns to title/options with 0x1cd.
            if (result.Kind == MenuEventKind.Back || (result.Kind == MenuEventKind.Activate && result.Item.Id == "back"))
            {
                if (Sound != null) Sound(SndBack);
            }
            return result;
        }

        MenuEvent HandleList(UiInput input)
        {
            if (Entries == null) return base.Handle(input);
            int delta = input.Down ? 1 : input.Up ? -1 : input.PageDown ? 5 : input.PageUp ? -5 : 0;
            if (delta != 0)
            {
                Selected = Math.Clamp(Selected + delta, 0, Entries.Count);
                if (Selected < First) First = Selected;
                if (Selected < Entries.Count && Selected >= First + 5) First = Selected - 4;
                Refresh();
                Focus = Selected == Entries.Count ? 5 : Selected - First;
            }
            if (input.Wheel != 0) First -= input.Wheel;
            bool scrollClick = input.Click && (UpArrow.Contains(input.PointerX, input.PointerY) || DownArrow.Contains(input.PointerX, input.PointerY) || Track.Contains(input.PointerX, input.PointerY));
            if (input.Click && UpArrow.Contains(input.PointerX, input.PointerY)) First--;
            if (input.Click && DownArrow.Contains(input.PointerX, input.PointerY)) First++;
            if (input.Click && Track.Contains(input.PointerX, input.PointerY)) dragging = true;
            if (dragging)
            {
                if (input.PointerDown) First = (int)Math.Round(Math.Clamp((input.PointerY - Track.Y0) / Track.Height, 0, 1) * Math.Max(0, Entries.Count - 5));
                else dragging = false;
            }
            Refresh();
            input.Up = input.Down = false;
            if (scrollClick || dragging) input.Click = false;
            if (input.Enter && Focus >= 0 && Focus < Items.Count && !Items[Focus].Enabled) input.Enter = false;
            MenuEvent result = base.Handle(input);
            if (Focus >= 0 && Focus < 5) Selected = First + Focus;
            return result;
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            UiFont labelFont = fonts.Get(UiFonts.Menu);
            if (labelFont != null)
                for (int row = 0; row < 5; row++) Items[row].Label = Fit(labelFont, Items[row].Label, (int)Items[row].Rect.Width - 8);
            string rowLabel = Editing ? Items[editRow].Label : null;
            if (Editing) Items[editRow].Label = "";
            base.Build(list, fonts, text);
            if (Editing)
            {
                Items[editRow].Label = rowLabel;
                UiFont editFont = fonts.Get(UiFonts.Menu);
                if (editFont != null)
                {
                    UiRect row = Items[editRow].Rect;
                    UiRect field = new UiRect(row.X0 + 4, row.Y0 + 2, row.X1 - 4, row.Y0 + 2 + editFont.LineHeight);
                    list.TooltipBackdrop(field);
                    // Scroll the text horizontally to keep the caret visible, including long existing names.
                    int start = 0;
                    while (start < Caret && editFont.Measure(EditName.Substring(start, Caret - start) + "|") > field.Width) start++;
                    string visible = EditName.Substring(start);
                    while (visible.Length > 0 && editFont.Measure(visible + "|") > field.Width) visible = visible.Substring(0, visible.Length - 1);
                    editFont.Draw(list, visible, field.X0, field.Y0, Lit);
                    if ((int)(blink / 0.25f) % 2 == 0)
                        editFont.Draw(list, "|", field.X0 + editFont.Measure(EditName.Substring(start, Caret - start)), field.Y0, Lit);
                }
            }
            // Reuse the trade screen's arrow crops and stone bar; no new artwork.
            if (Entries != null && Entries.Count > 5)
            {
                list.Image("screens/trd_u", 576, 34, 32, 27, UpArrow);
                list.Image("screens/trd_u", 576, 344, 32, 27, DownArrow);
                list.Image("screens/trd_u", 437, 75, 8, 255, new UiRect(Track.X0 + 10, Track.Y0, Track.X1 - 10, Track.Y1));
                float y = Track.Y0 + (Track.Height - 20) * First / Math.Max(1, Entries.Count - 5);
                list.Image("screens/trd_u", 540, 31, 32, 27, new UiRect(Track.X0, y, Track.X1, y + 20));
            }
            UiFont font = fonts.Get(UiFonts.Menu);
            if (font != null)
                font.DrawCentred(list, text.Get(Saving ? "opt021" : "opt020"), UiRect.FromArt(174, 21, 594, 43), new Color32(255, 255, 255, 255));
            if (font != null && ShowTabs)
            {
                BuildTab(list, font, SavesTab, "Saves", Tab == TabSaves, Count(TabSaves) > 0);
                BuildTab(list, font, LibraryTab, "Library", Tab == TabLibrary, Count(TabLibrary) > 0);
            }
            if (font != null && Entries != null && Entries.Count == 0)
                font.DrawCentred(list, Tab == TabLibrary ? "No library saves" : "No saves", Items[0].Rect, Dim);
            UiFont small = fonts.Get(UiFonts.Hud);
            if (small == null)
                return;
            for (int i = 0; i < SaveSlotIndex.SlotCount; i++)
            {
                SaveEntry entry = Entries != null && First + i < Entries.Count ? Entries[First + i] : null;
                SaveSlotHeader h = entry == null || entry.Id < 5 ? Slots.Slots[entry != null ? entry.Id : i] : new SaveSlotHeader { Slot = 5, Time = (int)entry.Time, PlayerLevel = entry.PlayerLevel };
                if (h.IsEmpty() || (entry != null && entry.Time == 0 && entry.PlayerLevel == 0 && entry.Id >= 5))
                    continue;
                string when = DateTimeOffset.FromUnixTimeSeconds((uint)h.Time).ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
                string line = text.Get("pan194") + " " + h.PlayerLevel + "   " + when;
                if (entry != null && !string.IsNullOrEmpty(entry.Note)) line = entry.Note + "   " + line;
                // NF-022/NF-023: who wrote the files (docs/save-provenance.md), as a tag and a slight tint
                string tag = entry != null ? SaveProvenance.Label(entry.Provenance) : "";
                if (tag.Length > 0 && entry.IsIncomplete) tag += " (incomplete)";   // NF-032: the original will not see it all
                if (tag.Length > 0) line = tag + "   " + line;
                // NF-039: the slot number first (the save<N> folder, the play log's save/load key), so Fit never cuts it
                line = SlotLabel(entry != null ? entry.Id : i) + "   " + line;
                line = Fit(small, line, (int)Items[i].Rect.Width - 8);
                small.DrawCentred(list, line, UiRect.FromArt(174, 88 + 75 * i, 594, 105 + 75 * i), ProvenanceColour(entry != null ? entry.Provenance : ""));
            }
        }
        // A header tab in the menu's own look: the pressed (ls_d) art behind the active one, lit text, a gold rule under it.
        void BuildTab(UiDrawList list, UiFont font, UiRect r, string label, bool active, bool any)
        {
            if (active)
            {
                list.TooltipBackdrop(r);
                list.Fill(new UiRect(r.X0 + 6, r.Y1 - 3, r.X1 - 6, r.Y1 - 1), new Color32(220, 180, 90, 255));
            }
            font.DrawCentred(list, label, r, active ? Lit : any ? Normal : Dim);
        }

        // The original's parchment yellow for original saves; untrusted ones are dimmer (decompile) or greyer (rebuild).
        public static Color32 ProvenanceColour(string provenance)
        {
            if (provenance == SaveProvenance.Decompile) return new Color32(200, 160, 120, 255);
            if (provenance == SaveProvenance.Rebuild) return new Color32(180, 180, 165, 255);
            return new Color32(220, 200, 150, 255);
        }

        // NF-039: "Slot 74" on a row's second line.
        public static string SlotLabel(int id)
        {
            return "Slot " + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static string Fit(UiFont font, string value, int width)
        {
            if (font.Measure(value) <= width) return value;
            while (value.Length > 0 && font.Measure(value + "...") > width) value = value.Substring(0, value.Length - 1);
            return value + "...";
        }
    }
}

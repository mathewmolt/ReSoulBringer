// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    public enum UiScreen
    {
        Game = 0,     // playing: the HUD
        Title,
        Options,
        Save,
        Load,
        Inventory,    // the inventory screen (HUD inventory button / I)
        Shop,         // the trade screen (script ShopPanel; OpenShop)
        Character,    // the character screen (HUD screen-2 button / C; CharacterScreen)
        Journal,      // the quest log (character screen's Journal / J; QuestScreen)
        SpellBook,
        Map,          // the map (script DoHexStone: travel; M: world map with the hero; MapScreen)
        Combo,        // the combo (sequence) screen (HUD COMBO slot, right click on a sequence slot, K; ComboScreen)
        Credits       // NF-034 the title's Credits sub-menu (CreditsMenu)
    }
}

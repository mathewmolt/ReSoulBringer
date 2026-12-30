// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    public struct MenuEvent
    {
        public MenuEventKind Kind;
        public MenuItem Item;

        public MenuEvent(MenuEventKind kind, MenuItem item)
        {
            Kind = kind;
            Item = item;
        }
    }
}

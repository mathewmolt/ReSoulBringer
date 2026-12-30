// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Text;

namespace Soulbringer.Items
{
    // The item templates (data/obj.dat) and their display names (data/lang/<language>/<l>_obj.uni).
    public class ItemCatalog
    {
        public ObjDat Defs;
        public LangText Names;      // null: names fall back to the template id
        public ActionsDat Actions = new ActionsDat();   // data/actions.dat (item actions: Eat, Drink, Read ...)
        public LangText ActionNames;                    // <l>_objact.uni: action labels (act035 "Eat")
        public DamDat Damage = new DamDat();            // data/dam.dat: damage per weapon move

        public static ItemCatalog Load(IFileSystem fs)
        {
            ItemCatalog c = new ItemCatalog();
            c.Defs = ObjDat.Parse(fs.ReadAllText("data/obj.dat"));
            if (fs.Exists("data/iobjs.dat"))
                c.Defs.IndexModels(fs.ReadAllText("data/iobjs.dat"));
            if (fs.Exists("data/lang/english/e_obj.uni"))
                c.Names = LangText.Read(fs.ReadAllBytes("data/lang/english/e_obj.uni"), 'e');
            if (fs.Exists("data/actions.dat"))
                c.Actions = ActionsDat.Parse(fs.ReadAllText("data/actions.dat"));
            if (fs.Exists("data/dam.dat"))
                c.Damage = DamDat.Parse(fs.ReadAllText("data/dam.dat"));
            if (fs.Exists("data/lang/english/e_objact.uni"))
                c.ActionNames = LangText.Read(fs.ReadAllBytes("data/lang/english/e_objact.uni"), 'e');
            return c;
        }

        public ItemDef Find(string name)
        {
            return Defs.Find(name);
        }

        // was: objmgr_get_name (0x536154): an identified item (+0x49 bit 1, or template flag 0x100000 "always
        // identified") is named by key +0x24, an unidentified one by +0x2b ("Potion", "Strange Sword" ...; the
        // identified-at-creation templates have "*" there). docs/mechanics/identify.md.
        public string DisplayName(Item item)
        {
            string s = Item.IsIdentified(item) ? Text(item.Def.TextId) : Text(item.Def.AltTextId);
            if (s == null)
                s = Text(item.Def.TextId);
            if (s == null)
                s = Text(item.Def.AltTextId);
            return s != null ? s : item.Def.Name;
        }

        // The lowest and highest base damage of a weapon's moves, as its info text shows them. Without any move they
        // stay at the original's start values 100 and 0. was: objmgr_fill_out_obj_info (0x5e53b4), group 5
        public void WeaponDamage(ItemDef weapon, out int low, out int high)
        {
            low = 100;
            high = 0;
            foreach (ActionDef a in Actions.ForItemAll(weapon.Name))
            {
                if (a.Id < ActionsDat.MoveFirst || a.Id > ActionsDat.MoveLast)
                    continue;
                DamRow row = Damage.ForMove(a.Id);
                int damage = row != null ? row.Damage : 0;
                if (damage > high)
                    high = damage;
                if (damage < low)
                    low = damage;
            }
        }

        // An action's label ("Eat"), or its key when the text is missing.
        public string ActionName(ActionDef a)
        {
            string s;
            if (ActionNames != null && a.LabelKey != null && ActionNames.Table.TryGetValue(a.LabelKey, out s))
                return s.Trim();
            return a.LabelKey != null ? a.LabelKey : a.Item;
        }

        // An obj.uni text by key ("dei001"), null when missing, empty or "*".
        public string ActionDescription(ActionDef action)
        {
            string value;
            if (action.DescKey != null && ActionNames != null && ActionNames.Table.TryGetValue(action.DescKey, out value))
                return value.Trim();
            return action.DescKey ?? "";
        }

        public string Text(string key)
        {
            string s;
            if (Names == null || key == null || !Names.Table.TryGetValue(key, out s))
                return null;
            s = s.Trim();
            return s.Length == 0 || s == "*" ? null : s;
        }
    }
}

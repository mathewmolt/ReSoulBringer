// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.World;

namespace Soulbringer.Items
{
    // One nwobj.dat object with its two save flags (CHAR_WOBJ_MAN in s_script.sav).
    public class WorldObject
    {
        public WorldObjectDef Def;
        public int Enabled;   // +0x24: starts as the file's auto flag; set by Reveal / a searched barrel
        public int Placed;    // +0x28: 1 once spawned; never spawned again (the item then lives on as a map item)
    }

    // The game's world-object list (CNewWorldObjectManager, docs/mechanics/world-items.md A2): every item the
    // designers placed, in the original's list order (reverse file order). Level entry spawns the enabled,
    // not-yet-placed objects of that level; `c_r_<label>` barrels and the Reveal command enable one and spawn it.
    // was: world_obj_list_spawn_for_level (0x5f36c4), world_obj_list_enable_and_spawn_by_label (0x535ca4)
    public class WorldObjectList
    {
        public List<WorldObject> Objects = new List<WorldObject>();

        public static WorldObjectList Load(IFileSystem fs)
        {
            WorldObjectList l = new WorldObjectList();
            if (fs == null || !fs.Exists("data/nwobj.dat"))
                return l;
            List<WorldObjectDef> defs = NwobjDat.Parse(fs.ReadAllText("data/nwobj.dat"));
            for (int i = defs.Count - 1; i >= 0; i--)
            {
                WorldObject o = new WorldObject();
                o.Def = defs[i];
                o.Enabled = defs[i].Auto;
                l.Objects.Add(o);
            }
            return l;
        }

        // The first object with this template and label (the save's matching rule, world_objmgr_load_from_savegame).
        public WorldObject Find(string template, string label)
        {
            foreach (WorldObject o in Objects)
            {
                if (string.Equals(o.Def.Template, template, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(o.Def.Label, label, StringComparison.OrdinalIgnoreCase))
                    return o;
            }
            return null;
        }

        // The n-th (0-based) object with this template and label: the save list repeats a few pairs (nwobj.dat
        // has duplicate lines), so save entries are matched by occurrence, in list order. (The original's loader
        // gives every duplicate entry to the first match, world_objmgr_load_from_savegame 0x5ffb14; matching by
        // occurrence keeps an unmodified save byte-identical.)
        public WorldObject Find(string template, string label, int occurrence)
        {
            foreach (WorldObject o in Objects)
            {
                if (string.Equals(o.Def.Template, template, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(o.Def.Label, label, StringComparison.OrdinalIgnoreCase) && occurrence-- == 0)
                    return o;
            }
            return null;
        }

        // Level entry: every enabled, unplaced object of `level` becomes a map item. Returns the new items.
        public List<Item> SpawnForLevel(string level, ItemCatalog items, IGroundHeight ground, List<Item> mapItems)
        {
            List<Item> spawned = new List<Item>();
            foreach (WorldObject o in Objects)
            {
                if (!string.Equals(o.Def.Level, level, StringComparison.OrdinalIgnoreCase) || o.Enabled == 0 || o.Placed != 0)
                    continue;
                Item it = Spawn(o, items, ground, mapItems);
                if (it != null)
                    spawned.Add(it);
            }
            return spawned;
        }

        // A searched barrel (`c_r_<label>`) or Reveal: enables the first object with that label (on any level) and
        // spawns it if it belongs to `level` and was not placed yet. False = nothing found ("Empty."); spawned is the
        // new map item (null when the template is unknown).
        public bool EnableAndSpawn(string label, string level, ItemCatalog items, IGroundHeight ground, List<Item> mapItems, out Item spawned)
        {
            spawned = null;
            WorldObject o = null;
            foreach (WorldObject w in Objects)
            {
                if (string.Equals(w.Def.Label, label, StringComparison.OrdinalIgnoreCase))
                {
                    o = w;
                    break;
                }
            }
            if (o == null)
                return false;
            o.Enabled = 1;
            if (!string.Equals(o.Def.Level, level, StringComparison.OrdinalIgnoreCase) || o.Placed != 0)
                return false;
            spawned = Spawn(o, items, ground, mapItems);
            return true;
        }

        // map_entity_spawn_at_ground (0x4c7a3c): condition is the def's percent of the template's maximum, height is
        // the ground under (x, y) plus the z offset (-1 = none); children are created at 100 % and then get the
        // child line's quantity and raw condition, merged into the parent like a give (inv_try_merge_or_add_item).
        static Item Spawn(WorldObject o, ItemCatalog items, IGroundHeight ground, List<Item> mapItems)
        {
            o.Placed = 1;
            ItemDef def = items != null ? items.Find(o.Def.Template) : null;
            if (def == null)
                return null;
            Item it = Item.Create(def, o.Def.Label, 1);
            it.Quantity = o.Def.Quantity;
            it.Condition = def.MaxCondition * o.Def.Condition / 100;
            it.Level = o.Def.Level;
            // it.Flags stays as Create set it (0x53b5dc): bit0 doubles as "at rest" for map items, bit1 = identified.
            it.X = (ushort)o.Def.X;
            it.Y = (ushort)o.Def.Y;
            int h = ground != null ? (int)ground.GroundHeight(it.X, it.Y) : 0;
            if (o.Def.ZOffset != -1)
                h += o.Def.ZOffset;
            it.Height = h;
            if (it.Contents != null)
            {
                for (int k = o.Def.Children.Count - 1; k >= 0; k--)
                {
                    WorldObjectChild c = o.Def.Children[k];
                    ItemDef cd = items.Find(c.Template);
                    if (cd == null)
                        continue;
                    Item ch = Item.Create(cd, c.Label, 1);
                    ch.Quantity = c.Quantity;
                    ch.Condition = c.Condition;
                    ch.Level = "new";
                    AddToContainer(it, ch);
                }
            }
            mapItems.Add(it);
            return it;
        }

        // inv_try_merge_or_add_item (0x542458) into a container: a stack of the same stackable template takes the
        // quantity, else the next free slot (objmgr_container_add_item); a full container drops the item.
        public static bool AddToContainer(Item container, Item item)
        {
            foreach (Item s in container.Contents)
            {
                if (s != null && item.StacksWith(s))
                {
                    s.Quantity += item.Quantity;
                    return true;
                }
            }
            int slots = Math.Max(container.Def.ContainerSlots, 1);
            for (int i = 0; i < container.Contents.Count; i++)
            {
                if (container.Contents[i] == null)
                {
                    container.Contents[i] = item;
                    item.Flags |= Item.FlagInContainer;
                    return true;
                }
            }
            if (container.Contents.Count >= slots)
                return false;
            container.Contents.Add(item);
            item.Flags |= Item.FlagInContainer;
            return true;
        }
    }
}

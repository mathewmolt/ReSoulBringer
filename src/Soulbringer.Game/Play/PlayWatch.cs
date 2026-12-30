// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Items;
using Soulbringer.World;

namespace Soulbringer.Play
{
    // Playtest log, the state half (docs/playlog.md): once a second, compares the game state with the previous
    // look and emits what changed: new script flags, quests added / completed, items gained, items equipped.
    // A replaced table (a loaded save, a new game) is taken as the new baseline without events, so loading a late
    // save does not report everything in it as played. Cheap: does nothing when no sink is installed.
    public class PlayWatch
    {
        public const float PollSeconds = 1.0f;

        float since;
        object flagsRef, questsRef, playerRef;
        readonly HashSet<string> flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> quests = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> carried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> equipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Tick(PlaySession s, float dt)
        {
            if (PlayEvents.Sink == null)
                return;
            since += dt;
            if (since < PollSeconds)
                return;
            since = 0;
            try { Poll(s); }
            catch (Exception) { }
            PlayEvents.Pump();
        }

        public void Poll(PlaySession s)
        {
            WorldState w = s.World;
            if (w == null)
                return;
            Soulbringer.Scripting.ScriptFlags f = s.Script != null ? s.Script.Engine.Flags : w.Flags;
            bool fresh = !ReferenceEquals(f, flagsRef);
            flagsRef = f;
            if (f != null)
            {
                foreach (string k in f.Values.Keys)
                {
                    if (flags.Add(k) && !fresh)
                        PlayEvents.Emit("flag", k);
                }
                if (fresh || flags.Count > f.Values.Count)
                {
                    flags.Clear();
                    foreach (string k in f.Values.Keys) flags.Add(k);
                }
            }

            fresh = !ReferenceEquals(w.Quests, questsRef);
            questsRef = w.Quests;
            if (fresh) quests.Clear();
            foreach (QuestEntry e in w.Quests.Entries)
            {
                if (e.Id == null) continue;
                int old;
                bool had = quests.TryGetValue(e.Id, out old);
                if (!fresh)
                {
                    if (!had) PlayEvents.Emit("quest", e.Id, e.Active != 0 ? "added" : "done");
                    else if (old != 0 && e.Active == 0) PlayEvents.Emit("quest_done", e.Id);
                }
                quests[e.Id] = e.Active;
            }

            Hero(s, w);

            Inventory inv = w.Player;
            fresh = !ReferenceEquals(inv, playerRef);
            playerRef = inv;
            if (fresh) { carried.Clear(); equipped.Clear(); }
            List<string> now = new List<string>();
            foreach (Item it in inv.Backpack) Names(it, now);
            foreach (Item it in inv.Equip) Names(it, now);
            Names(inv.Held, now);
            // Compared with the previous poll (not with everything ever seen): a drop + reacquire or an unequip +
            // re-equip is reported again.
            HashSet<string> nowCarried = new HashSet<string>(now, StringComparer.OrdinalIgnoreCase);
            HashSet<string> nowEquipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Item it in inv.Equip)
                if (it != null && it.Def != null) nowEquipped.Add(it.Def.Name);
            if (!fresh)
            {
                foreach (string n in nowCarried)
                    if (!carried.Contains(n)) PlayEvents.Emit("item", n);
                foreach (string n in nowEquipped)
                    if (!equipped.Contains(n)) PlayEvents.Emit("equip", n);
            }
            carried.Clear(); carried.UnionWith(nowCarried);
            equipped.Clear(); equipped.UnionWith(nowEquipped);
        }

        // A hero snapshot every HeroSeconds when something changed (moved HeroMoveUnits, another level, hp, mana,
        // level or weapon): k = level dir, d = "x,y hp a/b mana a/b lvl n weapon w". Lets a playtest be followed on
        // the map (where a death, a stuck walk or a bug happened).
        public const float HeroSeconds = 10.0f;
        public const float HeroMoveUnits = 100.0f;
        float heroSince = HeroSeconds;
        string heroLevel, heroStats;
        float heroX, heroY;

        void Hero(PlaySession s, WorldState w)
        {
            heroSince += PollSeconds;
            if (heroSince < HeroSeconds || s.Hero == null)
                return;
            string level = s.Level != null ? s.Level.Directory : w.Level;
            string weapon = s.Combat != null && s.Combat.Hero != null && s.Combat.Hero.Weapon != null && s.Combat.Hero.Weapon.Def != null
                ? s.Combat.Hero.Weapon.Def.Name : "-";
            string stats = "hp " + w.Hp + "/" + w.HpMax + " mana " + w.Mana + "/" + w.ManaMax + " lvl " + w.PlayerLevel + " weapon " + weapon;
            float dx = s.Hero.X - heroX, dy = s.Hero.Y - heroY;
            if (level == heroLevel && stats == heroStats && dx * dx + dy * dy < HeroMoveUnits * HeroMoveUnits)
                return;
            heroSince = 0;
            heroLevel = level;
            heroStats = stats;
            heroX = s.Hero.X;
            heroY = s.Hero.Y;
            PlayEvents.Emit("hero", level, ((int)s.Hero.X).ToString(System.Globalization.CultureInfo.InvariantCulture) + ","
                + ((int)s.Hero.Y).ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + stats);
        }

        static void Names(Item it, List<string> outList)
        {
            if (it == null || it.Def == null) return;
            outList.Add(it.Def.Name);
            if (it.Contents != null)
                foreach (Item c in it.Contents) Names(c, outList);
        }
    }
}

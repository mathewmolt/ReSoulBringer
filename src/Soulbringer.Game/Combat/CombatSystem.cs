// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Text;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;

namespace Soulbringer.Combat
{
    // Handheld-weapon combat (docs/mechanics/combat-melee.md): drawing and sheathing, the attack queue, the hit
    // at the clip's hit frame, damage, reactions, death and loot, and the NPC side (attack on sight, macros).
    // The hero's fighter wraps the PlaySession's mover and animator; NPC fighters are ticked here.
    public partial class CombatSystem
    {
        public const int QueueLength = 1;          // NF-008: one waiting move; a newer click replaces it (the original keeps the latest click)
        public const float BodyRadius = 50.0f;     // a person's body cylinder (obj_point_in_body_cylinder 0x57ee58, placement radius 0x32)
        public const float BodyHeight = 280.0f;    // rebuild: the cylinder's height above the feet (head height in the capture units ~250)
        public const float BladeDefault = 40.0f;   // grip -> tip before the weapon was first seen in the hand
        public const float FaceRate = (float)Math.PI;   // rad/s fighters turn toward their target (rebuild value)
        public const float StandoffSlack = 20.0f;  // fighters beyond standoff + slack step in, inside standoff - slack back away
        public const float ClearRange = 2560.0f;   // the hero's target is dropped beyond this (g_terrain_fade_radius_max)
        public const float DrawRange = 900.0f;     // AI: draws its weapon
        public const float NpcCooldown = 0.6f;     // AI: pause between its moves (rebuild value)
        public const float TargetRange = 2560.0f;  // hero: nearest-enemy selection range (g_terrain_fade_radius_max)

        public bool BypassArmour;   // original damage bypass flag 0x3557ba4
        public PlaySession Play;
        public WeaponMoves Moves;
        public MotionLibrary Motion;
        public List<CharacterProfile> Profiles = new List<CharacterProfile>();
        public Dictionary<string, Macro> Macros = new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
        public Fighter Hero;
        public List<Fighter> Npcs = new List<Fighter>();
        public Func<Fighter, float, MoveInput> PersonDrive;   // set by ScriptWorld: the controllers' walks (person-control.md)
        public List<int>[] Combos = new List<int>[10];   // the ten sequence slots (move ids); the combo editor is later
        public List<string> Log = new List<string>();   // hits, deaths (debug / scripted runs)
        public FloatingNumbers Numbers = new FloatingNumbers();
        public int NumberRangeCells = Soulbringer.Atmosphere.DistanceFade.DefaultRangeCells;

        public static CombatSystem Create(PlaySession play, IFileSystem fs)
        {
            CombatSystem c = new CombatSystem();
            c.Play = play;
            c.Motion = play.Motion;
            c.Moves = WeaponMoves.Load(fs, play.Items != null ? play.Items.Actions : null, "male");
            if (fs.Exists("data/cinfo.dat"))
                c.Profiles = CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat"));
            c.ImportProfileFlags(null);   // remembers cinfo.dat's identified / destiny flags
            foreach (CharacterProfile profile in c.Profiles)
                OriginalBugFixes.CharacterReaction(profile);
            if (fs.Exists("data/script/chars.s"))
                c.ReadCharacters(fs.ReadAllText("data/script/chars.s"));
            if (fs.Exists("data/script/macros.s"))
                c.Macros = MacroFile.Parse(fs.ReadAllText("data/script/macros.s"));
            c.Hero = new Fighter();
            c.Hero.Name = "P";
            c.Hero.IsHero = true;
            c.Hero.Mover = play.Hero;
            c.Hero.Anim = play.HeroAnim;
            return c;
        }

        // person -> archetype of the scripts' AddCharacter lines (chars.s; the script engine's list may not exist yet
        // when a level's SETUP places people)
        public Dictionary<string, string> Characters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // person -> its SetMCap entry (chars.s): the special capture a `PlaceC person point mcap` creates it in.
        public Dictionary<string, PersonMcap> Mcaps = new Dictionary<string, PersonMcap>(StringComparer.OrdinalIgnoreCase);

        // `PlaceC person point mcap`: obj_spawn_npc_from_info (0x613ff0) builds "special\<vigmcap file>" from the
        // person's SetMCap capture and creates its ai actor in that motion (ai 0x100041b0 ->
        // ai_actor_motion_init_from_resource 0x10052770: start frame = n). Every shipped mcap person is a lying body
        // at that frame: the "freeze" corpses (HORATH, DEAD_ADV_n, DEAD_CREDO: cM_V5_GET_OFF_BED1 frame 1, on the
        // bier) hold it for good; the "run" ones (stemple SB_SKEL_n, cM_RISE_LIKE_ZOMBIE3) are frozen by FreezeC and
        // play the rise on UnFreezeC. False when the person has no SetMCap entry or its capture is missing.
        public bool PoseMcap(Fighter f)
        {
            PersonMcap m;
            if (f == null || !Mcaps.TryGetValue(f.Name, out m))
                return false;
            ClipRef clip = null;
            if (Play.Script != null)
                clip = Play.Script.CaptureClip(m.Capture);
            else if (Motion != null && Play.Files != null && Play.Files.Exists("data/vigmcap.dat"))
            {
                foreach (string line in Play.Files.ReadAllText("data/vigmcap.dat").Split('\n'))
                {
                    string[] w = line.Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length >= 2 && string.Equals(w[0], m.Capture, StringComparison.OrdinalIgnoreCase))
                        clip = Motion.Special(w[1]);
                }
            }
            return PoseMcap(f, clip);
        }

        bool PoseMcap(Fighter f, ClipRef clip)
        {
            PersonMcap m;
            if (f == null || clip == null || f.Anim == null || !f.Anim.Library.IsHumanoid || !Mcaps.TryGetValue(f.Name, out m))
                return false;
            f.Mcap = m;
            f.McapClip = clip;
            f.Anim.ActionRate = 0;
            f.Anim.Lie(clip, m.Frame, !m.Run);
            f.Anim.Held = !m.Run;
            f.Anim.HeldDrop = OriginalBugFixes.FloatingBodyDrop(Play != null && Play.OriginalFloatingBodies, f.Name, m, f.Anim);
            return true;
        }

        void ReadCharacters(string text)
        {
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw;
                int c = line.IndexOf("//", StringComparison.Ordinal);
                if (c >= 0)
                    line = line.Substring(0, c);
                string[] t = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length >= 3 && string.Equals(t[0], "AddCharacter", StringComparison.OrdinalIgnoreCase))
                    Characters[t[1]] = t[2];
                // SetMCap person capture n run|freeze (misc_npc_info_list_set_entry_by_mode 0x5f67fc): npc info +4 the
                // vigmcap key, +0xc n, +0x10 1 for "run". Exactly five words, as script_handler_profile_quest_epilogue_commands.
                if (t.Length == 5 && string.Equals(t[0], "SetMCap", StringComparison.OrdinalIgnoreCase))
                {
                    PersonMcap m = new PersonMcap();
                    m.Capture = t[2];
                    int.TryParse(t[3], out m.Frame);
                    m.Run = string.Equals(t[4], "run", StringComparison.OrdinalIgnoreCase);
                    Mcaps[t[1]] = m;
                }
            }
        }

        public CharacterProfile ProfileOfPerson(string person)
        {
            string arch;
            return Characters.TryGetValue(person, out arch) ? FindProfile(arch) : null;
        }

        // ChangeProfileTo(Not)Identified / (Not)Destiny and ChangeProfilePortrait state for the save (CHAR_PROFMAN:
        // +0x10, +0x28, +0x1c).
        public List<Soulbringer.Formats.Save.SaveProfile> ExportProfileFlags()
        {
            List<Soulbringer.Formats.Save.SaveProfile> list = new List<Soulbringer.Formats.Save.SaveProfile>();
            foreach (CharacterProfile p in Profiles)
                list.Add(new Soulbringer.Formats.Save.SaveProfile { Name = p.Name, Known = p.Known, Destiny = p.Ints[2], Portrait = p.Portrait });
            return list;
        }

        // A loaded world's flags and portraits; profiles it does not list (a new game: none) go back to cinfo.dat's
        // values (char_archetype_list_reinit reloads cinfo.dat before char_profile_manager_load 0x602604, which
        // replaces +0x1c with the saved string, a zero length leaving none).
        public void ImportProfileFlags(List<Soulbringer.Formats.Save.SaveProfile> saved)
        {
            if (profileDefaults == null)
            {
                profileDefaults = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
                portraitDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (CharacterProfile p in Profiles)
                {
                    profileDefaults[p.Name] = new[] { p.Known, p.Ints[2] };
                    portraitDefaults[p.Name] = p.Portrait;
                }
            }
            foreach (CharacterProfile p in Profiles)
            {
                int[] d;
                if (profileDefaults.TryGetValue(p.Name, out d))
                {
                    p.Known = d[0];
                    p.Ints[2] = d[1];
                    p.Portrait = portraitDefaults[p.Name];
                }
            }
            if (saved == null)
                return;
            foreach (Soulbringer.Formats.Save.SaveProfile s in saved)
            {
                CharacterProfile p = FindProfile(s.Name);
                if (p == null)
                    continue;
                p.Known = s.Known;
                p.Ints[2] = s.Destiny;
                p.Portrait = s.Portrait;
            }
        }

        Dictionary<string, int[]> profileDefaults;
        Dictionary<string, string> portraitDefaults;

        public CharacterProfile FindProfile(string name)
        {
            foreach (CharacterProfile p in Profiles)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            return null;
        }

        public Fighter Find(string name)
        {
            foreach (Fighter f in Npcs)
            {
                if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
                    return f;
            }
            return null;
        }

        // A person from its cinfo archetype at (x, y): hp, armour, held weapon (condition = the +0x68 percent), macro
        // and the carried loot rolled once (docs/mechanics/world-items.md A1). was: obj_spawn_npc_from_info (0x613ff0)
        // AnimationPlayer.InView of every person from the camera's look-at point (camera B) before clips may start
        // this tick. was: misc_actor_in_camera_view_radius (0x530f30), called by ai_obj_set_motion_wrapper (ai 0x10055220)
        public void UpdateInView()
        {
            foreach (Fighter f in Npcs)
                UpdateInView(f);
        }

        public static bool InViewRadius(float x, float y, Soulbringer.Maths.Vec3 cameraB, int rangeCells)
        {
            float dx = x - cameraB.X, dy = y - cameraB.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy) < rangeCells * 256;
        }

        void UpdateInView(Fighter f)
        {
            if (f.Anim != null && f.Mover != null && Play != null && Play.Camera != null)
                f.Anim.Player.InView = InViewRadius(f.Mover.X, f.Mover.Y, Play.Camera.Target, NumberRangeCells);
        }

        public Fighter Spawn(string name, CharacterProfile p, float x, float y, float heading)
        {
            Fighter old = Find(name);
            if (old != null)
                Npcs.Remove(old);
            Fighter f = new Fighter();
            f.Name = name;
            f.Profile = p;
            f.ExperienceValue = p.Numbers[0];
            f.Good = p.Ints[1] != 0;   // cinfo +0x24 -> npc info +0x18 (CScriptCharInitMan::AddChar 0x675460)
            bool good;
            if (Play != null && Play.World != null && Play.World.Alignments.TryGetValue(name, out good))
                f.Good = good;         // npc info +0x18 as SetGoodBad / a loaded save left it
            f.Model = Play.World.PersonModel(name, p.Model);
            f.Mover = new PlayerMover();
            f.Mover.Params.Radius = BodyRadius;
            // ai_obj_step_position / ai_entity_finish_move_step use planar collision, not a height cap.
            // hcoll can deliberately open a raised feature (bridges, stairs and platforms).
            f.Mover.Params.StepUp = int.MaxValue;
            f.Mover.X = f.HomeX = x;
            f.Mover.Y = f.HomeY = y;
            f.Mover.Heading = f.HomeHeading = heading;
            f.Mover.Z = Play.Ground != null ? Play.Ground.GroundHeight(x, y) : 0;
            SetSpawnStats(f, p);
            f.Anim = CreateAnimator(p);
            f.Anim.SpeedStat = f.Speed;
            f.Hp = p.Numbers[3];
            f.HpMax = p.Numbers[2];
            f.MaterialKind = MaterialOf(p.Ints[4]);
            Macro m;
            if (p.Macro != null && Macros.TryGetValue(p.Macro, out m))
                f.Macro = m;
            if (p.HeldItem != null && Play.Items != null)
            {
                ItemDef d = Play.Items.Find(p.HeldItem);
                if (d != null)
                {
                    f.Weapon = Item.Create(d, name, 1);
                    // arch +0x68 != 100: inv_actor_scale_item_u16_field (0x536b1c) by +0x68 * 0.01 (0x369e228)
                    if (p.HeldChance != 100)
                        f.Weapon.Condition = ScaleCondition(f.Weapon.Condition, p.HeldChance);
                }
            }
            f.Anim.Player.StaffWeapon = Moves.StaffLayout(f.Weapon == null ? null : f.Weapon.Def);
            RollLoot(f, p);
            f.Ai = FighterAi.Wander;
            Npcs.Add(f);
            UpdateInView(f);
            Log.Add("placed " + name + " (" + p.Name + ", hp " + f.Hp + ", " + (f.Weapon != null ? f.Weapon.Def.Name : "unarmed")
                + ", " + f.Carried.Count + " carried) at " + (int)x + " " + (int)y);
            return f;
        }

        // Spiders have their own procedural 61-point animation; never send them through the male wrappers. The kraken
        // (cinfo type 4, mcap/KRAKEN: 27 points) and its tentacles (type 5, mcap/TENTACLE: 8 points) play their own
        // type's clips (mcap/ctypes.txt order: male female spider girl kraken tentacle); the male clips put their 9 and 4
        // parts on unrelated humanoid points (c3-03: "incomplete bodies").
        public HeroAnimator CreateAnimator(CharacterProfile profile)
        {
            if (profile != null && profile.Ints[0] == 2)
                return new HeroAnimator(new MotionLibrary(Play.Files, "spider"));
            if (profile != null && profile.Ints[0] == 4)
                return new HeroAnimator(KrakenMotion());
            if (profile != null && profile.Ints[0] == 5)
                return new HeroAnimator(TentacleMotion());
            return new HeroAnimator(Motion);
        }

        MotionLibrary krakenMotion, tentacleMotion;   // shared by every kraken and tentacle (8 per kraken, 8 krakens in dune)

        public MotionLibrary KrakenMotion()
        {
            if (krakenMotion == null) krakenMotion = new MotionLibrary(Play.Files, "kraken");
            return krakenMotion;
        }

        public MotionLibrary TentacleMotion()
        {
            if (tentacleMotion == null) tentacleMotion = new MotionLibrary(Play.Files, "tentacle");
            return tentacleMotion;
        }

        // npc_get_template_kind_code (0x5834a4): cinfo +0x30 -> the hit sound column.
        public static int MaterialOf(int kind)
        {
            switch (kind)
            {
                case 0: return 2;
                case 1: return 3;
                case 2: return 4;
                case 3: return 1;
                case 4: return 0;
            }
            return 2;
        }

        // The archetype's base attributes into the new person's GameObj: cinfo +0xa0 strength (+0x18), +0xa4
        // combat, +0xa8 speed (+0x1a); +0xac health, +0xb0 magic are read from the profile where used. Every archetype,
        // not only spiders. was: obj_spawn_npc_from_info (0x613ff0), first spawn (npc info +0x14 == 0)
        public static void SetSpawnStats(Fighter f, CharacterProfile p)
        {
            f.Strength = p.Skills[0];
            f.Combat = p.Skills[1];
            f.Speed = p.Skills[2];
        }

        // An item condition (+0xe) scaled by a cinfo percent: the percent * 0.01 stored as a double, the ushort
        // condition times it stored as a double, truncated, kept as a ushort.
        // was: inv_actor_scale_item_u16_field (0x536b1c) for +0x68 (0x369e228 = 0.01); obj_spawn_npc_from_info
        // (0x613ff0) inline for +0x70 (0x369e218 = 0.01)
        public static int ScaleCondition(int condition, int percent)
        {
            double factor = percent * 0.01;
            double v = (ushort)condition * factor;
            return (ushort)(int)v;
        }

        // The archetype's kit lists into the person's backpack (the carried loot). was: obj_spawn_npc_from_info (0x613ff0)
        // - The five lists at +0x74..+0x84 (slots 0..4), then, with no container at +0x88 (none in the shipped cinfo),
        //   the four at +0x8c..+0x98 (slots 5..8). A "#" slot is empty and skipped, but keeps its slot number.
        // - Each unit of a list counts if its template has no rarity (+0xe4 == 0, no rand drawn) or a roll
        //   trunc(rand * 10 / 32768) + 1 <= rarity (0x369e248 / 0x369e240 = 10, 0x369e24c / 0x369e244 = 1/32768).
        //   An unknown template counts nothing.
        // - "gold": under 40 units a roll trunc(rand * 5 / 32768) quadruples (0), keeps (1) or clears (else) it
        //   (0x369e210 / 0x369e238 = 5); drawn also when the count is 0.
        // - Slot 0 (+0x74) always gives its full count (after the rolls above were drawn), as does every list for "P".
        //   The second group (+0x8c) has no such slot.
        // - Slot 0's item condition is then scaled by cinfo +0x70 percent when it is not 100 (0x369e218 = 0.01).
        void RollLoot(Fighter f, CharacterProfile p)
        {
            if (Play.Items == null)
                return;
            for (int i = 0; i < p.Items.Count; i++)
            {
                CharacterItem ci = p.Items[i];
                ItemDef d = Play.Items.Find(ci.Name);
                int n = 0;
                for (int u = 0; u < ci.Count && d != null; u++)
                {
                    if (d.IntE4 == 0 || (int)((long)Play.Rand.Next() * 10 / 32768) + 1 <= d.IntE4)
                        n++;
                }
                if (string.Equals(ci.Name, Inventory.GoldName, StringComparison.OrdinalIgnoreCase) && n < 40)
                {
                    int r = (int)((long)Play.Rand.Next() * 5 / 32768);
                    n = r == 0 ? n * 4 : r == 1 ? n : 0;
                }
                if (ci.Slot == 0 || string.Equals(f.Name, "P", StringComparison.OrdinalIgnoreCase))
                    n = ci.Count;
                if (n == 0 || d == null)
                    continue;
                Item it = Item.Create(d, f.Name, n);
                f.Carried.Add(it);
                if (ci.Slot == 0 && p.KitPercent != 100)
                    it.Condition = ScaleCondition(it.Condition, p.KitPercent);
            }
        }

        // ---- the hero's commands ----

        // The weapon the hero fights with: the hand slots 9/10, else none.
        public Item HeroHandWeapon()
        {
            Inventory inv = Play.World.Player;
            for (int s = 9; s <= 10; s++)
            {
                Item it = inv.Equip[s];
                if (it != null && (it.Def.Kind == (int)ItemKind.Kind3 || RangedActions.First(it) >= 0))
                    return it;
            }
            return null;
        }

        // A HUD weapon move: the move's weapon goes into the hand (the HUD's selected item is drawn when an
        // action is performed, hud-actions.md A1) and the move joins the queue. was: spell_use_by_index (0x4168cc)
        public bool HeroUseMove(ActionDef a)
        {
            if (!Hero.Alive() || a == null || Moves.Find(a.Id) == null)
                return false;
            Inventory inv = Play.World.Player;
            if (a.Word20 > inv.Stats.Effective(Soulbringer.Progress.HeroStats.Combat, inv))
                return false;   // above the hero's combat attribute (the HUD does not list it)
            Item w = HeroItemFor(a.Item);
            if (w == null)
                return false;
            if (Hero.Weapon != w)
            {
                if (Hero.Drawn && Hero.Weapon != null)
                    Hero.Queue.Clear();
                Hero.Weapon = w;
            }
            return Enqueue(Hero, a.Id);
        }

        // Rebuild: Q with empty hands draws the first carried melee weapon that has moves.
        Item FirstCarriedWeapon()
        {
            foreach (Item it in AllCarried(Play.World.Player.Backpack))
            {
                if (it != null && (RangedActions.First(it) >= 0 || (it.Def.Kind == (int)ItemKind.Kind3 && Moves.ForWeapon(it.Def.Name, 9999).Count > 0)))
                    return it;
            }
            return null;
        }

        Item HeroItemFor(string template)
        {
            if (template == null)
                return null;
            Inventory inv = Play.World.Player;
            Item hand = HeroHandWeapon();
            if (hand != null && string.Equals(hand.Def.Name, template, StringComparison.OrdinalIgnoreCase))
                return hand;
            foreach (Item it in inv.Equip)
            {
                if (it != null && string.Equals(it.Def.Name, template, StringComparison.OrdinalIgnoreCase))
                    return it;
            }
            // the backpack and the bags in it: the HUD lists a weapon carried in a sack (hud-actions.md A1), so its
            // moves must find it there too (before: listed, but choosing a move did nothing)
            return RangedActions.Find(inv.Backpack, template);
        }

        // Every carried item, bags' contents included (depth first, slot order).
        static IEnumerable<Item> AllCarried(IList<Item> slots)
        {
            foreach (Item it in slots)
            {
                if (it == null)
                    continue;
                yield return it;
                if (it.Contents != null)
                    foreach (Item c in AllCarried(it.Contents))
                        yield return c;
            }
        }

        // Clears the slot holding exactly `it`, in the bags too.
        static bool RemoveExact(IList<Item> slots, Item it)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] == null)
                    continue;
                if (slots[i] == it)
                {
                    slots[i] = null;
                    return true;
                }
                if (slots[i].Contents != null && RemoveExact(slots[i].Contents, it))
                    return true;
            }
            return false;
        }

        public bool Enqueue(Fighter f, int id)
        {
            if (f == Hero)
            {
                if (HeroComboOn)
                    f.Queue.Clear();   // one clicked move replaces the whole combo (0x4168cc: a new order at ai +0x130)
                HeroComboStop();
            }
            if (f.Queue.Count >= QueueLength)
                f.Queue.RemoveAt(f.Queue.Count - 1); // NF-008: the newest click replaces the waiting one
            f.Queue.Add(id);
            return true;
        }

        // A combo (sequence slot): its moves replace the queue, as the original sends a slot's whole list.
        // loopRow = the record's +0x200 (-1 none): after the last row the player jumps back to it, so rows
        // loopRow..end repeat until another order replaces the combo (combo-screen.md A5a). Rows are checked only
        // when they reach the head (HeroWeaponForHead, HeroCastRow), as ai 0x1004ecf0 checks each row when it gets to it.
        // was: spell_cast_sequence_slot (0x416b44) -> ai.dll 0x1000af80 (+0x19c), player ai 0x1004ecf0
        public bool HeroCombo(List<int> moves, int loopRow = -1)
        {
            HeroComboStop();
            if (!Hero.Alive() || moves == null || moves.Count == 0)
                return false;
            Hero.Queue.Clear();
            bool any = false;
            foreach (int id in moves)
            {
                any |= IsCastRow(id) || Moves.Find(id) != null;
                if (Hero.Weapon == null)
                    Hero.Weapon = ComboRowWeapon(id);
                Hero.Queue.Add(id);   // a combo may be longer than the click buffer (the original takes up to 15)
            }
            if (!any)
            {
                Hero.Queue.Clear();
                return false;
            }
            HeroComboOn = true;
            heroComboRows = moves.Count;
            Soulbringer.Play.PlayEvents.Emit("combo", moves.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), loopRow >= 0 ? "loop" : null);
            heroComboTarget = Hero.Target;
            heroComboTargetName = Hero.Target != null ? Hero.Target.Name : null;
            if (loopRow >= 0 && loopRow < moves.Count)
                HeroLoopMoves = moves.GetRange(loopRow, moves.Count - loopRow);
            return true;
        }

        Item ComboRowWeapon(int id)
        {
            MeleeMove m = Moves.Find(id);
            return m != null ? HeroItemFor(m.Def.Item) : null;
        }

        // The combo order: on while its rows play (or loop), the rows a loop repeats (null = no loop), and the
        // target it was ordered against (the original names the order after the target, ai 0x1000af80).
        public bool HeroComboOn;
        public List<int> HeroLoopMoves;
        Fighter heroComboTarget;
        string heroComboTargetName;

        // Any other order replaces the hero's combo (the original's +0x19c / +0x280 orders and a script's
        // controller replace the agent's current order at +0x130): clicks, spells, scrolls, ranged, sheathing,
        // movement input, a new combo, a script taking the hero.
        public void HeroComboStop()
        {
            HeroComboOn = false;
            if (Hero != null)
                Hero.OrderDone = false;   // the replaced order no longer defends him
            HeroLoopMoves = null;
            heroComboTarget = null;
            heroComboTargetName = null;
            heroSpecial = null;
            HeroComboRowsEnd();
        }

        // The order's target, looked up every update as ai 0x10029940 does (ai_lookup_entry_for_current_context
        // ai 0x10070010 -> ai_lookup_entry_checked ai 0x1006f750): by name (host +4, obj_get_render_handle_by_name
        // game 0x52ed30), and not found when it is dead (host +0xf0, obj_ref_is_dead_stdcall game 0x531560:
        // hp == 0). Rebuild: the area / perception checks of that lookup are not modelled (any living fighter of
        // that name in the level counts).
        Fighter HeroComboTarget()
        {
            if (!string.IsNullOrEmpty(heroComboTargetName))
            {
                foreach (Fighter n in Npcs)
                {
                    if (n.Alive() && string.Equals(n.Name, heroComboTargetName, StringComparison.OrdinalIgnoreCase))
                        return n;
                }
                return null;
            }
            return heroComboTarget != null && heroComboTarget.Alive() && Npcs.Contains(heroComboTarget) ? heroComboTarget : null;
        }

        // Each hero update while a combo runs. Returns true when the hero idles: the target lookup failed, so no
        // row starts (the order stays; it resumes when the target is found again). Otherwise the order's target
        // becomes the hero's target, and a drained queue wraps to the loop row (0x1004ed1c / 0x1004edbb) with
        // every row again (each re-checked at the head), or ends the order without a loop (agent +0x3c).
        bool HeroComboStep()
        {
            if (!HeroComboOn)
                return false;
            if (!Hero.Alive())
            {
                HeroComboStop();
                return false;
            }
            if (Hero.Queue.Count == 0 && HeroLoopMoves == null)
            {
                bool done = Hero.OrderDone;
                HeroComboStop();   // the player runs before the lookup: past the last row the order is done
                Hero.OrderDone = done;
                return false;
            }
            if (heroComboTarget != null)
            {
                Fighter t = HeroComboTarget();
                if (t == null)
                    return true;
                Hero.Target = t;
            }   // else an untargeted list (the dev console's HeroCombo; HUD combos need a target): no lookup
            if (Hero.Queue.Count == 0)
            {
                Hero.Queue.AddRange(HeroLoopMoves);
                if (heroComboRan)   // a list of rows that all fail wraps every few ticks
                    Soulbringer.Play.PlayEvents.Emit("combo_loop");
                heroComboRan = false;
            }
            return false;
        }

        // A HUD sequence slot (click, Ctrl+1..0): spell_cast_sequence_slot (0x416b44) does nothing without a target,
        // else hands the whole list and the loop row to the hero (docs/mechanics/combo-screen.md A5).
        public Func<int, int> ComboLoopRow;   // the record's loop row (+0x200), set by PlaySession

        public bool HeroRunCombo(int slot)
        {
            if (Hero == null || Hero.Target == null || Combos == null || slot < 0 || slot >= Combos.Length)
                return false;
            if (!HeroCombo(Combos[slot], ComboLoopRow != null ? ComboLoopRow(slot) : -1))
                return false;
            HeroComboItems(slot);
            return true;
        }

        // The queue head's weapon (a sequence row carries its own weapon, spell_cast_sequence_slot +0x244/+0x254):
        // a move of another carried weapon puts that weapon in the hand (undraw / draw follow); a move whose weapon
        // the hero no longer carries is dropped. Rebuild rule: the renderer's handling (vtbl +0x19c) is not decoded.
        void HeroWeaponForHead()
        {
            while (Hero.Queue.Count > 0)
            {
                int id = Hero.Queue[0];
                if (HeroComboOn && IsCastRow(id))
                    return;   // HeroCastRow does it; one left over by a replaced combo is dropped here
                MeleeMove m = Moves.Find(id);
                Item w = m != null ? HeroItemFor(m.Def.Item) : null;
                if (w == null)
                {
                    Hero.Queue.RemoveAt(0);
                    continue;
                }
                if (Hero.Weapon == null || !string.Equals(Hero.Weapon.Def.Name, w.Def.Name, StringComparison.OrdinalIgnoreCase))
                    Hero.Weapon = w;
                return;
            }
        }

        // Draw / sheathe toggle. Sheathing clears the queue.
        public void HeroToggleDraw()
        {
            if (!Hero.Alive() || Hero.Busy())
                return;
            PendingRanged = null;
            if (RangedActions.First(Hero.Weapon) >= 0)
            {
                Hero.WeaponVisible = !Hero.WeaponVisible;
                return; // ranged draw/fire/reload is one Special capture, never a COMB1 sword draw
            }
            if (Hero.Drawn)
            {
                Hero.Queue.Clear();
                HeroComboStop();
                StartUndraw(Hero);
                return;
            }
            if (Hero.Weapon == null)
                Hero.Weapon = HeroHandWeapon();
            if (Hero.Weapon == null)
                Hero.Weapon = FirstCarriedWeapon();
            if (RangedActions.First(Hero.Weapon) >= 0)
            {
                Hero.WeaponVisible = true;
                return;
            }
            if (Hero.Weapon != null)
                StartDraw(Hero);
        }

        // The hero's waiting orders end; the move that plays finishes and the weapon stays in the hand.
        public void HeroDropOrders()
        {
            PendingRanged = null;
            Hero.Queue.Clear();
            HeroComboStop();
        }

        // Movement input interrupts attacks; their root step otherwise moves the actor.
        // Movement input (keys or click-to-walk) interrupts the hero's attacks: the queue is cleared and an attack
        // that plays is cut off at once (its hit frame, if not reached, never resolves). Draw, undraw, hit
        // reactions and death are not interrupted. Rebuild rule: the original's cancel point lives in ai.dll's
        // motion queue and is not traced (B8). Returns true when something was cancelled.
        // An attack cut off mid-step by a hit reaction would leave the fighter where its
        // step had carried it, in the opponent's face; the rest of the step's way back is slid over StepFinishTime
        // (rebuild rule; the original's handling of a cut step is not traced).
        void FinishStep(Fighter f)
        {
            ClipRef c = f.Anim.Player.Current;
            if (c == null || !f.Anim.RootFixedHeading || f.Anim.RootMotionClip != c)
                return;
            float f1, s1, t1, f2, s2, t2;
            WeaponReach.Root(c, (int)f.Anim.Player.Time, out f1, out s1, out t1);
            WeaponReach.Root(c, f.Anim.Player.Reverse ? 0 : c.FrameCount - 1, out f2, out s2, out t2);
            float sh = (float)Math.Sin(f.Anim.RootHeading), ch = (float)Math.Cos(f.Anim.RootHeading);
            float df = f2 - f1, ds = s2 - s1;
            float left = c.FrameCount > 1 ? f.Anim.Player.Time / (c.FrameCount - 1) : 0;
            left = f.Anim.Player.Reverse ? -left : 1 - left;
            f.SlideX = df * sh - ds * ch + f.Anim.RootOffsetX * left;
            f.SlideY = df * ch + ds * sh + f.Anim.RootOffsetY * left;
            f.SlideLeft = StepFinishTime;
            f.Anim.RootMotionClip = null;
        }

        public const float StepFinishTime = 0.4f;

        void Slide(Fighter f, float dt)
        {
            if (f.SlideLeft <= 0)
                return;
            float k = Math.Min(1.0f, dt / f.SlideLeft);
            float sx = f.SlideX * k, sy = f.SlideY * k;
            f.Mover.MoveBy(sx, sy, Play.Collision, Play.Ground);
            f.SlideX -= sx;
            f.SlideY -= sy;
            f.SlideLeft -= dt;
        }

        public bool HeroMoveInterrupt()
        {
            bool any = Hero.Queue.Count > 0 || PendingRanged != null || PendingSpell != null;
            PendingSpell = null;
            PendingRanged = null;
            Hero.Queue.Clear();
            any |= HeroComboOn;
            HeroComboStop();
            if ((Hero.Current != null || Hero.Defending || Hero.Ranged != null || Hero.Casting != null) && Hero.Anim.Action != null && !Hero.Drawing && !Hero.Undrawing && !Hero.Reacting && Hero.Alive())
            {
                Hero.Anim.Action = null;
                Hero.Anim.ActionRate = 0;
                // the cancelled clip's fixed-heading root step goes with it: HeroAnimator only drops it when the
                // action ends, and kept putting the heading back to RootHeading, so a turn in place never turned
                Hero.Anim.RootMotionClip = null;
                Hero.Anim.RootFixedHeading = false;
                Hero.Current = null;
                Hero.Ranged = null;
                Hero.Casting = null;
                Hero.CurrentHit = true;
                Hero.Defending = false;
                any = true;
            }
            return any;
        }

        public bool HeroLocked()
        {
            return Hero.Busy() || !Hero.Alive();
        }

        // ---- per tick ----

        // Before the movers: AI decisions, queued actions start. Returns the NPC move inputs via their movers.
        public void Think(float dt)
        {
            heroX0 = Play.Hero.X;
            heroY0 = Play.Hero.Y;
            SyncHero();
            KeepHeroTarget();
            TickMarker(dt);
            TickProjectiles(dt / PlaySession.GameTimeScale);
            TickMagic(dt / PlaySession.GameTimeScale);
            UpdateReach(Hero);
            Think(Hero, dt);
            SyncHeldItem();
            foreach (Fighter f in Npcs)
            {
                if (f.Frozen) continue;
                // Lock: where the person stood before any of this tick's movement (brain slides, steps, separation)
                float lx = f.Mover.X, ly = f.Mover.Y, lh = f.Mover.Heading;
                if (f.UtilityWaitSeconds > 0) {
                    f.UtilityWaitSeconds = Math.Max(0, f.UtilityWaitSeconds - dt);
                    f.Anim.Tick(dt, f.Mover);
                    if (f.Locked) { f.Mover.X = lx; f.Mover.Y = ly; f.Mover.Heading = lh; }
                    continue;
                }
                if (f.Anim.Library.IsDriven)
                {
                    // A kraken body or tentacle: no walks (ctype.txt haswalks=0) and no combat brain; its controller
                    // (ScriptWorld.TickKrakens, ai class 0x1007e01c) decides everything. It stays where PlaceKraken put
                    // it; the hero's steps against the living body are checked in AfterHero.
                    f.Anim.Tick(dt, f.Mover);
                    if (f.Kraken != null && f.Anim.HitThisTick)
                        KrakenBodyMarker(f);
                    continue;
                }
                UpdateReach(f);
                MoveInput input = new MoveInput();
                // The priority slot (ai +0x134: daze ConfusionSequence, Pax/Secumind MhrbSequence) is ticked
                // before the controller slot (ai_obj_update_active_child ai 0x10055300): no combat brain meanwhile.
                bool overridden = f.Actor != null && f.Actor.OverrideActive();
                if (overridden) {
                    if (f.ScrollFearSeconds > 0) f.ScrollFearSeconds = Math.Max(0, f.ScrollFearSeconds - dt);
                    if (f.Alive() && PersonDrive != null) input = PersonDrive(f, dt);
                }
                else if (f.ScrollFearSeconds > 0) {
                    f.ScrollFearSeconds = Math.Max(0, f.ScrollFearSeconds - dt);
                    if (f.Alive()) input = Navigate(f, f.Mover.X + (f.Mover.X - Hero.Mover.X) * 4,
                        f.Mover.Y + (f.Mover.Y - Hero.Mover.Y) * 4, true, dt);
                }
                else if (f.Alive())
                    input = f.Anim.Library.IsSpider && (f.SpiderAggressive || f.Ai == FighterAi.Attack) ? SpiderBrain(f, dt) : Brain(f, dt);
                if (!overridden && f.ScrollFearSeconds <= 0 && f.Alive() && PersonDrive != null && (f.Ai == FighterAi.Wander || f.Ai == FighterAi.None))
                    input = PersonDrive(f, dt);   // not fighting: the person's script controller moves it
                // ai_obj_update_active_child (ai 0x10055300) returns after ticking +0x134: the combat controller
                // (+0x130) does not run, so no queued strike, draw or cast starts meanwhile (queue left untouched).
                if (overridden) {
                    Slide(f, dt);
                    if (f.Flinch > 0) f.Flinch = Math.Max(0, f.Flinch - dt);
                }
                else Think(f, dt);
                if (f.Busy() || !f.Alive())
                    input = new MoveInput();
                float ox = f.Mover.X, oy = f.Mover.Y;
                f.Mover.Tick(dt, input, 0, Play.Collision, Play.Ground);
                if (input.Forward == 0 && input.Right == 0)
                    Face(f, dt);
                f.Anim.Tick(dt, f.Mover);   // an attack's root step moves the mover too: bodies block it below
                // Authored walks pass through people; NPC MoveC still collides with terrain and objects.
                // Death removes the AI body (game 0x455f4c / 0x45e1ac); the world object remains targetable.
                if (f.Alive() && Hero.Alive() && !f.Mover.Params.NoClip && !f.Mover.Params.IgnoreActors && !Play.Hero.Params.NoClip && !Play.Hero.Params.IgnoreActors)
                    PlaySession.SeparateActors(Play.Hero, Play.Hero.X, Play.Hero.Y, f.Mover, ox, oy, Play.Ground, Play.Collision);
                foreach (Fighter o in Npcs)
                {
                    if (o != f && o.Alive() && f.Alive() && !f.Mover.Params.NoClip && !f.Mover.Params.IgnoreActors && !o.Mover.Params.NoClip && !o.Mover.Params.IgnoreActors)
                        PlaySession.SeparateActors(o.Mover, o.Mover.X, o.Mover.Y, f.Mover, ox, oy, Play.Ground, Play.Collision);
                }
                if (f.Locked)
                {
                    // Lock: the ai keeps neither motion nor position updates (ai 0x10019550 / 0x10009f90).
                    f.Mover.X = lx;
                    f.Mover.Y = ly;
                    f.Mover.Heading = lh;
                }
                After(f);
            }
        }

        // After the hero's animator ticked: its events.
        float heroX0, heroY0;   // the hero's position before this tick's movement

        public void AfterHero()
        {
            // the hero's attack step (its animator ticks after the movers) is blocked by bodies like a walk
            bool heroScripted = Play.Script != null && Play.Script.Hero != null && Play.Script.Hero.Task == Soulbringer.Scripting.ScriptTask.Move;
            foreach (Fighter o in Npcs)
            {
                if (o.Alive() && !heroScripted && !Play.Hero.Params.IgnoreActors && !o.Mover.Params.NoClip && !o.Mover.Params.IgnoreActors)
                    PlaySession.SeparateActors(o.Mover, o.Mover.X, o.Mover.Y, Play.Hero, heroX0, heroY0, Play.Ground, Play.Collision);
            }
            After(Hero);
            TickContacts();
            TickTrails();
            SyncHeldItem();
            TickSickman();
            if (Hero.IsHero)
                Play.World.Hp = Hero.Hp;
        }

        void SyncHero()
        {
            Inventory inv = Play.World.Player;
            Hero.Hp = Play.World.Hp;
            Hero.HpMax = Play.World.HpMax;
            Hero.Strength = inv.Stats.Effective(Soulbringer.Progress.HeroStats.Strength, inv);
            Hero.Speed = inv.Stats.Effective(Soulbringer.Progress.HeroStats.Speed, inv);
            Hero.Combat = inv.Stats.Effective(Soulbringer.Progress.HeroStats.Combat, inv);
            if (Hero.Weapon != null && !HeroOwns(Hero.Weapon))
            {
                // dropped, sold or broken
                Hero.Weapon = null;
                if (!ComboBombThrown())
                    Hero.Queue.Clear();
                if (Hero.Drawn && !Hero.Busy())
                {
                    Hero.Drawn = false;
                    Hero.WeaponVisible = false;
                    Hero.Anim.Stance = "norm";
                }
            }
        }

        void Think(Fighter f, float dt)
        {
            Slide(f, dt);
            if (f.Flinch > 0)
                f.Flinch = Math.Max(0, f.Flinch - dt);
            if (f.Dead || f.Busy())
                return;
            bool ended = f.Current != null;
            FinishSwing(f);
            f.Current = null;
            f.Ranged = null;
            f.Casting = null;
            f.Reacting = false;
            f.Defending = false;
            if (f.Drawing)
            {
                f.Drawing = false;
                f.WeaponVisible = true;
            }
            if (f.Undrawing)
            {
                f.Undrawing = false;
                f.Drawn = false;
                f.WeaponVisible = false;
                f.Anim.Stance = "norm";
            }
            if (DefendBetweenMoves(f, ended))
                return;
            if (f.IsHero)
            {
                if (HeroSpecialStarts())
                    return;
                if (HeroComboStep())
                    return;   // the combo's target is not found: idle (ai 0x10029940 starts no row)
                HeroWeaponForHead();
                if (HeroCastRow())
                    return;
            }
            if (f.Queue.Count == 0 || f.Weapon == null)
                return;
            if (ChangesWeapon(f) || TakesStanceAgain(f))
                return;
            if (f.IsHero && HeroStepsInFirst(dt))
                return;   // HeroInput steps to this move's standoff, then it starts
            f.SpacingWaited = 0;
            int id = f.Queue[0];
            f.Queue.RemoveAt(0);
            heroComboRan |= f.IsHero;
            StartAttack(f, id);
        }

        void StartDraw(Fighter f)
        {
            f.Set = Moves.SetOf(f.Weapon.Def.Name);
            f.Anim.Player.StaffWeapon = Moves.StaffLayout(f.Weapon.Def);
            f.Drawn = true;
            f.Drawing = true;
            f.WeaponVisible = true;   // on the back at frame 0, in the hand from the hand frame: the limb carries it
            f.Anim.Stance = f.Set;
            f.Anim.ActionRate = 0;
            f.Anim.PlayAction(Motion.Resolve(f.Set, "draw", false), Moves.DrawFrame(f.Set, "draw"), false);
        }

        void StartUndraw(Fighter f)
        {
            f.Undrawing = true;
            f.Anim.ActionRate = 0;
            f.Anim.PlayAction(Motion.Resolve(f.Set, "undraw", false), Moves.DrawFrame(f.Set, "undraw"), false);
        }

        // was: ai_obj_select_next_motion (ai 0x10055440): the next queued move's clip, lead 0
        void StartAttack(Fighter f, int id)
        {
            if (RangedActions.IsRanged(id))
            {
                StartRanged(f, id, f.Target, 0, 0);
                return;
            }
            MeleeMove m = Moves.Find(id);
            if (m == null || m.Set != f.Set)
                return;
            if (f.IsHero && (f.Target == null || !f.Target.Alive()))
                SelectNearest();   // rebuild: a move used without a target takes the nearest enemy (the Up key)
            f.Current = m;
            f.CurrentHit = false;
            f.InWindow = false;
            f.Parrier = null;
            f.Dodged = false;
            f.OrderTarget = f.Target;
            f.OrderDone = false;
            if (f.IsHero)
                Soulbringer.Play.PlayEvents.Emit("move", m.Def.Item, m.Set);   // playtest log: weapon template, move set
            f.AttackRate = 0.8f + 0.25f * (Ramp(f.Combat) + Ramp(f.Speed));
            f.Anim.SpeedStat = f.Speed;
            // Faced to the target first (ai_obj_install_face_target_anim_sequence ai 0x10001240 queues the turn before
            // the action; the rebuild turns at once): the clip's root step is rotated by the heading it starts with, so
            // the stance heading (target + angle.txt) turns the step toward the target.
            if (f.Target != null && f.Target.Alive())
                f.Mover.Heading = AnimationPlayer.NormalizeAngle(PlayerMover.HeadingOf(f.Target.Mover.X - f.Mover.X, f.Target.Mover.Y - f.Mover.Y) + StanceAngle(f));
            PlayCombatClip(f, Motion.Resolve(m.Set, m.Entry.Clip, false), m.Entry.Hit, f.AttackRate, f.Target);
            SwingSound(f);
            StartTrail(f);
        }

        // (v - 10) / 60 within 0..1, the combat and speed shares of the clip rates (ai 0x1007decc, 0x1007dec8)
        public static float Ramp(int v)
        {
            return Math.Min(1.0f, Math.Max(0.0f, (v - 10) / 60.0f));
        }

        // ---- the hero's target (g_target_obj_id 0x6b80d8) ----

        // Candidates: living persons other than the hero within TargetRange whose alignment is bad (npc info +0x18
        // == 0; good persons are never targets). was: combat_target_select_nearest_enemy (0x463fc0),
        // combat_target_poll_keys (0x463920)
        List<Fighter> Candidates()
        {
            List<Fighter> l = new List<Fighter>();
            foreach (Fighter o in Npcs)
            {
                if (o.Alive() && !o.Good && Distance(Hero, o) <= TargetRange)
                    l.Add(o);
            }
            return l;
        }

        public static float Distance(Fighter a, Fighter b)
        {
            float dx = b.Mover.X - a.Mover.X, dy = b.Mover.Y - a.Mover.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        // Click on a person: it becomes the target. was: ui_handle_world_mouse_click (0x58a820)
        public void SelectTarget(Fighter f)
        {
            if (f == null || f.IsHero || !f.Alive() || f.Good)
                return;   // a good person under the cursor is a talk target (cursor mode 5), not a combat one
            if (Hero.Target != f)
                Log.Add("target " + f.Name);
            Hero.Target = f;
        }

        // Up: the nearest bad person. was: combat_target_select_nearest_enemy (0x463fc0)
        public Fighter SelectNearest()
        {
            Fighter best = null;
            float bestScore = float.MaxValue;
            foreach (Fighter o in Candidates())
            {
                float score = Distance(Hero, o);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = o;
                }
            }
            if (best != null)
                SelectTarget(best);
            return best;
        }

        // SetGoodBad <person> good|bad (script_handler_profile_quest_epilogue_commands 0x5e9d30 ->
        // npc_set_alignment_by_name 0x5f6588); a person turned good stops being the target.
        public void SetGoodBad(string name, bool good)
        {
            // the npc info node keeps it by name (saved in CHARINFO), for a person on another level or not yet placed too
            if (Play != null && Play.World != null)
                Play.World.Alignments[name] = good;
            Fighter f = Find(name);
            if (f == null)
                return;
            f.Good = good;
            if (good && Hero.Target == f)
                Hero.Target = null;
        }

        // Left / Right: the previous / next candidate by bearing from the hero, wrapping round; only with a target
        // (the original's qsort by atan2, compare 0x4555d0). Rebuild: without a target it selects the nearest.
        public Fighter CycleTarget(int step)
        {
            if (Hero.Target == null || !Hero.Target.Alive())
                return SelectNearest();
            List<Fighter> l = Candidates();
            if (!l.Contains(Hero.Target))
                l.Add(Hero.Target);
            l.Sort((a, b) => Bearing(a).CompareTo(Bearing(b)));
            int i = l.IndexOf(Hero.Target);
            Fighter next = l[((i + step) % l.Count + l.Count) % l.Count];
            SelectTarget(next);
            return next;
        }

        float Bearing(Fighter o)
        {
            return (float)Math.Atan2(o.Mover.Y - Hero.Mover.Y, o.Mover.X - Hero.Mover.X);
        }

        // Down. was: combat_target_clear (0x464530)
        public void ClearTarget()
        {
            Hero.Target = null;
        }

        // Every frame: a dead target or one beyond the fade radius is dropped. was: fx_update_frame_effects (0x4dd420)
        // The cinfo.uni key of a person's shown name: the profile's name id once it is known (+0x10), else its
        // title id; null without a profile. was: npc_get_name (0x44d064), used by hud_draw_target_name (0x422590)
        public static string NameKey(Fighter f)
        {
            CharacterProfile p = f != null ? f.Profile : null;
            if (p == null)
                return null;
            if (p.Known != 0 && p.NameId != null)
                return p.NameId;
            return p.TitleId;
        }

        // Engaged with the hero: a living fighter whose AI is fighting the hero (the original asks the renderer
        // for the player's combat opponent, vtable +0x1a4 in misc_record36_emit_for_actor_in_current_cell 0x4f99a0;
        // rebuild reading: attacking with the hero as its target).
        public bool EngagedWithHero(Fighter f)
        {
            return f != null && f.Alive() && !f.IsHero && f.Ai == FighterAi.Attack && f.Target == Hero && Hero.Alive();
        }

        // ---- the ground marker under the target (docs/mechanics/combat-melee.md A1b) ----

        public const float MarkerHalfSize = 80.0f;   // the decal square is the feet position +/- 0x50
        public const float MarkerRate = 0.2f;        // frames per 30 ms tick (0x3686790), 8 frames
        public float MarkerPhase;                    // 0x35590f8

        // Advances the marker's animation while a target is selected. was: fx_update_frame_effects (0x4dd420)
        void TickMarker(float dt)
        {
            if (Hero.Target == null)
                return;
            MarkerPhase += MarkerRate * dt / 0.03f;
            while (MarkerPhase >= 8.0f)
                MarkerPhase -= 8.0f;
        }

        void KeepHeroTarget()
        {
            Fighter t = Hero.Target;
            if (t != null && (!t.Alive() || !Npcs.Contains(t) || Distance(Hero, t) > ClearRange || t.Good))
                Hero.Target = null;
        }

        // ---- facing and spacing ----

        // Turns f toward its target at FaceRate (the original faces the target when an action starts,
        // ai_obj_install_face_target_anim_sequence ai 0x10001240; its rate is not traced).
        void Face(Fighter f, float dt)
        {
            Fighter t = f.Target;
            if (t == null || !t.Alive() || !f.Alive() || (!f.Drawn && f.Current == null) || f.Current != null)
                return;   // an attack keeps the heading it started with (its turn is in the joints)
            float want = PlayerMover.HeadingOf(t.Mover.X - f.Mover.X, t.Mover.Y - f.Mover.Y) + StanceAngle(f);
            float err = PlayerMover.AngleDiff(want, f.Mover.Heading);
            float turn = FaceRate * dt;
            f.Mover.Heading += Math.Abs(err) <= turn ? err : Math.Sign(err) * turn;
        }

        // The centre distance a fighter keeps from its target: where the weapon tip of the move it is about to play
        // (or plays) just reaches the target's body at its furthest forward point of the swing (TipContact from the
        // target's centre), so no swing passes into the body (docs/mechanics/combat-melee.md A1b "Spacing").
        // Before the reach is known (no clip or model): the old estimate arm + blade + body - margin.
        // Never closer than the two bodies.
        public static float Standoff(Fighter f)
        {
            return RangedActions.First(f.Weapon) >= 0 ? 1000.0f : CombatDistance;
        }

        // ai.dll's "target combat distance" ([ai 0x10085524]+0x50 = 407.0, set by ai_load_character_type_data
        // ai 0x1003e3f0): fighters approach to this centre distance when farther than it + CombatHysteresis
        // (ai_check_attack_approach_clear ai 0x10024090), the same for every weapon and character type.
        public const float CombatDistance = 407.0f;
        public const float CombatHysteresis = 15.0f;
        public const float CloseGap = 250.0f;   // rebuild: an idle NPC closer than this backs off (90 u/s)

        // The heading offset of f's stance from its target (mcap angle.txt): COMB1 1.15, COMB2 0.78, 0 undrawn.
        public float StanceAngle(Fighter f)
        {
            return f.Drawn && Motion != null ? Motion.StanceAngle(f.Set) : 0;
        }

        public const float StaticReachSquared = 193600.0f;   // 440 squared (ai 0x1007df90)

        // Beyond the hysteresis the fighter walks, and then all the way in: the goal is the point at the distance itself.
        // was: ai_check_attack_approach_clear (ai 0x10024090)
        static bool OutOfPlace(Fighter f, float distance, float standoff)
        {
            f.Approaching = distance >= standoff + CombatHysteresis || (f.Approaching && distance > standoff);
            return f.Approaching;
        }

        // Per-move fallback (not used for spacing): the furthest forward tip point of a clip played in place + 30.
        public const float StandoffMargin = 25.0f;   // fallback only: reach - standoff (rebuild)
        public const float TipContact = 30.0f;       // the tip comes this close to the target's centre: on its torso (rebuild)

        // The move whose reach sets f's spacing: the one playing, else the next queued, else (NPC) the macro's next
        // move, else (hero idle) the weapon's longest-reaching move, so no move of the weapon is obscured.
        MeleeMove SpacingMove(Fighter f)
        {
            if (f.Current != null)
                return f.Current;
            if (f.Queue.Count > 0)
                return Moves.Find(f.Queue[0]);
            if (!f.IsHero && f.Macro != null && f.Macro.Moves.Count > 0)
            {
                int i = f.MacroIndex >= f.Macro.Moves.Count ? f.Macro.LoopFrom : f.MacroIndex;
                if (i >= 0 && i < f.Macro.Moves.Count)
                    return Moves.Find(f.Macro.Moves[i]);
            }
            return null;
        }

        // Sets f.Blade (the held model's grip -> tip length) and f.TipReach for its spacing move.
        void UpdateReach(Fighter f)
        {
            if (f.Weapon == null || Motion == null)
                return;
            float len = ModelLength(f.Weapon.Def.Model);
            if (len > 0)
                f.Blade = len;
            else if (f.BladeMeasured > 0)
                f.Blade = f.BladeMeasured;
            else
                return;
            MeleeMove m = SpacingMove(f);
            if (m != null)
            {
                f.TipReach = MoveReach(m, f.Blade);
                return;
            }
            float best = -1;
            foreach (MeleeMove o in Moves.ForWeapon(f.Weapon.Def.Name, 9999))
                best = Math.Max(best, MoveReach(o, f.Blade));
            if (best > 0)
                f.TipReach = best;
        }

        Dictionary<string, float> modelLengths = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, float> moveReaches = new Dictionary<string, float>();

        float ModelLength(string model)
        {
            if (model == null || Play.Models == null)
                return -1;
            float l;
            if (!modelLengths.TryGetValue(model, out l))
                modelLengths[model] = l = WeaponReach.ModelLength(Play.Models.Get(model));
            return l;
        }

        // The move's standoff (WeaponReach.Standoff: the tip just reaches the target, root step and turn included),
        // cached per move and blade.
        public float MoveReach(MeleeMove m, float blade)
        {
            string key = m.Id + "/" + (int)blade;
            float r;
            if (moveReaches.TryGetValue(key, out r))
                return r;
            ClipRef c = Motion.Resolve(m.Set, m.Entry.Clip, false);
            r = c != null && c.FrameCount > 0 ? WeaponReach.Standoff(c, blade, TipContact, Motion.StanceAngle(m.Set)) : -1;
            moveReaches[key] = r;
            return r;
        }

        // The hero keeps its standoff while a target is selected, the weapon is drawn, no action plays and the
        // player gives no move input: a step in or out at walking pace. Turning toward the target happens here too.
        public MoveInput HeroInput(MoveInput move, float dt)
        {
            return HeroInput(move, dt, 0);
        }

        // cameraYaw: the yaw the hero's mover reads its input in (the step in is turned into that frame).
        public MoveInput HeroInput(MoveInput move, float dt, float cameraYaw)
        {
            if (move.Forward != 0 || move.Right != 0 || HeroComboAwaitsClick())
                return move;
            Face(Hero, dt);
            if (!Hero.Drawn || RangedActions.First(Hero.Weapon) >= 0)
                return move;
            Fighter t = Hero.Target;
            if (t == null || !t.Alive())
                return move;
            float d = Distance(Hero, t);
            float s = Standoff(Hero);
            float dx = t.Mover.X - Hero.Mover.X, dy = t.Mover.Y - Hero.Mover.Y;
            if (!Hero.Busy() && OutOfPlace(Hero, d, s) && d < s + StepInRange)
            {
                // world (dx, dy) into the camera frame PlayerMover.WishDirection rotates from
                float c = (float)Math.Cos(cameraYaw), sn = (float)Math.Sin(cameraYaw);
                return Toward(dx * c - dy * sn, dx * sn + dy * c, false);
            }
            return move;
        }

        // The hero's next queued move waits while the target is outside that move's standoff band (beyond it by up
        // to StepInRange, or inside it): HeroInput steps in or gives ground first, so the move just reaches. It
        // waits at most SpacingWait, so an opponent that keeps pressing in cannot stall the queue (rebuild rule;
        // the original's AI picks moves whose end offsets fit, ai_task_step_approach_target_choose_move ai 0x10024360).
        bool HeroStepsInFirst(float dt)
        {
            if (RangedActions.First(Hero.Weapon) >= 0)
                return false;
            UpdateReach(Hero);   // the move that just ended no longer sets the spacing
            Fighter t = Hero.Target;
            if (t == null || !t.Alive() || Hero.TipReach <= 0 || Hero.SpacingWaited >= SpacingWait)
                return false;
            float d = Distance(Hero, t), s = Standoff(Hero);
            bool wait = OutOfPlace(Hero, d, s) && d < s + StepInRange;
            if (wait)
                Hero.SpacingWaited += dt;
            return wait;
        }

        public const float SpacingWait = 1.5f;     // s a queued hero move waits for the spacing (rebuild)
        public const float StepInRange = 400.0f;   // the hero closes in on its target from up to standoff + this

        public bool SpacingLog;   // dev: log each attacking NPC's distance per tick ("spacing" console command)
        public const float StepBackSpeed = 90.0f;   // units/s a fighter gives ground, facing its target (rebuild)

        // Gives ground away from (dx, dy) without turning (the move clips have no backward walk in the mover).
        void StepBack(Fighter f, float dx, float dy, float dt)
        {
            float l = (float)Math.Sqrt(dx * dx + dy * dy);
            if (l <= 0)
                return;
            float sx = -dx / l * StepBackSpeed * dt, sy = -dy / l * StepBackSpeed * dt;
            f.Mover.MoveBy(sx, sy, Play.Collision, Play.Ground);
        }

        void After(Fighter f)
        {
            if (f.WeaponVisible && f.Weapon != null)
            {
                Soulbringer.Maths.Vec3 g = f.Anim.World[30], tip = f.Anim.World[29];
                float bx = tip.X - g.X, by = tip.Y - g.Y, bz = tip.Z - g.Z;
                float len = (float)Math.Sqrt(bx * bx + by * by + bz * bz);
                if (len > 1.0f && len < 400.0f)
                    f.BladeMeasured = len;
            }
            if (!f.Anim.HitThisTick)
                return;
            if (f.Anim.Library.IsSpider)
            {
                SpiderProjectile(f);
                return;
            }
            if (f.Casting != null && !f.Casting.Released)
                ReleaseSpell(f);
            if (f.Ranged != null && !f.Ranged.Released)
                ReleaseRanged(f);
            // Draw / undraw hand frames need nothing here: the sword limb carries the weapon between the back and the
            // hand, so it is shown for the whole clip and hidden when the undraw ends (Think). An attack's blow is not
            // tied to its hit frame: TickContacts.
        }

        // Whether a's weapon can touch t's body at all. ai_segment_hit_query_visit_obj (ai 0x100357b0) skips a body
        // whose flags +0x30 bit 4 equal the attacker's, unless either is the hero (ai_is_special_entry ai 0x10059ff0:
        // the entry keyed "P", 0x100845a0). Bit 4 is the person's alignment: set from the game interface's vtbl +0xec
        // = npc_info_get_alignment_by_obj_stdcall (0x531520, npc info +0x18: 1 good) when the AI body is created
        // (ai 0x100040c0) and again on SetGoodBad (npc_set_alignment_by_name 0x5f6588 -> renderer +0x27c ->
        // ai_actor_refresh_flag4_from_host ai 0x1000b6d0). So rats never cut rats and Madrigal's soldiers never cut
        // each other, while anyone's blade can still land on the hero and the hero's on anyone.
        public static bool BladeCanTouch(Fighter a, Fighter t)
        {
            if (a.IsHero || t.IsHero)
                return true;
            return a.Good != t.Good;
        }

        IEnumerable<Fighter> All()
        {
            yield return Hero;
            foreach (Fighter f in Npcs.ToArray())
                yield return f;
        }

        // The weapon touched t at LastContact: damage against the armour under the touched part.
        // was: combat_handle_weapon_contact (0x45c8cc) -> combat_apply_damage_to_obj (0x41b4e0)
        void Strike(Fighter a, Fighter t, MeleeMove m, int part)
        {
            int kind = CombatMath.KindOfPart(part);
            int level;
            float r0, r1, r2;
            ArmourOf(t, kind, out level, out r0, out r1, out r2);
            int total, afterSpeed;
            int loss = CombatMath.Hit(Play.Rand, m.Damage.Damage, a.Weapon.Condition, a.Weapon.Def.MaxCondition, a.Strength,
                t.Speed, level, r0, r1, r2, m.Damage.F1, m.Damage.F2, m.Damage.F3, out total, out afterSpeed, BypassArmour);
            HitSound(a, t);
            if (a.IsHero)
                WearWeapon(a.Weapon, Math.Abs(total) - Math.Abs(loss));
            if (t.IsHero)
                WearArmour(kind, Math.Abs(afterSpeed) - Math.Abs(loss));
            Log.Add(a.Name + " " + m.Id + " hits " + t.Name + (t == a.Target ? "" : " (not its target)") + " for " + loss + " (total " + total + ", kind " + kind + ", part " + part + ", " + (int)Distance(a, t) + " units)");
            Damage(t, loss, a, LastContact, false, LastBlow);
            WeaponEnchantHit(a, t);
            ArchetypeBonusHit(a, t, m.Id);
        }

        // Some moves' hit callbacks add 50 hp that skip the armour (flag 0x3557ba4) when the struck person's archetype
        // has a flag set: actions 562..575 (0x232..0x23f) test archetype +0x44, Bloodmaster's 595..598 (0x253..0x256)
        // +0x3c (Bvampire_Lightstealer: his armour 5000 stops every other blow, so this is how Bane and then the hero
        // wear him down, blood.s BaneFightsLightstealer). The +0x44 ones credit a kill by the hero (0x3557b1c).
        // was: combat_apply_move_hit_with_bonus_damage* (0x40b410..0x40b9c0), combat_apply_move_table_damage_then_archetype_hit*
        // (0x40bdc0..0x40bee0), npc_has_archetype_field44 (0x481564) / field3c (0x4ed1c4), combat_apply_damage_at_obj (0x45b3f8)
        public const int ArchetypeBonus = 0x32;

        public static int ArchetypeBonusField(int action)
        {
            if (action >= 0x232 && action <= 0x23f)
                return 9;   // Ints[9] = archetype +0x44
            if (action >= 0x253 && action <= 0x256)
                return 7;   // Ints[7] = archetype +0x3c
            return -1;
        }

        void ArchetypeBonusHit(Fighter a, Fighter t, int action)
        {
            int field = ArchetypeBonusField(action);
            if (field < 0 || !t.Alive() || t.Profile == null || t.Profile.Ints[field] == 0)
                return;
            Damage(t, ArchetypeBonus, null, NumberPosition(t, 200), field == 9 && a.IsHero);
        }

        void ArmourOf(Fighter t, int kind, out int level, out float r0, out float r1, out float r2)
        {
            if (t.IsHero)
            {
                Inventory inv = Play.World.Player;
                Armour a = Armour.Compute(inv);
                level = inv.Stats.ArmourPart(kind, a);
                r0 = a.Resist[kind, 0];
                r1 = a.Resist[kind, 1];
                r2 = a.Resist[kind, 2];
                return;
            }
            level = t.Profile != null ? t.Profile.ArmourLevel[kind] : 0;
            foreach (Soulbringer.Progress.StatModifier modifier in t.SpellModifiers)
                level = (short)(level + modifier.Armour(kind));
            level = Math.Max(0, level);
            r0 = t.Profile != null ? t.Profile.ArmourResist[kind, 0] : 0;
            r1 = t.Profile != null ? t.Profile.ArmourResist[kind, 1] : 0;
            r2 = t.Profile != null ? t.Profile.ArmourResist[kind, 2] : 0;
        }

        // was: inv_adjust_player_held_item_condition_by_abs_delta (0x4693fc)
        void WearWeapon(Item w, int by)
        {
            if (CombatMath.Wear(w, by))
                BreakHeroItem(w);
        }

        // Armour wear of the hero by hit kind (0x46945c): robe 2/20 of D; head / chest 18/20, or arms+hands /
        // legs+feet 9/20 each.
        void WearArmour(int kind, int d)
        {
            if (d <= 0)
                return;
            Inventory inv = Play.World.Player;
            Reduce(inv.Equip[0], 2 * d / 20);
            switch (kind)
            {
                case 0: Reduce(inv.Equip[1], 18 * d / 20); break;
                case 1: Reduce(inv.Equip[3], 18 * d / 20); break;
                case 2: Reduce(inv.Equip[6], 9 * d / 20); Reduce(inv.Equip[7], 9 * d / 20); break;
                case 3: Reduce(inv.Equip[5], 9 * d / 20); Reduce(inv.Equip[8], 9 * d / 20); break;
            }
        }

        void Reduce(Item it, int by)
        {
            if (CombatMath.Wear(it, by))
                BreakHeroItem(it);
        }

        // was: inv_item_reduce_condition_or_break (0x53918c)
        void BreakHeroItem(Item it)
        {
            Inventory inv = Play.World.Player;
            for (int i = 0; i < inv.Equip.Length; i++)
            {
                if (inv.Equip[i] == it)
                    inv.Equip[i] = null;
            }
            RemoveExact(inv.Backpack, it);   // a weapon drawn from a bag breaks there
            if (inv.Held == it)
                inv.Held = null;
            Play.Post((Play.Items != null ? Play.Items.DisplayName(it) : it.Def.Name) + " broke.");
        }

        // hp loss, reaction or death. was: combat_apply_hp_delta_to_obj (0x45e1ac)
        public void Damage(Fighter t, int loss, Fighter from)
        {
            Damage(t, loss, from, NumberPosition(t, 200)); // combat_apply_damage_at_obj (0x45b3f8)
        }

        public Soulbringer.Maths.Vec3 NumberPosition(Fighter t, int height)
        {
            int x = (int)t.Mover.X, y = (int)t.Mover.Y;
            float z = Play.Ground != null ? Play.Ground.GroundHeight(x, y) : t.Mover.Z;
            return new Soulbringer.Maths.Vec3(x, y, z + height);
        }

        public void ShowNumber(Fighter target, int delta, Soulbringer.Maths.Vec3 position, bool healing)
        {
            // Damage wrappers test GameObj flags & 2; healing (0x4585a8) does not.
            Numbers.Spawn(position, delta, Play.Camera.Eye, Play.Camera.Target, NumberRangeCells,
                !healing && target.SuppressDamageNumbers);
        }

        public void Damage(Fighter t, int loss, Fighter from, Soulbringer.Maths.Vec3 position, bool creditExperience = false, Blow blow = null)
        {
            if (t.Alive())
                ShowNumber(t, -loss, position, false);
            // a flag-2 (MakeInvisible) hero takes nothing (combat_apply_hp_delta_to_obj 0x45e1ac)
            if (!t.Alive() || (t.IsHero && (Play.Invulnerable || t.SuppressDamageNumbers)) || (t.Profile != null && t.Profile.Ints[0] == 3))
                return;
            t.Damaged = true;
            // renderer +0xa4 (ai 0x10006e50) calls controller slot +0x34; the kraken's (ai 0x1002dce0) counts the hit,
            // which shortens its cast cooldown and unlocks its spit (KrakenController.Hits).
            if (t.Kraken != null)
                t.Kraken.Hits++;
            if (from != null && from != t)
                t.LastHitBy = from;
            // the same call adds the sight record "P" (ai 0x1005a6f0): a struck person knows where the hero is
            if (!t.IsHero)
                Soulbringer.Scripting.ScriptWorld.ActorOf(t).SightGiven = SightMemory;
            // A struck armed person fights back (rebuild rule, combat-melee.md B2), but not one on a scripted walk
            // (MoveC / MoveCDir / MoveC_1tel / Engage): the original's hit call
            // (ai 0x10006e50) only calls slot +0x34 of the controller at actor +0x130, and for the go-to task (vtable
            // ai 0x1007d9fc, directly or through the wrapper 0x1007cac4 -> 0x1000cfe0) that slot is the no-op
            // ai 0x1000d220, so the walk goes on. Skorn fleeing dhex2's pentagram (AmbushAtPentagram: MoveC SKORN
            // pSKORN3 run) stood and fought instead once his macro had put acrimon in his hand.
            if (!t.IsHero && from != null && from.IsHero && t.Macro != null && t.Weapon != null && !OnScriptedWalk(t) &&
                !OnScriptedCapture(t))
            {
                t.Hostile = true;   // a struck armed person fights back
                if (t.Ai == FighterAi.None || t.Ai == FighterAi.Wander)
                    Become(t, FighterAi.Attack);
            }
            t.Hp = Math.Max(0, t.Hp - loss);
            if (t.Hp == 0 && Play.Script != null && Play.Script.SkornOutlives(t))
                t.Hp = 1;   // OB-031
            SpillBlood(t, loss, position, blow);
            if (t.IsHero)
                Play.World.Hp = t.Hp;
            if (t.Hp == 0)
            {
                if (!t.IsHero && (creditExperience || (from != null && from.IsHero)))
                {
                    // 0x45e1ac -> 0x4660e4: credit only the killing damage, once.
                    if (t.Good) Play.LoseExperience(t.ExperienceValue);
                    else Play.AwardExperience(t.ExperienceValue);
                }
                Die(t);
                if (Play.Script != null)
                    Play.Script.PersonDied(t);
                return;
            }
            if (loss <= 0)
                return;
            PainCry(t, loss);
            // The original's hit call (renderer vtbl+0xa4 = ai 0x10006e50) only pokes the controller at actor+0x130
            // (slot +0x34: a no-op, or a flag on some move tasks) and logs a timed "P" record; it plays no clip and
            // does not stop the hero. So traps, spell barrages and blows never lock the hero's movement or actions.
            if (t.IsHero)
                return;
            // Rebuild: an NPC already in its reaction is not restarted by further hits (repeated trap/spell ticks
            // would otherwise hold it in the clip forever).
            if (t.Reacting && t.Current == null)
                return;
            if (OnScriptedWalk(t))
                return;   // so does the go-to task (slot +0x34 no-op ai 0x1000d220): a hit does not hold up a scripted walk
            if (OnScriptedCapture(t))
                return;   // the capture controller ignores the hit (slot +0x34 no-op): Laen, Candice in gthor keep their pose
            if (!t.Anim.Library.IsHumanoid)
                return; // SPIDER, KRAKEN and TENTACLE have no hit clip; a humanoid dodge would put their parts on unrelated points.
            if (t.Current != null && !t.CurrentHit)
            {
                t.Flinch = 0.25f;   // an attacker keeps swinging (rebuild: no reaction clip mid attack)
                return;
            }
            // Rebuild: the original's reaction clip is chosen inside ai.dll (vtbl+0xa4, not traced); the male sets
            // have no hit clips, so a dodge-back plays (drawn) or a step back (unarmed).
            t.Drawing = t.Undrawing = false;   // queued moves wait until the reaction ends
            if (t.Drawn)
                t.WeaponVisible = true;
            t.Reacting = true;
            t.Current = null;
            t.Ranged = null;
            t.Casting = null;
            t.Anim.ActionRate = 0;
            FinishStep(t);
            ClipRef clip = t.Drawn ? Motion.Resolve(t.Set, "DMD1", false) : Motion.Resolve("norm", "steplb", false);
            t.Anim.PlayAction(clip, -1, false);
            t.Anim.ActionYaw = true;
            // its root step moves the body too (a reaction cuts the attacker's own step short where it stood)
            t.Anim.RootMotionClip = clip;
            t.Anim.RootFixedHeading = true;
            t.Anim.RootHeading = t.Mover.Heading;
        }

        // Rebuild simplification: unrestricted fall1..8 until renderer death results and death types are modelled.
        // was: obj_on_death_drop_items_and_play_anim (0x455f4c)
        void Die(Fighter t)
        {
            t.Dead = true;
            DeathCry(t);
            if (t.IsHero) Soulbringer.Play.PlayEvents.Emit("death", Play.Level != null ? Play.Level.Directory : null);
            else Soulbringer.Play.PlayEvents.Emit("kill", t.Name, Play.Level != null ? Play.Level.Directory : null);
            t.Ranged = null;
            t.Casting = null;
            t.Queue.Clear();
            t.Current = null;
            t.Drawing = t.Undrawing = false;
            t.WeaponVisible = false;
            int n = (int)((long)Play.Rand.Next() * 8 / 32768);
            t.Anim.ActionRate = 0;
            t.Anim.PlayFall(t.Anim.Library.Resolve("norm", "fall" + (n + 1), false));
            t.Fall = n + 1;
            Log.Add(t.Name + " dies (fall" + (n + 1) + ")");
            if (t.IsHero)
            {
                Play.Post("You have died.");
                return;
            }
            Log.Add(t.Name + " drops " + (t.Weapon != null ? t.Weapon.Def.Name + " " : "") + Names(t.Carried));
            if (t.Weapon != null)
                DropAt(t.Weapon, t.Mover.X, t.Mover.Y);
            foreach (Item it in t.Carried)
            {
                if (it != t.Weapon)   // a weapon taken from the backpack (TakeMacroWeapon) is still listed there
                    DropAt(it, t.Mover.X, t.Mover.Y);
            }
            if (t.Stowed != null)
                DropAt(t.Stowed, t.Mover.X, t.Mover.Y);
            t.Carried.Clear();
            t.Weapon = null;
            t.Stowed = null;
        }

        static string Names(List<Item> items)
        {
            string s = "";
            foreach (Item it in items)
                s += it.Def.Name + "x" + it.Quantity + " ";
            return s;
        }

        // An item to the ground with the original's small jitter (ItemActions.DropAtHero at a position).
        public void DropAt(Item it, float x, float y)
        {
            float dx = 0, dy = 0;
            float w = it.Def.Weight * it.Quantity;
            if (w < 25.0f)
            {
                int k = (int)(25.0f - w);
                float half = (25.0f - w) * 0.5f;
                dx = (int)((long)Play.Rand.Next() * k / 32768) - half;
                dy = (int)((long)Play.Rand.Next() * k / 32768) - half;
            }
            it.X = (int)(x + dx);
            it.Y = (int)(y + dy);
            it.Height = Play.Ground != null ? (int)Play.Ground.GroundHeight(it.X, it.Y) : 0;
            it.Level = Play.Level != null ? Play.Level.Directory : "";
            it.Flags |= Item.FlagInContainer;
            Play.World.MapItems.Add(it);
            Play.RebuildItems();
        }

        // ---- sounds (wavs.dat indices) ----

        // obj_get_held_item_class (0x5a6124): obj.dat flags 0x4000..0x80000 -> 0..5
        public static int HeldClass(Item w)
        {
            if (w == null)
                return -1;
            uint f = w.Def.Flags;
            for (int i = 0; i < 6; i++)
            {
                if ((f & (0x4000u << i)) != 0)
                    return i;
            }
            return -1;
        }

        // was: snd_play_random_weapon_sound_at_obj (0x5a5ef4)
        void SwingSound(Fighter f)
        {
            int cls = HeldClass(f.Weapon);
            if (cls < 0)
                return;
            if (cls <= 2)
                Sound(f, 0x28f + (int)((long)Play.Rand.Next() * 4 / 32768));
            else
                Sound(f, 0x293 + (int)((long)Play.Rand.Next() * 5 / 32768));
        }

        static readonly int[] HitVariants = { 8, 5, 7, 7, 5, 6, 3, 7, 3, 5, 6, 4, 5, 5, 4 };
        static readonly int[] HitFirst = {
            0x215, 0x21d, 0x222, 0x229, 0x230, 0x235, 0x23b, 0x23e, 0x245, 0x248, 0x24d, 0x253, 0x257, 0x25c, 0x261,
        };

        // was: snd_play_random_sound_by_held_item_and_target_kind (0x464a18)
        void HitSound(Fighter a, Fighter t)
        {
            int cls = HeldClass(a.Weapon);
            if (cls < 0)
                return;
            int slot = (cls % 3) * 5 + t.MaterialKind;
            Sound(t, HitFirst[slot] + (int)((long)Play.Rand.Next() * HitVariants[slot] / 32768));
        }

        void Sound(Fighter f, int index)
        {
            SoundRequest r = new SoundRequest();
            r.Index = index;
            r.X = (int)f.Mover.X;
            r.Y = (int)f.Mover.Y;
            Play.Sounds.Add(r);
        }

        // ---- NPC brain ----

        // The fighting half of the attack controllers (rebuild reading of AttackDemo2 & co.): stand at the post; on
        // sight of the hero approach, draw, and play the macro's moves one by one in range. Giving up:
        // - a leashed person (RestrictedWander*: Fighter.Leashed, the attack half's DontGoFar(post, 350, 3920 / 3930)
        //   traced at game 0x5cafa0 / 0x5cac20, the filter's tick ai 0x1002b550) turns back once it is itself
        //   farther than its threshold from the post, walks home without fighting until within 350, and the
        //   threshold becomes far + rand(0..1100); then it fights again if the hero is still in sight, else it goes
        //   back to its routine (the wander half);
        // - any person whose foe is dead goes back to its post (rebuild);
        // - any person that has not seen its foe for SightMemory seconds stops where it is: the attack controllers
        //   look their target up through the sight test every tick and do nothing without it (ai 0x10070010, e.g.
        //   ai_action55_update_build_approach_step_lists ai 0x10029940). A RestrictedWander* person or one under
        //   SwitchOnSightOfPlayer is back on its routine then, and a new sighting starts the fight again.
        MoveInput Brain(Fighter f, float dt)
        {
            MoveInput input = new MoveInput();
            if (f.Cooldown > 0)
                f.Cooldown -= dt;
            Fighter foe = Enemy(f);
            float hx = foe != null ? foe.Mover.X : Play.Hero.X, hy = foe != null ? foe.Mover.Y : Play.Hero.Y;
            float dx = hx - f.Mover.X, dy = hy - f.Mover.Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (f.FoeSeenSeconds > 0)
                f.FoeSeenSeconds -= dt;
            bool seen = (f.Hostile || f.Ai == FighterAi.Attack) && Sees(f, foe);
            switch (f.Ai)
            {
                case FighterAi.Wander:
                    if (f.Hostile && seen)
                        Become(f, FighterAi.Attack);
                    break;
                case FighterAi.Attack:
                    if (foe == null || (f.Leashed && LeashDistance(f) > f.LeashThreshold))
                    {
                        Become(f, FighterAi.Return);
                        break;
                    }
                    if (!seen)
                    {
                        f.Queue.Clear();
                        if (!f.Busy())
                            Become(f, FighterAi.Wander);
                        break;
                    }
                    f.Target = foe;
                    if (NpcSpell(f, d))
                        break;
                    if (!f.Drawn && !f.Busy() && f.Queue.Count == 0)
                        TakeMacroWeapon(f);
                    if (RangedActions.First(f.Weapon) >= 0)
                    {
                        if (d > Standoff(f) + CombatHysteresis && !f.Busy())
                            input = Navigate(f, hx, hy, d > 1800, dt);
                        else if (!f.Busy() && f.Cooldown <= 0)
                        {
                            int rangedId = NpcAmmo(f);
                            if (rangedId >= 0 && StartRanged(f, rangedId, foe, 0, 0))
                                f.Cooldown = NpcCooldown;
                        }
                        break;
                    }
                    if (f.Weapon != null && !f.Drawn && d < DrawRange && !f.Busy() && f.Queue.Count == 0)
                    {
                        StartDraw(f);
                        break;
                    }
                    float s = Standoff(f);
                    if (f.Static)
                    {
                        // Never steps (ai 0x10029940: approach states need +0x10 == 0) and swings only at a target in
                        // reach. The original tests twice the x distance squared there (its x getter is called for
                        // both axes); kept as it is.
                        if (d > s + CombatHysteresis || 2 * dx * dx > StaticReachSquared)
                            break;
                    }
                    else if (OutOfPlace(f, d, s))
                    {
                        // ai_check_attack_approach_clear: head for the point `s` short of the target
                        if (!f.Busy())
                            input = Navigate(f, hx, hy, d > 600.0f, dt);
                        break;   // attacks start from within the band; the moves' steps close the rest
                    }
                    else if (d < CloseGap && !f.Busy())
                        StepBack(f, dx, dy, dt);   // rebuild: pressed together after a cut-short step, give ground
                    if (Log.Count < 100000 && SpacingLog)
                        Log.Add("spacing " + f.Name + " d=" + (int)d + " standoff=" + (int)s + (f.Busy() ? " busy" : "") + (Hero.Busy() ? " hero-busy" : ""));
                    if (f.Drawn && !f.Busy() && f.Queue.Count == 0 && f.Cooldown <= 0 && f.Macro != null && f.Macro.Moves.Count > 0)
                    {
                        if (f.MacroIndex >= f.Macro.Moves.Count)
                            f.MacroIndex = f.Macro.LoopFrom;
                        f.Queue.Add(f.Macro.Moves[f.MacroIndex++]);
                        f.Cooldown = NpcCooldown;
                    }
                    break;
                case FighterAi.Return:
                    if (f.Leashed)
                    {
                        // DontGoFar's walk home: the attack is suspended until the person is back inside `near`
                        float lx = f.LeashX - f.Mover.X, ly = f.LeashY - f.Mover.Y;
                        if (LeashDistance(f) < f.LeashNear)
                        {
                            f.LeashThreshold = f.LeashFar + LeashRandom(1100.0f);
                            Become(f, f.Hostile && seen ? FighterAi.Attack : FighterAi.Wander);
                        }
                        else
                            input = Navigate(f, f.LeashX, f.LeashY, false, dt);
                        break;
                    }
                    float rx = f.HomeX - f.Mover.X, ry = f.HomeY - f.Mover.Y;
                    float rd = (float)Math.Sqrt(rx * rx + ry * ry);
                    if (f.Hostile && seen)
                        Become(f, FighterAi.Attack);
                    else if (rd < 40.0f)
                    {
                        f.Mover.Heading = f.HomeHeading;
                        Become(f, FighterAi.Wander);
                    }
                    else
                        input = Navigate(f, f.HomeX, f.HomeY, false, dt);
                    break;
            }
            return input;
        }

        // The attack controller's macro row takes its weapon from the backpack. AttackDemo2 & co. (ai 0x10004f50) build
        // the cinfo macro's rows through host +0x184 (game 0x533f30): a weapon move (spell def kind bit 1) names its
        // own item (group/record) with need_item set. The sequence player (ai 0x1004ecf0) skips a row whose item the
        // person does not carry (host +0x118, game 0x532170) and, starting one, puts that item in hand (host +0x114,
        // game 0x532150 -> obj_set_effect_from_inventory_ref 0x53534c: the first match in the backpack, then in its
        // bags). So a person without a held item in cinfo (+0x64 "#") still fights with the weapon it carries:
        // Lilith's M_MESS4 rows 572/573 take her mess4 (cinfo first item, and SETUP's AwardOb "stolen-sword"); the
        // same for Gargos2, Skorn, Chant, Renya, Bart, Will, the assassins, Circe, the Thar swordsman.
        // DrawSword (game 0x544214) only re-applies a held item already set, so it gives her none.
        // The item stays in the backpack (the original's +0x174 points into it): Carried keeps it, Weapon is it.
        // Rebuild: done when the person is about to draw for its next row, not at each row start.
        // was: ai_script_player_step_start_next_entry (ai 0x1004ecf0) -> host +0x114 obj_set_effect_from_inventory_ref (0x53534c)
        void TakeMacroWeapon(Fighter f)
        {
            if (f.IsHero || f.Macro == null || f.Macro.Moves.Count == 0)
                return;
            int row = f.MacroIndex >= f.Macro.Moves.Count ? f.Macro.LoopFrom : f.MacroIndex;
            if (row < 0 || row >= f.Macro.Moves.Count)
                return;
            MeleeMove m = Moves.Find(f.Macro.Moves[row]);
            if (m == null || m.Def.Item == null)
                return;
            if (f.Weapon != null && string.Equals(f.Weapon.Def.Name, m.Def.Item, StringComparison.OrdinalIgnoreCase))
                return;
            Item it;
            if (f.Stowed != null && string.Equals(f.Stowed.Def.Name, m.Def.Item, StringComparison.OrdinalIgnoreCase))
            {
                it = f.Stowed;   // put away for the bow (NpcShoot)
                f.Stowed = null;
            }
            else
                it = RangedActions.Find(f.Carried, m.Def.Item);
            if (it == null)
                return;
            f.Weapon = it;
            f.Anim.Player.StaffWeapon = Moves.StaffLayout(it.Def);
            Log.Add(f.Name + " takes " + it.Def.Name + " in hand for its macro");
        }

        // Whom an attacking person fights. The hero, for every attack controller; a MeleeAttack* person (FightsPeople)
        // instead takes the nearest living person of the other side in sight when closer: a bad one the good persons
        // and the hero, a good one the bad persons only (never the hero). The scripts rely on it: rockpass
        // HR_Brig_04_Nasty waits `WHILE !ISDEAD-HR_FARMER_5` after `MeleeAttack HR_BRIG_04`, mires2 / efens / market1
        // give MeleeAttack to good persons (LAEN, LORDBANE, WILL) beside bad ones. Rebuild: the ai.dll attack
        // object's own choice (ai 0x100062e0 builds it; the target lookup ai 0x1002dcf0 is not fully traced).
        //
        // The MeleeAttack* foe is locked: the first one chosen stays the target, and once it is dead the person
        // stands idle (no new target, the hero included) until it is struck (it then fights its striker) or a new
        // controller is given. In the original the MeleeAttack object (ai 0x100062e0) is built with goal name
        // "nobody" (ai 0x1008119c) where AttackDemo2's (ai 0x10004f50) names "P"; the scripts that use it re-issue
        // the controller for the next fight and follow with AttackDemo2 when the person must turn on the hero:
        // nforest DeathOfAndrus (NF_HEX_SEEKER waits through xs0001 / Hx242b / xs0003 after ANDRUS dies, then
        // AttackDemo2), rockpass HR_Brig_04_Nasty (AttackDemo2 HR_BRIG_04 after HR_FARMER_5 dies), mires2 (MeleeAttack
        // LAEN again for each MIRE_EVIL_0n).
        public Fighter Enemy(Fighter f)
        {
            if (f.FightsPeople)
            {
                if (f.MeleeFoe != null && f.MeleeFoe.Alive())
                    return f.MeleeFoe;
                if (f.MeleeFoe != null)
                {
                    f.MeleeFoe = null;
                    f.MeleeFoeDown = true;
                    f.LastHitBy = null;
                    f.Queue.Clear();   // the moves queued against the dead foe are dropped
                }
                if (f.MeleeFoeDown)
                {
                    Fighter by = f.LastHitBy;
                    // a striker of its own side is never a foe (the target tracker ai 0x1004eee0 rejects a candidate
                    // whose alignment bit +0x30 & 4 equals the agent's); the hero always qualifies
                    if (by == null || !by.Alive() || by == f || (!by.IsHero && by.Good == f.Good))
                        return null;
                    f.MeleeFoeDown = false;
                    f.MeleeFoe = by;
                    return by;
                }
                Fighter pick = NearestEnemy(f);
                if (Sees(f, pick))
                    f.MeleeFoe = pick;   // locked once in sight
                return pick;
            }
            return Hero.Alive() ? Hero : null;
        }

        Fighter NearestEnemy(Fighter f)
        {
            Fighter best = f.Good ? null : (Hero.Alive() ? Hero : null);
            float bd = best != null ? Math.Min(Distance(f, best), PickRange) : PickRange;
            foreach (Fighter o in Npcs)
            {
                if (o == f || !o.Alive() || o.Good == f.Good || (o.Profile != null && o.Profile.Ints[0] == 3))
                    continue;
                float od = Distance(f, o);
                if (od < bd)
                {
                    bd = od;
                    best = o;
                }
            }
            return best;
        }

        public static float LeashDistance(Fighter f)
        {
            float x = f.Mover.X - f.LeashX, y = f.Mover.Y - f.LeashY;
            return (float)Math.Sqrt(x * x + y * y);
        }

        // rand(0..scale) from the session's generator (misc_rand_range, as the DontGoFar filter's)
        float LeashRandom(float scale)
        {
            return Play.Rand != null ? Play.Rand.Next() * scale / 32768.0f : 0;
        }

        // The person walks for a script controller (MoveC, MoveCDir, MoveC_1tel, Engage): the go-to task owns it.
        static bool OnScriptedWalk(Fighter f)
        {
            if (f.Actor == null)
                return false;
            // Engage / EngageAndFace walk with an empty controller slot here (ScriptWorld.EngageStart)
            return f.Actor.WalkOwnsMover() || (f.Actor.Task == Soulbringer.Scripting.ScriptTask.Move && f.Actor.Control == null);
        }

        // The person plays a scripted capture clip (Capture / TCapture / TDCapture). Its controller slot +0x34 is the
        // no-op ai 0x1000d220: the capture record (vtable ai 0x1007d724, Capture through renderer +0x14c = ai
        // 0x10007780) directly, and TDCapture's list (ai 0x10009360, vtable ai 0x1007f57c) through
        // ai_com_obj_each_child_call_slot34 (ai 0x1000d550) on its go-to (0x1007d9fc) and capture record children.
        // So a hit does not end the pose.
        static bool OnScriptedCapture(Fighter f)
        {
            return f.Actor != null && f.Actor.Task == Soulbringer.Scripting.ScriptTask.Capture;
        }

        void Become(Fighter f, FighterAi ai)
        {
            if (ai == FighterAi.Attack && f.SeenFlag != null)
            {
                Play.World.Flags.Set(f.SeenFlag, 1);
                f.SeenFlag = null;
            }
            if (ai != FighterAi.Attack && f.Drawn && !f.Busy())
            {
                f.Queue.Clear();
                StartUndraw(f);
            }
            f.Ai = ai;
        }

        // Mover input toward world direction (dx, dy) (camera yaw 0: Right = +x, Forward = -y).
        static MoveInput Toward(float dx, float dy, bool run)
        {
            MoveInput m = new MoveInput();
            float l = (float)Math.Sqrt(dx * dx + dy * dy);
            if (l <= 0)
                return m;
            m.Right = dx / l;
            m.Forward = -dy / l;
            m.Run = run;
            return m;
        }

        // ---- drawing ----

        // game:0x4f9de4 -> 0x691ff0/0x692010 -> 0x41c91c: sword1 points
        // 29 (direction), 30 (model origin), 31 (twist), after animation wrappers.
        public static bool WeaponFrame(Fighter f, out HeldItemFrame frame)
        {
            frame = new HeldItemFrame();
            if (!f.WeaponVisible || f.Weapon == null)
                return false;
            return HeldItemFrame.Build(f.Anim.World[29], f.Anim.World[30], f.Anim.World[31],
                f.Weapon.Def.Group, f.Weapon.Def.Kind56, f.Weapon.Charges, out frame);
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Audio;
using Soulbringer.Formats.Level;
using Soulbringer.Play;

namespace Soulbringer.DevTools
{
    // The rebuild's testing commands (docs/mechanics/console.md). Each is registered with usage, help and the
    // original command it ports ("" when it is new); handlers act on the PlaySession, the level audio and the
    // host's DevOptions. Original names are kept as aliases where they mean the same thing.
    public class GameCommands
    {
        public const int RichGold = 100000;   // was: bigcheat sets PLAYER->gold = 100000

        public PlaySession Play;
        // The current level's audio, asked for on every command: the host replaces the LevelAudio on each level
        // switch, so holding the first one would keep driving the old level's music. Null result: no sound.
        public Func<LevelAudio> AudioSource;
        public LevelAudio Audio { get { return AudioSource != null ? AudioSource() : null; } }
        public DevOptions Options;
        // The options-screen settings (NF-030 retro look) and the host's hook to apply and save them; set by the host.
        public Soulbringer.Ui.GameSettings Settings;
        public Action SettingsChanged;

        public static GameCommands Register(DevConsole console, PlaySession play, Func<LevelAudio> audio, DevOptions options)
        {
            GameCommands g = new GameCommands();
            g.Play = play;
            g.AudioSource = audio;
            g.Options = options;
            CommandRegistry r = console.Registry;
            r.Add("help", "help [command]", "list the commands, or show one command's usage", "help", 0, 1, g.Help).Completer = g.CompleteCommand;
            r.Add("invulnerable", "invulnerable [on|off]", "toggle: the hero takes no damage", "cheat", 0, 1, g.Invulnerable).Completer = CompleteOnOff;
            r.Add("togglegod", "togglegod [on|off]", "alias of invulnerable: the hero takes no damage", "cheat", 0, 1, g.Invulnerable).Completer = CompleteOnOff;
            r.Add("iamrich", "iamrich [amount]", "give the hero gold (default 100000)", "bigcheat (gold part)", 0, 1, g.IAmRich);
            ConsoleCommand tp = r.Add("teleport", "teleport <point | x y [heading°]>",
                "move the hero to a tele.dat/spos.dat point (another level's too: FS_EAST_ARCH loads faith), or to world units x y (optionally facing a heading in degrees, 0 = +y)", "tel, gotoxy", 1, 3, g.Teleport);
            r.Add("gotomap", "gotomap <level | code>", "load another level (directory or maps.dat code, e.g. faith or FS) at its start point", "gotomap", 1, 1, g.GotoMap);
            tp.Completer = g.CompletePoint;
            r.Add("points", "points", "list this level's named points (teleport targets)", "listtele", 0, 0, g.Points);
            r.Add("gotosq", "gotosq <cx> <cy>", "move the hero to the centre of map cell (cx, cy)", "gotosq", 2, 2, g.GotoSquare);
            r.Add("pos", "pos", "print the hero's position, heading and cell", "whereami / where", 0, 0, g.Pos);
            r.Add("speed", "speed [x]", "hero walk/run speed multiplier (1 = original)", "", 0, 1, g.Speed);
            r.Add("alwaysrun", "alwaysrun [on|off]", "toggle always-run (Shift then walks)", "", 0, 1, g.AlwaysRun).Completer = CompleteOnOff;
            r.Add("cartpush", "cartpush [on|off]", "debug: allow the hero to push mine carts (default off)", "", 0, 1, g.CartPush).Completer = CompleteOnOff;
            r.Add("noclip", "noclip [on|off]", "toggle walking through objects and walls", "togglecollision (per object)", 0, 1, g.NoClip).Completer = CompleteOnOff;
            r.Add("freecam", "freecam [on|off]", "toggle the free debug camera (same as F1)", "freecam / normalcam", 0, 1, g.FreeCam).Completer = CompleteOnOff;
            r.Add("normalcam", "normalcam", "back to the follow camera", "normalcam", 0, 0, g.NormalCam);
            r.Add("timescale", "timescale [x]", "simulation speed multiplier (1 = normal, 0.25 = slow motion)", "", 0, 1, g.TimeScale);
            r.Add("fps", "fps [on|off]", "toggle the frame rate display and print it", "fps", 0, 1, g.Fps).Completer = CompleteOnOff;
            r.Add("togglefps", "togglefps [on|off]", "alias of fps: toggle the frame rate overlay", "fps", 0, 1, g.Fps).Completer = CompleteOnOff;
            r.Add("togglefog", "togglefog [on|off]", "distance fade to black on/off", "", 0, 1, g.ToggleFog).Completer = CompleteOnOff;
            r.Add("togglesnow", "togglesnow [on|off]", "snowfall on/off", "snow (start/stop snow)", 0, 1, g.ToggleSnow).Completer = CompleteOnOff;
            r.Add("lightning", "lightning", "the thunderstorm's lightning strike near the camera at the next weather update (where weather runs)", "", 0, 0, g.Lightning);
            r.Add("togglelights", "togglelights [on|off]", "point lights (fires, torches) on/off", "", 0, 1, g.ToggleLights).Completer = CompleteOnOff;
            r.Add("togglehud", "togglehud [on|off]", "show/hide the in-game HUD frame (Classic: the 3D view fills the window)", "", 0, 1, g.ToggleHud).Completer = CompleteOnOff;
            r.Add("retro", "retro [on|off|pixels|16bit|<height>]", "NF-030 retro look: the 3D view at an original-era height (480/600/1024 lines) point-scaled, optionally 16-bit dithered (F4 toggles)", "mode3/mode4/mode5 (resolution)", 0, 1, g.Retro).Completer = CompleteRetro;
            r.Add("lights", "lights", "list the point lights of this level", "", 0, 0, g.ListLights);
            r.Add("addbigfire", "addbigfire <x> <y>", "a flickering fire light on the ground at (x, y)", "AddBigFire (script)", 2, 2, g.AddBigFire);
            r.Add("fxtorch", "fxtorch <x> <y> <z>", "a flickering torch light at (x, y, z)", "FX_Torch (script)", 3, 3, g.FxTorch);
            r.Add("showcoll", "showcoll [on|off]", "draw the collision shapes around the hero (red: terrain cells, yellow/cyan: objects)", "", 0, 1, g.ShowColl).Completer = CompleteOnOff;
            r.Add("level", "level", "print the current level's directory, map, size and start point", "whatlevel / whatmap", 0, 0, g.Level);
            r.Add("sound", "sound [0-10]", "effects volume", "", 0, 1, g.Sound);
            r.Add("music", "music [0-10 | file.wav]", "music volume, or play a music file", "music", 0, 1, g.Music);
            r.Add("stopmusic", "stopmusic", "fade the music out", "stopmusic", 0, 0, g.StopMusic);
            r.Add("clear", "clear", "clear the console", "cls", 0, 0, g.ClearConsole);
            r.Add("equip", "equip <template> [...]", "put new items of these obj.dat templates on the hero's body slots", "", 1, 16, g.Equip);
            r.Add("identify", "identify", "identify every carried and equipped item (\"Backpack objects identified\")", "identify", 0, 0, g.Identify);
            r.Add("hexstone", "hexstone <stone> [activate]", "open the travel map as if the hero touched that hex stone (script DoHexStone); with 'activate', ActivateHexStone every stone first", "", 1, 2, g.HexStone);
            r.Add("give", "give <template> [count]", "put new items of an obj.dat template in the hero's backpack", "", 1, 2, g.Give);
            r.Add("use", "use <template>", "give one item of an obj.dat template and use it at once (eat / drink: ale, mshrm_trippy, mshrm_sick...)", "", 1, 1, g.Use);
            r.Add("door", "door <name> open|closed|locked", "set every door of that name (all levels) to a state, like IDoorOpen/IDoorClosed/IDoorLocked", "", 2, 2, g.Door);
            r.Add("spawn", "spawn <template> [count]", "drop a new item of an obj.dat template at the hero's feet", "", 1, 2, g.Spawn);
            r.Add("fight", "fight [archetype] [distance] [angle°]", "place a hostile cinfo.dat person in front of the hero (default Mbrigand_Wuss, 400; angle: off the heading)", "", 0, 3, g.Fight);
            r.Add("place", "place [archetype] [distance] [angle°]", "place a peaceful cinfo.dat person in front of the hero (like fight, not hostile)", "", 0, 3, g.Place);
            r.Add("kill", "kill <person>|target", "kill a placed person at once (its hp to 0: falls, drops its loot; ISDEAD- turns true)", "", 1, 1, g.Kill);
            r.Add("persons", "persons", "list the placed persons of this level (name, archetype, hp, AI)", "", 0, 0, g.Persons);
            r.Add("spacing", "spacing on|off", "log every attacking person's distance to the hero each tick (combat log)", "", 1, 1, g.Spacing);
            r.Add("target", "target nearest|next|prev|clear|<name>", "select the hero's combat target (the arrow keys)", "", 1, 1, g.Target);
            r.Add("wield", "wield <template>", "put a new weapon of an obj.dat template in the hero's hand (slot 9)", "", 1, 1, g.Wield);
            r.Add("draw", "draw", "draw or sheathe the hero's weapon", "", 0, 0, g.Draw);
            r.Add("attack", "attack <move id> [...]", "queue weapon moves (actions.dat ids 512..693) for the hero", "", 1, 16, g.Attack);
            r.Add("combo", "combo <action id> [...]", "run a list of actions.dat ids (a combo slot: weapon moves, spells, items) for the hero", "", 1, 15, g.Combo);
            r.Add("script", "script <command line>", "run one level-script command now (e.g. script Stock HAMM_SHOP apple 3)", "", 1, 64, g.Script);
            r.Add("exit", "exit", "close the console", "exit", 0, 0, g.Exit);
            r.Add("quit", "quit", "quit the game", "quit / quitgame", 0, 0, g.Quit);
            Alias(r, "cheat", "invulnerable");
            Alias(r, "tel", "teleport");
            Alias(r, "whereami", "pos");
            Alias(r, "cls", "clear");
            return g;
        }

        static void Alias(CommandRegistry r, string alias, string target)
        {
            ConsoleCommand t = r.Find(target);
            ConsoleCommand a = r.Add(alias, t.Usage.Replace(target, alias), "original name of --" + target, alias,
                t.MinArgs, t.MaxArgs, t.Handler);
            a.Completer = t.Completer;
        }

        static float ParseFloat(string s)
        {
            return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string F(float v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // "on"/"off"/"1"/"0" -> value; no argument -> !current.
        static bool Switch(string[] args, bool current)
        {
            if (args.Length < 2)
                return !current;
            string a = args[1].ToLowerInvariant();
            if (a == "on" || a == "1" || a == "true")
                return true;
            if (a == "off" || a == "0" || a == "false")
                return false;
            throw new FormatException();
        }

        static string OnOff(bool v)
        {
            return v ? "on" : "off";
        }

        static string[] CompleteOnOff(int index)
        {
            return index == 1 ? new string[] { "on", "off" } : null;
        }

        string[] CompleteCommand(int index)
        {
            return null;
        }

        // Names of the level's points (tele.dat, spos.dat, hexstone.dat), in file order.
        public string[] PointNames()
        {
            List<string> names = new List<string>();
            foreach (PointRecord p in Play.Level.Points)
            {
                if (!string.IsNullOrEmpty(p.Name) && names.IndexOf(p.Name) < 0)
                    names.Add(p.Name);
            }
            return names.ToArray();
        }

        string[] CompletePoint(int index)
        {
            return index == 1 ? PointNames() : null;
        }

        // was: the original "help" printed a fixed 21-line list (console_exec_game_command_ext 0x4c8ab0)
        void Help(DevConsole c, string[] args)
        {
            if (args.Length > 1)
            {
                ConsoleCommand cmd = c.Registry.Find(args[1]);
                if (cmd == null)
                {
                    c.Print("No command '" + args[1] + "'.");
                    return;
                }
                c.Print("--" + cmd.Usage);
                c.Print("  " + cmd.Help + (cmd.Original.Length > 0 ? "   [original: " + cmd.Original + "]" : ""));
                return;
            }
            c.Print("Commands (type with or without --; Tab completes, Up/Down history, PgUp/PgDn scroll, Esc or § closes):");
            foreach (ConsoleCommand cmd in c.Registry.Commands())
            {
                string u = "--" + cmd.Usage;
                c.Print((u.Length < 34 ? u.PadRight(34) : u + "  ") + cmd.Help);
            }
        }

        // was: "cheat" toggles 0x355632c; combat_apply_hp_delta_to_obj (0x45e1ac) then refills the player's hp
        // instead of killing it. There is no combat yet: the flag is kept for when there is.
        void Invulnerable(DevConsole c, string[] args)
        {
            Play.Invulnerable = Switch(args, Play.Invulnerable);
            c.Print("Invulnerable " + OnOff(Play.Invulnerable) + " (no combat/damage in the rebuild yet).");
        }

        // was: "bigcheat" sets gold = 100000 (plus stats and the cheat flag)
        void Script(DevConsole c, string[] args)
        {
            if (Play.Script == null)
            {
                c.Print("no script engine");
                return;
            }
            Play.Script.Engine.ExecuteNow(string.Join(" ", args, 1, args.Length - 1));
        }

        // Dev: an opponent for melee tests (docs/mechanics/combat-melee.md B6).
        void Place(DevConsole c, string[] args)
        {
            int before = Play.Combat != null ? Play.Combat.Npcs.Count : 0;
            Fight(c, args);
            if (Play.Combat != null && Play.Combat.Npcs.Count > before)
                Play.Combat.Npcs[Play.Combat.Npcs.Count - 1].Hostile = false;
        }

        void Kill(DevConsole c, string[] args)
        {
            if (Play.Combat == null)
                return;
            Soulbringer.Combat.Fighter f = string.Equals(args[1], "target", StringComparison.OrdinalIgnoreCase)
                ? Play.Combat.Hero.Target : Play.Combat.Find(args[1]);
            if (f == null || f.IsHero)
            {
                c.Print("no person " + args[1] + " (see: persons)");
                return;
            }
            Play.Combat.Damage(f, f.Hp + 1000, Play.Combat.Hero);
            c.Print(f.Name + (f.Dead ? " killed" : " still alive"));
        }

        void Persons(DevConsole c, string[] args)
        {
            if (Play.Combat == null)
                return;
            foreach (Soulbringer.Combat.Fighter f in Play.Combat.Npcs)
                c.Print(string.Format(CultureInfo.InvariantCulture, "{0} ({1}) hp {2}/{3} {4} at {5:F0} {6:F0} h {7:F2}{8}{9}", f.Name,
                    f.Profile != null ? f.Profile.Name : "?", f.Hp, f.HpMax, f.Ai, f.Mover.X, f.Mover.Y, f.Mover.Heading,
                    f.Dead ? " DEAD" : "", ScriptState(f)));
        }

        // The person's script side for `persons`: its task and controller (a stalled UUComplete shows here).
        static string ScriptState(Soulbringer.Combat.Fighter f)
        {
            Soulbringer.Scripting.ScriptActor a = f.Actor;
            if (a == null)
                return "";
            string target = a.Task == Soulbringer.Scripting.ScriptTask.Move
                ? string.Format(CultureInfo.InvariantCulture, " to {0:F0} {1:F0}", a.TargetX, a.TargetY) : "";
            return " | task " + a.Task + target + " ctl " + (a.Control != null ? a.Control.Describe() : "-")
                + (a.ControlDone ? " (done)" : "") + (a.Busy() ? " busy" : "");
        }

        void Spacing(DevConsole c, string[] args)
        {
            if (Play.Combat != null)
                Play.Combat.SpacingLog = args[1].ToLowerInvariant() == "on";
        }

        void Fight(DevConsole c, string[] args)
        {
            string arch = args.Length > 1 ? args[1] : "Mbrigand_Wuss";
            float dist = args.Length > 2 ? float.Parse(args[2], CultureInfo.InvariantCulture) : 400.0f;
            Soulbringer.Formats.Text.CharacterProfile p = Play.Combat != null ? Play.Combat.FindProfile(arch) : null;
            if (p == null)
            {
                c.Print("no cinfo.dat archetype " + arch);
                return;
            }
            float h = Play.Hero.Heading + (args.Length > 3 ? float.Parse(args[3], CultureInfo.InvariantCulture) * (float)Math.PI / 180.0f : 0);
            float x = Play.Hero.X + (float)Math.Sin(h) * dist, y = Play.Hero.Y + (float)Math.Cos(h) * dist;
            string name = "DEV_" + arch.ToUpperInvariant() + "_" + Play.Combat.Npcs.Count;
            Soulbringer.Combat.Fighter f = Play.Combat.Spawn(name, p, x, y, h + (float)Math.PI);
            f.Hostile = true;
            c.Print(name + " (" + p.Model + ", hp " + f.Hp + ", " + (f.Weapon != null ? f.Weapon.Def.Name : "unarmed") + ") at " + (int)x + " " + (int)y);
        }

        void Target(DevConsole c, string[] args)
        {
            Soulbringer.Combat.CombatSystem cs = Play.Combat;
            string a = args[1].ToLowerInvariant();
            if (a == "nearest") cs.SelectNearest();
            else if (a == "next") cs.CycleTarget(1);
            else if (a == "prev") cs.CycleTarget(-1);
            else if (a == "clear") cs.ClearTarget();
            else cs.SelectTarget(cs.Find(args[1]));
            c.Print("target " + (cs.Hero.Target != null ? cs.Hero.Target.Name : "none"));
        }

        void Wield(DevConsole c, string[] args)
        {
            Soulbringer.Formats.Items.ItemDef def = Play.Items != null ? Play.Items.Find(args[1]) : null;
            if (def == null)
            {
                c.Print("no template " + args[1]);
                return;
            }
            Soulbringer.Items.Item it = Soulbringer.Items.Item.Create(def, "dev", 1);
            Play.World.Player.Equip[9] = it;
            Play.Combat.Hero.Weapon = it;
            c.Print(args[1] + " in hand");
        }

        void Draw(DevConsole c, string[] args)
        {
            Play.Combat.HeroToggleDraw();
        }

        void Attack(DevConsole c, string[] args)
        {
            for (int i = 1; i < args.Length; i++)
            {
                int id = int.Parse(args[i], CultureInfo.InvariantCulture);
                Soulbringer.Formats.Items.ActionDef a = null;
                foreach (Soulbringer.Formats.Items.ActionDef d in Play.Items.Actions.All)
                {
                    if (d.Id == id)
                        a = d;
                }
                c.Print(id + (a != null && Play.Combat.HeroUseMove(a) ? " queued" : " refused"));
            }
        }

        void Combo(DevConsole c, string[] args)
        {
            System.Collections.Generic.List<int> ids = new System.Collections.Generic.List<int>();
            for (int i = 1; i < args.Length; i++)
                ids.Add(int.Parse(args[i], CultureInfo.InvariantCulture));
            c.Print(Play.Combat.HeroCombo(ids) ? "combo of " + Play.Combat.Hero.Queue.Count : "combo refused");
        }

        // Dev helper: equips new items by obj.dat template name (the body slot from the template, as a drop does).
        void Equip(DevConsole c, string[] args)
        {
            for (int i = 1; i < args.Length; i++)
            {
                Soulbringer.Formats.Items.ItemDef def = Play.Items != null ? Play.Items.Find(args[i]) : null;
                if (def == null)
                {
                    c.Print("no template " + args[i]);
                    continue;
                }
                int slot = Soulbringer.Items.Inventory.EquipSlotFor(def.BodySlot, -1, Play.World.Player.Equip);
                if (slot < 0)
                {
                    c.Print(args[i] + " is not worn");
                    continue;
                }
                Play.World.Player.Equip[slot] = Soulbringer.Items.Item.Create(def, "dev", 1);
                c.Print(args[i] + " -> slot " + slot);
            }
        }

        // Dev helper: a new map item at the hero's feet (gold piles too), as a drop from the inventory lands.
        void Spawn(DevConsole c, string[] args)
        {
            Soulbringer.Formats.Items.ItemDef def = Play.Items != null ? Play.Items.Find(args[1]) : null;
            if (def == null)
            {
                c.Print("no template " + args[1]);
                return;
            }
            int n = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 1;
            Soulbringer.Items.Item it = Soulbringer.Items.Item.Create(def, "dev", n);
            it.Quantity = n;
            Soulbringer.Interaction.ItemActions.DropAtHero(Play, it);
            c.Print(args[1] + " x" + n + " at " + it.X + " " + it.Y);
        }

        void Door(DevConsole c, string[] args)
        {
            Soulbringer.Interaction.DoorState st;
            switch (args[2].ToLowerInvariant())
            {
                case "open": st = Soulbringer.Interaction.DoorState.Open; break;
                case "closed": st = Soulbringer.Interaction.DoorState.Closed; break;
                case "locked": st = Soulbringer.Interaction.DoorState.Locked; break;
                default: c.Print("open, closed or locked"); return;
            }
            c.Print(Play.SetDoorsByName(args[1], st) ? args[1] + " " + args[2] : "no door " + args[1]);
        }

        // was: inv_identify_player_items (0x4c7110)
        void HexStone(DevConsole c, string[] args)
        {
            if (args.Length > 2)
            {
                foreach (Soulbringer.World.HexStone s in Play.World.HexStones.Stones)
                    s.Active = true;
            }
            if (Play.World.HexStones.Find(args[1]) == null)
                c.Print("no hex stone " + args[1] + " (" + Play.World.HexStones.Stones.Count + " known)");
            else if (!Play.RequestHexMap(args[1]))
                c.Print("no map UI");
        }

        void Identify(DevConsole c, string[] args)
        {
            foreach (Soulbringer.Items.Item it in Play.World.Player.Backpack)
                IdentifyAll(it);
            foreach (Soulbringer.Items.Item it in Play.World.Player.Equip)
                IdentifyAll(it);
            c.Print("Backpack objects identified");
        }

        static void IdentifyAll(Soulbringer.Items.Item it)
        {
            if (it == null)
                return;
            it.Flags |= Soulbringer.Items.Item.FlagIdentified;
            if (it.Contents != null)
            {
                foreach (Soulbringer.Items.Item c in it.Contents)
                    IdentifyAll(c);
            }
        }

        void Give(DevConsole c, string[] args)
        {
            Soulbringer.Formats.Items.ItemDef def = Play.Items != null ? Play.Items.Find(args[1]) : null;
            if (def == null)
            {
                c.Print("no template " + args[1]);
                return;
            }
            int n = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 1;
            bool ok = Play.World.Player.Give(Soulbringer.Items.Item.Create(def, "dev", n));
            c.Print(ok ? args[1] + " x" + n + " given" : "backpack full");
        }

        // Rebuild developer command: the item's action as if used from the backpack (ItemUse.Use).
        void Use(DevConsole c, string[] args)
        {
            Soulbringer.Formats.Items.ItemDef def = Play.Items != null ? Play.Items.Find(args[1]) : null;
            var actions = def != null ? Play.Items.Actions.ForItem(args[1]) : null;
            if (def == null || actions == null || actions.Count == 0 || Play.Combat == null)
            {
                c.Print("cannot use " + args[1]);
                return;
            }
            if (!Play.World.Player.Give(Soulbringer.Items.Item.Create(def, "dev", 1)))
            {
                c.Print("backpack full");
                return;
            }
            c.Print(Soulbringer.Items.ItemUse.Use(Play.World, actions[0], Play.Combat) ? args[1] + " used" : args[1] + " not used");
        }

        void IAmRich(DevConsole c, string[] args)
        {
            int amount = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : RichGold;
            Play.World.Player.Gold += amount;
            c.Print("Gold +" + amount + " = " + Play.World.Player.Gold);
        }

        // was: "tel <destination>" queued "t_<name>" for the script system (same-level teleport points);
        // "gotoxy x y" moved the editor cursor/camera to world units.
        void Teleport(DevConsole c, string[] args)
        {
            if (args.Length >= 3)
            {
                float x = ParseFloat(args[1]);
                float y = ParseFloat(args[2]);
                float h = args.Length > 3 ? ParseFloat(args[3]) * (float)Math.PI / 180.0f : Play.Hero.Heading;
                Play.Teleport(x, y, h, PlaySession.YawBehind(h));
                c.Print("Teleported to " + F(Play.Hero.X) + " " + F(Play.Hero.Y) + ".");
                return;
            }
            PointRecord p = PointRecord.Find(Play.Level.Points, args[1]);
            if (p == null)
            {
                // Another level's point: "XX_NAME" names its level by maps.dat code (the original's t_ exits).
                string dir = Play.LevelOfCode(args[1]);
                if (dir != null && !string.Equals(dir, Play.Level.Directory, System.StringComparison.OrdinalIgnoreCase))
                {
                    Play.RequestLevel(dir, args[1]);
                    c.Print("off we go... " + dir + " / " + args[1]);
                    return;
                }
                c.Print("Unknown point '" + args[1] + "' in " + Play.Level.Directory + ". --points lists them; XX_NAME points of other levels load that level.");
                return;
            }
            // Placed as a level exit would place the hero (TelePoints.ArrivalPoint), so a tele.dat exit
            // record does not fire right away; points without a rectangle are used as they are.
            if (p.W > 0 && p.H > 0)
            {
                int ax, ay;
                Soulbringer.Interaction.TelePoints.ArrivalPoint(p, out ax, out ay);
                Play.Teleport(ax, ay, p.Angle);
                Play.RegionRevision++;
            }
            else
                Play.Teleport(p.X, p.Y, p.Angle);
            c.Print("off we go... " + p.Name + " (" + F(Play.Hero.X) + ", " + F(Play.Hero.Y) + ")");
        }

        // was: "gotomap <level>" (0x4c8ab0) loaded another level at its entry point.
        void GotoMap(DevConsole c, string[] args)
        {
            string dir = null;
            if (Play.Files != null && Play.Files.Exists("data/maps.dat"))
            {
                foreach (MapsDatEntry e in MapsDat.Parse(Play.Files.ReadAllText("data/maps.dat")))
                {
                    if (string.Equals(e.Directory, args[1], System.StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(e.Code, args[1], System.StringComparison.OrdinalIgnoreCase))
                    {
                        dir = e.Directory;
                        break;
                    }
                }
            }
            if (dir == null)
            {
                c.Print("Unknown level '" + args[1] + "' (a levels/ directory or maps.dat code).");
                return;
            }
            Play.RequestLevel(dir, null);
            c.Print("Loading " + dir + "...");
        }

        // was: "listtele"
        void Points(DevConsole c, string[] args)
        {
            string[] names = PointNames();
            c.Print(names.Length + " points in " + Play.Level.Directory + ":");
            string line = "";
            foreach (string n in names)
            {
                if (line.Length + n.Length + 2 > 100)
                {
                    c.Print(line);
                    line = "";
                }
                line += (line.Length > 0 ? "  " : "") + n;
            }
            if (line.Length > 0)
                c.Print(line);
        }

        // was: "gotosq cx cy" (world = cell << 8)
        void GotoSquare(DevConsole c, string[] args)
        {
            int cx = int.Parse(args[1], CultureInfo.InvariantCulture);
            int cy = int.Parse(args[2], CultureInfo.InvariantCulture);
            Play.Teleport(cx * 256 + 128, cy * 256 + 128, Play.Hero.Heading);
            c.Print("Teleported to cell " + cx + " " + cy + ".");
        }

        // was: console_print_current_coords (0x493c00) printed world X and Y as integers
        void Pos(DevConsole c, string[] args)
        {
            c.Print(string.Format(CultureInfo.InvariantCulture, "x {0:F0} y {1:F0} z {2:F0}  heading {3:F3}  cell {4} {5}  region {6}",
                Play.Hero.X, Play.Hero.Y, Play.Hero.Z, Play.Hero.Heading, (int)Play.Hero.X >> 8, (int)Play.Hero.Y >> 8,
                Play.Level.RegionAt((int)Play.Hero.X, (int)Play.Hero.Y)));
        }

        void Speed(DevConsole c, string[] args)
        {
            if (args.Length > 1)
            {
                float v = ParseFloat(args[1]);
                if (v <= 0 || v > 20)
                {
                    c.Print("speed: 0 < x <= 20");
                    return;
                }
                Play.Hero.Params.SpeedMultiplier = v;
            }
            c.Print("Speed x" + F(Play.Hero.Params.SpeedMultiplier));
        }

        void AlwaysRun(DevConsole c, string[] args)
        {
            Play.Hero.Params.AlwaysRun = Switch(args, Play.Hero.Params.AlwaysRun);
            c.Print("Always run " + OnOff(Play.Hero.Params.AlwaysRun));
        }

        void CartPush(DevConsole c, string[] args)
        {
            Play.World.MineCarts.HeroPushingEnabled = Switch(args, Play.World.MineCarts.HeroPushingEnabled);
            c.Print("Cart pushing " + OnOff(Play.World.MineCarts.HeroPushingEnabled));
        }

        void NoClip(DevConsole c, string[] args)
        {
            Play.Hero.Params.NoClip = Switch(args, Play.Hero.Params.NoClip);
            c.Print("No-clip " + OnOff(Play.Hero.Params.NoClip));
        }

        // was: "freecam" / "normalcam" (misc_set_flag_clamped 0/1): "The camera is now in FREE mode"
        void FreeCam(DevConsole c, string[] args)
        {
            Options.FreeCam = Switch(args, Options.FreeCam);
            c.Print(Options.FreeCam ? "The camera is now in FREE mode (WASD QE RF, wheel)" : "The camera is now in NORMAL mode");
        }

        void NormalCam(DevConsole c, string[] args)
        {
            Options.FreeCam = false;
            c.Print("The camera is now in NORMAL mode");
        }

        void TimeScale(DevConsole c, string[] args)
        {
            if (args.Length > 1)
            {
                float v = ParseFloat(args[1]);
                if (v < 0 || v > 10)
                {
                    c.Print("timescale: 0 <= x <= 10");
                    return;
                }
                Play.TimeScale = v;
            }
            c.Print("Time scale x" + F(Play.TimeScale));
        }

        // was: "fps" toggled the counter (0x34fa0fc) and printed "fps N W H"
        void Fps(DevConsole c, string[] args)
        {
            Options.ShowFps = Switch(args, Options.ShowFps);
            c.Print("fps " + F((float)Math.Round(Options.Fps)) + " (display " + OnOff(Options.ShowFps) + ")");
        }

        void ToggleFog(DevConsole c, string[] args)
        {
            Options.FogEnabled = Switch(args, Options.FogEnabled);
            c.Print("Fog " + OnOff(Options.FogEnabled));
        }

        void ToggleLights(DevConsole c, string[] args)
        {
            Options.LightsEnabled = Switch(args, Options.LightsEnabled);
            c.Print("Lights " + OnOff(Options.LightsEnabled));
        }

        void ToggleHud(DevConsole c, string[] args)
        {
            Options.HudEnabled = Switch(args, Options.HudEnabled);
            c.Print("HUD " + OnOff(Options.HudEnabled));
        }

        static string[] CompleteRetro(int index)
        {
            return index == 0 ? new[] { "on", "off", "pixels", "16bit", "480", "600", "1024" } : new string[0];
        }

        void Retro(DevConsole c, string[] args)
        {
            if (Settings == null)
            {
                c.Print("No display settings in this session");
                return;
            }
            string a = args.Length < 2 ? "" : args[1].ToLowerInvariant();
            int height;
            if (a == "pixels") Settings.RetroMode = 1;
            else if (a == "16bit" || a == "16") Settings.RetroMode = 2;
            else if (int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out height) && height >= 120 && height <= 4320)
            {
                Settings.RetroHeight = height;
                Settings.RetroLook = true;
            }
            else Settings.RetroLook = Switch(args, Settings.RetroLook);
            if (SettingsChanged != null)
                SettingsChanged();
            c.Print("Retro look " + OnOff(Settings.RetroLook) + " (" + Settings.RetroHeight + " lines, " + (Settings.Retro16Bit ? "16-bit dithered" : "full colour") + ")");
        }

        void ListLights(DevConsole c, string[] args)
        {
            foreach (Soulbringer.World.PointLight l in Play.Lights.Lights)
                c.Print(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} intensity {4}", l.Source, l.X, l.Y, l.Z, l.Intensity));
            c.Print(Play.Lights.Lights.Count + " lights");
        }

        // was: script AddBigFire x y -> fx_spawn_ground_fire_at_c (0x561468)
        void AddBigFire(DevConsole c, string[] args)
        {
            int x = (int)ParseFloat(args[1]), y = (int)ParseFloat(args[2]);
            int z = (int)Play.Ground.GroundHeight(x, y) + Soulbringer.World.LightGrid.FireHeight;
            Play.Lights.Lights.Add(new Soulbringer.World.PointLight(x, y, z, Soulbringer.World.LightGrid.FireIntensity, true, "addbigfire"));
            c.Print("fire at " + x + " " + y);
        }

        // was: script FX_Torch x y z (0x5beb90)
        void FxTorch(DevConsole c, string[] args)
        {
            int x = (int)ParseFloat(args[1]), y = (int)ParseFloat(args[2]), z = (int)ParseFloat(args[3]);
            Play.Lights.Lights.Add(new Soulbringer.World.PointLight(x, y, z, Soulbringer.World.LightGrid.FireIntensity, true, "fxtorch"));
            c.Print("torch at " + x + " " + y + " " + z);
        }

        void ShowColl(DevConsole c, string[] args)
        {
            Options.ShowCollision = Switch(args, Options.ShowCollision);
            c.Print("Collision overlay " + OnOff(Options.ShowCollision));
        }

        // was: "snow" toggled the weather ("It starts to snow." / "The snow is stopping.")
        void ToggleSnow(DevConsole c, string[] args)
        {
            Options.SnowEnabled = Switch(args, Options.SnowEnabled);
            c.Print(Options.SnowEnabled ? "It starts to snow." : "The snow is stopping.");
        }

        // Rebuild dev command: the strike of fx_lightning_random_flash_or_strike (0x566410) without its rolls.
        void Lightning(DevConsole c, string[] args)
        {
            if (Play.Script == null || Play.Script.Weather == null)
            {
                c.Print("No weather.");
                return;
            }
            Play.Script.Weather.ForceStrike = true;
            c.Print(Play.Script.Weather.Active ? "Lightning." : "Lightning when the weather runs here.");
        }

        void Level(DevConsole c, string[] args)
        {
            c.Print(string.Format(CultureInfo.InvariantCulture, "level {0}  map {1}  {2}x{3} cells  start {4}  {5} points  {6} camera nodes  {7} collision shapes",
                Play.Level.Directory, Play.Level.MapBaseName, Play.Level.Map.Width, Play.Level.Map.Height,
                Play.Level.StartPointName ?? "-", Play.Level.Points.Count, Play.Level.CameraNodes.Count, Play.ShapeCount));
        }

        bool NeedAudio(DevConsole c)
        {
            if (Audio != null)
                return true;
            c.Print("No sound (audio not imported or SB_NO_AUDIO=1).");
            return false;
        }

        static float Volume(string s)
        {
            float v = ParseFloat(s);
            return Math.Max(0, Math.Min(AudioSettings.Max, v));
        }

        void Sound(DevConsole c, string[] args)
        {
            if (!NeedAudio(c))
                return;
            if (args.Length > 1)
                Audio.Settings.Effects = Volume(args[1]);
            c.Print("Effects volume " + F(Audio.Settings.Effects) + " / 10");
        }

        // was: "music <file>" started a music stream; here a number sets the volume instead
        void Music(DevConsole c, string[] args)
        {
            if (!NeedAudio(c))
                return;
            if (args.Length > 1)
            {
                float v;
                if (float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    Audio.Settings.Music = Volume(args[1]);
                    Audio.SettingsChanged();
                }
                else
                {
                    Audio.PlayMusic(args[1], true);
                    c.Print("Playing " + args[1]);
                    return;
                }
            }
            c.Print("Music volume " + F(Audio.Settings.Music) + " / 10");
        }

        void StopMusic(DevConsole c, string[] args)
        {
            if (NeedAudio(c))
                Audio.PlayMusic("none", false);
        }

        void ClearConsole(DevConsole c, string[] args)
        {
            c.Clear();
        }

        // was: "exit" (switch off the console)
        void Exit(DevConsole c, string[] args)
        {
            c.Close();
        }

        // was: "quit" / "quitgame" -> misc_error_exit
        void Quit(DevConsole c, string[] args)
        {
            Options.QuitRequested = true;
        }
    }
}

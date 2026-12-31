// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Dialogue;

namespace Soulbringer.Scripting
{
    // The death of a "character of destiny" (cinfo profile +0x28, ChangeProfileTo(Not)Destiny) ends the game, whoever
    // kills them. docs/mechanics/combat-melee.md A6.
    // was: ui_destiny_character_killed (0x45fb54), ui_post_destiny_kill_message (0x45fbe0), ui_death_screen_update (0x456650)
    // Rebuild (the user's choice): the screen stays, tinted by the red drops (DeathDrops), until the player loads a save (F9)
    // or opens the menu (Esc). The original waits for a click after 5 seconds and goes on to the title screen (states 2..6);
    // that and the sound it plays are left out on purpose. The hero's controls are off meanwhile.
    public partial class ScriptWorld
    {
        public const float DeathRollPerTick = 0.006135273f;     // double 0x367abf8: the view slowly turns over
        public int DeathScreen;                                 // 0x357dbd0: 0 none, 1 shown
        public Soulbringer.Ui.DeathDrops Drops = new Soulbringer.Ui.DeathDrops();

        // A person's hp reached 0 (the end of combat_apply_hp_delta_to_obj 0x45e1ac).
        public void PersonDied(Fighter f)
        {
            if (f.IsHero)
                StartDrops();       // nothing else happens: the player loads a save
            if (DeathScreen != 0 || f.IsHero || f.Profile == null || f.Profile.Ints[2] == 0)
                return;
            DeathScreen = 1;
            StartDrops();
            Soulbringer.Play.PlayEvents.Emit("essential_death", f.Name, Play.Level != null ? Play.Level.Directory : null);
            Widescreen = true;
            Engine.Aborted = Engine.Paused = true;              // every running vignette ends and none starts
            if (Dialogue != null)
            {
                Dialogue.StopSpeech();
                Dialogue.ClearChoices();
                Dialogue.Choosing = false;
                Dialogue.ResetChoice();
            }
            if (Play.Combat != null)
                Play.Combat.HeroDropOrders();
            Play.Messages.Clear();
            bool woman = f.Profile.Ints[0] == 1;
            if (f.Profile.Ints[0] == 0 || woman)
                Play.Messages.Post(Panel(woman ? "pan218" : "pan216", "The character ") +
                    DialogueText.PersonName(f, Dialogue != null ? Dialogue.Text : null) +
                    Panel(woman ? "pan219" : "pan217", " died."), false, 5000, 10000);
            Epilogue.Banner = Panel("pan214", "GAME OVER");
            ReleaseCamera(true, false, 0, f);
        }

        // The original has no red ones with the Blood option off (0x357dbcc).
        void StartDrops()
        {
            if (!Drops.Shown && (Play.Combat == null || Play.Combat.Blood != CombatSystem.BloodOff))
                Drops.Start(Play.Rand);
        }

        string Panel(string key, string fallback)
        {
            return Play.PanelString(key) ?? fallback;
        }

        void TickDeathScreen(float realSeconds)
        {
            Drops.Tick(realSeconds / 0.03f);
            if (DeathScreen == 0)
                return;
            if (Engine.Busy())
                Engine.DropRunning();   // also a scene in the middle of a wait
            Play.Camera.Shake.RollGoal += DeathRollPerTick * realSeconds / 0.03f;
        }

        void EndDeathScreen()
        {
            Drops.Stop();
            if (DeathScreen == 0)
                return;
            DeathScreen = 0;
            Epilogue.Banner = null;
            Play.Messages.Clear();
            Play.Camera.Shake.RollGoal = Play.Camera.Shake.Roll = 0;
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Dialogue;

namespace Soulbringer.Scripting
{
    // The death of a "character of destiny" (cinfo profile +0x28, ChangeProfileTo(Not)Destiny) ends the game, whoever
    // kills them. docs/mechanics/combat-melee.md A6.
    // was: ui_destiny_character_killed (0x45fb54), ui_post_destiny_kill_message (0x45fbe0), ui_death_screen_update (0x456650)
    // Rebuild: the hero's controls are off meanwhile, and the click leads straight to the title screen (the original
    // first fills the screen with a noise pattern, states 3..5).
    public partial class ScriptWorld
    {
        public const float DeathScreenSeconds = 5.0f;           // 5000 ms before the click is taken
        public const float DeathRollPerTick = 0.006135273f;     // double 0x367abf8: the view slowly turns over
        public int DeathScreen;                                 // 0x357dbd0: 0 none, 1 shown, 2 waits for the click
        float deathScreenLeft;

        // A person's hp reached 0 (the end of combat_apply_hp_delta_to_obj 0x45e1ac).
        public void PersonDied(Fighter f)
        {
            if (DeathScreen != 0 || f.IsHero || f.Profile == null || f.Profile.Ints[2] == 0)
                return;
            DeathScreen = 1;
            deathScreenLeft = DeathScreenSeconds;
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

        string Panel(string key, string fallback)
        {
            return Play.PanelString(key) ?? fallback;
        }

        void TickDeathScreen(float realSeconds)
        {
            if (DeathScreen == 0)
                return;
            if (Engine.Busy())
                Engine.DropRunning();   // also a scene in the middle of a wait
            Play.Camera.Shake.RollGoal += DeathRollPerTick * realSeconds / 0.03f;
            deathScreenLeft -= realSeconds;
            if (DeathScreen == 1 && deathScreenLeft <= 0)
            {
                DeathScreen = 2;
                Play.Messages.Post(Panel("pan220", "Please click the left mouse button when ready."), false, int.MaxValue, int.MaxValue);
            }
        }

        // The left mouse button is down in the game view: back to the title screen (GameOverDue).
        public void DeathScreenClick()
        {
            if (DeathScreen == 2)
                GameOver = true;
        }

        void EndDeathScreen()
        {
            if (DeathScreen == 0)
                return;
            DeathScreen = 0;
            Epilogue.Banner = null;
            Play.Messages.Clear();
            Play.Camera.Shake.RollGoal = Play.Camera.Shake.Roll = 0;
        }
    }
}

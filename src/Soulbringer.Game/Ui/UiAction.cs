// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // What the host must do after a UI step.
    public enum UiAction
    {
        None = 0,
        NewGame,      // title: New Game (the host starts/resumes play)
        QuitGame,     // confirmed quit: exit the program
        SettingsChanged,
        SaveGame,     // save menu: slot UiFlow.PendingSlot clicked (the host writes it)
        LoadGame,     // load menu: slot UiFlow.PendingSlot clicked (the host loads it)
        PlayTrailer   // NF-034 credits menu: Trailer (the host plays the movie, then UiFlow.TrailerDone)
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Audio;

namespace Soulbringer.Dialogue
{
    // Conversations: voiced speech lines with a portrait (Say / QuickSay / UnimportantSay), the choice menu
    // (AddChoice / GetChoice / CHOICE) and the EpiText subtitle. Engine free: the host calls Update with real
    // time and the advance key/mouse (or feeds the keys and the game tick steps it), and draws through DialogueView. The script interpreter calls the API
    // below; blocking commands (Say, UUSay, GetChoice) wait while IsBusy / Choosing. docs/mechanics/dialogue.md.
    public class DialogueSystem
    {
        public const int MaxChoices = 16;   // the 16 text-driver widgets 0x213f3f0
        public const string NoChoice = "warning, UUChosen() - no player with name {0} found";

        public DialogueText Text;
        public SpeakerTable Speakers = new SpeakerTable();
        public IAudio Audio;                 // null: silent (pages then time out by the text estimate)
        public AudioIndex AudioFiles;        // clip sizes for the page timing; null: estimate
        public string Language = "english";
        public float SpeechVolume = 1.0f;    // option Speech 0..100 -> 0..1
        public TextDelay Delay = TextDelay.Medium;
        public bool SkipWaits;               // 0x355910c: cutscene skip; speech does not start
        public bool FastSkip;                // 0x2b92004: the '.' cutscene run-out; speech does not start either
        public double NowMs;                 // the dialogue's clock (GetTickCount)

        // --- speech line (0x213f46c and friends) ---
        public bool Speaking;                // 0x213f46c
        public string LineId;                // base clip name 0x213f44c
        public string Speaker;
        public char Clip = 'a';              // 0x6b84dc
        public string Page;                  // the page shown
        public string Portrait;              // asset stem under textures/ports, null = none
        public bool HeroSide;                // 0x213f470: "Hx" lines, portrait left
        public uint PageMs;                  // 0x3575fac
        public double PageStartMs;           // 0x3575fa8
        public float Progress;               // 0x3575fa4
        public string VoiceClip;             // "vo/english/ah0014a.wav" playing (or missing)
        string source;
        int pos;
        int voice = -1;
        int advanceState;                    // 0x21404e8: 0 wait release, 1 armed, 2 pressed

        // --- choices ---
        public List<DialogueChoice> Choices = new List<DialogueChoice>();   // 0x213f3f0 / tags 0x213f430
        public bool Choosing;                // 0x213f444
        public string ChoicePerson;
        public string ChoicePortrait;
        public int Choice = -1;              // CHOICE (0x213f3d4)
        public int Hover = -1;
        bool mouseReleased;

        // --- EpiText subtitle (g_gfx_subtitle_obj) ---
        public bool SubtitleShown;           // 0x1e78688
        public string SubtitlePage;
        public double SubtitleDeadlineMs;    // 0x1e7868c
        public int SubtitleAlign = 2;        // 0x6b86f4: 0 left, 1 right, 2 centred
        string subtitleSource;
        int subtitlePos;
        int subtitleKeyState;                // 0x1e786b4

        // A script speech line. force: Say/QuickSay (replace a running line); UnimportantSay passes false and
        // is dropped while a line runs. speaker: a person name, a portrait file, or null (by the id's prefix).
        // was: ui_portrait_speech_start (0x5444ac)
        public bool Say(string lineId, string speaker, bool force)
        {
            if (SkipWaits || FastSkip || lineId == null)
                return false;
            if (!force && Speaking)
                return false;
            LineId = lineId;
            Speaker = speaker;
            Clip = 'a';
            PlayClip();
            HeroSide = lineId.StartsWith("Hx") || lineId.StartsWith("hx") || lineId.StartsWith("HX");
            Portrait = Speakers.PortraitFor(lineId, speaker);
            source = Text != null ? Text.Line(lineId) : lineId;
            pos = 0;
            Page = TextPager.Next(source, ref pos, TextPager.MaxChunk);
            BeginTiming();
            Speaking = true;
            Soulbringer.Play.PlayEvents.Emit("speech", lineId, speaker);   // playtest log
            advanceState = 0;
            return true;
        }

        // UUSay / Say's wait: true while a line is up.
        public bool IsBusy()
        {
            return Speaking;
        }

        // Ends the line at once (cutscene skip, level change).
        public void StopSpeech()
        {
            StopVoice();
            Speaking = false;
            Clip = 'a';
            Progress = 0;
            Page = null;
        }

        // Per frame: dtSeconds of real time; advanceDown = the speech key (and in Click mode the mouse) held.
        // was: game_run_frame's calls of snd_update_wave_timing (0x452fe0) / ui_portrait_speech_advance (0x454e34),
        // gfx_subtitle_update_and_draw (0x608240)
        public void Update(float dtSeconds, bool keyDown, bool mouseDown)
        {
            updatedOutsideTick = true;
            Advance(dtSeconds, keyDown, mouseDown);
        }

        // The game tick's dialogue step (ScriptWorld.Tick): the original advances the speech line inside the game frame
        // (game_run_frame 0x5edbd4 -> ui_portrait_speech_advance 0x454e34), so a line ends on time whoever drives the
        // ticks. The host's keys come through Feed. A driver that called Update itself since the last tick has
        // already advanced the dialogue for it (tests), so the step is not taken twice.
        public void Step(float dtSeconds)
        {
            if (updatedOutsideTick)
            {
                updatedOutsideTick = false;
                return;
            }
            Advance(dtSeconds, keyLatch, mouseLatch);
            keyLatch = keyHeld;
            mouseLatch = mouseHeld;
        }

        // The host's speech key and mouse button this frame, for the next game tick's Step. A press between two
        // ticks is held until a tick has seen it.
        public void Feed(bool keyDown, bool mouseDown)
        {
            keyHeld = keyDown;
            mouseHeld = mouseDown;
            keyLatch |= keyDown;
            mouseLatch |= mouseDown;
        }

        bool updatedOutsideTick, keyLatch, mouseLatch, keyHeld, mouseHeld;

        void Advance(float dtSeconds, bool keyDown, bool mouseDown)
        {
            NowMs += dtSeconds * 1000.0;
            if (Speaking)
            {
                Progress = PageMs > 0 ? (float)((NowMs - PageStartMs) / PageMs) : 1.0f;
                if (Progress >= 1.0f)
                    NextPage(true, keyDown, mouseDown);
                else
                    NextPage(false, keyDown, mouseDown);
            }
            if (!mouseDown)
                mouseReleased = true;
            UpdateSubtitle(keyDown);
        }

        // was: ui_portrait_speech_advance (0x454e34)
        void NextPage(bool force, bool keyDown, bool mouseDown)
        {
            bool down = keyDown || (Delay == TextDelay.Click && mouseDown);
            if (advanceState == 0 && !down)
                advanceState = 1;
            else if (advanceState != 0 && down)
                advanceState = 2;
            if (advanceState != 2 && !force)
                return;
            advanceState = 0;
            Page = TextPager.Next(source, ref pos, TextPager.MaxChunk);
            if (Page == null)
            {
                StopSpeech();
                return;
            }
            Clip = (char)(Clip + 1);
            PlayClip();
            BeginTiming();
        }

        void PlayClip()
        {
            StopVoice();
            VoiceClip = "vo/" + Language + "/" + LineId.ToLowerInvariant() + Clip + ".wav";
            if (Audio != null)
                voice = Audio.Play(VoiceClip, false, SpeechVolume, 0);
        }

        void StopVoice()
        {
            if (Audio != null && voice >= 0)
                Audio.Stop(voice);
            voice = -1;
        }

        // was: snd_begin_wave_timing (0x4513c4)
        void BeginTiming()
        {
            long bytes = ClipBytes(VoiceClip);
            PageMs = bytes >= 0 ? SpeechTiming.VoiceMs(bytes) : SpeechTiming.EstimateMs(Page != null ? Page.Length : 0, Delay);
            PageStartMs = NowMs;
            Progress = 0;
        }

        long ClipBytes(string name)
        {
            if (AudioFiles == null)
                return -1;
            for (int i = 0; i < AudioFiles.Files.Count; i++)
            {
                AudioFileInfo f = AudioFiles.Files[i];
                if (f.Name == name)
                    return (long)f.Frames * f.Channels * (f.Bits / 8);
            }
            return -1;
        }

        // --- choices ---

        // AddChoice tag textId. was: ui_text_driver_push_script_text (0x4d88b8)
        public void AddChoice(int tag, string textId)
        {
            if (Choices.Count >= MaxChoices)
                return;   // the original exits with "No text driver" past 16
            DialogueChoice c = new DialogueChoice();
            c.Tag = tag;
            c.TextId = textId;
            c.Text = Text != null ? Text.Line(textId) : textId;
            Choices.Add(c);
        }

        // ClearChoices (0x213f448 = 0).
        public void ClearChoices()
        {
            Choices.Clear();
        }

        // ResetChoice: CHOICE = -1.
        public void ResetChoice()
        {
            Choice = -1;
        }

        // SetChoiceToExit: CHOICE = 0.
        public void SetChoiceToExit()
        {
            Choice = 0;
        }

        // GetChoice person [portrait]: shows the menu; the script then waits while Choosing and reads Choice.
        // Returns false (CHOICE = 0) when the person is not in the level (isPresent false) as the original's
        // warning path. was: the getchoice branch of script_handler_character_dialog_door_commands (0x5eb490)
        public bool BeginChoice(string person, string portraitFile, bool isPresent)
        {
            ChoicePerson = person;
            ChoicePortrait = portraitFile != null ? SpeakerTable.PortraitStem(portraitFile) : Speakers.PortraitForPerson(person);
            if (!isPresent)
            {
                Choice = 0;
                Choosing = false;
                return false;
            }
            Choosing = !SkipWaits;
            if (SkipWaits)
                Choice = 0;
            Hover = -1;
            mouseReleased = false;   // first wait for the button to be let go
            return Choosing;
        }

        // The entry under the pointer (DialogueView.ChoiceAt) and a click. was: ui_mouse_press_handle (0x58def0)
        public void PointChoice(int entry, bool click)
        {
            if (!Choosing)
                return;
            Hover = entry;
            if (click && mouseReleased && Hover >= 0)
                Pick(Hover);
        }

        // Picks entry index (keyboard / tests).
        public void Pick(int index)
        {
            if (!Choosing || index < 0 || index >= Choices.Count)
                return;
            Choice = Choices[index].Tag;
            Choosing = false;
            Hover = -1;
        }

        // --- EpiText subtitle ---

        // EpiText id. was: gfx_subtitle_show_script_text (0x5f4be4)
        public void ShowSubtitle(string id)
        {
            ShowSubtitleText(Text != null ? Text.Line(id) : id);
        }

        // EpiText with the text already looked up (the subtitle widget's own file is panel.uni, gfx_subtitle_setup 0x672fe0).
        public void ShowSubtitleText(string text)
        {
            subtitleSource = text;
            subtitlePos = 0;
            SubtitlePage = TextPager.Next(subtitleSource, ref subtitlePos, TextPager.MaxChunk);
            SubtitleShown = true;
            SubtitleDeadlineMs = NowMs + SpeechTiming.SubtitleMs(SubtitlePage != null ? SubtitlePage.Length : 0, Delay, true);
            subtitleKeyState = 0;
        }

        // EpiTextHide.
        public void HideSubtitle()
        {
            SubtitleShown = false;
            SubtitlePage = null;
            SubtitleDeadlineMs = 0;
        }

        // EpiResetMouseClick: the advance key's edge state back to "wait for release" (0x1e786b4 = 0).
        public void ResetSubtitleKey()
        {
            subtitleKeyState = 0;
        }

        // UUEpi's wait: true while a subtitle runs.
        public bool SubtitleBusy()
        {
            return SubtitleShown;
        }

        void UpdateSubtitle(bool keyDown)
        {
            if (subtitleKeyState == 0)
            {
                if (!keyDown)
                    subtitleKeyState = 1;
            }
            else if (keyDown)
                subtitleKeyState = 2;
            if (!SubtitleShown)
                return;
            if (subtitleKeyState != 2 && SubtitleDeadlineMs > NowMs)
                return;
            subtitleKeyState = 0;
            SubtitlePage = TextPager.Next(subtitleSource, ref subtitlePos, TextPager.MaxChunk);
            if (SubtitlePage == null)
            {
                HideSubtitle();
                return;
            }
            SubtitleDeadlineMs = NowMs + SpeechTiming.SubtitleMs(SubtitlePage.Length, Delay, false);
        }

        // Debug/console: plays a voice file directly (no text). Returns false when it is not there.
        public bool PlayVoice(string file)
        {
            StopVoice();
            string name = file.ToLowerInvariant();
            if (!name.EndsWith(".wav"))
                name += ".wav";
            if (name.IndexOf('/') < 0)
                name = "vo/" + Language + "/" + name;
            VoiceClip = name;
            if (Audio == null)
                return false;
            voice = Audio.Play(name, false, SpeechVolume, 0);
            return voice >= 0;
        }
    }
}

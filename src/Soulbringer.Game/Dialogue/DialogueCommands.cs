// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Soulbringer.DevTools;

namespace Soulbringer.Dialogue
{
    // Console commands to test the dialogue without scripts (docs/mechanics/console.md, dialogue.md). The
    // original's debug equivalents are wtstart/wtnext/wtprev/wtset (speech_test_*: walk <l>_wavs_stage1.uni)
    // and cmtstart/cmtnext (conversation choice test).
    public class DialogueCommands
    {
        public DialogueSystem Dialogue;

        public static DialogueCommands Register(DevConsole console, DialogueSystem dialogue)
        {
            DialogueCommands d = new DialogueCommands();
            d.Dialogue = dialogue;
            CommandRegistry r = console.Registry;
            r.Add("say", "say <lineId> [speaker]", "show and voice a speech line with its portrait (e.g. say ah0014, say Hx0001)",
                "Say (script)", 1, 2, d.Say);
            r.Add("vo", "vo <file>", "play a voice clip from wavs/vo/<language> (e.g. vo ah0014a)", "wtstart / wtnext", 1, 1, d.Vo);
            r.Add("choice", "choice <person> <tag:textId> ...", "show a choice menu (e.g. choice ALLIS 1:tx0019 2:tx0002 0:tx0003)",
                "cmtstart / AddChoice + GetChoice (script)", 2, 9, d.ChoiceCmd);
            r.Add("epitext", "epitext <id>", "show a subtitle page (the epilogue/credits text widget)", "EpiText (script)", 1, 1, d.EpiText);
            return d;
        }

        void Say(DevConsole c, string[] args)
        {
            string speaker = args.Length > 2 ? args[2] : null;
            if (Dialogue.Text != null && !Dialogue.Text.Has(args[1]))
                c.Print("No speech line " + args[1] + " (not imported? sbtool import dialogue)");
            Dialogue.Say(args[1], speaker, true);
            c.Print(args[1] + ": " + Dialogue.Page + "  [" + Dialogue.VoiceClip + ", " + Dialogue.PageMs + " ms, portrait "
                + (Dialogue.Portrait ?? "none") + "]");
        }

        void Vo(DevConsole c, string[] args)
        {
            bool ok = Dialogue.PlayVoice(args[1]);
            c.Print((ok ? "Playing " : "Cannot play ") + Dialogue.VoiceClip);
        }

        void ChoiceCmd(DevConsole c, string[] args)
        {
            Dialogue.ClearChoices();
            for (int i = 2; i < args.Length; i++)
            {
                int colon = args[i].IndexOf(':');
                int tag;
                if (colon <= 0 || !int.TryParse(args[i].Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out tag))
                {
                    c.Print("choice: expected tag:textId, got " + args[i]);
                    return;
                }
                Dialogue.AddChoice(tag, args[i].Substring(colon + 1));
            }
            Dialogue.ResetChoice();
            Dialogue.BeginChoice(args[1], null, true);
            c.Print("Choosing " + Dialogue.Choices.Count + " entries; CHOICE gets the picked tag");
        }

        void EpiText(DevConsole c, string[] args)
        {
            Dialogue.ShowSubtitle(args[1]);
            c.Print(args[1] + ": " + Dialogue.SubtitlePage);
        }
    }
}

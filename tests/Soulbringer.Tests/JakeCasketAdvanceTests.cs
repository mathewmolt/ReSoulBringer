// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
namespace Soulbringer.Tests
{
    // The death vignette removes the casket from the backpack and leaves none on Jake's table, however the
    // player advances it: plain play (0), the skip key (1), the speech key fast-forwarding each wait (2), and
    // showing the casket before opening it (3).
    public class JakeCasketAdvanceTests
    {
        [GameDataTheory]
        [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
        public void CasketLeavesInventoryAndTable(int mode)
        {
            ScriptWorld scripts;
            PlaySession play = PersonControlTests.Enter("jake", out scripts, "ce_JAKE");
            PersonControlTests.Settle(play, scripts);
            if (mode != 3) play.World.Flags.Set("gt_JAKE_SEEN_CASKET", 1);
            Assert.True(play.World.Player.Give(Item.Create(play.Items.Find("casket"), "casket", 1)));
            scripts.Engine.RunBlock(scripts.Engine.FindVig("TalkToJake"));
            int picks = 0;
            for (int i = 0; i < 16000; i++)
            {
                if (scripts.Dialogue.Choosing)
                {
                    int pick = 0;
                    int want = mode == 3 && picks == 0 ? 1 : 2;
                    for (int j = 0; j < scripts.Dialogue.Choices.Count; j++)
                        if (scripts.Dialogue.Choices[j].Tag == want) pick = j;
                    scripts.Dialogue.Pick(pick); picks++;
                }
                else if (mode == 1 && picks > 0) scripts.Skip();
                else if (mode == 2) scripts.FastForward();
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                play.Tick(new MoveInput(), new CameraInput());
                if (play.World.Flags.Has("f_JAKE_DEAD") && !scripts.Engine.Busy()) break;
            }
            Assert.True(play.World.Flags.Has("f_JAKE_DEAD"));
            Assert.False(play.World.Player.Has("casket"), "inv " + string.Join("; ", scripts.Engine.Log));
            foreach (Item item in play.World.MapItems) Assert.False(item.Def.Name == "casket", "world");
        }
    }
}

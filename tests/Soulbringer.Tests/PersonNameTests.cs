// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Text;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.WorldData;
using Xunit;

namespace Soulbringer.Tests
{
    public class PersonNameTests
    {
        [Fact]
        public void ScriptRenamesRefreshLabelsWithoutChangingTalkMessage()
        {
            PlaySession session = new PlaySession();
            session.Combat = new CombatSystem();
            session.Script = new ScriptWorld(session);
            session.Script.Dialogue = new DialogueSystem();
            DialogueText text = new DialogueText();
            session.Script.Dialogue.Text = text;
            CharacterProfile p = new CharacterProfile();
            p.Name = "profile"; p.NameId = "na0001"; p.TitleId = "ukn001";
            text.Names["na0001"] = "Chant"; text.Names["ukn001"] = "Traveller";
            session.Combat.Profiles.Add(p);
            Fighter f = new Fighter(); f.Name = "LAEN"; f.Profile = p; f.Good = true;
            session.Combat.Npcs.Add(f);
            Assert.Equal("Traveller", Interactor.PersonTarget(session, f, 0).Name);
            session.Script.Engine.ExecuteNow("ChangeProfileToIdentified profile");
            InteractTarget target = Interactor.PersonTarget(session, f, 0);
            Assert.Equal("Chant", target.Name);
            Interactor.Use(session, target);
            Assert.True(session.Script.Engine.Messages.Take("iLAEN"));
            Assert.False(session.Script.Engine.Messages.Take("iCHANT"));
            session.Script.Engine.ExecuteNow("ChangeProfileToNotIdentified profile");
            Assert.Equal("Traveller", Interactor.PersonTarget(session, f, 0).Name);
            CharacterProfile other = new CharacterProfile();
            other.Name = "other"; other.TitleId = "ukn002";
            text.Names["ukn002"] = "Guard";
            session.Combat.Profiles.Add(other);
            session.Script.Engine.ExecuteNow("ChangeProfile LAEN other");
            Assert.Equal("Guard", Interactor.PersonTarget(session, f, 0).Name);
            Assert.Equal("other", session.Script.Dialogue.Speakers.Characters["LAEN"]);
            f.Profile = null;
            Assert.Null(Interactor.PersonTarget(session, f, 0).Name);
        }

        [GameDataFact]
        public void EveryDossierPersonUsesOriginalLocalizedNameAndTitle()
        {
            DossierBuilder b = new DossierBuilder(GameFileSystem.FromEnvironment(), "english");
            DialogueText text = new DialogueText();
            text.Names = b.Names.Table;
            PlaySession session = new PlaySession();
            session.Script = new ScriptWorld(session);
            session.Script.Dialogue = new DialogueSystem();
            session.Script.Dialogue.Text = text;
            int checkedPeople = 0;
            bool chant = false;
            foreach (var map in b.Maps)
            {
                foreach (NpcDossier n in b.BuildLevel(map).Npcs)
                {
                    CharacterProfile p;
                    b.Profiles.TryGetValue(n.Profile ?? "", out p);
                    Fighter f = new Fighter();
                    f.Name = n.Id;
                    f.Profile = p;
                    int initial = p != null ? p.Known : 0;
                    for (int known = 0; known <= 1; known++)
                    {
                        if (p != null) p.Known = known;
                        // Original npc_get_name: +0x10 && +4 != NULL selects +4; otherwise +8.
                        string key = p == null ? null : known != 0 && p.NameId != null ? p.NameId : p.TitleId;
                        string expected = null;
                        if (key != null) b.Names.Table.TryGetValue(key, out expected);
                        Assert.Equal(expected, DialogueText.PersonName(f, text));
                        Assert.Equal(expected, Interactor.PersonTarget(session, f, 0).Name);
                        Assert.Equal(n.Id, f.Name);
                        if (n.Id == "LAEN" && known == 1)
                        {
                            Assert.Equal("Chant", expected);
                            chant = true;
                        }
                    }
                    if (p != null) p.Known = initial;
                    checkedPeople++;
                }
            }
            Assert.True(checkedPeople > 500);
            Assert.True(chant);
        }
    }
}

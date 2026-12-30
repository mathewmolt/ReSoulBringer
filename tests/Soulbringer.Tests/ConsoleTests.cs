// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.DevTools;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The developer console (docs/mechanics/console.md): tokenizer, registry, completion, history, commands.
    public class ConsoleTests
    {
        static PlaySession FlatSession()
        {
            MapFile m = new MapFile();
            m.Width = 16;
            m.Height = 16;
            m.Cells = new MapCell[256];
            for (int i = 0; i < m.Cells.Length; i++)
                m.Cells[i] = new MapCell();
            LevelTerrain level = new LevelTerrain();
            level.Directory = "test";
            level.Map = m;
            PointRecord p = new PointRecord();
            p.X = 1000;
            p.Y = 2000;
            p.Angle = 1.5f;
            p.Name = "ER_JETTY";
            level.Points.Add(p);
            PointRecord q = new PointRecord();
            q.X = 3000;
            q.Y = 500;
            q.Name = "ER_NORTH_ARCH";
            level.Points.Add(q);
            PlaySession s = new PlaySession();
            s.Level = level;
            s.Ground = new LevelGround(level);
            s.Hero.X = 100;
            s.Hero.Y = 100;
            return s;
        }

        static DevConsole NewConsole(out PlaySession play, out DevOptions options)
        {
            play = FlatSession();
            options = new DevOptions();
            DevConsole c = new DevConsole();
            GameCommands.Register(c, play, null, options);
            return c;
        }

        static string LastLine(DevConsole c)
        {
            return c.Lines[c.Lines.Count - 1];
        }

        // music/sound must follow the host's current LevelAudio (replaced on every level switch), not the first.
        [Fact]
        public void AudioCommandsAskForTheCurrentLevelAudioEachTime()
        {
            PlaySession play = FlatSession();
            DevConsole c = new DevConsole();
            int asked = 0;
            GameCommands.Register(c, play, () => { asked++; return null; }, new DevOptions());
            c.Submit("music");
            c.Submit("sound");
            Assert.Equal(2, asked);
        }

        [Fact]
        public void TokenizeSpacesAndQuotes()
        {
            List<string> w = CommandRegistry.Tokenize("  --teleport   \"a b\"  c ");
            Assert.Equal(new string[] { "--teleport", "a b", "c" }, w.ToArray());
            Assert.Empty(CommandRegistry.Tokenize("   "));
        }

        [Fact]
        public void DashesOptionalAndCaseInsensitive()
        {
            Assert.Equal("help", CommandRegistry.StripDashes("--HELP"));
            Assert.Equal("help", CommandRegistry.StripDashes("help"));
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            c.Submit("--NoClip");
            Assert.True(p.Hero.Params.NoClip);
            c.Submit("noclip off");
            Assert.False(p.Hero.Params.NoClip);
            c.Submit("--nosuchthing");
            Assert.StartsWith("Unknown command", LastLine(c));
        }

        [Fact]
        public void CartPushDefaultsOffAndSupportsToggleAndExplicitValues()
        {
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            Assert.False(p.World.MineCarts.HeroPushingEnabled);
            c.Submit("--CARTPUSH");
            Assert.True(p.World.MineCarts.HeroPushingEnabled);
            Assert.Equal("Cart pushing on", LastLine(c));
            c.Submit("cartpush off");
            Assert.False(p.World.MineCarts.HeroPushingEnabled);
            c.Submit("cartpush on");
            Assert.True(p.World.MineCarts.HeroPushingEnabled);
            List<string> matches = new List<string>();
            Assert.Equal("cartpush off ", c.Registry.Complete("cartpush of", matches));
        }

        [Fact]
        public void WrongArgumentCountPrintsUsage()
        {
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            c.Submit("--teleport");
            Assert.StartsWith("usage: --teleport", LastLine(c));
            c.Submit("--speed fast");
            Assert.StartsWith("usage: --speed", LastLine(c));
        }

        [Fact]
        public void CompleteCommandNames()
        {
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            List<string> m = new List<string>();
            Assert.Equal("--invulnerable ", c.Registry.Complete("--inv", m));
            Assert.Equal("iamrich ", c.Registry.Complete("iam", m));
            // "s" -> sound, speed, stopmusic, showcoll, spawn, script, spacing: no common prefix beyond "s", all listed.
            Assert.Equal("s", c.Registry.Complete("s", m));
            Assert.Equal(7, m.Count);  // sound speed stopmusic showcoll spawn script spacing
            Assert.Equal("--teleport ER_JETTY ", c.Registry.Complete("--teleport er_j", m));
            Assert.Equal("--teleport ER_", c.Registry.Complete("--teleport ", m));
        }

        [Fact]
        public void TabAndHistoryKeys()
        {
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            foreach (char ch in "--spe")
                c.Type(ch);
            c.Key(ConsoleEditKey.Tab);
            foreach (char ch in "2")
                c.Type(ch);
            c.Key(ConsoleEditKey.Enter);
            Assert.Equal(2.0f, p.Hero.Params.SpeedMultiplier);
            c.Submit("--pos");
            c.Key(ConsoleEditKey.Up);
            Assert.Equal("--pos", c.Input);
            c.Key(ConsoleEditKey.Up);
            Assert.Equal("--speed 2", c.Input);
            c.Key(ConsoleEditKey.Down);
            c.Key(ConsoleEditKey.Down);
            Assert.Equal("", c.Input);
        }

        [Fact]
        public void TeleportToPointAndCoordinates()
        {
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            c.Submit("--teleport er_jetty");
            Assert.Equal(1000f, p.Hero.X);
            Assert.Equal(2000f, p.Hero.Y);
            Assert.Equal(1.5f, p.Hero.Heading);
            c.Submit("tel 1234 567");
            Assert.Equal(1234f, p.Hero.X);
            Assert.Equal(567f, p.Hero.Y);
            c.Submit("--teleport nowhere");
            Assert.StartsWith("Unknown point", LastLine(c));
            c.Submit("--gotosq 2 3");
            Assert.Equal(2 * 256 + 128f, p.Hero.X);
        }

        [Fact]
        public void TogglesAndValues()
        {
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            c.Submit("--invulnerable");
            Assert.True(p.Invulnerable);
            c.Submit("cheat");
            Assert.False(p.Invulnerable);
            c.Submit("--iamrich");
            Assert.Equal(GameCommands.RichGold, p.World.Player.Gold);
            c.Submit("--timescale 0.25");
            Assert.Equal(0.25f, p.TimeScale);
            c.Submit("--freecam");
            Assert.True(o.FreeCam);
            c.Submit("--normalcam");
            Assert.False(o.FreeCam);
            c.Submit("--alwaysrun on");
            Assert.True(p.Hero.Params.AlwaysRun);
            c.Submit("--music 5");
            Assert.StartsWith("No sound", LastLine(c));
            c.Submit("--togglefog");
            Assert.False(o.FogEnabled);
            c.Submit("--togglesnow off");
            Assert.False(o.SnowEnabled);
            c.Submit("--quit");
            Assert.True(o.QuitRequested);
        }

        [Fact]
        public void HelpListsEveryCommand()
        {
            PlaySession p;
            DevOptions o;
            DevConsole c = NewConsole(out p, out o);
            c.Submit("--help");
            Assert.Equal(c.Registry.Commands().Count + 2, c.Lines.Count);
            c.Submit("--help teleport");
            Assert.Contains("original: tel", LastLine(c));
            c.Submit("--clear");
            Assert.Empty(c.Lines);
        }

        [Fact]
        public void PausedSessionDoesNotAdvance()
        {
            PlaySession p = FlatSession();
            p.Paused = true;
            p.Update(1.0f, new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Equal(0, p.Ticks);
        }
    }
}

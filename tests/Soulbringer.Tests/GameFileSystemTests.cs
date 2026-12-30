// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Xunit;

namespace Soulbringer.Tests
{
    public class GameFileSystemTests
    {
        static string MakeDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "sbfs_" + Path.GetRandomFileName());
            Directory.CreateDirectory(d);
            return d;
        }

        [Fact]
        public void ResolvesNamesCaseInsensitively()
        {
            string game = MakeDir();
            Directory.CreateDirectory(Path.Combine(game, "Levels", "ERIV"));
            File.WriteAllText(Path.Combine(game, "Levels", "ERIV", "EAST.hed"), "x");
            GameFileSystem fs = new GameFileSystem(game);
            Assert.True(fs.Exists("levels/eriv/east.HED"));
            Assert.False(fs.Exists("levels/eriv/west.hed"));
            Assert.Equal("x", fs.ReadAllText("LEVELS\\eriv\\East.Hed"));
        }

        [Fact]
        public void OverlayIsSearchedFirst()
        {
            string game = MakeDir();
            string overlay = MakeDir();
            Directory.CreateDirectory(Path.Combine(game, "data"));
            Directory.CreateDirectory(Path.Combine(overlay, "DATA"));
            File.WriteAllText(Path.Combine(game, "data", "maps.dat"), "original");
            File.WriteAllText(Path.Combine(overlay, "DATA", "Maps.dat"), "mod");
            GameFileSystem fs = new GameFileSystem(game, overlay);
            Assert.Equal("mod", fs.ReadAllText("data/maps.dat"));
            Assert.Single(fs.ListFiles("data"));
        }
    

        [Fact]
        public void LaterOverlayOverridesEarlier()
        {
            string game = MakeDir();
            string a = MakeDir();
            string b = MakeDir();
            Directory.CreateDirectory(Path.Combine(game, "data"));
            Directory.CreateDirectory(Path.Combine(a, "data"));
            Directory.CreateDirectory(Path.Combine(b, "Data"));
            File.WriteAllText(Path.Combine(game, "data", "x.txt"), "game");
            File.WriteAllText(Path.Combine(a, "data", "x.txt"), "a");
            File.WriteAllText(Path.Combine(b, "Data", "X.TXT"), "b");
            File.WriteAllText(Path.Combine(a, "data", "only_a.txt"), "a");
            IFileSystem fs = new GameFileSystem(game, new List<string> { a, b });
            Assert.Equal("b", fs.ReadAllText("data/x.txt"));
            Assert.Equal("a", fs.ReadAllText("data/only_a.txt"));
            Assert.Equal(2, fs.ListFiles("data").Count);
        }

        [Fact]
        public void ListingsAreSortedAndIncludeModOnlyDirectories()
        {
            string game = MakeDir();
            string mod = MakeDir();
            Directory.CreateDirectory(Path.Combine(game, "levels", "zeta"));
            Directory.CreateDirectory(Path.Combine(game, "levels", "Alpha"));
            File.WriteAllText(Path.Combine(game, "levels", "c.dat"), "");
            File.WriteAllText(Path.Combine(game, "levels", "A.dat"), "");
            Directory.CreateDirectory(Path.Combine(mod, "levels", "newlevel"));
            File.WriteAllText(Path.Combine(mod, "levels", "newlevel", "b.map"), "");
            File.WriteAllText(Path.Combine(mod, "levels", "B.dat"), "");
            IFileSystem fs = new GameFileSystem(game, mod);
            Assert.Equal(new List<string> { "A.dat", "B.dat", "c.dat" }, fs.ListFiles("levels"));
            Assert.Equal(new List<string> { "Alpha", "newlevel", "zeta" }, fs.ListDirectories("levels"));
            Assert.NotNull(fs.ResolveDirectory("LEVELS/NewLevel"));
            Assert.Single(fs.ListFiles("levels/newlevel"));
        }

        [Fact]
        public void ModOverlaysFollowTheEnabledOrder()
        {
            string mods = MakeDir();
            Directory.CreateDirectory(Path.Combine(mods, "beta"));
            Directory.CreateDirectory(Path.Combine(mods, "Alpha"));
            List<string> all = GameFileSystem.ModOverlays(mods, null);
            Assert.Equal(2, all.Count);
            Assert.EndsWith("Alpha", all[0]);
            List<string> picked = GameFileSystem.ModOverlays(mods, "beta, alpha, missing");
            Assert.Equal(2, picked.Count);
            Assert.EndsWith("beta", picked[0]);
            Assert.EndsWith("Alpha", picked[1]);
            Assert.Empty(GameFileSystem.ModOverlays(Path.Combine(mods, "nope"), null));
        }
    }
}

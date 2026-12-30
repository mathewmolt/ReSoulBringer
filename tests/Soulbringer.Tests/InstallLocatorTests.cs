// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Xunit;

namespace Soulbringer.Tests
{
    public class InstallLocatorTests
    {
        static string MakeDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "sbinst_" + Path.GetRandomFileName());
            Directory.CreateDirectory(d);
            return d;
        }

        static string MakeInstall(string dir)
        {
            Directory.CreateDirectory(Path.Combine(dir, "DATA"));
            Directory.CreateDirectory(Path.Combine(dir, "levels"));
            return dir;
        }

        [Fact]
        public void ParsesLibraryFoldersVdf()
        {
            string vdf = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"/home/u/.local/share/Steam\"\n"
                + "\t\t\"apps\"\n\t\t{\n\t\t\t\"228980\"\t\t\"285221655\"\n\t\t}\n\t}\n"
                + "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\SteamLibrary\"\n\t}\n}\n";
            List<string> paths = InstallLocator.ParseLibraryFolders(vdf);
            Assert.Equal(new List<string> { "/home/u/.local/share/Steam", "D:\\SteamLibrary" }, paths);
            // old format: numeric keys map straight to paths
            List<string> old = InstallLocator.ParseLibraryFolders("\"LibraryFolders\"\n{\n\"TimeNextStatsReport\" \"123\"\n\"1\" \"E:\\\\Games\\\\Steam\"\n}");
            Assert.Equal(new List<string> { "E:\\Games\\Steam" }, old);
        }

        [Fact]
        public void PrefersGameDirVariableThenSteamThenGog()
        {
            string steam = MakeDir();
            string lib = MakeDir();
            Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                "\"libraryfolders\" { \"0\" { \"path\" \"" + steam + "\" } \"1\" { \"path\" \"" + lib + "\" } }");
            string steamGame = MakeInstall(Path.Combine(lib, "steamapps", "common", "Soulbringer"));
            string gog = MakeInstall(MakeDir());
            string env = MakeInstall(MakeDir());

            List<string> roots = new List<string> { steam };
            List<string> gogs = new List<string> { gog };
            Assert.Equal(Path.GetFullPath(env), InstallLocator.Find(env, roots, gogs));
            Assert.Equal(steamGame, InstallLocator.Find(null, roots, gogs));
            Assert.Equal("Steam", InstallLocator.LastSource);
            Assert.Equal(gog, InstallLocator.Find(null, new List<string>(), gogs));
            Assert.Equal("GOG", InstallLocator.LastSource);
        }

        [Fact]
        public void ReportsAClearErrorWhenNotFound()
        {
            Assert.Null(InstallLocator.Find(null, new List<string> { MakeDir() }, new List<string> { MakeDir() }));
            Assert.Contains("SB_GAME_DIR", InstallLocator.LastSource);
            // a set but wrong SB_GAME_DIR does not fall back to another copy
            Assert.Null(InstallLocator.Find(MakeDir(), new List<string>(), new List<string> { MakeInstall(MakeDir()) }));
            Assert.Contains("not a Soulbringer install", InstallLocator.LastSource);
        }

        [Fact]
        public void UnknownExecutableIsNotAKnownVersion()
        {
            string game = MakeInstall(MakeDir());
            File.WriteAllText(Path.Combine(game, "SoulbringeVC.exe"), "not the game");
            GameVersion v = GameVersion.Identify(new GameFileSystem(game));
            Assert.False(v.Known);
            Assert.Equal(1, v.FilesChecked);
            Assert.Equal(0, v.FilesMatched);
            Assert.Equal(40, v.MainExeSha1.Length);
        }

        [GameDataFact]
        public void InstalledGameIsTheDigitalRelease()
        {
            GameVersion v = GameVersion.Identify(GameFileSystem.FromEnvironment());
            Assert.True(v.Known, "unknown release, SoulbringeVC.exe sha1 " + v.MainExeSha1);
            Assert.Equal(4, v.FilesMatched);
        }
    }
}

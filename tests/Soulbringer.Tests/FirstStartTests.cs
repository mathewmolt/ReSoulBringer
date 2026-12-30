// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Soulbringer.Formats.IO;
using Soulbringer.Import;
using Xunit;

namespace Soulbringer.Tests
{
    // What the first-start screen rests on: the player's folder, the chosen game folder, the conversion's stamp.
    public class FirstStartTests : IDisposable
    {
        readonly string dir = Path.Combine(Path.GetTempPath(), "sb-first-" + Guid.NewGuid().ToString("N"));

        public FirstStartTests() { Directory.CreateDirectory(dir); }
        public void Dispose() { Directory.Delete(dir, true); }

        string Install(string name)
        {
            string d = Path.Combine(dir, name);
            Directory.CreateDirectory(Path.Combine(d, "Data"));
            Directory.CreateDirectory(Path.Combine(d, "LEVELS"));
            return d;
        }

        [Fact]
        public void AFolderWithTheEarlierNameStaysInUse()
        {
            Assert.Equal(Path.Combine(dir, "ReSoulBringer"), PlayerFolder.Under(dir));
            Directory.CreateDirectory(Path.Combine(dir, "soulbringer-rebuild"));
            Assert.Equal(Path.Combine(dir, "soulbringer-rebuild"), PlayerFolder.Under(dir));
        }

        [Fact]
        public void APickedFolderIsUnderstood()
        {
            string game = Install("Soulbringer");
            string exe = Path.Combine(game, "Soulbringer.exe");
            File.WriteAllText(exe, "");
            Assert.Equal(game, InstallLocator.FromPicked(game));
            Assert.Equal(game, InstallLocator.FromPicked("  \"" + game + "\" "));
            Assert.Equal(game, InstallLocator.FromPicked(game + Path.DirectorySeparatorChar));
            Assert.Equal(game, InstallLocator.FromPicked(exe));
            Assert.Equal(game, InstallLocator.FromPicked(Path.Combine(game, "Data")));
            Assert.Equal(game, InstallLocator.FromPicked(dir));
            Assert.Null(InstallLocator.FromPicked(Path.Combine(game, "Data", "nothing")));
            Assert.Null(InstallLocator.FromPicked(""));
        }

        [Fact]
        public void TheChosenFolderIsKeptWhileItIsAnInstall()
        {
            string game = Install("mine"), file = Path.Combine(dir, "new", "game-folder.txt");
            Assert.Null(InstallLocator.Chosen(file));
            InstallLocator.Choose(file, game);
            Assert.Equal(game, InstallLocator.Chosen(file));
            Directory.Delete(Path.Combine(game, "Data"));
            Assert.Null(InstallLocator.Chosen(file));
        }

        [Fact]
        public void OnlyAStampOfThisVersionCountsAsConverted()
        {
            string stamp = Path.Combine(dir, AssetImport.StampName);
            Assert.False(AssetImport.Finished(dir));
            File.WriteAllText(stamp, "{\"Version\": " + AssetImport.Version + "}");
            Assert.True(AssetImport.Finished(dir));
            File.WriteAllText(stamp, "{\"Version\": " + (AssetImport.Version - 1) + "}");
            Assert.False(AssetImport.Finished(dir));
            File.WriteAllText(stamp, "{\"Versi");
            Assert.False(AssetImport.Finished(dir));
        }

        [Fact]
        public void ABadFileIsCountedAFullDiskAndACancelEndTheJob()
        {
            List<string> said = new List<string>();
            ImportJob job = new ImportJob { Say = s => { lock (said) said.Add(s); } };
            List<string> names = new List<string> { "a", "b", "c", "d" };
            int ran = 0;
            Assert.Equal(1, job.Each(names, i =>
            {
                Interlocked.Increment(ref ran);
                if (i == 1)
                    throw new InvalidDataException("odd");
            }));
            Assert.Equal(4, ran);
            Assert.Equal(1f, job.Fraction());
            Assert.Equal("b: FAILED: odd", Assert.Single(said));
            Assert.Throws<IOException>(() => job.Each(names, i => throw new IOException("no space left")));
            job.Cancelled = true;
            Assert.Throws<OperationCanceledException>(() => job.Each(names, i => { }));
        }
    }
}

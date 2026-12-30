// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Xunit;

namespace Soulbringer.Tests
{
    public class TexturePageTests
    {
        [Fact]
        public void UiFilteringCannotBleedTransparentGreenAndKeepsOtherGreenArt()
        {
            byte[] pixels = { 0, 115, 0, 255, 0, 115, 0, 0, 100, 200, 50, 128 };
            Soulbringer.World.OriginalBugFixes.ClearCompassBackground(pixels);
            UiSpritePixels.Prepare(pixels);
            Assert.Equal(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 50, 100, 25, 128 }, pixels);
            byte[] other = { 0, 115, 0, 255 };
            UiSpritePixels.Prepare(other);
            Assert.Equal(new byte[] { 0, 115, 0, 255 }, other);
        }

        [GameDataFact]
        public void LoadedCompassPageHasNoVisibleBackgroundKey()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            byte[] pixels = PixelDecoder.Decode1555(fs.ReadAllBytes("data/tpage89.b16"), 0, 256, 256);
            int opaqueKey = 0;
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i] == 0 && pixels[i + 1] == 115 && pixels[i + 2] == 0 && pixels[i + 3] > 0)
                    opaqueKey++;
            Assert.True(opaqueKey > 0); // Regression exists in the shipped data, before filtering.
            Soulbringer.World.OriginalBugFixes.ClearCompassBackground(pixels);
            UiSpritePixels.Prepare(pixels);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                Assert.False(pixels[i] == 0 && pixels[i + 1] == 115 && pixels[i + 2] == 0 && pixels[i + 3] > 0);
                if (pixels[i + 3] == 0)
                    Assert.Equal(new byte[3], new byte[] { pixels[i], pixels[i + 1], pixels[i + 2] });
            }
        }

        [Fact]
        public void IndexedDecodeMakesIndexZeroTransparent()
        {
            Palette p = new Palette();
            p.R[1] = 252;
            p.G[1] = 8;
            p.B[1] = 4;
            byte[] rgba = PixelDecoder.DecodeIndexed(new byte[] { 0, 1 }, 0, 2, 1, p);
            Assert.Equal(0, rgba[3]);
            Assert.Equal(new byte[] { 252, 8, 4, 255 }, new byte[] { rgba[4], rgba[5], rgba[6], rgba[7] });
        }

        [Fact]
        public void Argb1555DecodeExpandsFiveBitsAndAlpha()
        {
            // 0xFC00 = alpha, R 31, G 0, B 0 ; 0x0000 = transparent black
            byte[] rgba = PixelDecoder.Decode1555(new byte[] { 0x00, 0xfc, 0x00, 0x00 }, 0, 2, 1);
            Assert.Equal(new byte[] { 255, 0, 0, 255, 0, 0, 0, 0 }, rgba);
        }

        [GameDataFact]
        public void PaletteAndAlphaTablesRead()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            Palette p = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            Assert.True(p.R[255] > 0 || p.G[255] > 0 || p.B[255] > 0);
            AlphaTables t = AlphaTables.Read(fs.ReadAllBytes("data/alpha.tab"), fs.ReadAllBytes("data/alphad.tab"),
                fs.ReadAllBytes("data/alphas.tab"));
            Assert.Equal(77, t.BlendIndex(0, 5, 77));
            Assert.Equal(9, t.DarkenIndex(0, 9));
        }

        [GameDataFact]
        public void EveryLooseTextureDecodes()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            Palette p = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            List<TextureEntry> entries = TextureCatalog.Scan(fs);
            Assert.True(entries.Count > 900);
            foreach (TextureEntry e in entries)
            {
                byte[] rgba = TextureCatalog.DecodeRgba(fs, e, p);
                Assert.Equal(e.Width * e.Height * 4, rgba.Length);
            }
        }

        [GameDataFact]
        public void SixPageScreensAreFound()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            List<ScreenSet> sets = ScreenSet.Find(TextureCatalog.Scan(fs));
            Assert.True(sets.Count >= 30);
        }

        [GameDataFact]
        public void EveryStoryPackReads()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            Palette p = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            int packs = 0;
            foreach (string dir in fs.ListDirectories("levels"))
            {
                foreach (string sub in fs.ListDirectories("levels/" + dir))
                {
                    string bins = "levels/" + dir + "/" + sub + "/bins.bin";
                    if (!fs.Exists(bins))
                        continue;
                    PagePack pack = PagePack.Read(fs.ReadAllBytes(bins), false);
                    for (int i = 0; i < PagePack.SlotTableSize; i++)
                    {
                        if (pack.HasPage(i))
                            Assert.Equal(256 * 256 * 4, pack.DecodeRgba(i, p).Length);
                    }
                    packs++;
                }
            }
            Assert.True(packs > 60);
        }
    }
}

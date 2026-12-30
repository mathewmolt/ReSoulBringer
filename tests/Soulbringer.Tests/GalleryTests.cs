// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Gallery;
using Xunit;

namespace Soulbringer.Tests
{
    public class GalleryTests
    {
        [Fact]
        public void GroupsByLevelDirectory()
        {
            Assert.Equal("global", GalleryCatalog.GroupOf("data/tpage60.bin"));
            Assert.Equal("eriv", GalleryCatalog.GroupOf("levels/ERIV/ER1/AllisHam"));
            Assert.Equal("eriv", GalleryCatalog.GroupOf("levels/eriv/boat.ob"));
        }

        [GameDataFact]
        public void CatalogHasEveryKindAndTheHero()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            List<GalleryItem> items = GalleryCatalog.Scan(fs);
            int[] counts = new int[3];
            bool hero = false;
            foreach (GalleryItem it in items)
            {
                counts[(int)it.Kind]++;
                if (it.Kind == GalleryKind.Character && it.Source.ToLowerInvariant() == "data/pcstage1/pcstage1")
                    hero = true;
            }
            Assert.True(counts[0] > 1000, "models " + counts[0]);
            Assert.True(counts[1] > 100, "characters " + counts[1]);
            Assert.True(counts[2] > 1000, "textures " + counts[2]);
            Assert.True(hero);
        }

        [GameDataFact]
        public void HeroWalkLoopsThroughTheAnimationPlayer()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            GalleryCharacter c = GalleryCharacter.Load(fs, "data/PCStage1/PCStage1");
            Assert.Equal("male", c.Type);
            Assert.True(c.DrawableParts > 8);
            int walk = c.Clips.FindIndex(x => x.ToLowerInvariant() == "norm/walkl");
            Assert.True(walk >= 0);
            GalleryAnimator a = new GalleryAnimator(fs, c.Type, c.Skeleton, c.Clips[walk]);
            int frames = a.FrameCount();
            a.Advance(frames / 120.0f * 1.5f);   // one and a half clip lengths: wraps, never ends
            Assert.InRange(a.Frame(), 0, frames - 1);
            Assert.Equal(35, a.Points().Length);
        }

        [GameDataFact]
        public void LoadsAModelWithItsPages()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            GalleryModel m = GalleryModel.Load(fs, "levels/eriv/boat.ob");
            Assert.True(m.TriangleCount() > 100);
            Assert.Empty(m.MissingPages);
        }
    }
}

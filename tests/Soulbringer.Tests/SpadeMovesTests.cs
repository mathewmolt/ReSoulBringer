// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Items;
using Xunit;

namespace Soulbringer.Tests
{
    // actions.dat class M2H -> STANCES.TXT index 2 (comb2); strike (+0x16) = index into the set's attack lines in
    // Info.txt file order (ai 0x1003cba0 prepends, ai 0x1003c7a0 drains back to front; ai 0x10028f40 reads
    // set+8[strike]). The spade's Whirling Spade (611, strike 5) is AMR1 swingmr, Strike Low (610, strike 3) ALR1.
    public class SpadeMovesTests
    {
        [GameDataFact]
        public void SpadeMovesUseTheirOwnClips()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            WeaponMoves moves = WeaponMoves.Load(fs, cat.Actions, "male");
            MeleeMove low = moves.Find(610), whirl = moves.Find(611);
            Assert.Equal("comb2", low.Set);
            Assert.Equal("comb2", whirl.Set);
            Assert.Equal("ALR1", low.Entry.Clip);
            Assert.Equal("AMR1", whirl.Entry.Clip);
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Soulbringer.Formats.Save;
using Xunit;

namespace Soulbringer.Tests
{
    public class ModelSwapSaveTests
    {
        [Fact]
        public void ModelStringsExcludeTheTerminatorFromTheirCount()
        {
            var bytes = new List<byte>();
            bytes.AddRange(Encoding.Latin1.GetBytes("opaque\0CSWAPMODELLIST_START\0"));
            bytes.AddRange(new byte[] { 1, 0, 0, 0 });
            bytes.AddRange(Encoding.Latin1.GetBytes("CSWAPMODEL_START\0"));
            bytes.AddRange(new byte[] { 5, 0 });
            bytes.AddRange(Encoding.Latin1.GetBytes("BARTH\0"));
            bytes.AddRange(new byte[] { 11, 0 });
            bytes.AddRange(Encoding.Latin1.GetBytes("Barthelago5\0"));
            bytes.AddRange(Encoding.Latin1.GetBytes("CSWAPMODEL_END\0CSWAPMODELLIST_END\0untouched\0"));
            var file = new SaveScriptFile { Tail = bytes.ToArray() };
            var swaps = file.ModelSwaps();
            Assert.Equal("BARTH", Assert.Single(swaps).Person);
            Assert.Equal("Barthelago5", swaps[0].Model);
            file.SetModelSwaps(swaps);
            Assert.Equal(bytes.ToArray(), file.Tail);
            swaps[0].Model = "";
            file.SetModelSwaps(swaps);
            Assert.Equal("", Assert.Single(file.ModelSwaps()).Model);
            Assert.EndsWith("untouched\0", Encoding.Latin1.GetString(file.Tail));
        }

        [GameDataFact]
        public void EveryOriginalModelSwapListRoundTripsWithoutChangingOtherBytes()
        {
            foreach (string dir in SaveFormatTests.SampleDirs()) {
                byte[] original = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.ScriptName));
                var script = SaveScriptFile.Read(original);
                script.SetModelSwaps(script.ModelSwaps());
                Assert.True(original.AsSpan().SequenceEqual(script.Write()), dir);
            }
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using Xunit;

namespace Soulbringer.Tests
{
    // Tests that flip process-wide switches (OriginalSave.AiWriter) or measure wall time. xUnit runs a
    // DisableParallelization collection on its own, after the parallel collections, so no other test reads a
    // switch mid-flip and no parallel load inflates a timing.
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class SerialCollection
    {
        public const string Name = "Serial (process-wide state, timing)";
    }
}

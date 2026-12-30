// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Diagnostics;

namespace Soulbringer.Play
{
    // Optional headless timing accumulator. Leave null on PlaySession during normal play.
    public class TickProfile
    {
        public Dictionary<string, double> Milliseconds = new Dictionary<string, double>();
        public long Begin() { return Stopwatch.GetTimestamp(); }
        public long Mark(string name, long start)
        {
            long end = Stopwatch.GetTimestamp();
            double previous;
            Milliseconds.TryGetValue(name, out previous);
            Milliseconds[name] = previous + (end - start) * 1000.0 / Stopwatch.Frequency;
            return end;
        }
    }
}

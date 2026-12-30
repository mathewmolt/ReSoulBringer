// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Wall-time bound: runs in the serial collection, so the other ~1000 tests do not share the CPU with it.
    [Collection(SerialCollection.Name)]
    public class PersonControlPerfTests
    {
        readonly ITestOutputHelper output;

        public PersonControlPerfTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // Many persons wandering at once stay cheap (60 people, 10 s of game ticks). The cost is the fastest of six
        // 100-tick blocks: a per-tick regression (e.g. quadratic steering, path search every tick) raises every
        // block, while a GC pause or a stray background process only raises some.
        [GameDataFact]
        public void ManyWanderingPersonsAreCheap()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith", out scripts);
            PersonControlTests.Play(s, scripts, 10);
            for (int i = 0; i < 60; i++)
            {
                Fighter f = s.PlacePerson("MG_PATB_" + i, s.Hero.X + (i % 8) * 120 - 400, s.Hero.Y + (i / 8) * 120 - 400, 0);
                if (f == null)
                {
                    s.Combat.Characters["MG_PATB_" + i] = "msoldier_guard";
                    f = s.PlacePerson("MG_PATB_" + i, s.Hero.X + (i % 8) * 120 - 400, s.Hero.Y + (i / 8) * 120 - 400, 0);
                }
                f.Hostile = false;
                scripts.Engine.ExecuteNow("Wander MG_PATB_" + i);
            }
            s.Teleport(s.Hero.X + 6000, s.Hero.Y, 0);
            double ms = double.MaxValue, total = 0;
            for (int block = 0; block < 6; block++)
            {
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                PersonControlTests.Play(s, scripts, 100);
                double b = sw.Elapsed.TotalMilliseconds / 100;
                ms = Math.Min(ms, b); total += b;
            }
            output.WriteLine("ms per tick with " + s.Combat.Npcs.Count + " persons: fastest block " + ms + ", mean " + total / 6);
            Assert.True(ms < 8.0, "tick cost " + ms + " ms");
        }
    }
}

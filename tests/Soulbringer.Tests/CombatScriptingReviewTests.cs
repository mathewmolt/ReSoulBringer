// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    public class CombatScriptingReviewTests
    {
        [Theory]
        [InlineData(100)]
        [InlineData(500)]
        [InlineData(1000)]
        [InlineData(5000)]
        [InlineData(10000)]
        [InlineData(60000)]
        public void TimerBoundaryIsStrictAndExcessIsDiscarded(int period)
        {
            ScriptPulses p = new ScriptPulses();
            p.Advance(period);
            Assert.False(Pulse(p, period));
            p.Advance(1);
            Assert.True(Pulse(p, period));
            p.Clear();
            p.Advance(period * 2 + 50);
            Assert.True(Pulse(p, period));
            p.Clear();
            p.Advance(period);
            Assert.False(Pulse(p, period));
            p.Advance(1);
            Assert.True(Pulse(p, period));
        }

        static bool Pulse(ScriptPulses p, int period)
        {
            switch (period)
            {
                case 100: return p.TenthSec;
                case 500: return p.HalfSec;
                case 1000: return p.OneSec;
                case 5000: return p.FiveSec;
                case 10000: return p.TenSec;
                default: return p.OneMin;
            }
        }

        [Fact]
        public void LightingKeywordIsRecognizedWithoutSideEffects()
        {
            ScriptEngine e = new ScriptEngine(null);
            Assert.NotNull(e.Commands.Find("PleaseSteveDontMessWithTheLightingAfterThisVignette", 1));
            e.Flags.Set("sentinel", 7);
            e.ExecuteNow("PleaseSteveDontMessWithTheLightingAfterThisVignette");
            Assert.Equal(7, e.Flags.Get("sentinel"));
            Assert.Empty(e.Log);
            Assert.False(e.Busy());
        }
    }
}

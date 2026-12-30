// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // The timer words of trigger conditions: TENTHSEC, HALFSEC, ONESEC, FIVESEC, TENSEC, ONEMIN are true during the
    // one trigger pass after their period of real time (timeGetTime) has run out, then the counter restarts from 0
    // (the remainder is dropped). Time spent inside a running vignette counts toward the next pass.
    // was: script_update_timers_and_run_triggers (0x58ac70): counters 0x1e4cfd8.. (> 100/500/1000/5000/10000/60000 ms)
    public class ScriptPulses
    {
        public bool TenthSec, HalfSec, OneSec, FiveSec, TenSec, OneMin;
        public int OneSecCount;   // ONESEC pulses so far: the weather's thunderstorm roll reads 0x6b8518 in the same frame
        int tenth, half, one, five, ten, min;

        public void Advance(int ms)
        {
            if (ms < 0)
                ms = 0;
            tenth += ms;
            half += ms;
            one += ms;
            five += ms;
            ten += ms;
            min += ms;
            if (half > 500) { HalfSec = true; half = 0; }
            if (tenth > 100) { TenthSec = true; tenth = 0; }
            if (one > 1000) { OneSec = true; one = 0; OneSecCount++; }
            if (ten > 10000) { TenSec = true; ten = 0; }
            if (five > 5000) { FiveSec = true; five = 0; }
            if (min > 60000) { OneMin = true; min = 0; }
        }

        public void Clear()
        {
            TenthSec = HalfSec = OneSec = FiveSec = TenSec = OneMin = false;
        }
    }
}

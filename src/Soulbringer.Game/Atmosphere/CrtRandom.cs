// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Atmosphere
{
    // The MSVC C runtime rand(): 0..32767. was: crt_rand
    public class CrtRandom
    {
        uint state;

        public CrtRandom(uint seed)
        {
            state = seed;
        }

        public int Next()
        {
            unchecked
            {
                state = state * 214013u + 2531011u;
            }
            return (int)((state >> 16) & 0x7fff);
        }
    }
}

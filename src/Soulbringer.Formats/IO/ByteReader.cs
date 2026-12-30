// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.IO
{
    // Little-endian reads from a byte array (the original reads raw x86 structs).
    public static class ByteReader
    {
        public static int Int32(byte[] d, int o)
        {
            return d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24);
        }

        public static uint UInt32(byte[] d, int o)
        {
            return (uint)Int32(d, o);
        }

        public static short Int16(byte[] d, int o)
        {
            return (short)(d[o] | (d[o + 1] << 8));
        }

        public static ushort UInt16(byte[] d, int o)
        {
            return (ushort)(d[o] | (d[o + 1] << 8));
        }

        public static float Float(byte[] d, int o)
        {
            return BitConverter.Int32BitsToSingle(Int32(d, o));
        }
    }
}

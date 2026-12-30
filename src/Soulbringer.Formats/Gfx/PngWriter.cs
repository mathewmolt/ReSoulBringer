// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO;
using System.IO.Compression;

namespace Soulbringer.Formats.Gfx
{
    // Minimal RGBA8 PNG encoder for the import step (no image library dependency).
    public static class PngWriter
    {
        public static void Write(string path, int width, int height, byte[] rgba)
        {
            using (FileStream f = File.Create(path))
            {
                byte[] sig = { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a };
                f.Write(sig, 0, sig.Length);
                byte[] ihdr = new byte[13];
                PutBE(ihdr, 0, (uint)width);
                PutBE(ihdr, 4, (uint)height);
                ihdr[8] = 8;   // bit depth
                ihdr[9] = 6;   // RGBA
                Chunk(f, "IHDR", ihdr);
                MemoryStream raw = new MemoryStream();
                using (ZLibStream z = new ZLibStream(raw, CompressionLevel.Optimal, true))
                {
                    for (int y = 0; y < height; y++)
                    {
                        z.WriteByte(0);   // filter: none
                        z.Write(rgba, y * width * 4, width * 4);
                    }
                }
                Chunk(f, "IDAT", raw.ToArray());
                Chunk(f, "IEND", new byte[0]);
            }
        }

        static void Chunk(Stream s, string type, byte[] data)
        {
            byte[] len = new byte[4];
            PutBE(len, 0, (uint)data.Length);
            s.Write(len, 0, 4);
            byte[] body = new byte[4 + data.Length];
            for (int i = 0; i < 4; i++)
                body[i] = (byte)type[i];
            data.CopyTo(body, 4);
            s.Write(body, 0, body.Length);
            byte[] crc = new byte[4];
            PutBE(crc, 0, Crc(body));
            s.Write(crc, 0, 4);
        }

        static void PutBE(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v >> 24);
            b[o + 1] = (byte)(v >> 16);
            b[o + 2] = (byte)(v >> 8);
            b[o + 3] = (byte)v;
        }

        static uint Crc(byte[] data)
        {
            uint c = 0xffffffffu;
            for (int i = 0; i < data.Length; i++)
            {
                c ^= data[i];
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1;
            }
            return c ^ 0xffffffffu;
        }
    }
}

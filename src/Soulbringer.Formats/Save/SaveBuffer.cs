// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.Formats.Save
{
    // Cursor over a save file's bytes (the original freads raw little-endian values and tags without a NUL).
    // Every Take returns a copy so the parsed pieces can be written back unchanged.
    public class SaveCursor
    {
        public byte[] Data;
        public int Pos;

        public SaveCursor(byte[] data)
        {
            Data = data;
        }

        public bool AtEnd()
        {
            return Pos >= Data.Length;
        }

        public bool Peek(string tag)
        {
            if (Pos + tag.Length > Data.Length)
                return false;
            for (int i = 0; i < tag.Length; i++)
            {
                if (Data[Pos + i] != (byte)tag[i])
                    return false;
            }
            return true;
        }

        // A section tag as save_write_tag writes it (no NUL) or, with a trailing "\0" in tag, with its NUL.
        public void Tag(string tag)
        {
            if (!Peek(tag))
                throw new FormatException("save: expected tag " + tag.TrimEnd('\0') + " at 0x" + Pos.ToString("x"));
            Pos += tag.Length;
        }

        public int Int32()
        {
            Need(4);
            int v = Data[Pos] | (Data[Pos + 1] << 8) | (Data[Pos + 2] << 16) | (Data[Pos + 3] << 24);
            Pos += 4;
            return v;
        }

        public ushort UInt16()
        {
            Need(2);
            ushort v = (ushort)(Data[Pos] | (Data[Pos + 1] << 8));
            Pos += 2;
            return v;
        }

        public byte[] Take(int n)
        {
            if (n < 0)
                throw new FormatException("save: negative length at 0x" + Pos.ToString("x"));
            Need(n);
            byte[] b = new byte[n];
            Array.Copy(Data, Pos, b, 0, n);
            Pos += n;
            return b;
        }

        // The bytes up to (not including) the next occurrence of tag; used where the length depends on level
        // data the file does not store (map cell count, transform count).
        public byte[] TakeUntil(string tag)
        {
            int at = Find(tag, Pos);
            if (at < 0)
                throw new FormatException("save: tag " + tag + " not found after 0x" + Pos.ToString("x"));
            return Take(at - Pos);
        }

        public int Find(string tag, int from)
        {
            for (int i = from; i + tag.Length <= Data.Length; i++)
            {
                bool ok = true;
                for (int k = 0; k < tag.Length; k++)
                {
                    if (Data[i + k] != (byte)tag[k])
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok)
                    return i;
            }
            return -1;
        }

        void Need(int n)
        {
            if (Pos + n > Data.Length)
                throw new FormatException("save: truncated at 0x" + Pos.ToString("x"));
        }
    }

    // Output side: a growing byte list.
    public class SaveWriter
    {
        public List<byte> Out = new List<byte>();

        public void Tag(string tag)
        {
            for (int i = 0; i < tag.Length; i++)
                Out.Add((byte)tag[i]);
        }

        public void Int32(int v)
        {
            Out.Add((byte)v);
            Out.Add((byte)(v >> 8));
            Out.Add((byte)(v >> 16));
            Out.Add((byte)(v >> 24));
        }

        public void UInt16(ushort v)
        {
            Out.Add((byte)v);
            Out.Add((byte)(v >> 8));
        }

        public void Bytes(byte[] b)
        {
            Out.AddRange(b);
        }

        public byte[] ToArray()
        {
            return Out.ToArray();
        }
    }

    // Helpers for fields inside raw records.
    public static class SaveBytes
    {
        public static int GetInt(byte[] d, int o)
        {
            return d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24);
        }

        public static void SetInt(byte[] d, int o, int v)
        {
            d[o] = (byte)v;
            d[o + 1] = (byte)(v >> 8);
            d[o + 2] = (byte)(v >> 16);
            d[o + 3] = (byte)(v >> 24);
        }

        public static ushort GetUShort(byte[] d, int o)
        {
            return (ushort)(d[o] | (d[o + 1] << 8));
        }

        public static short GetShort(byte[] d, int o)
        {
            return (short)GetUShort(d, o);
        }

        public static void SetUShort(byte[] d, int o, int v)
        {
            d[o] = (byte)v;
            d[o + 1] = (byte)(v >> 8);
        }

        public static float GetFloat(byte[] d, int o)
        {
            return BitConverter.Int32BitsToSingle(GetInt(d, o));
        }

        public static void SetFloat(byte[] d, int o, float v)
        {
            SetInt(d, o, BitConverter.SingleToInt32Bits(v));
        }

        // A NUL-terminated ASCII string in a fixed field.
        public static string GetString(byte[] d, int o, int size)
        {
            int n = 0;
            while (n < size && d[o + n] != 0)
                n++;
            return Encoding.Latin1.GetString(d, o, n);
        }

        // Writes s and a NUL; bytes after the NUL are left as they were (the original strcpy'd into old buffers).
        public static void SetString(byte[] d, int o, int size, string s)
        {
            byte[] b = Encoding.Latin1.GetBytes(s);
            int n = Math.Min(b.Length, size - 1);
            Array.Copy(b, 0, d, o, n);
            d[o + n] = 0;
        }
    }
}

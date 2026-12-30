// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Text;

namespace Soulbringer.Formats.Audio
{
    // A RIFF/WAVE file as shipped in data/wavs (docs/formats/audio.md): every file is uncompressed PCM
    // (format tag 1), 16 bit, mono 11025/22050/44100 Hz or stereo 22050 Hz (music). Chunks other than
    // "fmt " and "data" are skipped. A data chunk whose size runs past the end of the file is clamped
    // (Truncated = true), as the original's streaming reader just stops at end of file.
    // was: snd_channel_load_wav (0x698eb0), snd_stream_voice_open (0x696900)
    public class WavFile
    {
        public const int FormatPcm = 1;
        public const int FormatImaAdpcm = 0x11;   // the stream reader also accepts ADPCM; no shipped file uses it

        public int FormatTag;
        public int Channels;
        public int SampleRate;
        public int BitsPerSample;
        public int BlockAlign;
        public int DataOffset;    // byte offset of the samples in the file
        public int DataLength;    // bytes of samples (clamped to the file)
        public bool Truncated;

        public int Frames
        {
            get { return BlockAlign == 0 ? 0 : DataLength / BlockAlign; }
        }

        public float Seconds
        {
            get { return SampleRate == 0 ? 0 : (float)Frames / SampleRate; }
        }

        public static WavFile Parse(byte[] data)
        {
            if (data.Length < 12 || Tag(data, 0) != "RIFF" || Tag(data, 8) != "WAVE")
                throw new FormatException("not a RIFF/WAVE file");
            WavFile w = new WavFile();
            bool haveFmt = false;
            int o = 12;
            while (o + 8 <= data.Length)
            {
                string id = Tag(data, o);
                int size = BitConverter.ToInt32(data, o + 4);
                int body = o + 8;
                if (id == "fmt ")
                {
                    if (size < 16 || body + 16 > data.Length)
                        throw new FormatException("short fmt chunk");
                    w.FormatTag = BitConverter.ToUInt16(data, body);
                    w.Channels = BitConverter.ToUInt16(data, body + 2);
                    w.SampleRate = BitConverter.ToInt32(data, body + 4);
                    w.BlockAlign = BitConverter.ToUInt16(data, body + 12);
                    w.BitsPerSample = BitConverter.ToUInt16(data, body + 14);
                    haveFmt = true;
                }
                else if (id == "data")
                {
                    if (!haveFmt)
                        throw new FormatException("data chunk before fmt");
                    w.DataOffset = body;
                    w.DataLength = size;
                    if (size < 0 || body + size > data.Length)
                    {
                        w.DataLength = data.Length - body;
                        w.Truncated = true;
                    }
                    if (w.BlockAlign > 0)
                        w.DataLength -= w.DataLength % w.BlockAlign;
                    return w;
                }
                if (size < 0 || (long)body + size > data.Length)
                    break;   // chunk runs past the end (also guards int overflow): no data chunk follows
                o = body + size + (size & 1);
            }
            throw new FormatException("no data chunk");
        }

        // A canonical 44-byte-header PCM WAV of the samples (what `sbtool import audio` writes).
        public byte[] ToCanonical(byte[] data)
        {
            if (FormatTag != FormatPcm)
                throw new FormatException("only PCM is converted");
            byte[] o = new byte[44 + DataLength];
            Put(o, 0, "RIFF");
            PutInt(o, 4, 36 + DataLength);
            Put(o, 8, "WAVE");
            Put(o, 12, "fmt ");
            PutInt(o, 16, 16);
            PutShort(o, 20, FormatPcm);
            PutShort(o, 22, Channels);
            PutInt(o, 24, SampleRate);
            PutInt(o, 28, SampleRate * BlockAlign);
            PutShort(o, 32, BlockAlign);
            PutShort(o, 34, BitsPerSample);
            Put(o, 36, "data");
            PutInt(o, 40, DataLength);
            Array.Copy(data, DataOffset, o, 44, DataLength);
            return o;
        }

        static string Tag(byte[] d, int o)
        {
            return Encoding.ASCII.GetString(d, o, 4);
        }

        static void Put(byte[] d, int o, string s)
        {
            for (int i = 0; i < 4; i++)
                d[o + i] = (byte)s[i];
        }

        static void PutInt(byte[] d, int o, int v)
        {
            d[o] = (byte)v;
            d[o + 1] = (byte)(v >> 8);
            d[o + 2] = (byte)(v >> 16);
            d[o + 3] = (byte)(v >> 24);
        }

        static void PutShort(byte[] d, int o, int v)
        {
            d[o] = (byte)v;
            d[o + 1] = (byte)(v >> 8);
        }
    }
}

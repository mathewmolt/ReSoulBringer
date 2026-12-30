// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.IO;

namespace Soulbringer.Formats.Map
{
    // <map>.spt (features, 0x28 bytes each) and <map>.spg (feature face UVs, 0x24 bytes each).
    // was: map_load_features (0x4c3f30)
    public static class FeatureFile
    {
        public const int FeatureSize = 0x28;
        public const int FaceUvSize = 0x24;

        public static MapCellFeature[] ReadFeatures(byte[] d)
        {
            if (d.Length % FeatureSize != 0)
                throw new FormatException("spt: size not a multiple of 0x28");
            MapCellFeature[] list = new MapCellFeature[d.Length / FeatureSize];
            for (int i = 0; i < list.Length; i++)
            {
                int o = i * FeatureSize;
                MapCellFeature f = new MapCellFeature();
                for (int k = 0; k < 8; k++)
                    f.FaceUv[k] = ByteReader.UInt16(d, o + k * 2);
                for (int k = 0; k < 9; k++)
                    f.VertexHeight[k] = ByteReader.Int16(d, o + 0x10 + k * 2);
                f.Shape = (FeatureShape)d[o + 0x22];
                f.Unknown23 = d[o + 0x23];
                f.ExtentY = ByteReader.UInt16(d, o + 0x24);
                f.ExtentX = ByteReader.UInt16(d, o + 0x26);
                list[i] = f;
            }
            return list;
        }

        public static FaceUv[] ReadFaceUvs(byte[] d)
        {
            if (d.Length % FaceUvSize != 0)
                throw new FormatException("spg: size not a multiple of 0x24");
            FaceUv[] list = new FaceUv[d.Length / FaceUvSize];
            for (int i = 0; i < list.Length; i++)
            {
                int o = i * FaceUvSize;
                FaceUv f = new FaceUv();
                for (int k = 0; k < 4; k++)
                {
                    f.U[k] = MapFile.SnapTexel(ByteReader.Int32(d, o + k * 4));
                    f.V[k] = MapFile.SnapTexel(ByteReader.Int32(d, o + 0x10 + k * 4));
                }
                f.Page = d[o + 0x20];
                list[i] = f;
            }
            return list;
        }
    }
}

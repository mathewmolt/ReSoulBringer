// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save.Ai
{
    // Adds fields to an s_ai.sav record that is built, in the order AiSaveReader reads them.
    static class AiFields
    {
        public static void U16(AiRecord r, string name, uint v)
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.U16, Value = v });
        }

        public static void U32(AiRecord r, string name, uint v)
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.U32, Value = v });
        }

        public static void F32(AiRecord r, string name, float v)
        {
            U32(r, name, BitConverter.SingleToUInt32Bits(v));
        }

        public static void U32s(AiRecord r, string name, int n)
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.U32Array, Value = (ulong)n, Data = new uint[n] });
        }

        public static void Str(AiRecord r, string name, string v = "")
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.Str, Data = v });
        }

        public static void Ref(AiRecord r, string name, AiShared to)
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.Ref, Value = to.Key, Data = new AiRef { Family = to.Family, Key = to.Key, Target = to } });
        }

        public static void U64(AiRecord r, string name, ulong v)
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.U64, Value = v });
        }

        public static void Sub(AiRecord r, string name, AiRecord v)
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.Record, Data = v });
        }

        public static void Subs(AiRecord r, string name, List<AiRecord> v)
        {
            r.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.Records, Data = v });
        }
    }
}

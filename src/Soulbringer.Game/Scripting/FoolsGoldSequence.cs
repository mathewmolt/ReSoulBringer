// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // ai.dll interface slot +0x2b4 (ai_actor_install_timed_child_134_with_clamped_pos_marker_list, ai 0x1000c1f0),
    // installed in the priority slot (ai +0x134) by Fools Gold's spell_11a_apply_to_hostiles_in_radius (0x5b0f74)
    // with the gold's (short) x, y and 90 s (no 1.5 factor):
    //
    //   Timeout(90,                                             ai_timed_obj_ctor (ai 0x1006f390)
    //     Sequence once(                                        ai_value_ref_ctor(list, 0)
    //       Move (x, y),                                        ai_obj_ctor_clamped_pos (ai 0x10020890)
    //       Capture special\rs1mi1,                             vtable 0x1007d724 record, empty pose pair
    //       Move (x, y) with +0x48 250, +0x4c 1, +0x50 0, +0x70 150))
    //
    // ai_obj_get_indexed_field28 (ai 0x10059f90) == 0 builds the first Move alone (taken as non-zero, as for
    // ConfusionSequence). The third walk's extra fields (+0x48/+0x4c/+0x50/+0x70) are not decoded; the rebuild
    // walks to the same point again (already there: completes at once). The vtable +0xb4 gate is not modelled.
    public static class FoolsGoldSequence
    {
        public const float Seconds = 90.0f;   // 0x42b40000 pushed by 0x5b0f74
        public const string Clip = "RS1Mi1";  // mcap/SPECIAL

        public static ScriptControl Build(float x, float y)
        {
            SequenceControl list = new SequenceControl();
            list.Mode = 0;
            list.Items.Add(new MoveControl(x, y, false, 0, false));
            CaptureControl c = new CaptureControl();
            c.Clip = Clip;
            list.Items.Add(c);
            list.Items.Add(new MoveControl(x, y, false, 0, false));
            FilterControl f = new FilterControl();
            f.Kind = FilterKind.Timeout;
            f.Seconds = Seconds;
            f.Inner = list;
            return f;
        }
    }
}

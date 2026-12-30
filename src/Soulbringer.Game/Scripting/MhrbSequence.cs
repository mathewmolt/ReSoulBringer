// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // The MHRB sequence of ai.dll interface slot +0x334 (ai_actor_install_timed_child_134_with_mhrb_animation_list,
    // ai 0x1000c730), installed in the person's priority slot (ai +0x134) by fx_actor_hit_flash_start (0x4f42d8)
    // with 1.5 * intensity seconds (double 0x3687990): Pax 0x13b (intensity 20 -> 30 s) and Secumind's Water branch.
    //
    //   Timeout(1.5 * i,                                         ai_timed_obj_ctor (ai 0x1006f390)
    //     Sequence random(                                       ai_value_ref_ctor(list, 2)
    //       Capture special\mhrb2 (pose special\mhrb1, special\mhrb6),   vtable 0x1007d724 records
    //       Capture special\mhrb3 (pose special\mhrb1, special\mhrb6),   (ai_initialize_owned_string_pair_object 0x1001e070)
    //       Delay 2 + rand 4))                                   ai_obj_init_pair (ai 0x10017e20)
    //
    // The records' string pair (+0x14/+0x18 = mhrb1, mhrb6; +0x10 = -1) is copied into the agent's requested pose
    // (+0xc8/+0xcc, ai_replace_owned_string_pair_fields 0x10018060) and the clip at +0x24 starts only when
    // ai_obj_eval_condition (0x10056540) finds the agent's current pose pair (+0x160) equal to it, i.e. after the
    // motion system has brought the person into the kneeling pose. The rebuild has no pose graph: the clip plays
    // at once (Capture), as for the confusion sequence (whose records carry an empty pair). Rebuild gap.
    // The vtable +0xb4 gate (inactive actors) is not modelled, as for ConfusionSequence.
    public static class MhrbSequence
    {
        public const float DurationScale = 1.5f;   // double 0x3687990
        public static readonly string[] Clips = { "MHRb2", "MHRb3" };   // +0x24 of the two records (mcap/SPECIAL)
        public static readonly string[] Pose = { "MHRb1", "MHRb6" };    // their +0x14/+0x18 pose pair (not ported)
        public const float DelayBase = 2.0f, DelayRandom = 4.0f;        // ai_obj_init_pair(2.0f, 4.0f)

        public static ScriptControl Build(float seconds)
        {
            SequenceControl list = new SequenceControl();
            list.Mode = 2;
            foreach (string clip in Clips)
            {
                CaptureControl c = new CaptureControl();
                c.Clip = clip;
                list.Items.Add(c);
            }
            DelayControl d = new DelayControl();
            d.Base = DelayBase;
            d.Random = DelayRandom;
            list.Items.Add(d);
            FilterControl f = new FilterControl();
            f.Kind = FilterKind.Timeout;
            f.Seconds = seconds;
            f.Inner = list;
            return f;
        }
    }
}

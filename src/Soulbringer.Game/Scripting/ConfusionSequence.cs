// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // The confusion ("daze") sequence of ai.dll interface slot +0x2b0 (console `confusionspell`), installed in the
    // person's priority slot (ai +0x134) by fx_pool100_add_or_extend_actor_status_effect (0x47e998) with
    // duration * 1.5 (double 0x367d3a8): mshrm_trippy (0x404460, duration 10 -> 15 s) and the spell-124 missile hit
    // (0x4f82e0). docs/mechanics/potions.md "mshrm_trippy".
    //
    //   Timeout(1.5 * d,                       ai_timed_obj_ctor (ai 0x1006f390): completes at its deadline
    //     Sequence random(                      ai_value_ref_ctor(list, 2): after each entry a random one
    //       Timeout(5,  Wander),                0x98-byte component 0x100210d0 = the Wander component
    //       [Timeout(10, attack "P")]           only when the actor is not the player and knows of it (not ported:
    //                                           ai_is_special_entry 'P' record; the combat brain has no such leaf)
    //       Timeout(1,  Sequence random(Capture special\ms2hl1, special\ms2hl2, special\rnmebc2))))
    //
    // The two staggers are added only when ai_obj_get_indexed_field28 (ai 0x10059f90) is non-zero for the actor
    // (a per-map-index table entry, not decoded; taken as true here). The gate self->vtbl+0xb4
    // (ai_obj_query_linked_or_first_dword ai 0x100046e0) skips the whole call for inactive actors.
    // was: ai_vtbl_1007c108_slot_172_start_special_ms2hl_sequence (ai 0x1000ba40)
    public static class ConfusionSequence
    {
        public const float DurationScale = 1.5f;   // double 0x367d3a8
        public const float WanderSeconds = 5.0f;
        public const float AttackSeconds = 10.0f;
        public const float StaggerSeconds = 1.0f;
        public static readonly string[] Staggers = { "MS2Hl1", "MS2Hl2", "RNMEbc2" };   // mcap/SPECIAL

        public static ScriptControl Build(float seconds, bool staggers)
        {
            SequenceControl list = new SequenceControl();
            list.Mode = 2;
            list.Items.Add(Timeout(WanderSeconds, new WanderControl()));
            if (staggers)
            {
                SequenceControl sub = new SequenceControl();
                sub.Mode = 2;
                foreach (string clip in Staggers)
                {
                    CaptureControl c = new CaptureControl();
                    c.Clip = clip;
                    sub.Items.Add(c);
                }
                list.Items.Add(Timeout(StaggerSeconds, sub));
            }
            return Timeout(seconds, list);
        }

        static FilterControl Timeout(float seconds, ScriptControl inner)
        {
            FilterControl f = new FilterControl();
            f.Kind = FilterKind.Timeout;
            f.Seconds = seconds;
            f.Inner = inner;
            return f;
        }
    }
}

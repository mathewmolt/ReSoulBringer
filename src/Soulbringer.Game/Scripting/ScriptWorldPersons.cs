// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.Text;

namespace Soulbringer.Scripting
{
    // Person / object / profile commands and queries of the shipped scripts after chapter 1 (Lock, CanBeHit, Follow,
    // MakeInvisible, ResetStats, ChangeProfileTo(Not)Destiny, SwapObj, EnableMover, Identify,
    // StealAllPlayersEquipmentAndPlaceAt, GOTORE-; OBJINAREA- is in ScriptWorldPuzzleFx.cs).
    // docs/mechanics/scripting-coverage.md lists them with their original handlers.
    public partial class ScriptWorld
    {
        void BindPersonObjectCommands(ScriptCommandTable t)
        {
            // script_handler_character_dialog_door_commands 0x5eb490
            t.Add("Lock", 2, CmdLock);
            t.Add("UnLock", 2, CmdLock);
            t.Add("CanBeHit", 2, CmdCanBeHit);
            t.Add("CannotBeHit", 2, CmdCanBeHit);
            t.Add("SetWalkType", 2, 3, CmdSetWalkType);
            t.Add("Follow", 2, 3, Direct);           // BuildControl "follow" -> FollowControl
            t.Add("EnableMover", 2, CmdEnableTeleport);   // the same misc_rect_record_mark_tx_by_name as EnableTeleport
            // script_handler_world_fx_sound_commands 0x5beb90
            t.Add("MakeInvisible", 2, CmdMakeInvisible);
            t.Add("MakeVisible", 2, CmdMakeInvisible);
            t.Add("SwapObj", 3, CmdSwapObj);
            t.Add("Identify", 2, CmdIdentify);
            t.Add("StealAllPlayersEquipmentAndPlaceAt", 2, CmdStealAllPlayersEquipment);
            // script_handler_profile_quest_epilogue_commands 0x5e9d30
            t.Add("ResetStats", 2, CmdResetStats);
            t.Add("ChangeProfileToDestiny", 2, CmdProfileDestiny);
            t.Add("ChangeProfileToNotDestiny", 2, CmdProfileDestiny);
        }

        // ---- per-person script flags (saved: s_rebuild.sav "pose", PersonPose.Flags) ----

        public static int PersonFlags(Fighter f)
        {
            return (f.Locked ? PersonPose.Locked : 0) | (f.CannotBeHit ? PersonPose.CannotBeHit : 0) |
                (f.SuppressDamageNumbers ? PersonPose.Invisible : 0) | (f.Actor != null && f.Actor.Runs ? PersonPose.Runs : 0);
        }

        public static void SetPersonFlags(Fighter f, int flags)
        {
            f.Locked = (flags & PersonPose.Locked) != 0;
            f.CannotBeHit = (flags & PersonPose.CannotBeHit) != 0;
            f.SuppressDamageNumbers = (flags & PersonPose.Invisible) != 0;
            if ((flags & PersonPose.Runs) != 0)
                ActorOf(f).Runs = true;
            else if (f.Actor != null)
                f.Actor.Runs = false;
        }

        // Lock / UnLock person: ai body flags +0x58 bit 0 (gfx_person_set_render_flag1_by_name 0x5f7938 -> ai slots
        // +0xe8 / +0xec, 0x1000ace0 / 0x1000ad10): the person's ai motion and position updates stop, so it stays where
        // it stands (captures still play: the diamond miners dig in place). Nothing when no such person is in the level.
        ScriptWait CmdLock(string[] w)
        {
            Fighter f = FindFighter(w[1]);
            if (f != null && !f.IsHero)
                f.Locked = Is(w[0], "Lock");
            return null;
        }

        // SetWalkType person [mode]: how the person walks from its next Engage, EngagePoint or wander leg on (ScriptActor.Runs).
        // The scripts say only run and walk; the other words of misc_parse_movement_mode (0x5cb9d4) walk here, as after
        // MoveC. was: gfx_obj_renderer_call_a0_by_name (0x5f76b8) -> ai_set_owner_id (ai 0x10053340)
        ScriptWait CmdSetWalkType(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a != null)
                a.Runs = w.Length > 2 && Is(w[2], "run");
            return null;
        }

        // CanBeHit / CannotBeHit person: ai body +0x30 bit 2 cleared / set (gfx_person_set_render_mask2_by_name 0x5f7a08
        // -> ai slots +0xc8 / +0xc4): the segment hit query skips a CannotBeHit body (ai 0x100357b0).
        ScriptWait CmdCanBeHit(string[] w)
        {
            Fighter f = FindFighter(w[1]);
            if (f != null)
                f.CannotBeHit = Is(w[0], "CannotBeHit");
            return null;
        }

        // MakeInvisible / MakeVisible name: GameObj +0xa8 bit 1 (objmgr_set_named_object_flag_2 0x582164 /
        // objmgr_clear_named_object_flag_2 0x5820f4). Despite the name nothing stops drawing the person: the damage
        // wrappers show no floating number, a flagged hero takes no hits (combat_apply_hp_delta_to_obj 0x45e1ac) and
        // ISINVISIBLE- (0x5c3410) reads it.
        ScriptWait CmdMakeInvisible(string[] w)
        {
            Fighter f = FindFighter(w[1]);
            if (f != null)
                f.SuppressDamageNumbers = Is(w[0], "MakeInvisible");
            return null;
        }

        // ISINVISIBLE-name: objmgr_named_object_has_flag_2 (0x5821e4).
        bool NamedObjectHasFlag2(string name)
        {
            Fighter f = FindFighter(name);
            return f != null && f.SuppressDamageNumbers;
        }

        // SwapObj id model: the level object whose rtr.dat id is `id` is drawn with the level model `model` from now on
        // (xform_set_model_by_names 0x557258: transform +0x10). Not saved (the original saves no transform model), so
        // the scripts set it again on entry (newhex SETUP, stemple SETUP).
        ScriptWait CmdSwapObj(string[] w)
        {
            if (!Play.SwapObject(w[1], w[2]))
                Engine.NoteOnce("script: SwapObj: no object " + w[1] + " or model " + w[2]);
            return null;
        }

        // Identify item: inv_player_touch_item_by_name (0x5812e4) rewrites the item flags ORed with 0: no effect.
        ScriptWait CmdIdentify(string[] w)
        {
            return null;
        }

        // StealAllPlayersEquipmentAndPlaceAt rect (lilith SETUP, after the Messengers mess2 / mess3 are deleted): the
        // hero's backpack and equipment are scattered over the rect as world items (ItemActions.ScatterHeroItemsInRect).
        // A drawn weapon leaves the hand with them (the fighter lets go of an item it no longer owns).
        // was: script_handler_world_fx_sound_commands (0x5beb90) -> inv_scatter_player_items_in_rect_by_name (0x5815a4)
        ScriptWait CmdStealAllPlayersEquipment(string[] w)
        {
            Soulbringer.Interaction.ItemActions.ScatterHeroItemsInRect(Play, w[1]);
            return null;
        }

        // ResetStats person: person_remove_by_name (the first live person of that name, else the first parked one of
        // any level), then the npc info record's +0x14 "kit given" flag is cleared (npc_info_clear_field14_by_name
        // 0x5f6894), so the next PlaceC spawns a fresh person with full hp and a new kit (obj_spawn_npc_from_info
        // 0x613ff0). The rebuild rolls a kit on every spawn already (no +0x14 flag), so only the removal is left.
        ScriptWait CmdResetStats(string[] w)
        {
            Play.RemovePersonFirst(w[1]);
            return null;
        }

        // ChangeProfileToDestiny / ChangeProfileToNotDestiny archetype: cinfo profile +0x28 (misc_char_archetype_set_field_28
        // 0x5f3a94), saved in s_script CHAR_PROFMAN. It picks the hover-name colour of good persons (0x555140); the
        // destiny death reads it too (ScriptWorld.EssentialDeath.cs, combat-melee.md A6).
        ScriptWait CmdProfileDestiny(string[] w)
        {
            CharacterProfile p = Play.Combat != null ? Play.Combat.FindProfile(w[1]) : null;
            if (p != null)
                p.Ints[2] = Is(w[0], "ChangeProfileToDestiny") ? 1 : 0;
            else
                Engine.NoteOnce("script: no profile " + w[1]);
            return null;
        }

        // GOTORE-n: the hero carries at least n "diingot" (stack quantities, containers included).
        // was: script_query_gotore_handler (0x5f1bc0) -> inv_person_has_item_count_at_least (0x5397fc)
        bool GotOre(string arg)
        {
            return Play.World.Player.Count("diingot") >= Atoi(arg);
        }
    }

    // Follow person [target=P]: ai slot +0x144 (0x10008090) deletes the controller and installs a follow task: while the
    // target is farther than 1000 units the person paths after it (re-planned every second), once within 750 it stops
    // and waits (hysteresis, ai_task_step_pursue_when_far_from_global_point_hysteresis ai 0x10023b00). It never
    // completes while the target exists (ai 0x10023ae0 returns done only when no path can be built).
    public class FollowControl : ScriptControl
    {
        public const float Near = 750.0f, Far = 1000.0f, Replan = 1.0f;
        public string Target;
        bool near;
        float replan;

        public override void Restart() { near = false; replan = 0; }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            float x, y, h;
            if (!w.WhereIs(Target, out x, out y, out h))
                return true;
            float dx = x - a.Mover.X, dy = y - a.Mover.Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (near ? d > Far : d < Near)
                near = !near;
            if (near)
            {
                if (a.TaskOwner == this && a.Task == ScriptTask.Move)
                    a.Stop();
                a.TaskOwner = this;
                return false;
            }
            replan -= dt;
            if (a.TaskOwner != this || a.Task == ScriptTask.None || replan <= 0)
            {
                replan = Replan;
                a.TaskOwner = this;
                if (w.Engine.Skipping)
                {
                    a.Mover.X = x - dx / d * Near;
                    a.Mover.Y = y - dy / d * Near;
                    a.Stop();
                    near = true;
                    return false;
                }
                a.Run = false;
                a.MoveTo(x, y, false, 0, w.Route(a, x, y));
            }
            return false;
        }

        public override string Describe() { return "Follow(" + Target + ")"; }
    }
}

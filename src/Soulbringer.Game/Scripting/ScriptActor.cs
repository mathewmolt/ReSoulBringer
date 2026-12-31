// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;

namespace Soulbringer.Scripting
{
    // The scripted task of one character (hero "P" or an NPC) for MoveC, MoveCDir, MoveC_1tel, LookAtTurn and
    // Capture; UUComplete waits until it is done. The original hands these to ai.dll character controllers
    // (path finding, capture players); the rebuild walks a straight line with the hero's own mover and clips, turns
    // in place, and plays capture clips (mcap/SPECIAL) once in place. was: script_handler_person_control_commands
    // (0x5c4130) MoveC/MoveCDir/MoveC_1tel, script_handler_character_dialog_door_commands LookAtTurn/Capture
    public class ScriptActor
    {
        public const float ArriveDistance = 24.0f;    // units: close enough to the target point
        public const float TurnRate = 4.0f;           // rad/s for LookAtTurn
        // A walk gives up only when it is really stuck: it has not got StuckProgress units away from where it stood
        // StuckSeconds (game time) ago. The original's go-to task (kind 41, ai_obj_ctor_clamped_pos ai 0x10020890) has
        // no time limit: its step (ai_obj_refresh_on_state_flag ai 0x10020d30) replans a blocked path every 3 s + rand(1)
        // (ai_task_step_revalidate_path ai 0x10020470, +0x30) for as long as it runs, and it fails (status 2 from
        // ai_obj_consume_pending_status ai 0x10020cf0, +0x88) only when ai_task_plan_path_to_goal_cell
        // (ai 0x10020a40) finds no free start, no free goal or no route. The rebuild keeps this give-up as a safety
        // net for walks its collision or planner cannot finish (rebuild rule). Until 2026-12-06 every walk ended after
        // 20 s game time however well it went, so long walks stopped short: Madrigal's rats beside MG_PATA, Laen
        // outside the Mire Pits' F03.
        public const float StuckSeconds = 20.0f;
        public const float StuckProgress = 128.0f;
        public const float StallSeconds = 0.5f;       // near the target with no headway for this long: arrived
        public const float StallProgress = 2.0f;      // units the distance must shrink to count as headway

        public string Name;
        public PlayerMover Mover;
        public HeroAnimator Anim;
        public ScriptTask Task;
        public float TargetX, TargetY;
        public float TargetHeading;
        public bool FaceAtEnd;                        // MoveCDir: turn to TargetHeading on arrival
        public bool TeleportAtEnd;                    // MoveC_1tel: then appear at (TeleX, TeleY)
        public float TeleX, TeleY, TeleHeading;
        // MoveC_1tel through an `m_` teleport record: after appearing at the record's destination the person walks on
        // to its point (AfterX, AfterY) and faces AfterHeading; the walk ends there. was: the ai.dll staged go-to
        // ai_construct_resource_owner_with_name (ai 0x10023e30): stage < count walks to the teleport record, the last
        // stage walks to the named point with its heading (ai_goal_create_point_obj ai 0x10023d40), complete only
        // when the stage index reached the count (ai_goal_ensure_point_and_check_slot ai 0x10023ee0).
        public bool WalkAfterTeleport;
        public float AfterX, AfterY, AfterHeading;
        public List<float[]> AfterRoute;
        public bool TeleWalk;                         // a MoveC_1tel walk (either stage) owns the mover
        public int Teleports;                         // bumped on each MoveC_1tel teleport (the host refreshes the region)
        public string LeaveTo;                        // MoveC_1tel through a `t_` exit: the level it goes to on arrival
        public bool Run;
        // The person's way of walking (SetWalkType person run|walk): Engage, EngagePoint and each leg of a wander go by
        // it. MoveC and MoveC_1tel bring their own and leave it behind; a fight and the player's own steps set it back
        // to walk. was: ai actor +0x44 (ai_set_owner_id ai 0x10053340)
        public bool Runs;
        public List<float[]> Route;                   // waypoints to the target (PathPlanner); null: straight line
        public int RouteIndex;
        public float Seconds;
        float stallBest, stallSeconds;                // the walk's closest distance so far and how long since it shrank
        float stuckX, stuckY, stuckSeconds;           // where the walk last counted as moving and how long ago
        public ClipRef Capture;
        public Soulbringer.Items.Item LeftHand; // scripted second render slot, separate from the weapon
        public float DelaySeconds;
        // The person's controller slot (ScriptControl; ScriptWorld.TickControls runs it) and whether it has completed.
        public ScriptControl Control;
        public bool ControlDone = true;
        public object TaskOwner;                      // the controller leaf that started the current task
        public Soulbringer.Combat.Fighter Fighter;    // the person (null for the hero)
        public float SightGiven;                      // GiveSightOfPlayerTo: s of game time the person knows where the hero is
        // The script lines that built Control since the slot was last replaced (saved, replayed on load: ControlRecord).
        public List<ControlLine> Journal = new List<ControlLine>();
        public bool Stopped;    // a script took its orders away (StopC) and gave no new ones

        // The controller in saved form (null: no controller, and none known to have been taken away).
        public ControlRecord SaveControl()
        {
            if (Control == null || Journal.Count == 0)
                return Stopped ? new ControlRecord { Done = true } : null;
            ControlRecord r = new ControlRecord();
            r.Lines.AddRange(Journal);
            Control.SaveState(r.State);
            r.Done = ControlDone;
            return r;
        }

        public bool Busy()
        {
            return Task != ScriptTask.None || (Control != null && !ControlDone) || OverrideActive();
        }

        // The priority slot (ai object +0x134, ticked before +0x130 by ai_obj_update_active_child ai 0x10055300): the
        // confusion / daze sequence of ai +0x2b0 (mshrm_trippy). While it runs the controller slot waits and the keys
        // do not take the hero back. Not saved (the original saves it with the ai state; rebuild gap).
        public ScriptControl Override;

        public bool OverrideActive()
        {
            return Override != null;
        }

        // The override completed: its task ends where it is and the controller slot (or the player) carries on.
        public void EndOverride()
        {
            Override = null;
            EndCapture();
            if (Task == ScriptTask.Capture && Anim != null)
                Anim.Player.Play(Anim.Library.Resolve("norm", "stopl", false), TransitionBlend.WalkLead);
            Task = ScriptTask.None;
            TaskOwner = null;
        }

        // Authored walks pass through people; only the hero also bypasses level collision. These flags are
        // derived state, set by MoveControl and dropped by SyncNoClip (every script tick) as soon as no such walk
        // runs, whatever ended it (SetControl, a SwitchControl swap, StopC, skip, vignette end). A walk cut short
        // used to leave the hero NoClip: through the inn wall past MM_FRONT into the market's empty inn shell.
        public bool ScriptNoClip;     // this actor owns the scripted collision exemptions

        public void BeginScriptNoClip()
        {
            ScriptNoClip = true;
            if (Mover != null)
            {
                Mover.Params.NoClip = Fighter == null;
                Mover.Params.IgnoreActors = true;
            }
        }

        public bool WalkOwnsMover()
        {
            if (Task != ScriptTask.Move)
                return false;
            if (TeleportAtEnd || TeleWalk)
                return true;   // MoveC_1tel: a directed walk with no controller, ends at its teleport (and point)
            return (TaskOwner is MoveControl || TaskOwner is TeleMoveControl || TaskOwner is EngageControl)
                && Control != null && !ControlDone;
        }

        public void SyncNoClip(bool force)
        {
            if (!ScriptNoClip || (!force && WalkOwnsMover()))
                return;
            ScriptNoClip = false;
            if (Mover != null)
            {
                Mover.Params.NoClip = false;
                Mover.Params.IgnoreActors = false;
            }
        }

        // The Engage line whose walk (or its last turn) runs with an empty controller slot (ScriptWorld.EngageStart);
        // null once the person has another order.
        public string[] EngageLine;

        // An order appended behind a running Engage waits for it. In the original Engage is a controller in the slot
        // (renderer vfn 0x13c = ai 0x10007f50 writes +0x130), so ai_object_append_child_ref (ai 0x1000a920) makes the
        // run-once sequence [Engage, new]. An empty slot here let the new controller stop the walk: Renya stood 2900
        // units from Barthelago and died there (faith FightBart, playtest 2026-12-29).
        void QueueBehindEngage(ScriptControl c)
        {
            EngageControl walk = new EngageControl();
            SequenceControl seq = new SequenceControl();
            seq.Items.Add(walk);
            seq.Items.Add(c);
            Control = seq;
            ControlDone = false;
            TaskOwner = walk;   // the walk under way goes on as the sequence's first entry
            ControlLine l = new ControlLine();
            l.Words = EngageLine;
            l.X = Mover.X;
            l.Y = Mover.Y;
            Journal = new List<ControlLine> { l };
            EngageLine = null;
        }

        // A direct command: the controller replaces the slot.
        public void SetControl(ScriptControl c)
        {
            EngageLine = null;
            Control = c;
            ControlDone = c == null;
            TaskOwner = null;
            SyncNoClip(false);
            if (Task != ScriptTask.Capture)
                Stop();
            if (c != null)
                c.Restart();
        }

        // The player takes the hero back: the controller slot is emptied (as StopC P) and the task ends where it is.
        // A vignette can leave a never-completing controller on the hero (PubIntro's `LookAtTurnFollow P LAEN`,
        // TalkToMalkuth's `AddControl P LookAtTurnFollow HEX_KEEPER`); in the original the keys and world clicks
        // still move the hero afterwards, here it kept Busy() and its turn task overrode every key press.
        public void ReleaseToPlayer()
        {
            EndCapture();
            if (Task == ScriptTask.Capture && Anim != null)
                Anim.Player.Play(Anim.Library.Resolve("norm", "stopl", false), TransitionBlend.WalkLead);
            Control = null;
            ControlDone = true;
            EngageLine = null;
            TaskOwner = null;
            Task = ScriptTask.None;
            Journal = new List<ControlLine>();
            Runs = false;
            SyncNoClip(true);
        }

        // AddControl: appended to the slot (ai_object_append_child_ref ai 0x1000a920): an existing sequence grows,
        // a single controller becomes a run-once sequence [old, new], an empty slot takes the controller.
        public void AppendControl(ScriptControl c)
        {
            SequenceControl seq = Control as SequenceControl;
            // the hero's finished controller stays in the slot when he engages (EngageStart): it counts as replaced
            if (EngageLine != null && (Control == null || ControlDone) && (Task == ScriptTask.Move || Task == ScriptTask.Turn))
            {
                QueueBehindEngage(c);
                return;
            }
            if (Control == null)
            {
                SetControl(c);
                return;
            }
            if (seq == null)
            {
                seq = new SequenceControl();
                seq.Items.Add(Control);
                seq.Current = ControlDone ? 0 : 0;
                Control = seq;
            }
            seq.Items.Add(c);
            if (ControlDone)
            {
                // the old controller had completed: the sequence moves on to the new one
                seq.Current = seq.Items.Count - 1;
                c.Restart();
                ControlDone = false;
            }
        }

        // SequenceLoops / SequenceRandomlySelects (ai_obj_ensure_slot_130_value_ref[_mode2] ai 0x1000aaa0 / 0x1000ab30).
        public void SetSequenceMode(int mode)
        {
            if (Control == null)
                return;
            SequenceControl seq = Control as SequenceControl;
            if (seq == null)
            {
                seq = new SequenceControl();
                seq.Items.Add(Control);
                Control = seq;
            }
            seq.Mode = mode;
            if (ControlDone)
            {
                ControlDone = false;
                seq.Restart();
            }
        }

        // AddControl DelayControl: stand still for `seconds`.
        public void Delay(float seconds)
        {
            EndCapture();
            Task = ScriptTask.Delay;
            DelaySeconds = seconds;
            Mover.Speed = 0;
            Seconds = 0;
        }

        // A new task replaces a capture still playing: its root track stops driving the person (else the clip's
        // root yaw kept turning the hero after a LookAtTurn / Face / MoveCDir that followed a Capture: the turn was
        // undone frame by frame). The original deletes the capture controller when the slot is replaced.
        void EndCapture()
        {
            if (Task == ScriptTask.Capture && Anim != null && Anim.RootMotionClip == Capture)
                Anim.RootMotionClip = null;
        }

        // Engage toward a living person: the walk follows that person (the goal is re-aimed every tick to
        // ChaseDistance short of it) and ends within ChaseDistance, facing it. The original hands the AI the target's
        // name for a living one (renderer vfn 0x13c in misc_obj_order_toward_named_obj 0x5f749c; a dead one gets its
        // map position, vfn 0x140). A fixed goal sent the hero to where Bane had been while Bane walked on to the
        // tower door: the two crossed (blands EnterTowerOfBlood, playtest 2026-11-03).
        public PlayerMover ChaseMover;
        public Soulbringer.Combat.Fighter ChaseFighter;
        public float ChaseDistance;

        public void MoveTo(float x, float y, bool faceAtEnd, float heading)
        {
            EndCapture();
            if (Task != ScriptTask.Move)
            {
                // a walk from standing starts its own headway clock; a walk re-aimed while walking (the DontGoFar walk
                // home and the wander taking turns, a chase) keeps counting, so two walks pulling against each other
                // in place still count as stuck
                stuckX = Mover.X;
                stuckY = Mover.Y;
                stuckSeconds = 0;
            }
            Task = ScriptTask.Move;
            ChaseMover = null;
            ChaseFighter = null;
            TargetX = x;
            TargetY = y;
            FaceAtEnd = faceAtEnd;
            TargetHeading = heading;
            TeleportAtEnd = false;
            LeaveTo = null;
            WalkAfterTeleport = false;
            TeleWalk = false;
            Route = null;
            RouteIndex = 0;
            Seconds = 0;
            stallBest = float.MaxValue;
            stallSeconds = 0;
        }

        // MoveTo along a planned route: the walk heads for each waypoint in turn, the last being (x, y).
        public void MoveTo(float x, float y, bool faceAtEnd, float heading, List<float[]> route)
        {
            MoveTo(x, y, faceAtEnd, heading);
            Route = route;
        }

        public void TurnTo(float heading)
        {
            EndCapture();
            Task = ScriptTask.Turn;
            TargetHeading = heading;
            Seconds = 0;
        }

        public void TurnToward(float x, float y)
        {
            float dx = x - Mover.X, dy = y - Mover.Y;
            if (dx * dx + dy * dy < 1)
                return;
            TurnTo(PlayerMover.HeadingOf(dx, dy));
        }

        // Plays `clip` once (Capture); the clip's root motion moves the actor (HeroAnimator.RootMotionClip).
        // The capture is the queued override motion (+0x190, set by the Capture task step
        // ai_task_step_start_named_motion_entry_with_event_lists ai 0x1001e2a0, installed through game 0x5f6328 ->
        // ai 0x10007780), which ai_obj_select_next_motion (ai 0x10055440) installs with lead 0.0, not 40: the
        // transition offset is used up linearly by the clip's end even when its feet never lift (.rft travel 0,
        // e.g. the guard-stand captures MHRa1..3), so looping captures do not pile up foot offsets.
        public void PlayCapture(ClipRef clip)
        {
            Task = ScriptTask.Capture;
            Capture = clip;
            Mover.Speed = 0;
            Mover.State = MoveState.Idle;
            Anim.Player.Play(clip, 0);
            Anim.GaitStopped();
            Anim.RootMotionClip = clip; // the clip's root track carries the actor (the ferry jump lands on the jetty)
            Anim.RootFixedHeading = false;   // its heading channel turns the body (not a fight's fixed step heading)
            Seconds = 0;
        }

        public void Stop()
        {
            Task = ScriptTask.None;
            EngageLine = null;
            LeaveTo = null;   // a stopped exit walk does not leave the level
        }

        // Jumps the current task to its end state, as if it had played out (the speech key fast-forward and the
        // cutscene skip): a walk arrives (MoveC_1tel appears at its point), a turn faces its heading, a capture clip
        // ends with its whole root motion applied, a delay ends.
        public void Finish()
        {
            switch (Task)
            {
                case ScriptTask.Move:
                    if (TeleportAtEnd && WalkAfterTeleport)
                    {
                        Mover.X = AfterX;
                        Mover.Y = AfterY;
                        Mover.Heading = AfterHeading;
                        Teleports++;
                    }
                    else if (TeleportAtEnd)
                    {
                        Mover.X = TeleX;
                        Mover.Y = TeleY;
                        Mover.Heading = TeleHeading;
                        Teleports++;
                    }
                    else
                    {
                        Mover.X = TargetX;
                        Mover.Y = TargetY;
                        if (FaceAtEnd)
                            Mover.Heading = TargetHeading;
                    }
                    Mover.Speed = 0;
                    Mover.State = MoveState.Idle;
                    break;
                case ScriptTask.Turn:
                    Mover.Heading = TargetHeading;
                    break;
                case ScriptTask.Capture:
                    if (Anim != null && Anim.Player.Current == Capture && Capture != null)
                    {
                        if (Anim.RootMotionClip == Capture && !Anim.Player.Ended)
                        {
                            float f0, h0, s0, f1, h1, s1;
                            Anim.Player.SampleRoot(Anim.Player.Time, out f0, out h0, out s0);
                            Anim.Player.SampleRoot(Capture.FrameCount - 1, out f1, out h1, out s1);
                            float start = Mover.Heading - h0;
                            float sn = (float)Math.Sin(start), cs = (float)Math.Cos(start);
                            float df = f1 - f0, ds = s1 - s0;
                            Mover.MoveBy(df * sn - ds * cs, df * cs + ds * sn);
                            Mover.Heading = AnimationPlayer.NormalizeAngle(Mover.Heading + PlayerMover.AngleDiff(h1, h0));
                        }
                        Anim.RootMotionClip = null;
                        Anim.Player.Time = Capture.FrameCount - 1;
                        Anim.Player.Ended = true;
                    }
                    break;
            }
            Task = ScriptTask.None;
        }

        // The movement keys for this tick (camera yaw 0: Right = world x, Forward = -world y); advances the task.
        public MoveInput Drive(float dt)
        {
            MoveInput m = new MoveInput();
            Seconds += dt;
            switch (Task)
            {
                case ScriptTask.Move:
                    {
                        if (ChaseMover != null && (ChaseFighter == null || ChaseFighter.Alive()))
                        {
                            float cx = ChaseMover.X - Mover.X, cy = ChaseMover.Y - Mover.Y;
                            float cd = (float)Math.Sqrt(cx * cx + cy * cy);
                            if (cd > 1)
                            {
                                TargetHeading = PlayerMover.HeadingOf(cx, cy);
                                if (cd <= ChaseDistance)
                                {
                                    Task = FaceAtEnd ? ScriptTask.Turn : ScriptTask.None;
                                    return m;
                                }
                                TargetX = ChaseMover.X - cx / cd * ChaseDistance;
                                TargetY = ChaseMover.Y - cy / cd * ChaseDistance;
                            }
                        }
                        float dx = TargetX - Mover.X, dy = TargetY - Mover.Y;
                        float d = (float)Math.Sqrt(dx * dx + dy * dy);
                        // Blocked by another character standing at (or next to) the target: as close as it can get, so done
                        // (the original's go-to task replans around the body; two script points this close are one spot).
                        bool near = d <= 2 * Mover.Params.Radius + ArriveDistance;
                        bool blockedNear = Mover.Blocked && near;
                        // Sliding along an obstacle at the target counts too: MoveAndSlide keeps creeping a fraction
                        // of a unit, so Blocked stays false while the distance stops shrinking (Hammer's TDCapture
                        // stand point lies inside the eriv anvil's box: 20 s against it, playtest 2026-11-03).
                        if (d < stallBest - StallProgress)
                        {
                            stallBest = d;
                            stallSeconds = 0;
                        }
                        else
                            stallSeconds += dt;
                        bool stalledNear = near && stallSeconds > StallSeconds;
                        float mx = Mover.X - stuckX, my = Mover.Y - stuckY;
                        if (mx * mx + my * my >= StuckProgress * StuckProgress)
                        {
                            stuckX = Mover.X;
                            stuckY = Mover.Y;
                            stuckSeconds = 0;
                        }
                        else
                            stuckSeconds += dt;
                        bool stuck = stuckSeconds > StuckSeconds;
                        if (d <= ArriveDistance || blockedNear || stalledNear || stuck)
                        {
                            if (TeleportAtEnd)
                            {
                                Mover.X = TeleX;
                                Mover.Y = TeleY;
                                Mover.Heading = TeleHeading;
                                Mover.Speed = 0;
                                Teleports++;
                                Task = ScriptTask.None;
                                if (WalkAfterTeleport)
                                {
                                    // the second stage: on from the destination record to the point
                                    float ax = AfterX, ay = AfterY, ah = AfterHeading;
                                    List<float[]> r = AfterRoute;
                                    MoveTo(ax, ay, true, ah, r);
                                    TeleWalk = true;
                                }
                            }
                            else if (FaceAtEnd)
                                Task = ScriptTask.Turn;
                            else
                                Task = ScriptTask.None;
                            return m;
                        }
                        // Head for the current waypoint; pass it when close (the last one is the target itself).
                        float wx = dx, wy = dy, wd = d;
                        while (Route != null && RouteIndex < Route.Count - 1)
                        {
                            wx = Route[RouteIndex][0] - Mover.X;
                            wy = Route[RouteIndex][1] - Mover.Y;
                            wd = (float)Math.Sqrt(wx * wx + wy * wy);
                            if (wd > ArriveDistance)
                                break;
                            RouteIndex++;
                            wx = dx; wy = dy; wd = d;
                        }
                        m.Right = wx / wd;
                        m.Forward = -wy / wd;
                        m.Run = Run;
                        return m;
                    }
                case ScriptTask.Turn:
                    {
                        float err = PlayerMover.AngleDiff(TargetHeading, Mover.Heading);
                        float step = TurnRate * dt;
                        if (Fighter != null && Fighter.Locked)
                        {
                            // Lock holds the body, not the order: it ends after the time the turn takes, and the
                            // person keeps its heading (CombatSystem.Think puts it back every tick). The original's
                            // turn task compares the ai object's own heading, not the held body's.
                            // was: ai_action_step_turn_pick_closest_heading_sequence (ai 0x1001d980),
                            // ai_obj_release_list_if_flag (ai 0x10019550)
                            if (Seconds * TurnRate >= Math.Abs(err))
                                Task = ScriptTask.None;
                            return m;
                        }
                        if (Math.Abs(err) <= step)
                        {
                            Mover.Heading = TargetHeading;
                            Task = ScriptTask.None;
                        }
                        else
                            Mover.Heading += Math.Sign(err) * step;
                        return m;
                    }
                case ScriptTask.Delay:
                    if (Seconds >= DelaySeconds)
                        Task = ScriptTask.None;
                    return m;
                case ScriptTask.Capture:
                    if (Anim.Player.Current != Capture || Anim.Player.Ended)
                    {
                        // ai_obj_advance_anim_and_root_motion (0x10053f00) clamps to the last
                        // frame; ai_obj_select_next_motion (0x10055440, state 2) retains the
                        // forced capture until replaced. Completion releases the controller,
                        // not the pose: the next capture must blend from this held frame.
                        Anim.RootMotionClip = null;
                        Task = ScriptTask.None;
                    }
                    return m;
            }
            return m;
        }
    }
}

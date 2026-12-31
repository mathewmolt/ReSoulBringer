// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Animation;

namespace Soulbringer.Scripting
{
    // A person's controller (docs/mechanics/person-control.md): the ai.dll object in the person's controller slot
    // (render object +0x130). Direct commands (MoveC, Capture, LookAtTurn, Wander, DelayControl ...) replace the
    // slot; AddControl appends to it (a sequence); SequenceLoops / SequenceRandomlySelects set the sequence's mode;
    // AddFilter wraps the slot; SwitchOnSightOfPlayer / SwitchOnScriptFlag put a switch around it.
    // Tick answers "completed" (the ai.dll slot +0x10 query, ai_com_slot_query_replace); Restart is slot +4 (a
    // sequence restarts each entry it moves to).
    public abstract class ScriptControl
    {
        public virtual void Restart() { }

        // Advances the controller one tick; true once it has completed.
        public abstract bool Tick(ScriptWorld w, ScriptActor a, float dt);

        // The entry that runs now (a sequence's current one).
        // was: ai_obj_get_child_then_call_slot38 (ai 0x1000d5f0)
        public virtual ScriptControl Running() { return this; }

        public virtual string Describe() { return GetType().Name; }

        // The progress a replay of the building commands cannot restore (ControlRecord.State; rebuild save choice).
        public virtual void SaveState(List<float> s) { }
        public virtual void LoadState(List<float> s, ref int i) { }

        protected static float Next(List<float> s, ref int i) { return i < s.Count ? s[i++] : 0; }
    }

    // ai_value_ref_ctor (ai 0x1006ee60) + ai_playlist_advance_and_run_next (ai 0x1006ef10): mode 0 runs the list
    // once and completes after the last; 1 loops back to the first; 2 picks a random entry (misc_rand_range over
    // the whole list, the same one may repeat) after each completion. Loops and random sequences never complete.
    public class SequenceControl : ScriptControl
    {
        public List<ScriptControl> Items = new List<ScriptControl>();
        public int Mode;              // 0 once, 1 loops, 2 randomly selects
        public int Current;

        public override void Restart()
        {
            Current = 0;
            if (Items.Count > 0)
                Items[0].Restart();
        }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (Current < 0 || Current >= Items.Count)
                return true;
            if (!Items[Current].Tick(w, a, dt))
                return false;
            // one advance per tick, as the original (a list of instant controllers cannot spin)
            if (Mode == 1)
                Current = (Current + 1) % Items.Count;
            else if (Mode == 2)
                Current = w.RandomIndex(Items.Count);
            else
                Current++;
            if (Current >= Items.Count)
                return true;
            Items[Current].Restart();
            return false;
        }

        public override ScriptControl Running()
        {
            return Current >= 0 && Current < Items.Count ? Items[Current].Running() : null;
        }

        public override void SaveState(List<float> s)
        {
            s.Add(Current);
            foreach (ScriptControl c in Items)
                c.SaveState(s);
        }

        public override void LoadState(List<float> s, ref int i)
        {
            Current = (int)Next(s, ref i);
            if (Current >= 0 && Current < Items.Count)
                Items[Current].Restart();
            foreach (ScriptControl c in Items)
                c.LoadState(s, ref i);
        }

        public override string Describe()
        {
            return "Sequence(" + (Mode == 0 ? "once" : Mode == 1 ? "loops" : "random") + ", " + Items.Count + ")";
        }
    }

    // SwitchOnSightOfPlayer person sub / SwitchOnScriptFlag person flag sub: ai node vtable 0x1007c720, update
    // ai_obj_state_switch_slot_update_ret0 (ai 0x1000d7e0). Each tick the condition is tested: true runs `Sub`, false
    // runs `Normal`, so a guard turns back to its patrol once the hero is out of sight. Never completes.
    public class SwitchControl : ScriptControl
    {
        public ScriptControl Normal;
        public ScriptControl Sub;
        public string Flag;           // null: sight of the player
        public bool OnSub;

        public override void Restart()
        {
            if (Normal != null) Normal.Restart();
            if (Sub != null) Sub.Restart();
        }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            bool cond = Flag != null ? w.Engine.Flags.Has(Flag) : w.Sees(a);
            if (cond != OnSub)
            {
                // the other branch takes over the person's task
                a.TaskOwner = null;
                OnSub = cond;
            }
            ScriptControl c = cond ? Sub : Normal;
            if (c != null)
                c.Tick(w, a, dt);
            return false;
        }

        public override void SaveState(List<float> s)
        {
            s.Add(OnSub ? 1 : 0);
            if (Normal != null) Normal.SaveState(s);
            if (Sub != null) Sub.SaveState(s);
        }

        public override void LoadState(List<float> s, ref int i)
        {
            OnSub = Next(s, ref i) != 0;
            if (Normal != null) Normal.LoadState(s, ref i);
            if (Sub != null) Sub.LoadState(s, ref i);
        }

        public override string Describe()
        {
            return "Switch(" + (Flag ?? "sight") + ": " + (Normal != null ? Normal.Describe() : "-") + " / " + (Sub != null ? Sub.Describe() : "-") + ")";
        }
    }

    public enum FilterKind
    {
        CompletesOnSightOfPlayer,   // +0x1bc, ai vtbl 0x1007c934
        CompletesOnDamaged,         // +0x1b4
        CompletesOnScriptFlag,      // +0x29c
        Timeout,                    // +0x1c0
        DontGoFar,                  // +0x1b8, ai vtbl 0x1007c54c
        KeepPosition,               // +0x288
        KeepPositionD,              // +0x28c
        Permanent,                  // +0x2c4
        UntilSuccess,               // +0x2c8
        FailCompletes,              // +0x1b0
        FilterToStart,              // +0x360
    }

    // AddFilter person modifier [args]: wraps the person's controller.
    public class FilterControl : ScriptControl
    {
        public const float KeepNear = 24.0f, KeepFar = 200.0f;   // KeepPosition (ai 0x1002bc00): back to the point beyond 200 units (dist2 > 40000); near = arrival
        public ScriptControl Inner;
        public FilterKind Kind;
        public string Flag;
        public float Seconds, Elapsed;
        public float X, Y, Heading;
        // DontGoFar (ai_wrapper_step_toggle_clamped_pos_obj_by_distance_then_forward_slot18, ai 0x1002b550):
        // Near (+0x10): the walk home ends inside it; Far (+0x14): the leash; Threshold (+0x18) starts at Far and
        // after each walk home becomes Far + rand(0..1100). KeepPosition(D) use the same walk home with Near 24 and
        // a fixed Threshold of 200 (ai 0x1002bc00).
        public float Near, Far, Threshold;
        public MoveControl Home;
        // DontGoFar: whether the walk home exists (the filter's helper +0x1c, a go-to made with
        // ai_obj_ctor_clamped_pos ai 0x10020890). Home is its walk; it is kept after the helper is released so that
        // a helper made again while the person still walks home carries on with that walk.
        public bool Homing;
        // The original asks its controller where to go only when a clip ends (ai_obj_select_next_motion ai 0x10055440,
        // controller slot +0x24, from ai_entity_apply_root_motion ai 0x100543c0), while the filter's own test runs
        // every tick. So the child that steers is picked once per step: a walk clip, the gait alternating NORM walkr
        // (58 frames) and walkl (60 frames) at 120 frames/s, played at the rate the person's speed gives it (as
        // HeroAnimator.TickGait); other clips at rate 1. The step's end thus falls on no fixed tick of the helper's
        // every-other-tick cycle, as the original's clip ends do not.
        public static readonly float[] StepSeconds = { 58 / 120.0f, 60 / 120.0f };
        bool steerHome;
        float stepLeft;
        int stepFoot;
        int hpAtStart = -1;

        public override void Restart()
        {
            Elapsed = 0;
            hpAtStart = -1;
            Home = null;
            Homing = false;
            steerHome = false;
            stepLeft = 0;
            stepFoot = 0;
            if (Inner != null)
                Inner.Restart();
        }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            bool done = TickFilter(w, a, dt);
            // `Filter ... SetScriptFlagControl flag`: the flag node wraps the filter's end (setscriptflagcontrol
            // +0x294 wraps the slot it is given): the flag is set when the filter completes (gg_BrigSeesPlayer)
            FlagControl flag = Inner as FlagControl;
            if (done && flag != null)
                FlagControl.Raise(w, flag.Flag);
            return done;
        }

        bool TickFilter(ScriptWorld w, ScriptActor a, float dt)
        {
            Elapsed += dt;
            switch (Kind)
            {
                case FilterKind.CompletesOnSightOfPlayer:
                    if (w.Sees(a))
                        return true;
                    break;
                case FilterKind.CompletesOnDamaged:
                    if (a.Fighter != null)
                    {
                        if (hpAtStart < 0)
                            hpAtStart = a.Fighter.Hp;
                        if (a.Fighter.Hp < hpAtStart || !a.Fighter.Alive())
                            return true;
                    }
                    break;
                case FilterKind.CompletesOnScriptFlag:
                    if (w.Engine.Flags.Has(Flag))
                        return true;
                    break;
                case FilterKind.Timeout:
                    if (Elapsed >= Seconds)
                        return true;
                    break;
                case FilterKind.DontGoFar:
                    if (TickDontGoFar(w, a, dt))
                        return false;
                    break;
                case FilterKind.KeepPosition:
                case FilterKind.KeepPositionD:
                    {
                        // back to the point once farther than 200 (ai 0x1002bc00: dist2 > 40000, a fixed constant
                        // 0x1007dfa4; no random part, unlike DontGoFar's threshold)
                        float dx = a.Mover.X - X, dy = a.Mover.Y - Y;
                        float d = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (Home == null && d > Threshold)
                        {
                            Home = new MoveControl(X, Y, Kind == FilterKind.KeepPositionD, Heading, false);
                            Home.Restart();
                        }
                        else if (Home != null && d < Near && Kind != FilterKind.KeepPositionD)
                        {
                            Home = null;
                            a.Stop();
                            a.TaskOwner = null;
                        }
                        if (Home != null)
                        {
                            if (Home.Tick(w, a, dt))
                            {
                                Home = null;
                                a.TaskOwner = null;
                            }
                            return false;
                        }
                        break;
                    }
            }
            if (Inner == null || Inner is FlagControl)
                return false;   // only the filter's own condition ends it (WaitUntilDamaged)
            bool done = Inner.Tick(w, a, dt);
            if (done && (Kind == FilterKind.Permanent || Kind == FilterKind.KeepPosition || Kind == FilterKind.KeepPositionD))
            {
                Inner.Restart();
                return false;
            }
            return done;
        }

        // DontGoFar's tick; true while the walk home steers (the inner controller waits).
        // was: ai_wrapper_step_toggle_clamped_pos_obj_by_distance_then_forward_slot18 (ai 0x1002b550), the filter's
        // completion query ai_com_obj_refresh_or_release_slot (ai 0x1000d120) and its steering
        // ai_obj_dispatch_by_predicate (ai 0x1000d1a0)
        bool TickDontGoFar(ScriptWorld w, ScriptActor a, float dt)
        {
            float dx = a.Mover.X - X, dy = a.Mover.Y - Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            // The helper, every tick: made when the person is farther than the threshold, released (and the
            // threshold drawn again) once it is closer than Near. With WanderNotFar's defaults (near 15 cells, far 5)
            // Near is the larger radius: the helper made beyond the threshold is released the next tick and made again
            // the tick after, as long as the person stays beyond the threshold.
            if (!Homing)
            {
                if (d > Threshold)
                {
                    Homing = true;
                    // a new helper; the walk home still in progress is the same walk (no new plan, no new order)
                    if (Home == null || a.TaskOwner != Home || a.Task != ScriptTask.Move)
                    {
                        Home = new MoveControl(X, Y, false, 0, false);
                        Home.Restart();
                    }
                }
            }
            else if (d < Near)
            {
                Threshold = Far + w.RandomFloat(1100.0f);
                Homing = false;
            }
            // The steering, once per step: the walk home while the helper exists at the step's start, else the inner
            // controller. A walk home whose helper was released during the step runs to the step's end (the
            // original's clip plays out); one made during an inner step waits for the step's end.
            stepLeft -= dt * StepRate(a.Mover);
            if (stepLeft <= 1e-4f)
            {
                stepFoot = 1 - stepFoot;
                stepLeft += StepSeconds[stepFoot];
                if (stepLeft <= 0)
                    stepLeft = StepSeconds[stepFoot];
                steerHome = Homing;
            }
            if (!steerHome)
                return false;
            if (Homing && Home.Tick(w, a, dt))
            {
                // the walk home completed: the helper is released without a new threshold (ai_release_slot
                // ai 0x100180e0 from the completion query ai 0x1000d120)
                Homing = false;
                a.TaskOwner = null;
            }
            return true;
        }

        // The playback rate of the person's current clip: the gait's follows its speed (HeroAnimator.TickGait).
        static float StepRate(Soulbringer.Actors.PlayerMover m)
        {
            if (m.State != Soulbringer.Actors.MoveState.Walk && m.State != Soulbringer.Actors.MoveState.Run)
                return 1.0f;
            float clipSpeed = m.State == Soulbringer.Actors.MoveState.Run ? m.Params.RunSpeed : m.Params.WalkSpeed;
            return Math.Max(0.3f, Math.Min(2.0f, m.Speed / clipSpeed));
        }

        public override void SaveState(List<float> s)
        {
            s.Add(Elapsed);
            s.Add(Threshold);
            if (Inner != null) Inner.SaveState(s);
        }

        public override void LoadState(List<float> s, ref int i)
        {
            Elapsed = Next(s, ref i);
            Threshold = Next(s, ref i);
            if (Kind == FilterKind.KeepPosition || Kind == FilterKind.KeepPositionD)
                Threshold = Far;   // fixed 200; older sidecars carry a drawn threshold
            if (Inner != null) Inner.LoadState(s, ref i);
        }

        public override string Describe() { return "Filter(" + Kind + ", " + (Inner != null ? Inner.Describe() : "-") + ")"; }
    }

    // A leaf: a walk to a point (MoveC / MoveCDir, EngagePoint, Engage, the DontGoFar walk home).
    public class MoveControl : ScriptControl
    {
        public float X, Y, Heading;
        public bool Face, Run;
        public string Target;         // Engage: walk toward a person or point by name
        public float Within;          // stop this short of the target (Engage)
        public bool SetsWalkType;     // MoveC / MoveCDir: Run becomes the person's way of walking (ScriptActor.Runs)
        bool started;

        public MoveControl(float x, float y, bool face, float heading, bool run)
        {
            X = x; Y = y; Face = face; Heading = heading; Run = run;
        }

        public override void Restart() { started = false; }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (started && a.TaskOwner == this)
            {
                if (a.Task != ScriptTask.None)
                    return false;
                a.Mover.Params.NoClip = false;
                if (a.Fighter != null)
                {
                    a.Fighter.HomeX = a.Mover.X;   // the post follows a scripted walk (the eriv spider's cave)
                    a.Fighter.HomeY = a.Mover.Y;
                    a.Fighter.HomeHeading = a.Mover.Heading;
                }
                return true;
            }
            float x = X, y = Y, h = Heading;
            if (Target != null)
            {
                float th;
                if (!w.WhereIs(Target, out x, out y, out th))
                    return true;
                float tx = x, ty = y;
                float dx = x - a.Mover.X, dy = y - a.Mover.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                h = d > 1 ? Soulbringer.Actors.PlayerMover.HeadingOf(dx, dy) : a.Mover.Heading;
                started = true;
                a.TaskOwner = this;
                if (d <= Within)
                {
                    if (Face)
                        a.TurnTo(h);
                    else
                        a.Stop();
                    return false;
                }
                x -= dx / d * Within;
                y -= dy / d * Within;
                float sx, sy;
                if (w.Play.Collision.Overlaps(x, y, a.Mover.Params.Radius)
                    && StopOnRoute(w.Play.Collision, w.Route(a, tx, ty, true), a.Mover.X, a.Mover.Y, tx, ty, Within, a.Mover.Params.Radius, out sx, out sy))
                {
                    x = sx;
                    y = sy;
                    h = Soulbringer.Actors.PlayerMover.HeadingOf(tx - x, ty - y);
                }
            }
            started = true;
            a.TaskOwner = this;
            if (w.Engine.Skipping)
            {
                a.Mover.X = x;
                a.Mover.Y = y;
                if (Face) a.Mover.Heading = h;
                a.Stop();
                return false;
            }
            if (SetsWalkType)
                a.Runs = Run;
            a.Run = Target != null ? a.Runs : Run;
            a.MoveTo(x, y, Face, h, w.Route(a, x, y, true));
            if (Target != null && !Face)
                w.Chase(a, Target, Within);   // Engage, not EngagePoint
            a.BeginScriptNoClip();   // scripted walks follow the authored path (as the hero's)
            return false;
        }

        // The first clear spot within `within` of the target along the planned route. The straight line to the target may
        // end inside something solid: shadow1's `EngagePoint P pASSN_F_START 250` from behind Curt's bar put the hero on
        // top of it (playtest 2026-12-14). The original's go-to follows its planned path and moves a stop that
        // collides to the nearest clear spot (ai 0x100216a0, 0x10020db0).
        public static bool StopOnRoute(Soulbringer.Physics.CollisionWorld world, System.Collections.Generic.List<float[]> route,
            float fromX, float fromY, float tx, float ty, float within, float radius, out float x, out float y)
        {
            const float Step = 16;
            x = fromX;
            y = fromY;
            if (route == null)
                return false;
            foreach (float[] p in route)
            {
                float lx = p[0] - x, ly = p[1] - y;
                float len = (float)Math.Sqrt(lx * lx + ly * ly);
                int steps = (int)Math.Ceiling(len / Step);
                float ox = x, oy = y;
                for (int i = 1; i <= steps; i++)
                {
                    x = ox + lx * i / steps;
                    y = oy + ly * i / steps;
                    float dx = tx - x, dy = ty - y;
                    if (dx * dx + dy * dy <= within * within && !world.Overlaps(x, y, radius))
                        return true;
                }
            }
            return false;
        }

        public override string Describe() { return "Move(" + (Target ?? ((int)X + "," + (int)Y)) + ")"; }
    }

    // A running direct Engage as the first entry of the sequence an AddControl made of it (ScriptActor.AppendControl):
    // the walk was started by ScriptWorld.EngageStart; completes when it has ended. A load builds a MoveControl from the
    // recorded line instead.
    public class EngageControl : ScriptControl
    {
        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            return a.TaskOwner != this || a.Task == ScriptTask.None;
        }

        public override string Describe() { return "Engage"; }
    }

    // LookAtTurn / Face (turn once, completes); LookAtTurnFollow (keeps facing, never completes).
    public class TurnControl : ScriptControl
    {
        public string Target;
        public bool Follow;
        bool started;

        public override void Restart() { started = false; }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            float x, y, h;
            if (!w.WhereIs(Target, out x, out y, out h))
                return true;
            if (!Follow && started && a.TaskOwner == this)
                return a.Task == ScriptTask.None;
            float dx = x - a.Mover.X, dy = y - a.Mover.Y;
            if (dx * dx + dy * dy < 1)
                return !Follow;
            float want = Soulbringer.Actors.PlayerMover.HeadingOf(dx, dy);
            if (Follow && a.TaskOwner == this && a.Task == ScriptTask.Turn)
            {
                a.TargetHeading = want;
                return false;
            }
            if (Follow && Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(want, a.Mover.Heading)) < 0.05f)
            {
                a.TaskOwner = this;
                if (a.Task == ScriptTask.Move)
                    a.Stop();
                return false;
            }
            started = true;
            a.TaskOwner = this;
            if (w.Engine.Skipping)
            {
                a.Mover.Heading = want;
                a.Stop();
                return !Follow;
            }
            a.TurnTo(want);
            return false;
        }

        public override string Describe() { return (Follow ? "LookAtTurnFollow(" : "LookAtTurn(") + Target + ")"; }
    }

    // LookAt / LookAtFollow: only the upper body turns, half the way to the target and at most 30 degrees; the hips and
    // legs keep their heading. LookAt completes as soon as it is near (the body straightens again), LookAtFollow never.
    // was: the task 0x1007cb98, step ai_task_step_pitch_toward_member4_target (ai 0x100179d0); Follow = the wrapper
    // 0x1007cc68 (ai 0x10008260)
    public class GlanceControl : ScriptControl
    {
        public const float Share = 0.5f;   // 0x1007d2cc
        public string Target;
        public bool Follow;

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            float x, y, h;
            if (a.Anim == null || !w.WhereIs(Target, out x, out y, out h))
                return true;
            if (a.Task != ScriptTask.None)
                a.Stop();
            float dx = x - a.Mover.X, dy = y - a.Mover.Y;
            if (dx * dx + dy * dy < 1)
                return !Follow;
            float want = Soulbringer.Actors.PlayerMover.HeadingOf(dx, dy);
            float offset = Soulbringer.Actors.PlayerMover.AngleDiff(want, a.Mover.Heading + a.Anim.DrawnTurn());
            return a.Anim.GlanceToward(offset * Share, dt) && !Follow;
        }

        public override string Describe() { return (Follow ? "LookAtFollow(" : "LookAt(") + Target + ")"; }
    }

    // Capture person clip / TDCapture: plays the clip once; completes at its end (a missing clip completes at once).
    public class CaptureControl : ScriptControl
    {
        public string Clip;
        public ScriptWorld.CaptureNotify Notify;   // TDCapture's notify frames: registered on start
        public float Heading = float.NaN;          // TDCapture: face the point's angle first
        public MoveControl Walk;                   // TDCapture: walk to the point first (when farther than WalkFrom)
        public const float WalkFrom = 64.0f;
        bool started, walking;

        public override void Restart()
        {
            started = false;
            walking = false;
            if (Walk != null)
                Walk.Restart();
        }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (!started && Walk != null)
            {
                if (!walking)
                {
                    float dx = Walk.X - a.Mover.X, dy = Walk.Y - a.Mover.Y;
                    walking = dx * dx + dy * dy > WalkFrom * WalkFrom;
                    if (!walking)
                        goto play;
                }
                if (!Walk.Tick(w, a, dt))
                    return false;
                walking = false;
            }
        play:
            if (started)
            {
                if (Notify != null && w.NotifyRunning(Notify))
                    return false;
                return a.TaskOwner != this || a.Task == ScriptTask.None;
            }
            started = true;
            if (!float.IsNaN(Heading))
                a.Mover.Heading = Heading;
            if (Notify != null)
                w.StartNotify(Notify, a);
            if (w.Engine.Skipping)
                return Notify == null;
            ClipRef clip = w.CaptureClip(Clip);
            if (clip == null)
                return Notify == null;
            a.PlayCapture(clip);
            a.TaskOwner = this;
            if (Notify != null)
                Notify.Clip = clip;
            return false;
        }

        public override string Describe() { return "Capture(" + Clip + ")"; }
    }

    // PlayChopCapture (lilith.s MeetLilithAgain only): into the first weapon stance (COMB1) and that stance's first
    // strike, with whatever the hand holds. Seen in the original on 2026-12-30: Lilith strikes with empty hands (her
    // DrawSword finds no held item) and waits for the fight in the stance.
    // Rebuild: these clips are of the person's own type (Lilith: mcap/FEMALE); then back to standing, because persons
    // stand and walk with the male clips, whose COMB1 stance pulls her dress out of shape.
    // was: ai 0x1000b580 (actor, 1, 0) -> task step ai 0x1001e2a0
    public class ChopControl : ScriptControl
    {
        const string Rest = "norm", Stance = "comb1";
        MotionLibrary clips;
        int step;

        public override void Restart()
        {
            step = 0;
        }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (step > 0 && a.TaskOwner == this && a.Task != ScriptTask.None)
                return false;
            if (w.Engine.Skipping || !a.Anim.Library.IsHumanoid || step == 3 || (step > 0 && a.TaskOwner != this))
                return true;
            if (clips == null)
            {
                bool woman = a.Fighter != null && a.Fighter.Profile != null && a.Fighter.Profile.Ints[0] == 1;
                clips = woman ? new MotionLibrary(w.Play.Files, "female") : a.Anim.Library;
            }
            string strike = clips.FirstStrike(Stance);
            if (strike == null)
                return true;
            ClipRef clip = step == 0 ? clips.Resolve(Rest, Stance, false)
                : step == 1 ? clips.Resolve(Stance, strike, false) : clips.Resolve(Stance, Rest, false);
            if (clip == null)
                return true;
            step++;
            a.PlayCapture(clip);
            a.TaskOwner = this;
            return false;
        }

        public override string Describe() { return "PlayChopCapture"; }
    }

    // DelayControl a b: completes a + rand(0..b) AI seconds (game time) after it starts; a restart draws again.
    // was: ai_obj_init_pair (ai 0x10017e20), ai_rand_deadline_expired (ai 0x10017e40)
    public class DelayControl : ScriptControl
    {
        public float Base, Random;
        float left = -1;

        public override void Restart() { left = -1; }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (left < 0)
            {
                left = Base + w.RandomFloat(Random);
                a.TaskOwner = this;
                if (a.Task == ScriptTask.Move)
                    a.Stop();
                return left <= 0 || w.Engine.Skipping;
            }
            left -= dt;
            return left <= 0 || w.Engine.Skipping;
        }

        public override void SaveState(List<float> s) { s.Add(left); }
        public override void LoadState(List<float> s, ref int i) { left = Next(s, ref i); }

        public override string Describe() { return "Delay(" + Base + "+" + Random + ")"; }
    }

    // SetScriptFlagControl flag: sets the flag and completes (at its turn in a sequence).
    // The game passes value 0 (script_handler_person_control_commands 0x5c4130: interface +0x294 with (tag, 0)); the
    // tag node (ai 0x1000b860, vtable 0x1007d08c) forwards (tag, 0) to the host's +0x168 = flags_add_to_global
    // (0x533ca0) -> flags_add: the flag is created with 0, an existing flag keeps its value. diamond.s relies on it:
    // `VIG DRBrig06 ONESEC && gd_DI_BRIG_06_ATTACK=0` then `AddTo ... 1` + `AttackDemo2 DI_BRIG_06`.
    public class FlagControl : ScriptControl
    {
        public string Flag;

        public static void Raise(ScriptWorld w, string flag)
        {
            w.Engine.Flags.Add(flag, 0);
        }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            Raise(w, Flag);
            return true;
        }

        public override string Describe() { return "SetFlag(" + Flag + ")"; }
    }

    // SynchronizeWith person partner: waits until the partner has come to its own SynchronizeWith for this person; then
    // both go on (mine.s AsmodeusSpeaks: P tosses the ore as ASMODEUS holds out the hand).
    // was: ai_trigger_poll_child_event (ai 0x10017f20), ai_obj_match_query_latch (ai 0x10017ef0)
    public class SynchronizeControl : ScriptControl
    {
        public string Partner;
        bool met;

        public override void Restart() { met = false; }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            ScriptActor p = w.Actor(Partner);
            // Rebuild: a partner with nothing left to do never comes. The original would wait for good; here a wait cut
            // short by the speech key can leave one of the two behind.
            if (met || w.Engine.Skipping || p == null || p.Control == null || p.ControlDone)
            {
                met = false;
                return true;
            }
            SynchronizeControl other = p.Control.Running() as SynchronizeControl;
            if (other == null || !string.Equals(other.Partner, a.Name, StringComparison.OrdinalIgnoreCase))
                return false;
            other.met = true;
            return true;
        }

        public override string Describe() { return "SynchronizeWith(" + Partner + ")"; }
    }

    // Controllers that complete at once in the rebuild (NotificationControl ...).
    public class DoneControl : ScriptControl
    {
        public string Name;
        public override bool Tick(ScriptWorld w, ScriptActor a, float dt) { return true; }
        public override string Describe() { return "Done(" + Name + ")"; }
    }

    // AttackDemo, AttackDemo2, MeleeAttack(BLands), Static*, *AttackOnSight, AttackDemoIfProvoked ...: the person
    // turns hostile and the combat brain (CombatSystem) fights; completes when the person is dead.
    public class AttackControl : ScriptControl
    {
        public string Name;
        bool started;
        public override void Restart() { started = false; }
        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (a.Fighter == null)
                return true;
            a.Fighter.Hostile = true;
            // MeleeAttack / StaticMeleeAttack(BLands) go for the nearest enemy person (persons of both sides get
            // it: rockpass HR_BRIG_04 kills HR_FARMER_5, mires2 LAEN fights MIRE_EVIL_0n); see CombatSystem.Enemy
            bool people = Name != null && Name.IndexOf("MeleeAttack", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!started)
            {
                // a new attack controller: a MeleeAttack* person picks its foe afresh (CombatSystem.Enemy)
                started = true;
                a.Runs = false;   // ai_action55_update_build_approach_step_lists (ai 0x10029940) sets +0x44 to walk
                a.Fighter.MeleeFoe = null;
                a.Fighter.MeleeFoeDown = false;
                a.Fighter.LastHitBy = null;
            }
            a.Fighter.FightsPeople = people;
            a.Fighter.Static = Name != null && Name.StartsWith("Static", StringComparison.OrdinalIgnoreCase);
            return !a.Fighter.Alive();
        }
        public override string Describe() { return "Attack(" + Name + ")"; }
    }

    // Wander / WanderNotFar / RestrictedWander* / WanderInRectangle: an endless walk from random point to random
    // point with no pause (ai_obj_refresh_random_vertex_path ai 0x10021600 builds the next random path the moment
    // the last one ends). The original's path is up to 10 random hops over the pathfind.tyy vertex graph
    // (ai_nav_build_random_vertex_path ai 0x10021220); the rebuild has no vertex graph and picks a random point
    // 256..1024 units away (inside the rectangle for WanderInRectangle) and walks the planner's route there.
    public class WanderControl : ScriptControl
    {
        public const float MinLeg = 256.0f, MaxLeg = 1024.0f, LegTimeout = 8.0f;
        public List<int[]> Rects;     // WanderInRectangle: x0 y0 x1 y1 rectangles (null: anywhere)
        float legSeconds;

        public const int MaxHops = 10;
        float legLimit = LegTimeout;
        Soulbringer.Formats.Level.PathfindGraph failedGraph;
        Soulbringer.Physics.CollisionSnapshot failedCollision;
        float failedX, failedY, failedRadius;
        public int GraphSearches;   // diagnostic count, not save state

        List<float[]> FindGraphPath(ScriptWorld w, ScriptActor a)
        {
            Soulbringer.Formats.Level.PathfindGraph g = w.Graph();
            if (failedCollision != null && failedGraph == g && failedX == a.Mover.X && failedY == a.Mover.Y
                && failedRadius == a.Mover.Params.Radius && failedCollision.Matches(w.Play.Collision))
                return null;
            GraphSearches++;
            List<float[]> path = GraphPath(w, a);
            failedCollision = null;
            if (path == null)
            {
                // No random draw occurs in GraphPath when no vertex is reachable. Reuse that failure while
                // its inputs are unchanged; still run PickPoint every tick with the same random sequence.
                failedGraph = g;
                failedX = a.Mover.X; failedY = a.Mover.Y;
                failedRadius = a.Mover.Params.Radius;
                failedCollision = new Soulbringer.Physics.CollisionSnapshot(w.Play.Collision);
            }
            return path;
        }

        // The walk in progress (the component's path, ai +0x90): kept while another order has the person (a
        // DontGoFar walk home), so the wander carries on along it afterwards; a new one only once it is walked
        // (ai_obj_refresh_random_vertex_path ai 0x10021600 builds only when the path is empty).
        bool walking;
        float walkX, walkY;
        List<float[]> walkRoute;   // null: a straight leg
        int walkIndex;             // the person's waypoint on it when the wander last steered

        public override void Restart()
        {
            legSeconds = 0;
            walking = false;
            walkRoute = null;
        }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            legSeconds += dt;
            if (a.TaskOwner == this)
            {
                if (a.Task == ScriptTask.Move && legSeconds < legLimit)
                {
                    walkIndex = a.RouteIndex;
                    return false;
                }
                walking = false;   // walked (or given up): the next one
            }
            else if (walking && legSeconds < legLimit && Resume(w, a))
                return false;
            walking = false;
            List<float[]> path = Rects == null ? FindGraphPath(w, a) : null;
            if (path != null)
            {
                float[] end = path[path.Count - 1];
                legSeconds = 0;
                legLimit = LegTimeout * path.Count;
                Walk(a, end[0], end[1], path, 0);
                return false;
            }
            legLimit = LegTimeout;
            float x, y;
            if (!PickPoint(w, a, out x, out y))
                return false;
            legSeconds = 0;
            Walk(a, x, y, w.Route(a, x, y, false), 0);
            return false;
        }

        void Walk(ScriptActor a, float x, float y, List<float[]> route, int index)
        {
            walking = true;
            walkX = x;
            walkY = y;
            walkRoute = route;
            walkIndex = index;
            a.TaskOwner = this;
            a.Run = a.Runs;
            a.Mover.Params.NoClip = false;
            a.MoveTo(x, y, false, a.Mover.Heading, route);
            a.RouteIndex = index;
        }

        // Back onto the walk in progress from wherever the person is now: straight to its next point when the line is
        // clear, else by the planner's route to that point (the original re-plans its local path to the path's
        // current vertex, ai_task_step_revalidate_path ai 0x10020470). False: no way back, a new walk is drawn.
        bool Resume(ScriptWorld w, ScriptActor a)
        {
            bool onRoute = walkRoute != null && walkIndex < walkRoute.Count;
            float nx = onRoute ? walkRoute[walkIndex][0] : walkX, ny = onRoute ? walkRoute[walkIndex][1] : walkY;
            if (w.Play.Collision == null
                || Soulbringer.Physics.PathPlanner.Clear(w.Play.Collision, a.Mover.X, a.Mover.Y, nx, ny, a.Mover.Params.Radius))
            {
                Walk(a, walkX, walkY, walkRoute, walkIndex);
                return true;
            }
            List<float[]> lead = w.Route(a, nx, ny, false);
            if (lead == null)
                return false;
            if (onRoute)
                for (int i = walkIndex + 1; i < walkRoute.Count; i++)
                    lead.Add(walkRoute[i]);
            Walk(a, walkX, walkY, lead, 0);
            return true;
        }

        // ai_nav_build_random_vertex_path (ai 0x10021220): first a random graph vertex in clear sight of the person
        // (ai_path_pick_random_vertex_from_endpoints ai 0x10062f50), then up to 9 more hops each to a random
        // neighbour of the last vertex other than the one before (ai_path_pick_random_next_vertex ai 0x10033210;
        // the original's turn-side rule, ai 0x10032a40, is not ported). Null: no graph / no vertex in sight.
        public static List<float[]> GraphPath(ScriptWorld w, ScriptActor a)
        {
            Soulbringer.Formats.Level.PathfindGraph g = w.Graph();
            if (g == null)
                return null;
            List<int> seen = new List<int>();
            for (int v = 2; v < g.VertexCount; v++)
            {
                if (!g.Has(v) || g.Neighbours[v].Count == 0)
                    continue;
                float dx = g.X[v] - a.Mover.X, dy = g.Y[v] - a.Mover.Y;
                if (dx * dx + dy * dy < 32 * 32)
                    continue;
                if (w.Walkable(a, g.X[v], g.Y[v]))
                    seen.Add(v);
            }
            if (seen.Count == 0)
                return null;
            List<float[]> path = new List<float[]>();
            int prev = -1, cur = seen[w.RandomIndex(seen.Count)];
            path.Add(new float[] { g.X[cur], g.Y[cur] });
            List<int> cand = new List<int>();
            for (int hop = 1; hop < MaxHops; hop++)
            {
                cand.Clear();
                foreach (int u in g.Neighbours[cur])
                    if (u != prev && u != cur)
                        cand.Add(u);
                if (cand.Count == 0)
                    break;
                prev = cur;
                cur = cand[w.RandomIndex(cand.Count)];
                path.Add(new float[] { g.X[cur], g.Y[cur] });
            }
            return path;
        }

        bool PickPoint(ScriptWorld w, ScriptActor a, out float x, out float y)
        {
            for (int tries = 0; tries < 8; tries++)
            {
                if (Rects != null && Rects.Count > 0)
                {
                    int[] r = Rects[w.RandomIndex(Rects.Count)];
                    x = Math.Min(r[0], r[2]) + w.RandomFloat(Math.Abs(r[2] - r[0]));
                    y = Math.Min(r[1], r[3]) + w.RandomFloat(Math.Abs(r[3] - r[1]));
                }
                else
                {
                    float ang = w.RandomFloat((float)(2 * Math.PI));
                    float len = MinLeg + w.RandomFloat(MaxLeg - MinLeg);
                    x = a.Mover.X + (float)Math.Sin(ang) * len;
                    y = a.Mover.Y + (float)Math.Cos(ang) * len;
                }
                if (w.Walkable(a, x, y))
                    return true;
            }
            x = a.Mover.X;
            y = a.Mover.Y;
            return false;
        }

        public override string Describe() { return Rects != null ? "WanderInRectangle" : "Wander"; }
    }

    // RunAwayFrom person|point (+0x180 / +0x184, flee task ai 0x100223e0): runs 2500 units away from the source,
    // then completes (ai 0x10022c20). The original's up-to-10 nav hops away from the source are a straight run here.
    public class RunAwayControl : ScriptControl
    {
        public const float FleeDistance = 2500.0f;   // flee task +0x78 = 2500 x agent+0x1c (ai 0x1001f3c0; the scale assumed 1)
        public string From;
        MoveControl run;

        public override void Restart() { run = null; }

        public override bool Tick(ScriptWorld w, ScriptActor a, float dt)
        {
            if (run == null)
            {
                float x, y, h;
                if (!w.WhereIs(From, out x, out y, out h))
                    return true;
                float dx = a.Mover.X - x, dy = a.Mover.Y - y;
                float d = Math.Max(1, (float)Math.Sqrt(dx * dx + dy * dy));
                run = new MoveControl(a.Mover.X + dx / d * FleeDistance, a.Mover.Y + dy / d * FleeDistance, false, 0, true);
            }
            return run.Tick(w, a, dt);
        }

        public override string Describe() { return "RunAwayFrom(" + From + ")"; }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Actors
{
    // Chooses the hero's clips from the movement state and plays them (docs/mechanics/animation.md B1/B3):
    // walk = the NORM base gait walkr, <flip>walkr, ...; run = the RUN gait (<flip>walkl, walkl); stopping plays
    // the stop clip of the foot that is next and then holds its last frame. The clip rate follows the ground
    // speed (speed / clip speed at rate 1) so the feet do not slide; stop/idle clips play at the Speed-stat rate.
    public class HeroAnimator : IAnimationEvents
    {
        public const int Points = MotionLibrary.HumanoidPoints;
        public const float SwayTau = 1.0f;   // s; the course follows the mean of the accumulated clip heading

        public MotionLibrary Library;
        public AnimationPlayer Player = new AnimationPlayer();
        public int SpeedStat = 10;            // GameObj attr[6]; R22 open: the hero's value at game start
        public int Footsteps;                 // count of footstep events (debug/scripted runs)
        public float LastFootX, LastFootY;    // world position of the last landed foot
        // Combat layer (docs/mechanics/combat-melee.md): a one-shot action clip (draw, undraw, attack, hit
        // reaction, death) overrides the gait; the stance set's `norm` loops as the idle when a weapon is drawn.
        public string Stance = "norm";        // motion set of the idle: norm, comb1, comb2, staff
        public ClipRef Action;                // playing action clip, null when none
        public int ActionHit = -1;            // frame of the action's event (hit frame, draw/undraw switch)
        public bool ActionHitFired;           // the event frame was crossed this action
        public bool HitThisTick;              // ... during the last Tick
        public bool ActionDone;               // the action ended during the last Tick
        public bool HoldLast;                 // keep the action's last frame (death)
        public bool Held;                     // an mcap "freeze" body: the action's frame never advances
        public float HeldDrop;                // OB-023: a Held pose is drawn this much lower (OriginalBugFixes.FloatingBodyDrop)
        public float ActionRate = 0;          // > 0 overrides the stat rate for the action
        // Root motion: while set, the clip's root track (forward, sideways, heading) moves the mover each tick, as
        // ai.dll's ai_entity_apply_root_motion (ai 0x100543c0) does for captured moves (script Capture/TDCapture:
        // the eriv ferry jump MV1a3 travels 228 units onto the jetty). Gait clips keep the movement code in charge.
        public ClipRef RootMotionClip;       // the clip whose root track moves the mover (null: none)
        // Attack, defence and pick clips: the heading stays RootHeading for the whole clip and the root's
        // forward/sideways change is rotated by it, as ai_entity_apply_root_motion does between clip boundaries
        // (docs/mechanics/animation.md A4); the heading channel turns only the drawn body (ActionYaw).
        public bool RootFixedHeading;
        public float RootHeading;
        // World offset spread evenly over a RootFixedHeading clip, on top of its root track: the clip ends that much
        // nearer its place (ai actor +0x188 / +0x18c, the rotated-offset wrapper ai 0x10046c10).
        public float RootOffsetX, RootOffsetY;
        // The action's points are turned by the clip's heading channel (relative to its first frame), also while its last
        // frame is held: a clip stores its points in the frame of its own yaw, the hips always square to it, and that
        // yaw runs to 1.7 rad in an attack (STAFF ATM1 at the hit frame 1.35: without it the thrust went past the
        // target's side) and by up to 190 degrees in a pick (pickl frames 114..198, the hand was behind the hero).
        // Set after PlayAction, with RootFixedHeading (PickAction, the hit reaction); PlayCombat does it itself.
        // was: the pose angle of ai_obj_update_cached_pose (ai 0x100023e0): ai_obj_angle_0_2pi (ai 0x10054700) =
        // heading + root channel 1 at the frame, which ai_body_compute_joint_positions_on_ground (ai 0x10033f40) adds
        public bool ActionYaw
        {
            get { return Player.DrawHeading; }
            set { Player.DrawHeading = value; }
        }
        // The glance: the upper body's turn off the hips (radians), steered by GlanceToward and straightened again by the
        // first Tick nobody steers it. Head, neck, shoulders, arms and held weapons turn; pelvis and legs do not.
        // was: ai actor +0xf8, steered flag 0x100aa0ec, point set 0x1007e250 (ai_body_compute_joint_positions_on_ground
        // ai 0x10033f40)
        public float Glance;
        bool glanceSteered;
        public const float GlanceRate = 0.26177165f;      // rad per second of game time (0x1007df74), 15 degrees
        public const float GlanceLimit = 0.5235433f;      // 0x1007dedc / 0x1007ded8, 30 degrees to either side
        public const float GlanceTolerance = 0.26177165f;
        public const float GlanceReturnRate = 1.7156112f; // 1000 * 0.142 * 0.0120817689 (ai 0x10053570)
        // A blow's push: the upper body's shift (x, height, y; units) off its place, of the points that Glance turns. It
        // halves every second of game time. Humanoids only.
        // was: ai actor +0xfc (set) and +0x100..+0x108; ai_obj_update_frame_sweep_hit (ai 0x10002490) sets it
        public Vec3 Push;
        MoveState state = MoveState.Idle;
        bool running;
        int parity;                           // 0: next step is walkr, 1: <flip>walkr
        float swayCentre;                     // smoothed Player.Sway
        float[] local = new float[Points * 3];
        // Pose of the last Update: world points in render order (x east, height, y south).
        public Vec3[] World = new Vec3[Points];
        float poseX, poseY, poseHeading;

        public HeroAnimator(MotionLibrary library)
        {
            Library = library;
            if (!Library.IsHumanoid)
            {
                local = new float[Library.PointCount() * 3];
                World = new Vec3[Library.PointCount()];
            }
            PlayStart();
        }

        // The first pose: a humanoid holds the end of its stop clip; a spider, kraken or tentacle starts its step clip.
        void PlayStart()
        {
            if (Library.IsDriven)
            {
                Player.Play(Library.Resolve("norm", "step", false), 0);
                Player.Time = 0;
                return;
            }
            Player.Play(Library.Resolve("norm", "stopl", false), 0);
            Player.Time = Library.IsSpider ? 0 : Player.Current.FrameCount - 1;
        }

        // The tentacle's pose this tick, chosen by its kraken's controller (KrakenController.TentacleClip/TentacleFrame
        // handed over by ai_obj_set_task_and_snapshot ai 0x1005a870): the clip and the frame, never advanced here.
        public void SetDrivenFrame(ClipRef clip, int frame)
        {
            if (Player.Current != clip)
                Player.Play(clip, 0);
            Player.Time = Math.Min(Math.Max(0, frame), clip.FrameCount - 1);
            Player.Ended = false;
        }

        // A different world must not blend from the old actor's death pose. The original reloads
        // actor playback from s_ai (save_read_game_file 0x598190, renderer slots 0x210/0x218).
        public void ResetForWorld()
        {
            Player = new AnimationPlayer();
            Action = RootMotionClip = null;
            ActionHit = -1;
            ActionHitFired = HitThisTick = ActionDone = HoldLast = Held = false;
            HeldDrop = 0;
            ActionRate = 0;
            RootFixedHeading = false;
            RootHeading = RootOffsetX = RootOffsetY = 0;
            Glance = 0;
            Push = new Vec3();
            glanceSteered = false;
            Stance = "norm";
            state = MoveState.Idle;
            running = false;
            parity = 0;
            swayCentre = 0;
            Footsteps = 0;
            LastFootX = LastFootY = 0;
            PlayStart();
        }

        ClipRef GaitClip()
        {
            if (Library.IsSpider || Library.IsDriven) return Library.Resolve("norm", "step", false);
            return Library.Resolve(running ? "run" : "norm", "walkr", parity == 1);
        }

        // One fixed tick: picks clips for the mover's state and advances the playhead.
        // Starts an action clip now (lead 0: combat moves do not carry a foot offset, A6). `eventFrame` < 0: none.
        public void PlayAction(ClipRef clip, int eventFrame, bool holdLast)
        {
            Player.WalkType = false;
            Player.Play(clip, 0);
            SetAction(clip, eventFrame, holdLast);
        }

        // An attack, block or dodge: its body stands at the mover's heading, whatever turn earlier clips had left it with
        // (the draw clip 0.7 rad), and turns with the clip's heading channel. The transition starts from the pose as drawn.
        public void PlayCombat(ClipRef clip, int eventFrame)
        {
            Player.WalkType = false;
            Player.Play(clip, 0, -DrawnTurn());
            swayCentre = Player.Sway;
            SetAction(clip, eventFrame, false);
            ActionYaw = true;
        }

        // A death: the body turns as it goes down, by the clip's heading channel, from where the mover faces.
        public void PlayFall(ClipRef clip)
        {
            PlayCombat(clip, -1);
            HoldLast = true;
        }

        // In `clip` at `frame` without having played up to it (a loaded corpse, an mcap body on its slab): it lies exactly
        // where its mover faces, which is what a body's heading says (s_ai.sav snapshot +0x24, the clip's turn included).
        public void Lie(ClipRef clip, int frame, bool holdLast)
        {
            PlayAction(clip, -1, holdLast);
            Player.Time = Math.Min(Math.Max(0, frame), clip.FrameCount - 1);
            Player.Blend.Active = false;
            FaceMover();
        }

        // The body as drawn faces where the mover does, whatever turn earlier clips left it with.
        public void FaceMover()
        {
            swayCentre = Player.Sway;
            Player.Turn = 0;
            Player.DrawHeading = false;
        }

        // How far a body that ends in the current clip will lie off the mover's heading.
        public float RestingTurn()
        {
            float now = Player.DrawHeading ? Player.HeadingNow() : 0;
            float end = Player.DrawHeading ? PlayerMover.AngleDiff(Player.Current.Heading(Player.Current.FrameCount - 1), Player.Current.Heading(0)) : 0;
            return DrawnTurn() - now + end;
        }

        void SetAction(ClipRef clip, int eventFrame, bool holdLast)
        {
            Action = clip;
            ActionHit = eventFrame;
            ActionHitFired = false;
            Held = false;
            HeldDrop = 0;
            HoldLast = holdLast;
            ActionDone = false;
            RootOffsetX = RootOffsetY = 0;
        }

        // The action plays back from here to its first frame and ends there; its event no longer fires.
        // was: ai_obj_end_tick's +0x154 branch (ai 0x10053570)
        public void Recoil()
        {
            ActionHit = -1;
            Player.Recoil();
        }

        public bool Busy()
        {
            return Action != null;
        }

        void PlayIdle()
        {
            if (Library.IsDriven)
                PlayStart();
            else if (Stance == "norm")
            {
                Player.Play(Library.Resolve("norm", "stopl", false), TransitionBlend.WalkLead);
                Player.Time = Library.IsSpider ? 0 : Player.Current.FrameCount - 1;
            }
            else if (Player.Current != null)
            {
                // Combat stance: hold the last frame of the clip that just ended (draw, an attack, a step). The set's
                // `norm` clip is not an idle: Info.txt lists it as `norm direct`, the direct transition from this
                // stance back to NORM (ai_parse_stance_transition_line_add_entry, ai 0x1003a040), and looping it
                // made the feet step about restlessly.
                Player.Time = Library.IsSpider || Player.Reverse ? 0 : Player.Current.FrameCount - 1;
                Player.Ended = true;
            }
        }

        // One fixed tick with the combat layer: an action clip plays to its end at the Speed-stat rate.
        public void Tick(float dt, PlayerMover mover)
        {
            HitThisTick = false;
            ActionDone = false;
            StraightenGlance(dt);
            FadePush(dt);
            if (Library.IsSpider && Action == null)
            {
                bool moving = mover.State == MoveState.Walk || mover.State == MoveState.Run;
                Player.WalkType = false;
                if (moving)
                {
                    Player.Rate = mover.Speed / (300.0f * AnimationPlayer.FramesPerSecond / 42);
                    ClipRef step = GaitClip();
                    if (Player.Current != step) Player.Play(step, 0);
                    Player.Time = (Player.Time + dt * AnimationPlayer.FramesPerSecond * Player.Rate) % (step.FrameCount - 1);
                    Player.Ended = false;
                }
                poseX = mover.X; poseY = mover.Y; poseHeading = mover.Heading;
                return;
            }
            if (Library.IsDriven && Action == null)
            {
                // A tentacle's frame is set by its kraken's controller each tick (SetDrivenFrame). The body has no
                // walks or stances (ctype.txt): it loops its step clip (KRAKEN NORM Info.txt "claw1 step", Derive.txt
                // step=claw1) at its Speed-stat rate.
                if (!Library.IsTentacle && Player.Current != null)
                {
                    Player.Rate = GaitMeasure.Rate(SpeedStat, 1.0f);
                    Player.Time = (Player.Time + dt * AnimationPlayer.FramesPerSecond * Player.Rate) % (Player.Current.FrameCount - 1);
                    Player.Ended = false;
                }
                poseX = mover.X; poseY = mover.Y; poseHeading = mover.Heading;
                return;
            }
            if (Action != null && Held)
            {
                poseX = mover.X;
                poseY = mover.Y;
                poseHeading = mover.Heading;
                return;
            }
            if (Action != null)
            {
                Player.Rate = ActionRate > 0 ? ActionRate : GaitMeasure.Rate(SpeedStat, 1.0f);
                AdvanceWithRoot(dt, mover);
                if (!ActionHitFired && ActionHit >= 0 && Player.Frame() >= ActionHit)
                {
                    ActionHitFired = true;
                    HitThisTick = true;
                }
                if (Player.Ended || Player.Current != Action)
                {
                    if (!HoldLast)
                    {
                        Action = null;
                        ActionDone = true;
                        state = MoveState.Idle;
                        // a fixed-heading root step (an attack, a pick) ends with its clip: the drawn stance holds
                        // the clip's last frame, and AdvanceWithRoot kept putting the heading back to RootHeading,
                        // so a scripted LookAtTurn after a fight never turned (rockpass HR_Brig_04_Nasty)
                        if (RootFixedHeading && RootMotionClip == Player.Current)
                            RootMotionClip = null;
                        if (mover.State == MoveState.Idle)
                            PlayIdle();
                    }
                    else if (Player.Ended && !ActionDone)
                    {
                        ActionDone = true;
                    }
                }
                poseX = mover.X;
                poseY = mover.Y;
                poseHeading = mover.Heading;
                return;
            }
            TickGait(dt, mover);
        }

        // A scripted clip took over from the gait (Capture): the gait is idle now, so the next tick does not play the
        // walk's stop clip over the capture (a Capture right after a scripted walk never showed).
        public void GaitStopped()
        {
            state = MoveState.Idle;
        }

        void TickGait(float dt, PlayerMover mover)
        {
            MoveState next = mover.State;
            bool moving = next == MoveState.Walk || next == MoveState.Run;
            bool wasMoving = state == MoveState.Walk || state == MoveState.Run;
            running = next == MoveState.Run;
            if (moving && !wasMoving)
            {
                Player.WalkType = true;
                Player.Play(GaitClip(), TransitionBlend.WalkLead);
            }
            else if (!moving && wasMoving)
            {
                // The stop clip of the foot that would step next (stopl = left foot, as walkl).
                Player.WalkType = false;
                // (also with a weapon drawn: the gait is NORM's, which carries the weapon limb in the right hand)
                Player.Play(Library.Resolve("norm", "stopr", parity == 1), TransitionBlend.WalkLead);
            }
            state = next;
            if (moving)
            {
                float clipSpeed = running ? mover.Params.RunSpeed : mover.Params.WalkSpeed;
                Player.Rate = Math.Max(0.3f, Math.Min(2.0f, mover.Speed / clipSpeed));
            }
            else
            {
                Player.Rate = GaitMeasure.Rate(SpeedStat, 1.0f);
            }
            AdvanceWithRoot(dt, mover);
            float a = 1.0f - (float)Math.Exp(-dt / SwayTau);
            swayCentre += FollowAngle(Player.Sway, swayCentre) * a;
            poseX = mover.X;
            poseY = mover.Y;
            poseHeading = mover.Heading;
        }

        // Advances the playhead; while RootMotionClip plays, its root track's change over this tick (same clip only) moves the
        // mover (forward / sideways in the clip's start frame) and turns it by the heading channel.
        void AdvanceWithRoot(float dt, PlayerMover mover)
        {
            ClipRef clip = Player.Current;
            float t0 = Player.Time;
            Player.Advance(dt, this);
            if (clip == null || clip != RootMotionClip || Player.Current != clip || mover == null)
                return;
            float f0, h0, s0, f1, h1, s1;
            Player.SampleRoot(t0, out f0, out h0, out s0);
            Player.SampleRoot(Player.Time, out f1, out h1, out s1);
            float df = f1 - f0, ds = s1 - s0;
            if (RootFixedHeading)
            {
                float hs = (float)Math.Sin(RootHeading), hc = (float)Math.Cos(RootHeading);
                float part = clip.FrameCount > 1 ? (Player.Time - t0) / (clip.FrameCount - 1) : 0;
                mover.MoveBy(df * hs - ds * hc + RootOffsetX * part, df * hc + ds * hs + RootOffsetY * part);
                mover.Heading = RootHeading;
                return;
            }
            float dh = PlayerMover.AngleDiff(h1, h0);
            // The root position is cumulative in the clip's start frame; the heading channel turns the body (the
            // points are in the frame of the clip yaw, animation.md A4): rotate by the heading the clip started at.
            float start = mover.Heading - h0;
            float sn = (float)Math.Sin(start), cs = (float)Math.Cos(start);
            mover.MoveBy(df * sn - ds * cs, df * cs + ds * sn);
            mover.Heading = AnimationPlayer.NormalizeAngle(mover.Heading + dh);
        }

        static float FollowAngle(float to, float from)
        {
            return PlayerMover.AngleDiff(to, from);
        }

        public void Footstep(AnimationPlayer player, int foot)
        {
            Footsteps++;
            int point = MotionDistanceTable.HumanoidFootPoints[foot];
            LastFootX = World[point].X;
            LastFootY = World[point].Z;
        }

        public void ClipEnded(AnimationPlayer player)
        {
            if (Action != null)
                return;   // the action holds its last frame; Tick moves on
            if (state == MoveState.Walk || state == MoveState.Run)
            {
                parity = 1 - parity;
                player.Play(GaitClip(), TransitionBlend.WalkLead);
            }
        }

        // Turns the upper body toward `offset` radians off the drawn heading. True when it is near enough, or when the
        // offset lies beyond the limit (the original then counts as done at once). was: ai_obj_steer_pitch_toward (ai 0x10057a80)
        public bool GlanceToward(float offset, float dt)
        {
            glanceSteered = true;
            float step = GlanceRate * dt;
            bool clamped = Math.Abs(offset) > GlanceLimit;
            float want = Math.Max(-GlanceLimit, Math.Min(GlanceLimit, offset));
            float diff = want - Glance;
            if (Math.Abs(diff) <= step)
            {
                Glance = want;
                return true;
            }
            Glance += diff > 0 ? step : -step;
            return clamped || Math.Abs(diff) < step + GlanceTolerance;
        }

        // was: ai_obj_end_tick_reset_anim_or_recenter_angle (ai 0x10053570)
        void StraightenGlance(float dt)
        {
            if (!glanceSteered)
            {
                float step = GlanceReturnRate * dt;
                Glance = Math.Abs(Glance) <= step ? 0 : Glance - Math.Sign(Glance) * step;
            }
            glanceSteered = false;
        }

        // was: misc_vec3_div_by_pow_and_update (ai 0x10002660), base 2 (0x1007c488)
        void FadePush(float dt)
        {
            float left = (float)Math.Pow(2, -dt);
            Push = new Vec3(Push.X * left, Push.Y * left, Push.Z * left);
        }

        // Points 0..3 head and neck, 5..10 shoulders and arms, 21..24 their twist references, 29..34 held weapons.
        static bool GlancePoint(int i)
        {
            return i <= 10 && i != 4 || i >= 21 && i <= 24 || i >= 29;
        }

        // World points of the current pose at (x, y) with the given heading: clip frame rotated by the heading
        // plus the body sway, feet fitted to the ground (A10). Output in render order (x, height, y).
        public void Pose(float x, float y, float heading, IGroundHeight ground)
        {
            Player.SamplePose(local);
            float h = heading + DrawnTurn();
            float s = (float)Math.Sin(h);
            float c = (float)Math.Cos(h);
            float glance = Library.IsHumanoid ? Glance : 0;
            float glanceS = (float)Math.Sin(h + glance), glanceC = (float)Math.Cos(h + glance);
            float baseZ = ground == null ? 0 : ground.GroundHeight(x, y);
            // OB-023: a listed corpse's held lying frame comes down onto the floor (the ground fit below still uses baseZ)
            float drop = Held && Action != null && Player.Current == Action ? HeldDrop : 0;
            for (int i = 0; i < World.Length; i++)
            {
                float px = local[i * 3], py = local[i * 3 + 1], pz = local[i * 3 + 2];
                // forward = (sin h, cos h), right (+z) = (-cos h, sin h)
                bool upper = Library.IsHumanoid && GlancePoint(i);
                bool turned = glance != 0 && upper;
                float ps = turned ? glanceS : s, pc = turned ? glanceC : c;
                float wx = x + px * ps - pz * pc;
                float wy = y + px * pc + pz * ps;
                float wz = baseZ + py - drop;
                if (upper)
                {
                    wx += Push.X;
                    wy += Push.Z;
                    wz += Push.Y;
                }
                if (ground != null && Library.IsHumanoid)
                    wz += GroundFit.Lift(TransitionBlend.PointClass(i), ground.GroundHeight(wx, wy), baseZ, 1.0f);
                World[i] = new Vec3(wx, wz, wy);
            }
            // The ground fit lifts the ankle and the toe by the ground under each; keep the foot's pose length so a
            // foot on a slope or a step edge is not stretched (rebuild choice, as AnimationPlayer.SamplePose).
            if (Library.IsSpider && ground != null)
            {
                // ai_index_map_init_default (0x100442b0): toes and their twist references follow the
                // ground under point 45 + 2*g; the lower-leg end follows half that ground delta.
                for (int i = 29; i < World.Length; i++)
                {
                    int g = i >= 45 ? (i - 45) / 2 : (i - 29) / 2;
                    if (i < 45 && (i - 29) % 2 != 0) continue;
                    Vec3 foot = World[45 + g * 2];
                    float lift = Math.Max(-140, Math.Min(140, ground.GroundHeight(foot.X, foot.Z) - baseZ));
                    if (i < 45 || (i - 45) % 2 != 0) lift *= 0.5f;
                    Vec3 p = World[i];
                    p.Y += lift;
                    World[i] = p;
                }
            }
            if (Library.IsHumanoid)
            {
                KeepFoot(17, 19);
                KeepFoot(18, 20);
            }
        }

        // How far round from the mover's heading the body is drawn.
        public float DrawnTurn()
        {
            return SwayOffset() + Player.TurnNow() + (Player.DrawHeading && Player.Current != null ? Player.HeadingNow() : 0);
        }

        // The body's turn off the course drawn on top of the heading (the walk sway, A4).
        public float SwayOffset()
        {
            return PlayerMover.AngleDiff(Player.Sway, swayCentre);
        }

        void KeepFoot(int ankle, int toe)
        {
            float lx = local[toe * 3] - local[ankle * 3], ly = local[toe * 3 + 1] - local[ankle * 3 + 1], lz = local[toe * 3 + 2] - local[ankle * 3 + 2];
            float want = (float)Math.Sqrt(lx * lx + ly * ly + lz * lz);
            Vec3 d = new Vec3(World[toe].X - World[ankle].X, World[toe].Y - World[ankle].Y, World[toe].Z - World[ankle].Z);
            float have = (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            if (have < 1e-3f)
                return;
            float k = want / have;
            World[toe] = new Vec3(World[ankle].X + d.X * k, World[ankle].Y + d.Y * k, World[ankle].Z + d.Z * k);
        }

        public void Pose(IGroundHeight ground)
        {
            Pose(poseX, poseY, poseHeading, ground);
        }
    }
}

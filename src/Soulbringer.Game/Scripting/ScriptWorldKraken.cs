// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Animation;
using Soulbringer.Atmosphere;
using Soulbringer.Combat;
using Soulbringer.Formats.Level;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Scripting
{
    public partial class ScriptWorld
    {
        // ai_rand angle step between tentacles: double at 0x36953b8 (0.78531495, just under pi/4).
        public const double KrakenTentacleStep = 0.78531495;
        public const int KrakenTipPoint = 7;   // a tentacle's selected joint: cached point +0x54 (ai 0x10058e90, type 5)
        public Dictionary<string, KrakenController> Krakens = new Dictionary<string, KrakenController>(StringComparer.OrdinalIgnoreCase);
        string krakenName = "";   // the handler's stack buffer (ebp-0xa40), read stale by makecorpse
        // ai.dll's own crt rand() (its CRT is linked in statically, so its stream is not the game's)
        public CrtRandom KrakenRand = new CrtRandom(1);
        public int KrakenSpits, KrakenRings;   // tentacle casts of spells 0x148 / 0x149 (CombatKrakenSpells.cs)
        public const float KrakenRingStep = 0.7853149771690369f;   // float ai 0x1007d370
        HashSet<string> krakensSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void BindKraken(ScriptCommandTable t)
        {
            t.Add("PlaceKraken", 3, CmdPlaceKraken);
            t.Add("makecorpse", 2, CmdMakeCorpse);
        }

        // PlaceKraken NAME RECT (script_handler_person_control_commands 0x5c4130): eight tentacles NAME0..NAME7 at the
        // rect centre, angle + i * 0.78531495, their tasks cleared (renderer +0xb0, ai 0x10004620) and hp = hp_max = 0;
        // then NAME at the centre with the rect angle, the kraken controller installed (+0x290, ai 0x1000b7f0) and
        // +0xe8 (ai 0x1000ace0). Any failed placement ends the command.
        ScriptWait CmdPlaceKraken(string[] w)
        {
            PointRecord p = Play.FindPoint(w[2]);
            if (p == null)
                return null;
            float x = (ushort)(p.X + (p.W >> 1)), y = (ushort)(p.Y + (p.H >> 1));
            krakenName = w[1];
            for (int i = 0; i < 8; i++)
            {
                krakenName = w[1] + (char)('0' + i);
                float a = (float)(p.Angle + i * KrakenTentacleStep);
                Fighter t = Play.PlacePerson(krakenName, x, y, a);
                if (t == null)
                    return null;
                ClearTasks(t);
                t.Hp = 0;
                t.HpMax = 0;
            }
            Fighter k = Play.PlacePerson(w[1], x, y, p.Angle);
            if (k == null)
                return null;
            InstallKraken(k);
            return null;
        }

        // renderer +0x290 (ai_actor_install_ctx_float_child_130 ai 0x1000b7f0): a fresh controller at +0x130.
        KrakenController InstallKraken(Fighter k)
        {
            KrakenController c = new KrakenController(TentacleClipFrames());
            Krakens[k.Name] = c;
            k.Kraken = c;
            krakensSeen.Add(k.Name);
            return c;
        }

        // makecorpse NAME: clear the person's tasks, then hp = hp_max = 0 on the person named by the PlaceKraken
        // buffer (an original bug: the stale/uninitialised name, not NAME).
        ScriptWait CmdMakeCorpse(string[] w)
        {
            Fighter f = FindFighter(w[1]);
            if (f == null)
                return null;
            ClearTasks(f);
            Fighter g = FindFighter(krakenName);
            if (g != null) { g.Hp = 0; g.HpMax = 0; }
            return null;
        }

        // renderer +0xb0 (ai_obj_clear_tasks_and_relink_to_context ai 0x10004620): the controller at +0x130 goes too.
        void ClearTasks(Fighter f)
        {
            f.Hostile = false;
            f.FightsPeople = false;
            f.Static = false;
            f.Ai = FighterAi.None;
            if (f.Kraken != null)
            {
                f.Kraken = null;
                Krakens.Remove(f.Name);
            }
        }

        // Frame counts of the TENTACLE NORM clip table (Info.txt order, tmot3..tmot12).
        int[] TentacleClipFrames()
        {
            MotionLibrary lib = TentacleLibrary();
            List<string> names = lib != null ? lib.InfoClips("norm") : new List<string>();
            int[] frames = new int[10];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = i < names.Count ? lib.Resolve("norm", names[i], false).FrameCount : 1;
            return frames;
        }

        MotionLibrary TentacleLibrary()
        {
            return Play.Combat != null ? Play.Combat.TentacleMotion() : null;
        }

        // The persons of a loaded save come back without their controllers (the original reads them from s_ai.sav,
        // ai_file_load_record ai 0x1002c920; the rebuild does not keep them): a kraken body (character type 4) with its
        // tentacles gets a fresh one, once.
        void AdoptKrakens()
        {
            foreach (Fighter f in Play.Combat.Npcs)
            {
                if (f.Kraken != null || !f.Anim.Library.IsKraken || krakensSeen.Contains(f.Name))
                    continue;
                krakensSeen.Add(f.Name);
                if (Play.Combat.Find(f.Name + "0") != null)
                    InstallKraken(f);
            }
        }

        // One AI tick of every kraken controller against the hero: slot 4 (the state request, the state machine, its
        // events and the tentacles' clips and frames), then slot 6 (the S_328 cast).
        public void TickKrakens(float gameSeconds)
        {
            if (Play.Combat == null || Play.Combat.Hero == null)
                return;
            AdoptKrakens();
            if (Krakens.Count == 0)
                return;
            krakenClock += gameSeconds;
            Fighter hero = Play.Combat.Hero;
            foreach (KeyValuePair<string, KrakenController> kv in Krakens)
            {
                Fighter k = FindFighter(kv.Key);
                if (k == null)
                    continue;
                TickKraken(k, kv.Value, hero, gameSeconds);
            }
        }
        double krakenClock;

        // was: ai_vtbl_1007e01c_slot_4_pick_request_by_target_distance (ai 0x1002dcf0), then slot 6 (ai 0x1002e190)
        void TickKraken(Fighter k, KrakenController c, Fighter hero, float dt)
        {
            float dx = (int)(ushort)hero.Mover.X - (int)(ushort)k.Mover.X;
            float dy = (int)(ushort)hero.Mover.Y - (int)(ushort)k.Mover.Y;
            float d = (float)Math.Sqrt((double)dy * dy + (double)dx * dx);
            bool seen = Sees(ActorOf(k));
            if (seen && d < KrakenController.CloseHitRange &&
                OriginalBugFixes.KrakenBodyBlow(Play.OriginalKrakenContact, k.Hp != 0, krakenClock, c.LastBodyBlow))
            {
                c.LastBodyBlow = krakenClock;
                Play.Combat.KrakenHit(k, hero);   // host +0xc8 with the body's own joint
            }
            int sector, choice;
            KrakenState request = c.PickRequest(dx, dy, seen, k.Hp != 0, krakenClock, KrakenRand, out sector, out choice);
            c.Step(request, sector, choice, dt, krakenClock);
            foreach (KrakenEvent e in c.Events)
                KrakenEventFired(k, c, hero, e);
            MotionLibrary lib = null;
            List<string> clips = null;
            for (int i = 0; i < KrakenController.Tentacles; i++)
            {
                Fighter t = FindFighter(k.Name + (char)('0' + i));
                if (t == null || !t.Anim.Library.IsTentacle)
                    continue;
                if (lib == null)
                {
                    lib = t.Anim.Library;
                    clips = lib.InfoClips("norm");
                }
                int index = c.ClipIndex(i);
                if (index >= clips.Count)
                    continue;
                // ai_obj_set_task_and_snapshot (ai 0x1005a870): the clip (context node) and its frame
                t.Anim.SetDrivenFrame(lib.Resolve("norm", clips[index], false), c.TentacleFrame(i));
            }
            if (c.TryCast(d, k.Hp != 0, seen, krakenClock))
            {
                // slot 6: the body's queued motion is KRAKEN NORM table entry 0 (claw1) with the S_328 marker at frame 60
                // (and 70 for the close form); CombatSystem.KrakenBodyMarker casts 0x148 at them.
                k.Anim.ActionRate = 0;
                k.Anim.PlayAction(k.Anim.Library.Resolve("norm", "claw1", false), 0x3c, false);
                Play.Combat.Log.Add(k.Name + " casts " + KrakenController.Spell + (c.CastClose ? " (close)" : ""));
            }
        }

        // Where tentacle i's tip is now (world x, height, map y), from its current pose.
        bool TentacleTip(Fighter k, int i, out Vec3 tip)
        {
            tip = new Vec3();
            Fighter t = FindFighter(k.Name + (char)('0' + i));
            if (t == null || !t.Anim.Library.IsTentacle)
                return false;
            t.Anim.Pose(t.Mover.X, t.Mover.Y, t.Mover.Heading, Play.Ground);
            tip = t.Anim.World[KrakenTipPoint];
            return true;
        }

        // was: ai_state_fire_timer_threshold_events (ai 0x1002cfc0)
        void KrakenEventFired(Fighter k, KrakenController c, Fighter hero, KrakenEvent e)
        {
            Vec3 tip;
            if (e.Kind == KrakenEventKind.Strike)
            {
                if (!TentacleTip(k, e.Tentacle, out tip))
                    return;
                Play.Combat.KrakenSoundAt((int)tip.X, (int)tip.Z, CombatSystem.KrakenSlamSound);   // host +0x1b8
                float hx = (ushort)hero.Mover.X, hy = (ushort)hero.Mover.Y;
                float tx = hx - tip.X;
                double ty = hy - tip.Z;
                if (!(ty * ty + (double)tx * tx >= KrakenController.StrikeHitRange2))
                {
                    Play.Combat.KrakenHit(k, hero);
                    Play.Combat.KrakenHit(k, hero);
                }
                // the target in front of the slamming tentacle and nearer than its tip: one more blow
                float kx = (ushort)k.Mover.X, ky = (ushort)k.Mover.Y;
                float ox = tip.X - kx;
                double oy = tip.Z - ky;
                float angle = (float)Math.Atan2(ox, oy);
                float reach2 = (float)(oy * oy + (double)ox * ox);
                float fx = (int)hx - (int)kx, fy = (int)hy - (int)ky;
                float diff = KrakenController.NormalizeSigned((float)Math.Atan2(fx, fy) - angle);
                if (!(diff >= KrakenController.StrikeCone) && diff > -KrakenController.StrikeCone &&
                    !((double)fy * fy + (double)fx * fx >= reach2))
                    Play.Combat.KrakenHit(k, hero);
                return;
            }
            // Spit (0x148 at the target +-35) and the rings (0x149 outwards) are spell casts from every tip, host +0x178
            // (spell_cast_with_source_stack_args game 0x533d60) with the tip as the source: (int) x, map y, height.
            int n = 0;
            for (int i = 0; i < KrakenController.Tentacles; i++)
            {
                if (!TentacleTip(k, i, out tip))
                    continue;
                int sx = (int)tip.X, sy = (int)tip.Z, sz = (int)tip.Y;
                if (e.Kind == KrakenEventKind.Spit)
                {
                    if (hero == null)
                        continue;
                    // a = f32(ai_rand_scaled_float(70) + target x - 35), b likewise with y; tx = ftol(a), ty = b
                    float tx = (ushort)hero.Mover.X, ty = (ushort)hero.Mover.Y;
                    float a = (float)(KrakenController.RandScaled(KrakenRand.Next(), KrakenController.SpitScatter) + tx - KrakenController.SpitHalf);
                    float b = (float)(KrakenController.RandScaled(KrakenRand.Next(), KrakenController.SpitScatter) + ty - KrakenController.SpitHalf);
                    Play.Combat.KrakenTipCast(CombatSystem.KrakenSpitSpell, k, (int)a, b, sx, sy, sz);
                }
                else
                {
                    // angle = i * 0.78531498 (float 0x1007d370) + base; tx = ftol(sin * dist + x), ty = f32(cos * dist + y)
                    double angle = i * (double)KrakenRingStep + e.RingAngle;
                    float ty = (float)(Math.Cos(angle) * e.RingDistance + tip.Z);
                    int tx = (int)(Math.Sin(angle) * e.RingDistance + tip.X);
                    Play.Combat.KrakenTipCast(CombatSystem.KrakenRingSpell, k, tx, ty, sx, sy, sz);
                }
                n++;
            }
            if (e.Kind == KrakenEventKind.Spit)
            {
                KrakenSpits += n;
                Play.Combat.Log.Add(k.Name + " spits 0x148 from " + n + " tentacles");
            }
            else
            {
                KrakenRings += n;
                Play.Combat.Log.Add(k.Name + " rings 0x149 from " + n + " tentacles at " + e.RingDistance);
            }
        }
    }
}

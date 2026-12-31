// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;

namespace Soulbringer.Animation
{
    // The clips of one character type (mcap/<type>/<SET>/), read on demand from the game files with the
    // existing readers (MotionClip, MotionDistanceTable). Names resolve through the set's Derive.txt;
    // `<flip>`, `<turn>` and `<stafffix>` are evaluated (docs/mechanics/animation.md A2.4).
    // Other tags still fall back to their clip.
    // was: ai_anim_parse_tagged_name (ai 0x100395b0), ai_motion_load_resource_and_distance_table (ai 0x1003eb20)
    public class MotionLibrary
    {
        public const int HumanoidPoints = 35;

        IFileSystem fs;
        string type;
        public bool IsSpider { get { return string.Equals(type, "spider", StringComparison.OrdinalIgnoreCase); } }
        // The kraken (mcap/KRAKEN, character type 4) and its tentacles (mcap/TENTACLE, type 5): ctype.txt haswalks=0,
        // hasstances=0, ishumanoid=0. They have no gait or stance clips; the kraken controller (KrakenController, ai class
        // 0x1007e01c) chooses the tentacles' clips and frames, and the body loops its one listed clip.
        public bool IsKraken { get { return string.Equals(type, "kraken", StringComparison.OrdinalIgnoreCase); } }
        public bool IsTentacle { get { return string.Equals(type, "tentacle", StringComparison.OrdinalIgnoreCase); } }
        public bool IsDriven { get { return IsKraken || IsTentacle; } }
        public bool IsHumanoid { get { return !IsSpider && !IsDriven; } }
        Dictionary<string, ClipRef> cache = new Dictionary<string, ClipRef>();
        Dictionary<string, Dictionary<string, string>> derive = new Dictionary<string, Dictionary<string, string>>();

        public MotionLibrary(IFileSystem fs, string type)
        {
            this.fs = fs;
            this.type = type;
        }

        LimbSkeleton limbs;
        bool limbsRead;

        // The type's limb list (mcap/<type>/SET.TY8), the point pairs ai.dll's hit query tests a body by
        // (ai_body_call_cached_joint_segments ai 0x10058a60); null when the file is missing.
        // was: ai_limb_skeleton_load_ty8_file (ai 0x10043ce0)
        public LimbSkeleton Limbs()
        {
            if (!limbsRead)
            {
                limbsRead = true;
                string path = "mcap/" + type + "/SET.TY8";
                if (fs != null && fs.Exists(path))
                    limbs = LimbSkeleton.Parse(fs.ReadAllText(path));
            }
            return limbs;
        }

        // Capture points of this type's clips: 35 humanoid, 61 spider, else the SET.TY8 skeleton's (kraken 27, tentacle 8).
        public int PointCount()
        {
            if (IsSpider)
                return SpiderMotion.Points;
            if (IsHumanoid)
                return HumanoidPoints;
            LimbSkeleton l = Limbs();
            return l != null ? l.PointCount : HumanoidPoints;
        }

        // The clip names of a set's Info.txt in file order ('/' starts a comment): ai.dll's clip table of the set, which
        // the kraken controller indexes (ai_get_context_node ai 0x1002ca00: table[k] + 8 is the clip). TENTACLE NORM
        // lists tmot3..tmot12 (0..9), KRAKEN NORM only claw1 (claw2..4 are commented out).
        // was: ai_parse_anim_action_line_add_entry (ai 0x1003cba0)
        public List<string> InfoClips(string set)
        {
            List<string> names = new List<string>();
            string path = "mcap/" + type + "/" + set + "/Info.txt";
            if (fs == null || !fs.Exists(path))
                return names;
            MotionInfo info = MotionInfo.Parse(fs.ReadAllText(path));
            foreach (MotionInfoEntry e in info.Entries)
                names.Add(e.Clip);
            return names;
        }

        // The set's first strike line (FEMALE COMB1 AHL6, MALE COMB1 AHL1); null without one.
        public string FirstStrike(string set)
        {
            string path = "mcap/" + type + "/" + set + "/Info.txt";
            MotionInfoEntry e = fs != null && fs.Exists(path) ? MotionInfo.Parse(fs.ReadAllText(path)).ByStrike(0) : null;
            return e != null ? e.Clip : null;
        }

        // Resolves `name` in `set` (e.g. "norm", "walkr"); `flip` mirrors the result once more.
        public ClipRef Resolve(string set, string name, bool flip)
        {
            if (IsDriven)
                return ResolveDriven(set, name);
            if (IsSpider)
            {
                string spiderName = name.StartsWith("fall", StringComparison.OrdinalIgnoreCase) ? "fall1" :
                    string.Equals(name, "bite", StringComparison.OrdinalIgnoreCase) ? "bite" : "step";
                ClipRef spider;
                if (!cache.TryGetValue(spiderName, out spider))
                {
                    spider = SpiderMotion.Create(spiderName);
                    cache[spiderName] = spider;
                }
                return spider;
            }
            string key = (flip ? "<flip>" : "") + set.ToLowerInvariant() + "/" + name.ToLowerInvariant();
            ClipRef r;
            if (cache.TryGetValue(key, out r))
                return r;
            if (flip && (DeriveOf(set, name).IndexOf("<turn>", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         DeriveOf(set, name).IndexOf("<stafffix>", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                // The caller's mirror wraps the whole derived spec, its turn included.
                ClipRef plain = Resolve(set, name, false);
                r = new ClipRef();
                r.Name = key;
                r.Clip = MotionClip.Flip(plain.Clip, MotionClip.HumanoidMirror);
                r.Feet = SwapTracks(plain.Feet);
                cache[key] = r;
                return r;
            }
            string spec = DeriveOf(set, name);
            bool specFlip = false;
            bool staffFix = false;
            float turn = 0;
            while (spec.StartsWith("<"))
            {
                int close = spec.IndexOf('>');
                string tag = spec.Substring(1, close - 1).ToLowerInvariant();
                if (tag == "stafffix")
                    staffFix = true;
                if (tag == "flip")
                    specFlip = !specFlip;
                spec = spec.Substring(close + 1);
                // <turn>a,spec: the whole clip is yawed by -a (right): its points and its root step (channels 0 and
                // 2); the heading channel is left alone. COMB1/COMB2 attacks use it to aim the move from the stance
                // heading (target + angle.txt) back at the target.
                // was: ai_anim_parse_tagged_name (ai 0x100395b0) wrapper vtable 0x1007e44c, yaw -a at +0x1c:
                // ai_rotated_offset_get_component (ai 0x10049820, root), ai_child_forward_slot18_2args_add_offset
                // (ai 0x10040490, point yaw)
                if (tag == "turn" && spec.IndexOf(',') >= 0)
                {
                    if (specFlip)
                        throw new NotSupportedException("<turn> inside <flip>: " + set + "/" + name);
                    turn += float.Parse(spec.Substring(0, spec.IndexOf(',')), System.Globalization.CultureInfo.InvariantCulture);
                    spec = spec.Substring(spec.IndexOf(',') + 1);
                }
            }
            string clipSet = set;
            if (spec.StartsWith("~"))
            {
                // ~male\norm\x: another set of a type.
                string[] parts = spec.Substring(1).Replace('\\', '/').Split('/');
                clipSet = parts[parts.Length - 2];
                spec = parts[parts.Length - 1];
            }
            bool totalFlip = flip != specFlip;
            if (totalFlip)
            {
                ClipRef plain = Resolve(clipSet, spec, false);
                r = new ClipRef();
                r.Name = key;
                r.Clip = MotionClip.Flip(plain.Clip, MotionClip.HumanoidMirror);
                r.Feet = SwapTracks(plain.Feet);
            }
            else if (!string.Equals(spec, name, StringComparison.OrdinalIgnoreCase) || !string.Equals(clipSet, set, StringComparison.OrdinalIgnoreCase))
            {
                r = Resolve(clipSet, spec, false);
            }
            else
            {
                r = Load(set, name);
            }
            if (staffFix)
            {
                ClipRef plain = r;
                r = new ClipRef();
                r.Name = key;
                r.Clip = MotionClip.StaffFix(plain.Clip);
                r.Feet = plain.Feet;
            }
            if (turn != 0)
            {
                ClipRef plain = r;
                r = new ClipRef();
                r.Name = key;
                r.Clip = MotionClip.Yaw(plain.Clip, -turn);
                r.Feet = plain.Feet;
            }
            cache[key] = r;
            return r;
        }

        // A kraken or tentacle clip: a clip of the set, else its Derive.txt name (fall1 and step are claw1 / tmot3), else
        // the set's step. The humanoid tags (<flip>, <turn> ...) do not occur in these sets.
        ClipRef ResolveDriven(string set, string name)
        {
            string dir = "mcap/" + type + "/" + set + "/";
            string spec = name;
            if (!fs.Exists(dir + spec + ".mpb"))
                spec = DeriveOf(set, name);
            if (!fs.Exists(dir + spec + ".mpb"))
                spec = DeriveOf(set, "step");
            string key = set.ToLowerInvariant() + "/" + spec.ToLowerInvariant();
            ClipRef r;
            if (cache.TryGetValue(key, out r))
                return r;
            r = Load(set, spec);
            cache[key] = r;
            return r;
        }

        // A clip of the shared mcap/SPECIAL directory (no Info.txt, no character type): vignette captures
        // (vigmcap.dat) and the hero's Special actions of actions.dat +0x18 (MOAL1 eat, RNMECA1 drink, MOAH2
        // unlock). The original builds the name "Special\\<name>" (misc_special_asset_path_get 0x417e8c); null when
        // the file does not exist.
        public ClipRef Special(string name)
        {
            string key = "special/" + name.ToLowerInvariant();
            ClipRef r;
            if (cache.TryGetValue(key, out r))
                return r;
            r = null;
            string path = "mcap/SPECIAL/" + name;
            if (fs.Exists(path + ".cc0"))
            {
                r = new ClipRef();
                r.Name = key;
                r.Clip = MotionClip.ReadCc0(fs.ReadAllBytes(path + ".cc0"), HumanoidPoints);
                if (fs.Exists(path + ".rft"))
                    r.Feet = MotionDistanceTable.ReadRft(fs.ReadAllBytes(path + ".rft"));
                if (r.Feet == null || r.Feet.FrameCount != r.Clip.FrameCount)
                    r.Feet = MotionDistanceTable.FromClip(r.Clip, MotionDistanceTable.HumanoidFootPoints, MotionDistanceTable.GeneratedScale);
            }
            cache[key] = r;
            return r;
        }

        // A mirrored clip's left foot is the source's right foot: the two foot tracks swap.
        static MotionDistanceTable SwapTracks(MotionDistanceTable t)
        {
            MotionDistanceTable s = new MotionDistanceTable();
            s.TrackCount = t.TrackCount;
            s.FrameCount = t.FrameCount;
            s.Values = new float[t.Values.Length];
            for (int track = 0; track < t.TrackCount; track++)
            {
                int from = t.TrackCount == 2 ? 1 - track : track;
                Array.Copy(t.Values, from * t.FrameCount, s.Values, track * t.FrameCount, t.FrameCount);
            }
            return s;
        }

        ClipRef Load(string set, string name)
        {
            string dir = "mcap/" + type + "/" + set + "/";
            ClipRef r = new ClipRef();
            r.Name = set.ToLowerInvariant() + "/" + name.ToLowerInvariant();
            if (fs.Exists(dir + name + ".cc0"))
            {
                r.Clip = MotionClip.ReadCc0(fs.ReadAllBytes(dir + name + ".cc0"), HumanoidPoints);
                if (fs.Exists(dir + name + ".rft"))
                    r.Feet = MotionDistanceTable.ReadRft(fs.ReadAllBytes(dir + name + ".rft"));
            }
            else if (fs.Exists(dir + name + ".mpb"))
            {
                string trk = dir + name + ".trk";
                r.Clip = MotionClip.ReadMpb(fs.ReadAllBytes(dir + name + ".mpb"), fs.Exists(trk) ? fs.ReadAllBytes(trk) : null);
            }
            else
            {
                throw new Exception("motion clip not found: " + dir + name);
            }
            if (IsDriven)
                r.Feet = NoFeet(r.Clip.FrameCount);   // no feet (a tentacle's 8 points do not reach the foot indices)
            else if (r.Feet == null || r.Feet.FrameCount != r.Clip.FrameCount)
                r.Feet = MotionDistanceTable.FromClip(r.Clip, MotionDistanceTable.HumanoidFootPoints, MotionDistanceTable.GeneratedScale);
            return r;
        }

        static MotionDistanceTable NoFeet(int frames)
        {
            MotionDistanceTable t = new MotionDistanceTable();
            t.TrackCount = 2;
            t.FrameCount = frames;
            t.Values = new float[2 * frames];
            return t;
        }

        Dictionary<string, float> angles = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        // The stance set's angle.txt ("angle=1.15" COMB1, "angle=0.78" COMB2; 0 when none): how far the fighter's
        // heading turns away from its target in that stance (left, +), so the attack clips' root steps, which go
        // that far to the right of the heading, carry it at the target (docs/mechanics/combat-melee.md A1b).
        public float StanceAngle(string set)
        {
            float a;
            if (set == null)
                return 0;
            if (angles.TryGetValue(set, out a))
                return a;
            a = 0;
            string path = "mcap/" + type + "/" + set + "/angle.txt";
            if (fs.Exists(path))
            {
                foreach (string line in fs.ReadAllText(path).Replace("\r", "").Split('\n'))
                {
                    string l = line.Trim();
                    if (l.StartsWith("angle=", StringComparison.OrdinalIgnoreCase))
                        float.TryParse(l.Substring(6), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out a);
                }
            }
            angles[set] = a;
            return a;
        }

        string DeriveOf(string set, string name)
        {
            string s = set.ToLowerInvariant();
            Dictionary<string, string> map;
            if (!derive.TryGetValue(s, out map))
            {
                map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string path = "mcap/" + type + "/" + set + "/Derive.txt";
                if (fs.Exists(path))
                {
                    string[] lines = fs.ReadAllText(path).Replace("\r", "").Split('\n');
                    foreach (string line in lines)
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0)
                            continue;
                        map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
                }
                derive[s] = map;
            }
            string spec;
            return map.TryGetValue(name, out spec) ? spec : name;
        }
    }
}

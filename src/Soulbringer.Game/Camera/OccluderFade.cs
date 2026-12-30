// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;
using Soulbringer.Render;

namespace Soulbringer.Camera
{
    // NF-036 occluder fade (docs/mechanics/camera.md B6): static models and terrain feature cells that stand
    // between the eye and the hero ease to OccluderAlpha and back. A rendering attribute only: the camera state never
    // reads it; the platform renderer draws the alpha, picking (Interactor) ignores what is faded.
    // Original: never fades (A6); `Enabled = false` gives that look.
    public sealed class OccluderFade
    {
        public static bool Enabled = true;

        public const float Radius = 96.0f;           // the cylinder around the eye -> hero segment
        public const float OccluderAlpha = 0.25f;
        public const float TauOut = 0.12f;           // fading out (s)
        public const float TauIn = 0.25f;            // coming back (s)
        public const float NearHero = 192.0f;         // an occluder this close to the hero (XY, at body height) is "next to him": kept
        public const float NearReach = 384.0f;        // ...unless the line enters it farther than this (XY) from the hero: a tree canopy or a deep span
        public const float StandOnTolerance = 32.0f;  // a footprint the hero is in counts as "under him" if its bottom is below feet + this
        public const float HeroAim = 0.6f;           // the segment ends at this fraction of the hero's height
        public const float HeroHeight = 200.0f;      // Interactor.CharacterHeight
        public const float MinFeatureHeight = 128.0f;   // lower feature cells (steps, kerbs) never hide the hero
        public const float FadedBelow = 0.9f;        // picking ignores an occluder whose alpha is below this (or targeted)
        const int HitEveryTicks = 2;                 // 30 Hz is enough

        public static int PlacementId(int placement) { return placement + 1; }
        // Allis's ship (eriv and constep, the only two placements of the model) is stood on, never in the way, and
        // its scenes show it: it never fades (decided 2026-12-13).
        public static bool NeverFades(string model) { return string.Equals(model, "boat", StringComparison.OrdinalIgnoreCase); }
        // A model's disconnected pieces (ObjectMeshBuilder.Pieces): piece 0 keeps the placement id, piece k adds
        // k * PieceStride. Placements stay far below the stride.
        public const int PieceStride = 1 << 20;
        public static int PieceId(int placementId, int piece) { return placementId + piece * PieceStride; }
        static int BaseOf(int id) { return id > 0 ? id % PieceStride : id; }
        public static int FeatureId(int cell) { return -(cell + 1); }

        public struct Box
        {
            public int Id;
            public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
        }

        readonly List<Box> boxes = new List<Box>();
        readonly List<Box> models = new List<Box>();   // per occluder: a model's pieces merged (the hit test's boxes)
        readonly Dictionary<int, float> alpha = new Dictionary<int, float>();      // only the ones not at 1
        readonly HashSet<int> targeted = new HashSet<int>();
        readonly List<int> hits = new List<int>();
        readonly List<int> scratch = new List<int>();
        int tick;

        public int Revision;          // bumped whenever an alpha changes
        public IReadOnlyList<Box> Boxes { get { return boxes; } }
        public bool Any { get { return alpha.Count > 0; } }

        // The bounds of every tagged occluder in these meshes (the drawn region's terrain and static objects).
        public void SetGeometry(params TerrainMesh[] meshes)
        {
            boxes.Clear();
            Dictionary<int, int> index = new Dictionary<int, int>();
            foreach (TerrainMesh m in meshes)
            {
                if (m == null)
                    continue;
                foreach (List<TerrainVertex> list in m.Triangles)
                {
                    if (list == null)
                        continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        TerrainVertex v = list[i];
                        if (v.Occluder == 0)
                            continue;
                        int k;
                        if (!index.TryGetValue(v.Occluder, out k))
                        {
                            k = boxes.Count;
                            index[v.Occluder] = k;
                            boxes.Add(new Box { Id = v.Occluder, MinX = float.MaxValue, MinY = float.MaxValue, MinZ = float.MaxValue,
                                MaxX = float.MinValue, MaxY = float.MinValue, MaxZ = float.MinValue });
                        }
                        Box b = boxes[k];
                        Vec3 p = v.Position;
                        b.MinX = Math.Min(b.MinX, p.X); b.MaxX = Math.Max(b.MaxX, p.X);
                        b.MinY = Math.Min(b.MinY, p.Y); b.MaxY = Math.Max(b.MaxY, p.Y);
                        b.MinZ = Math.Min(b.MinZ, p.Z); b.MaxZ = Math.Max(b.MaxZ, p.Z);
                        boxes[k] = b;
                    }
                }
            }
            boxes.RemoveAll(b => b.Id < 0 && b.MaxZ - b.MinZ < MinFeatureHeight);
            Merge();
            Prune();
        }

        // The hit test runs on whole models, as before pieces existed: a model's pieces merged into one box.
        readonly Dictionary<int, int> pieceCount = new Dictionary<int, int>();
        readonly Dictionary<int, float> modelBottom = new Dictionary<int, float>();
        public const float AtBaseTolerance = 64.0f;   // a piece whose bottom is this close to its model's bottom rests on the ground

        void Merge()
        {
            models.Clear();
            pieceCount.Clear();
            modelBottom.Clear();
            Dictionary<int, int> index = new Dictionary<int, int>();
            foreach (Box b in boxes)
            {
                int id = BaseOf(b.Id), k, n;
                pieceCount.TryGetValue(id, out n);
                pieceCount[id] = n + 1;
                if (!index.TryGetValue(id, out k))
                {
                    index[id] = models.Count;
                    Box m = b;
                    m.Id = id;
                    models.Add(m);
                    continue;
                }
                Box u = models[k];
                u.MinX = Math.Min(u.MinX, b.MinX); u.MaxX = Math.Max(u.MaxX, b.MaxX);
                u.MinY = Math.Min(u.MinY, b.MinY); u.MaxY = Math.Max(u.MaxY, b.MaxY);
                u.MinZ = Math.Min(u.MinZ, b.MinZ); u.MaxZ = Math.Max(u.MaxZ, b.MaxZ);
                models[k] = u;
            }
            foreach (Box m in models)
                modelBottom[m.Id] = m.MinZ;
        }

        // A region change rebuilds the geometry: occluders still drawn keep their alpha (no flash to opaque at a
        // region border); the ones the region rule now hides are dropped.
        void Prune()
        {
            HashSet<int> present = new HashSet<int>();
            foreach (Box b in boxes)
                present.Add(b.Id);
            int before = alpha.Count;
            foreach (int id in new List<int>(alpha.Keys))
                if (!present.Contains(id))
                    alpha.Remove(id);
            targeted.RemoveWhere(id => !present.Contains(id));
            if (alpha.Count != before)
                Revision++;
        }

        public void SetBoxes(IEnumerable<Box> list)
        {
            boxes.Clear();
            boxes.AddRange(list);
            Merge();
            Prune();
        }

        public void Clear()
        {
            if (alpha.Count > 0 || targeted.Count > 0)
                Revision++;
            alpha.Clear();
            targeted.Clear();
            tick = 0;
        }

        public float Alpha(int id)
        {
            float a;
            return id != 0 && alpha.TryGetValue(id, out a) ? a : 1.0f;
        }

        // The pieces of a model fade together, as one placement did before pieces: a hit model brings in its pieces,
        // except the low ones, which stay opaque - the stone slab inside efens' ring of standing stones (decided
        // 2026-11-03).
        void AddSiblings(List<int> into, float heroGroundZ)
        {
            HashSet<int> hit = null;
            foreach (int id in into)
            {
                if (id <= 0) continue;
                if (hit == null) hit = new HashSet<int>();
                hit.Add(id);
            }
            if (hit == null)
                return;
            into.RemoveAll(id => id > 0);
            foreach (Box b in boxes)
            {
                if (b.Id <= 0 || !hit.Contains(BaseOf(b.Id)))
                    continue;
                // a low piece of a model in pieces stays: lower than the hero, or itself shorter than him and on the
                // model's ground (the slab in the stone ring stands on the ring's mound, above the feet of a hero
                // outside it). A one-piece
                // model was hit as a whole and keeps the whole-box rules.
                int count;
                pieceCount.TryGetValue(BaseOf(b.Id), out count);
                if (count > 1 && (b.MaxZ <= heroGroundZ + HeroHeight
                    || (b.MaxZ - b.MinZ <= HeroHeight && b.MinZ <= modelBottom[BaseOf(b.Id)] + AtBaseTolerance)))
                    continue;   // ...short and resting at the model's base (not a lintel up on the stones)
                into.Add(b.Id);
            }
        }

        // Faded for the mouse: any piece of the placement aimed at or mostly see-through.
        public bool IsPlacementFaded(int placement)
        {
            int id = PlacementId(placement);
            foreach (int t in targeted)
                if (BaseOf(t) == id) return true;
            foreach (KeyValuePair<int, float> a in alpha)
                if (BaseOf(a.Key) == id && a.Value < FadedBelow) return true;
            return false;
        }

        // Faded for the mouse: aimed at by the fade or already mostly see-through.
        public bool IsFaded(int id)
        {
            if (id == 0)
                return false;
            float a;
            return targeted.Contains(id) || (alpha.TryGetValue(id, out a) && a < FadedBelow);
        }

        // The occluders whose bounds, grown by `radius`, the segment crosses. Overhead ones (an arch span or a bridge
        // the hero walks under, whose lowest point is above his head) count like any other. Skipped: what the hero
        // stands ON - he is inside its footprint, its bottom is at or below his feet and its top below his head
        // (a floor, a bridge deck with its parapets); and what stands right next to him (horizontal distance below
        // NearHero and reaching down below his head, e.g. the house wall he leans on), which stays an opaque wall; and
        // anything whose top is below the hero's height (a table, a crate), which cannot hide him.
        public void SegmentHits(Vec3 eye, Vec3 hero, float radius, float heroGroundZ, List<int> into)
        {
            into.Clear();
            Vec3 d = new Vec3(hero.X - eye.X, hero.Y - eye.Y, hero.Z - eye.Z);
            foreach (Box b in models)
            {
                if (b.MaxZ <= heroGroundZ + HeroHeight)
                    continue;   // lower than the hero (a table, a crate, a low wall): never hides him
                if (hero.X >= b.MinX && hero.X <= b.MaxX && hero.Y >= b.MinY && hero.Y <= b.MaxY
                    && b.MinZ <= heroGroundZ + StandOnTolerance && b.MaxZ <= heroGroundZ + HeroHeight)
                    continue;
                if (b.MinZ < heroGroundZ + HeroHeight)
                {
                    float dx = Math.Max(0, Math.Max(b.MinX - hero.X, hero.X - b.MaxX));
                    float dy = Math.Max(0, Math.Max(b.MinY - hero.Y, hero.Y - b.MaxY));
                    if (dx * dx + dy * dy < NearHero * NearHero && !EntersFar(eye, d, hero, b))
                        continue;
                }
                if (SegmentBox(eye, d, b.MinX - radius, b.MinY - radius, b.MinZ - radius, b.MaxX + radius, b.MaxY + radius, b.MaxZ + radius))
                    into.Add(b.Id);
            }
        }

        // The segment enters the (ungrown) box farther than NearReach from the hero: what blocks is out towards the
        // camera (a tree canopy reaching over the hero), not the wall at his side.
        static bool EntersFar(Vec3 o, Vec3 d, Vec3 hero, Box b)
        {
            float t0 = 0, t1 = 1;
            if (!(Slab(o.X, d.X, b.MinX, b.MaxX, ref t0, ref t1) && Slab(o.Y, d.Y, b.MinY, b.MaxY, ref t0, ref t1) && Slab(o.Z, d.Z, b.MinZ, b.MaxZ, ref t0, ref t1)))
                return false;
            float ex = o.X + d.X * t0 - hero.X, ey = o.Y + d.Y * t0 - hero.Y;
            return ex * ex + ey * ey > NearReach * NearReach;
        }

        // Slab test of eye + d * t, t in [0, 1].
        public static bool SegmentBox(Vec3 o, Vec3 d, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            float t0 = 0, t1 = 1;
            return Slab(o.X, d.X, x0, x1, ref t0, ref t1) && Slab(o.Y, d.Y, y0, y1, ref t0, ref t1) && Slab(o.Z, d.Z, z0, z1, ref t0, ref t1);
        }

        static bool Slab(float o, float d, float lo, float hi, ref float t0, ref float t1)
        {
            if (Math.Abs(d) < 1e-6f)
                return o >= lo && o <= hi;
            float a = (lo - o) / d, b = (hi - o) / d;
            if (a > b) { float t = a; a = b; b = t; }
            t0 = Math.Max(t0, a);
            t1 = Math.Min(t1, b);
            return t0 <= t1;
        }

        // One ease step towards target (exponential, TauOut down, TauIn up); snaps within 0.005.
        public static float Ease(float current, float target, float dt)
        {
            float tau = target < current ? TauOut : TauIn;
            float a = current + (target - current) * (1.0f - (float)Math.Exp(-dt / tau));
            return Math.Abs(a - target) < 0.005f ? target : a;
        }

        // Per game tick, outdoors and indoors alike (rooms such as Elsbeth's manor have walls and
        // arches between the eye and the hero too). What the region rule hides is not in the geometry, so the two
        // never fight.
        public void Tick(float dt, Vec3 eye, Vec3 heroGround)
        {
            Tick(dt, eye, heroGround, false);
        }

        // scriptedShot: a vignette camera (CamCut/CamPan) holds the view. Those shots are authored for the original,
        // which never fades, so nothing fades and what was faded comes back at once (the eriv ferry: from pos100 the
        // line to the hero crosses the boat's box, and the whole boat went see-through under him).
        public void Tick(float dt, Vec3 eye, Vec3 heroGround, bool scriptedShot)
        {
            bool on = Enabled && !scriptedShot;
            if (!on)
                targeted.Clear();
            else if (tick++ % HitEveryTicks == 0)
            {
                Vec3 aim = new Vec3(heroGround.X, heroGround.Y, heroGround.Z + HeroHeight * HeroAim);
                SegmentHits(eye, aim, Radius, heroGround.Z, hits);
                AddSiblings(hits, heroGround.Z);
                targeted.Clear();
                foreach (int id in hits)
                {
                    targeted.Add(id);
                    if (!alpha.ContainsKey(id))
                        alpha[id] = 1.0f;
                }
            }
            if (!on && alpha.Count > 0)
            {
                Clear();
                return;
            }
            if (alpha.Count == 0)
                return;
            scratch.Clear();
            scratch.AddRange(alpha.Keys);
            foreach (int id in scratch)
            {
                float a = alpha[id];
                float b = Ease(a, targeted.Contains(id) ? OccluderAlpha : 1.0f, dt);
                if (b != a)
                    Revision++;
                if (b >= 1.0f)
                    alpha.Remove(id);
                else
                    alpha[id] = b;
            }
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Model;
using Soulbringer.Formats.Save;
using Soulbringer.Maths;
using Soulbringer.Physics;
using Soulbringer.Play;

namespace Soulbringer.World
{
    public class MineCarts
    {
        public readonly List<MineCart> Carts = new List<MineCart>();
        public readonly List<byte[]> Emitters = new List<byte[]>();
        public bool[] IsCart = new bool[0];
        public CollisionWorld Collision = new CollisionWorld();
        public byte[] Saved; // original MINESTART body, including the unrelated transform tail
        public string SavedLevel; // the level Saved's transform tail belongs to (the loaded files' header level)
        public int Revision;
        public bool HeroPushingEnabled; // transient debug option (--cartpush), off by default
        byte[] transformWords;

        public void Bind(PlaySession play)
        {
            Carts.Clear();
            Collision = new CollisionWorld(); Collision.MinX = Collision.MinY = float.MinValue;
            Revision++;
            IsCart = new bool[play.Objects == null ? 0 : play.Objects.Placements.Count];
            BindTransformWords(play);
            if (play.Objects == null || !string.Equals(play.Level.Directory, "diamond", StringComparison.OrdinalIgnoreCase))
                return;
            for (int n = 0; n < 7; n++)
            {
                MineCart c = new MineCart();
                foreach (RtrRecord r in play.Objects.Rtr)
                {
                    if (!string.Equals(r.Id, "cart" + (n + 1), StringComparison.OrdinalIgnoreCase)) continue;
                    for (int i = 0; i < play.Objects.Placements.Count; i++)
                    {
                        ObjectPlacement p = play.Objects.Placements[i];
                        if (p.X != r.X || p.Y != r.Y || !string.Equals(play.Objects.ModelName(p.ModelIndex), r.Model, StringComparison.OrdinalIgnoreCase)) continue;
                        c.Placement = i;
                        c.Pose = Copy(p);
                        c.X = p.X; c.Y = p.Y;
                        c.Body = play.Files == null ? null : play.ColOf(r.Model);
                        IsCart[i] = true;
                        break;
                    }
                }
                if (c.Pose != null)
                {
                    SaveBytes.SetUShort(c.Raw, 0, (ushort)c.Placement);
                    if (Saved != null && Saved.Length >= 172 && SaveBytes.GetInt(Saved, Saved.Length-4) == 0)
                    {
                        Array.Copy(Saved, n * 24, c.Raw, 0, 24);
                        c.Direction = c.Raw[2]; c.Speed = SaveBytes.GetFloat(c.Raw, 4);
                        c.X = SaveBytes.GetInt(c.Raw, 8); c.Y = SaveBytes.GetInt(c.Raw, 12);
                        c.Pose.X = (int)c.X; c.Pose.Y = (int)c.Y;
                    }
                    CollisionWorld body = new CollisionWorld();
                    ObjectPlacement local = Copy(c.Pose); local.X = local.Y = 0;
                    body.AddStatic(c.Body, local, true);
                    c.Left = c.Top = float.MaxValue; c.Right = c.Bottom = float.MinValue;
                    foreach (float[] polygon in body.Polygons)
                    for (int j = 0; j < polygon.Length; j += 2)
                    {
                        c.Left = Math.Min(c.Left, polygon[j]); c.Right = Math.Max(c.Right, polygon[j]);
                        c.Top = Math.Min(c.Top, polygon[j+1]); c.Bottom = Math.Max(c.Bottom, polygon[j+1]);
                    }
                }
                Carts.Add(c);
            }
            Rebuild(play);
        }

        // MINE's tail has no stored count: the original reader consumes exactly g_xform_count
        // pairs (0x5998a0). A template from a different level therefore cannot supply this tail.
        void BindTransformWords(PlaySession play)
        {
            transformWords = null;
            if (play.Objects == null) return;
            transformWords = new byte[play.Objects.Placements.Count*8];
            if (Saved != null && Saved.Length == 172+transformWords.Length && 
                string.Equals(SavedLevel, play.Level.Directory, StringComparison.OrdinalIgnoreCase))
            {
                Array.Copy(Saved,168,transformWords,0,transformWords.Length);
                return;
            }
            if (play.Files == null) return;
            for (int i = 0; i < play.Objects.Placements.Count; i++)
            {
                ObjectPlacement p = play.Objects.Placements[i];
                if ((p.NoCollision & 1) != 0 || p.ModelIndex < 0 || p.ModelIndex >= play.Objects.Models.Count) continue;
                ColFile col = play.ColOf(play.Objects.ModelName(p.ModelIndex));
                if (col == null || !col.CanCollide) continue;
                // 0x67d5c0 stores the .col centre parameters in xform +0x3c/+0x40.
                SaveBytes.SetInt(transformWords,i*8,col.CentreX);
                SaveBytes.SetInt(transformWords,i*8+4,col.CentreY);
            }
        }

        public static ObjectPlacement Copy(ObjectPlacement p)
        {
            return new ObjectPlacement { ModelIndex = p.ModelIndex, X = p.X, Y = p.Y, Height = p.Height,
                Angle = p.Angle, ScaleX = p.ScaleX, ScaleY = p.ScaleY, ScaleZ = p.ScaleZ,
                Region = p.Region, NoCollision = p.NoCollision };
        }

        // was: misc_dir_slot_set_direction_play_sound (0x482d18). Reissuing the same direction is silent.
        public void Move(PlaySession play, int number, string direction)
        {
            if (number < 1 || number > Carts.Count || direction.Length == 0) return;
            byte dir;
            switch (direction[0])
            {
                case 'n': dir = 1; break; case 'e': dir = 2; break;
                case 's': dir = 4; break; case 'w': dir = 8; break; default: return;
            }
            MineCart c = Carts[number - 1];
            if (c.Pose == null || c.Direction == dir) return;
            c.Direction = dir;
            Vec3 start = new Vec3(play.Hero.X, play.Hero.Y, play.Ground.GroundHeight(play.Hero.X, play.Hero.Y) + 10);
            Vec3 end = new Vec3(c.X, c.Y, c.Pose.Height + 10);
            play.Strikes.Add(LightningStrike.CartArc(start, end, play.FxRandom));
            play.Strikes.Add(LightningStrike.CartArc(start, end, play.FxRandom));
            play.Sounds.Add(new SoundRequest { Index = dir == 1 || dir == 2 ? 0x2fb : 0x2fc, X = play.Hero.X, Y = play.Hero.Y });
        }

        // was: DoCartEffects (0x5beb90), behaviour 11 (0x4ef740), timer 0x4f3d40.
        public void Effects()
        {
            foreach (MineCart c in Carts)
            {
                if (c.Direction == 0 || c.Pose == null || Emitters.Count >= 100) continue;
                byte[] raw = new byte[0x34];
                SaveBytes.SetFloat(raw, 0x18, 165); raw[0x1c] = 8; raw[0x1d] = (byte)c.Placement;
                SaveBytes.SetFloat(raw, 0x20, 0.5f);
                SaveBytes.SetInt(raw, 0x28, 2); SaveBytes.SetInt(raw, 0x2c, 15); SaveBytes.SetInt(raw, 0x30, 79);
                Emitters.Add(raw);
            }

        }

        // was: misc_moving_xform_update_and_sound (0x482ec4), ai_clear_flagged_slots (0x1001ba60).
        // nscart locks X, ewcart locks Y. Terrain/static objects and the other carts supply the track ends.
        public bool Update(PlaySession play, float seconds)
        {
            if (Carts.Count == 0) return false;
            bool changed = false;
            foreach (MineCart c in Carts) c.Moving = false;
            CollisionWorld doors = play.Collision.Extra;
            // The cart collision is appended after the doors; do not sweep a cart against itself.
            if (doors != null) doors.Extra = null;
            for (int i = 0; i < Carts.Count; i++)
            {
                MineCart c = Carts[i];
                if (c.Pose == null) continue;
                if (c.Direction != 0)
                {
                    float delta = seconds / 0.03f;
                    c.Speed = c.Direction == 1 || c.Direction == 8 ? Math.Max(-256, c.Speed - delta) : Math.Min(256, c.Speed + delta);
                    bool ns = string.Equals(play.Objects.ModelName(c.Pose.ModelIndex), "nscart", StringComparison.OrdinalIgnoreCase);
                    float dx = ns ? 0 : c.Speed * seconds * PlaySession.GameTimeScale;
                    float dy = ns ? c.Speed * seconds * PlaySession.GameTimeScale : 0;
                    c.Moving |= MoveBody(play, i, dx, dy, 0);
                    play.Sounds.Add(new SoundRequest { Name = "crak" + (i+1) + ".wav", X = c.X, Y = c.Y, MovingLoop = true });
                }
            }
            for (int i = Emitters.Count-1; i >= 0; i--)
            {
                byte[] raw = Emitters[i];
                float ticks = seconds / 0.03f;
                float phase = SaveBytes.GetFloat(raw, 0x24) + ticks*SaveBytes.GetFloat(raw, 0x20);
                int steps = (int)phase;
                SaveBytes.SetFloat(raw, 0x24, phase-steps);
                for (int step = 0; step < steps; step++)
                foreach (MineCart c in Carts)
                {
                    if (c.Pose == null || (byte)c.Placement != raw[0x1d]) continue;
                    ObModel model = play.Models == null ? null : play.Models.Get(play.Objects.ModelName(c.Pose.ModelIndex));
                    if (model != null && model.Vertices.Length > 0)
                    {
                        Vec3 a = Vertex(play, c, model), b = Vertex(play, c, model);
                        // Retain the original 0x4ef740 start-Z typo and ground clamp.
                        a.Z = Math.Min(a.X, play.Ground.GroundHeight(a.X, a.Y) + 50);
                        play.Strikes.Add(LightningStrike.CartArc(a, b, play.FxRandom));
                    }
                    break;
                }
                float remaining = SaveBytes.GetFloat(raw, 0x18) - ticks;
                if (remaining < 0) Emitters.RemoveAt(i);
                else SaveBytes.SetFloat(raw, 0x18, remaining);
            }
            foreach (MineCart c in Carts)
            {
                if (c.Pose == null) continue;
                if (c.Pose.X != (int)c.X || c.Pose.Y != (int)c.Y) changed = true;
                c.Pose.X = (int)c.X; c.Pose.Y = (int)c.Y;
            }
            if (changed) Rebuild(play);
            if (doors != null) doors.Extra = Collision;
            return changed;
        }

        // The free cart (cart5) is pushed along its unlocked axis by cart3/cart4. Perpendicular
        // contact blocks both bodies; this is the central interlock of the stone puzzle (ai 0x10018f10).
        bool MoveBody(PlaySession play, int index, float dx, float dy, int visited)
        {
            if ((visited & (1 << index)) != 0 || (dx == 0 && dy == 0)) return false;
            visited |= 1 << index;
            MineCart c = Carts[index];
            float hx = (c.Right-c.Left)/2, hy = (c.Bottom-c.Top)/2;
            float cx = c.X+(c.Left+c.Right)/2, cy = c.Y+(c.Top+c.Bottom)/2;
            float limit = play.Collision.SweepBox(cx, cy, hx, hy, dx, dy);
            for (int j = 0; j < Carts.Count; j++)
            {
                MineCart other = Carts[j];
                if ((visited & (1 << j)) != 0 || other.Pose == null) continue;
                CollisionWorld obstacle = new CollisionWorld();
                ObjectPlacement pose = Copy(other.Pose); pose.X = (int)other.X; pose.Y = (int)other.Y;
                obstacle.AddStatic(other.Body, pose, true);
                float contact = obstacle.SweepBox(cx, cy, hx, hy, dx, dy);
                if (contact >= limit) continue;
                bool ns = string.Equals(play.Objects.ModelName(other.Pose.ModelIndex), "nscart", StringComparison.OrdinalIgnoreCase);
                if ((ns && dx == 0) || (!ns && dy == 0))
                {
                    float before = dx != 0 ? other.X : other.Y;
                    MoveBody(play, j, dx*(limit-contact), dy*(limit-contact), visited);
                    float pushed = (dx != 0 ? other.X : other.Y) - before;
                    float fraction = pushed / (dx != 0 ? dx : dy);
                    limit = Math.Min(limit, contact + fraction);
                }
                else limit = contact;
            }
            c.X += dx*limit; c.Y += dy*limit;
            c.Moving |= limit > 0;
            return limit > 0;
        }

        // Movable .col bodies resolve in the map plane; no riding/height attachment exists in
        // ai_obj_resolve_pair_overlap (0x10018f10). Hero pushing is available only as a debug option.
        public void ResolveHero(PlaySession play, float oldX, float oldY)
        {
            if (Carts.Count == 0 || play.Hero.Params.NoClip) return;
            CollisionWorld doors = play.Collision.Extra;
            if (doors != null) doors.Extra = null;
            bool changed = false;
            foreach (MineCart c in Carts)
            {
                if (c.Pose == null) continue;
                CollisionWorld body = new CollisionWorld();
                body.AddStatic(c.Body, c.Pose, true);
                if (!body.Overlaps(play.Hero.X, play.Hero.Y, play.Hero.Params.Radius)) continue;
                if (c.Moving && play.Combat != null) play.Combat.CartHit(play.Combat.Hero);
                bool ns = string.Equals(play.Objects.ModelName(c.Pose.ModelIndex), "nscart", StringComparison.OrdinalIgnoreCase);
                float dx = play.Hero.X-oldX, dy = play.Hero.Y-oldY, radius = play.Hero.Params.Radius;
                float pushX = dx > 0 ? play.Hero.X+radius-(c.X+c.Left) : play.Hero.X-radius-(c.X+c.Right);
                float pushY = dy > 0 ? play.Hero.Y+radius-(c.Y+c.Top) : play.Hero.Y-radius-(c.Y+c.Bottom);
                if (HeroPushingEnabled && ((ns && dy != 0) || (!ns && dx != 0)))
                    changed |= MoveBody(play, Carts.IndexOf(c), ns ? 0 : pushX, ns ? pushY : 0, 0);
            }
            if (changed)
            {
                foreach (MineCart c in Carts)
                    if (c.Pose != null) { c.Pose.X = (int)c.X; c.Pose.Y = (int)c.Y; }
                Rebuild(play); play.DoorRevision++;
            }
            Collision.PushOut(ref play.Hero.X, ref play.Hero.Y, play.Hero.Params.Radius);
            if (play.Combat != null)
            foreach (Soulbringer.Combat.Fighter npc in play.Combat.Npcs)
            {
                if (!npc.Alive()) continue;
                foreach (MineCart c in Carts)
                {
                    if (!c.Moving || c.Pose == null) continue;
                    CollisionWorld body = new CollisionWorld(); body.AddStatic(c.Body, c.Pose, true);
                    if (body.PushOut(ref npc.Mover.X, ref npc.Mover.Y, npc.Mover.Params.Radius)) play.Combat.CartHit(npc);
                }
            }
            if (doors != null) doors.Extra = Collision;
        }

        static Vec3 Vertex(PlaySession play, MineCart c, ObModel model)
        {
            ObVertex v = model.Vertices[(int)(play.FxRandom.Next() * model.Vertices.Length / 32768.0f)];
            double s = Math.Sin(c.Pose.Angle), co = Math.Cos(c.Pose.Angle);
            return new Vec3((float)(v.X*c.Pose.ScaleX*co + v.Z*c.Pose.ScaleZ*s) + c.Pose.X,
                (float)(v.Z*c.Pose.ScaleZ*co - v.X*c.Pose.ScaleX*s) + c.Pose.Y, v.Y*c.Pose.ScaleY + c.Pose.Height);
        }

        public void Rebuild(PlaySession play)
        {
            Collision = new CollisionWorld(); Collision.MinX = Collision.MinY = float.MinValue;
            foreach (MineCart c in Carts)
            {
                if (c.Pose == null) continue;
                Collision.AddStatic(c.Body, c.Pose, true);
            }
            Revision++;
        }

        public static bool IsCartEmitter(byte[] raw)
        {
            return raw != null && raw.Length == 0x34 && raw[0x1c] == 8 &&
                SaveBytes.GetInt(raw, 0x28) == 2 && SaveBytes.GetInt(raw, 0x2c) == 15 && SaveBytes.GetInt(raw, 0x30) == 79;
        }

        public void LoadEffects(List<byte[]> records)
        {
            Emitters.Clear();
            foreach (byte[] raw in records)
                if (IsCartEmitter(raw)) Emitters.Add((byte[])raw.Clone());
        }

        public void StoreEffects(List<byte[]> records)
        {
            List<byte[]> updated = new List<byte[]>();
            int next = 0;
            foreach (byte[] raw in records)
            {
                if (!IsCartEmitter(raw)) updated.Add(raw);
                else if (next < Emitters.Count) updated.Add((byte[])Emitters[next++].Clone());
            }
            while (next < Emitters.Count && updated.Count < 100) updated.Add((byte[])Emitters[next++].Clone());
            records.Clear(); records.AddRange(updated);
        }

        // was: save_write_world_state (0x59a0a0), save_read_game_file (0x598190).
        public byte[] Save(byte[] previous)
        {
            // The seven cart records are global, but the following transform words belong to the
            // level being saved. Never transplant diamond's transform tail into an eriv save.
            byte[] data;
            if (transformWords != null)
            {
                data = new byte[172+transformWords.Length];
                Array.Copy(transformWords,0,data,168,transformWords.Length);
            }
            else data = previous != null && previous.Length >= 172 ? (byte[])previous.Clone() : new byte[172];
            if (Carts.Count == 0)
            {
                if (Saved != null && Saved.Length >= 172)
                {
                    Array.Copy(Saved, 0, data, 0, 168);
                    SaveBytes.SetInt(data, data.Length-4, SaveBytes.GetInt(Saved, Saved.Length-4));
                }
                else
                {
                    Array.Clear(data, 0, 168);
                    SaveBytes.SetInt(data, data.Length-4, 1); // first diamond entry initialises the carts (0x689230)
                }
                return data;
            }
            for (int i = 0; i < Carts.Count; i++)
            {
                MineCart c = Carts[i];
                if (c.Pose == null) continue;
                c.Raw[2] = c.Direction; SaveBytes.SetFloat(c.Raw, 4, c.Speed);
                SaveBytes.SetInt(c.Raw, 8, c.Pose.X); SaveBytes.SetInt(c.Raw, 12, c.Pose.Y);
                SaveBytes.SetInt(c.Raw, 16, c.Pose.X); SaveBytes.SetInt(c.Raw, 20, c.Pose.Y);
                Array.Copy(c.Raw, 0, data, i*24, 24);
            }
            SaveBytes.SetInt(data, data.Length-4, 0);
            Saved = data;
            return data;
        }
    }
}

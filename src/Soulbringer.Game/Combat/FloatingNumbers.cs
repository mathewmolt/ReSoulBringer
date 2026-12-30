// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Sixteen shared signed-number widgets (0x3557b24). No merging, displacement, fade or distance scaling.
    public class FloatingNumbers
    {
        public const int Capacity = 16;
        public const float Near = 10; // original projection threshold at 0x3688520 (0x50f558)
        public List<FloatingNumber> Active = new List<FloatingNumber>();

        // camera_xz_within_range (0x45c104) and gfx_project_point_to_screen's near-plane rejection.
        public static bool InFront(Vec3 position, Vec3 eye, Vec3 target)
        {
            double dx = target.X - eye.X, dy = target.Y - eye.Y, dz = target.Z - eye.Z;
            double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            double depth = ((position.X - eye.X) * dx + (position.Y - eye.Y) * dy + (position.Z - eye.Z) * dz) / length;
            return depth >= Near;
        }

        // Called before HP application: show the calculated signed delta, including zero and overkill.
        public bool Spawn(Vec3 position, int value, Vec3 eye, Vec3 target, int rangeCells, bool suppressed)
        {
            double dx = position.X - target.X, dy = position.Y - target.Y;
            if (suppressed || !(Math.Sqrt(dx * dx + dy * dy) <= (rangeCells << 9)) || !InFront(position, eye, target))
                return false;
            for (int slot = 0; slot < Capacity; slot++)
            {
                bool used = false;
                foreach (FloatingNumber number in Active)
                    if (number.Slot == slot) used = true;
                if (used) continue;
                Active.Add(new FloatingNumber { Slot = slot, Value = value, Position = position });
                return true;
            }
            return false;
        }

        public void Update(float seconds, Vec3 eye, Vec3 target, int mapWidth = 0, int mapHeight = 0)
        {
            double dt = seconds / 0.03;
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                FloatingNumber number = Active[i];
                if (number.New)
                {
                    number.New = false;
                    continue;
                }
                // Explicit Euler: position uses the old velocity, then velocity receives acceleration +1.
                number.Position.Z = (float)(number.Position.Z + dt * number.RiseVelocity);
                number.RiseVelocity = (float)(number.RiseVelocity + dt);
                double life = number.Life - dt;
                number.Life = (float)life;
                // Shared FX pool boundary check (0x57dfa4); range culling itself is birth-only.
                bool outside = mapWidth > 0 && mapHeight > 0 &&
                    (number.Position.X < 256 || number.Position.X > (mapWidth - 2) * 256 ||
                     number.Position.Y < 256 || number.Position.Y > (mapHeight - 2) * 256);
                if (outside || life < 0 || !InFront(number.Position, eye, target))
                    Active.RemoveAt(i); // ui_slot_table_clear_by_row (0x468260)
            }
        }
    }
}

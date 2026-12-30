// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Level;

namespace Soulbringer.Interaction
{
    // tele.dat trigger rectangles and arrival points (docs/formats/level-points.md, docs/mechanics/interaction.md).
    // A record with an `m_` / `t_` message is a trigger: the half of its x..x+w, y..y+h rectangle on the side its
    // angle points to (in quarter-turn bands) fires when the player's integer map position is inside it.
    // A teleport to a record places the player at a point a quarter into the rectangle on the opposite side, facing
    // the record's angle, so the arrival point lies outside that record's own trigger half.
    public static class TelePoints
    {
        const double Band1 = 0.78531495, Band2 = 2.35594485, Band3 = 3.92657475, Band4 = 5.49720465;

        // The trigger rectangle (inclusive bounds), or false when w or h is 0.
        // was: misc_rect_records_run_triggers_for_objs_inside (0x6804d0) rect bounds + misc_avg_coord_pair_by_angle (0x54805c)
        public static bool TriggerRect(PointRecord r, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = r.X;
            y0 = r.Y;
            x1 = r.X + r.W;
            y1 = r.Y + r.H;
            if (r.W == 0 || r.H == 0)
                return false;
            if (!IsTrigger(r))
                return true;
            double f = r.Angle;
            if (Band2 >= f && f >= Band1)
                x1 = (x0 + x1) / 2;
            else if (!(f > Band3) && f >= Band2)
                y0 = (y0 + y1) / 2;
            else if (!(f > Band4) && f >= Band3)
                x0 = (x0 + x1) / 2;
            else
                y1 = (y0 + y1) / 2;
            return true;
        }

        // Where a teleport to this record puts the player. was: misc_rect_pick_point_by_angle (0x549c8c)
        public static void ArrivalPoint(PointRecord r, out int x, out int y)
        {
            double f = r.Angle;
            if (!(Band2 < f) && !(f < Band1))
            {
                x = r.X + ((r.W * 3) >> 2);
                y = r.Y + (r.H >> 1);
            }
            else if (!(f > Band3) && !(f < Band2))
            {
                x = r.X + (r.W >> 1);
                y = r.Y + (r.H >> 2);
            }
            else if (!(f > Band4) && !(f < Band3))
            {
                x = r.X + (r.W >> 2);
                y = r.Y + (r.H >> 1);
            }
            else
            {
                x = r.X + (r.W >> 1);
                y = r.Y + ((r.H * 3) >> 2);
            }
        }

        public static bool IsTrigger(PointRecord r)
        {
            string m = r.Message;
            return m != null && m.Length > 2 && m[1] == '_' && (m[0] == 't' || m[0] == 'm');
        }

        // The first trigger record containing the map position (mapX, mapY), or null.
        public static PointRecord TriggerAt(List<PointRecord> tele, int mapX, int mapY)
        {
            foreach (PointRecord r in tele)
            {
                if (!IsTrigger(r))
                    continue;
                int x0, y0, x1, y1;
                if (!TriggerRect(r, out x0, out y0, out x1, out y1))
                    continue;
                if (mapX >= x0 && mapX <= x1 && mapY >= y0 && mapY <= y1)
                    return r;
            }
            return null;
        }
    }
}

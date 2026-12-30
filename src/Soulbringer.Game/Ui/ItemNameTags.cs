// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // Deliberate rebuild feature: projected ground-item labels while Left Alt is held.
    public class ItemNameTags
    {
        public class Tag
        {
            public InteractTarget Target;
            public UiRect Rect;
        }
        public List<Tag> Tags = new List<Tag>();
        public List<UiRect> Reserved = new List<UiRect>();

        public void Begin(PlaySession session, UiInput input, bool blocked)
        {
            Tags.Clear();
            Reserved.Clear();
            Enabled = input.LeftAlt && !blocked && session != null && !session.Paused &&
                (session.Script == null || !session.Script.WorldClicksLocked());
        }
        public bool Enabled;

        // Projection and viewport clipping belong to Platform. Coordinates here use its uniform UI scale.
        public void Add(PlaySession session, WorldThingMesh mesh, float x, float y, UiRect bounds, UiFont font, Soulbringer.Atmosphere.DistanceFade fade = null)
        {
            if (!Enabled || mesh.Item == null || font == null ||
                !Soulbringer.Formats.Map.RomFile.RegionVisible(session.CurrentRegion, (byte)mesh.Region) ||
                !bounds.Contains(x, y)) return;
            if (!Soulbringer.Atmosphere.DistanceFade.Visible(fade,
                (mesh.MinX + mesh.MaxX) / 2, (mesh.MinY + mesh.MaxY) / 2)) return;
            string name = session.Items != null ? session.Items.DisplayName(mesh.Item) : mesh.Item.Def.Name;
            if (string.IsNullOrEmpty(name)) return;
            float w = Math.Min(bounds.Width, font.Measure(name) + 6), h = font.LineHeight + 6;
            if (h > bounds.Height) return;
            float left = Math.Clamp(x - w / 2, bounds.X0, bounds.X1 - w);
            float top = Math.Clamp(y, bounds.Y0, bounds.Y1 - h);
            UiRect rect;
            // Try the preferred column downwards, then scan from the top. If full, try other columns.
            for (int column = -1; column <= (int)Math.Ceiling(bounds.Width); column++)
            {
                float cx = column < 0 ? left : Math.Min(bounds.X0 + column, bounds.X1 - w);
                float cy = column < 0 ? top : bounds.Y0;
                while (cy + h <= bounds.Y1)
                {
                    rect = new UiRect(cx, cy, cx + w, cy + h);
                    float next = cy;
                    foreach (Tag tag in Tags)
                        if (rect.X0 < tag.Rect.X1 && rect.X1 > tag.Rect.X0 &&
                            rect.Y0 < tag.Rect.Y1 && rect.Y1 > tag.Rect.Y0)
                            next = Math.Max(next, tag.Rect.Y1);
                    foreach (UiRect obstacle in Reserved)
                        if (rect.X0 < obstacle.X1 && rect.X1 > obstacle.X0 &&
                            rect.Y0 < obstacle.Y1 && rect.Y1 > obstacle.Y0)
                            next = Math.Max(next, obstacle.Y1);
                    if (next == cy)
                    {
                        Tags.Add(new Tag { Target = new InteractTarget { Kind = InteractKind.Item,
                            Thing = mesh, Name = name }, Rect = rect });
                        return;
                    }
                    cy = next;
                }
            }
        }

        public InteractTarget Hit(UiInput input)
        {
            if (input.LeftAlt && Enabled)
                foreach (Tag tag in Tags)
                    if (tag.Rect.Contains(input.PointerX, input.PointerY)) return tag.Target;
            return new InteractTarget();
        }

        public void Build(UiDrawList list, UiFont font)
        {
            foreach (Tag tag in Tags)
            {
                list.Fill(tag.Rect, UiDrawList.BackdropShade);
                int start = list.Cmds.Count;
                font.Draw(list, tag.Target.Name, tag.Rect.X0 + 3, tag.Rect.Y0 + 3, new Color32(230, 200, 120, 255));
                for (int i = start; i < list.Cmds.Count; i++)
                { list.Cmds[i].HasClip = true; list.Cmds[i].Clip = tag.Rect; }
            }
        }
    }
}

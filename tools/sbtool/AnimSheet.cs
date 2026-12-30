// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Character;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Import;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Model;
using Soulbringer.Maths;

namespace Soulbringer.Tools
{
    // Close-up animation contact sheets through the game's own animation code (HeroAnimator: transitions, combat
    // idle, root motion) and held-item frame (HeldItemFrame), software rendered at a fixed scale with the camera
    // following the actor:
    //   sbtool anim <name|dir> --seq "walk:1.5,run:1.5,stop:1.5,draw:3.5,idle:1,undraw:3.5,special:MOAL1"
    //               [--weapon <obj.dat template>] [--set comb1] [--view N] [--pitch deg] [--every s] [--cell px]
    //               [--zoom k] [--centre-y units] [--cols N] [--out sheet.png] [--frames dir]
    // pick:<pickl|pickm|pickh> plays a pick clip as PickAction does (root step, clip yaw) with the item (yellow)
    // placed where the hand is drawn at the event frame; the item is gone from the event frame on (red border).
    // Steps: walk, run, stop (seconds); draw, undraw, idle; special:<clip> (mcap/SPECIAL); capture:<clip> (with root
    // motion). The weapon is drawn flat-shaded (orange = edge toward point 31) wherever the combat code shows it.
    public static partial class CharacterCommands
    {
        public static int Anim(IFileSystem fs, string[] args)
        {
            string dir = CharacterImport.ResolveName(fs, args[1]);
            string seq = "walk:1.5,stop:1.5";
            string weaponName = null, set = "comb1", output = "build/shots/anim/sheet.png", framesDir = null;
            int view = 2, cell = 240, cols = 8;
            float pitch = 25, every = 0.1f, zoom = 1.0f, centreY = 115;
            for (int i = 2; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--seq") seq = args[++i];
                else if (a == "--weapon") weaponName = args[++i];
                else if (a == "--set") set = args[++i];
                else if (a == "--view") view = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--pitch") pitch = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--every") every = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--cell") cell = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--centre-y") centreY = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--zoom") zoom = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--cols") cols = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--out") output = args[++i];
                else if (a == "--frames") framesDir = args[++i];
            }
            CharacterAtlasBuilder built = CharacterImport.BuildAsset(fs, dir);
            CharacterAsset asset = built.Asset;
            LimbSkeleton skeleton = CharacterImport.SkeletonFor(fs, asset.TypeOverride, asset.Name);
            MotionLibrary lib = new MotionLibrary(fs, new CharacterTypes(fs).Name(asset.Name, asset.TypeOverride));
            HeroAnimator anim = new HeroAnimator(lib);
            PlayerMover mover = new PlayerMover();
            mover.X = 0; mover.Y = 0; mover.Heading = 0;

            ItemDef weapon = null;
            ObModel model = null;
            if (weaponName != null)
            {
                weapon = ObjDat.Parse(fs.ReadAllText("data/obj.dat")).Find(weaponName);
                if (weapon == null)
                    throw new Exception("no obj.dat template " + weaponName);
                string path = "data/" + weapon.Model + ".ob";
                if (!fs.Exists(path))
                    throw new Exception("no model " + path);
                model = ObModel.Parse(fs.ReadAllText(path), path);
            }
            WeaponMoves weaponMoves = WeaponMoves.Load(fs, ActionsDat.Parse(fs.ReadAllText("data/actions.dat")), "male");
            anim.Player.StaffWeapon = weaponMoves.StaffLayout(weapon);
            Fighter fighter = new Fighter { Anim = anim, Weapon = weapon == null ? null : Soulbringer.Items.Item.Create(weapon, "sheet", 1) };
            bool weaponShown = false;
            List<Soulbringer.Interaction.PickEntry> picks = Soulbringer.Interaction.PickMotion.Load(fs, lib, "male");
            Vec3? item = null;
            Soulbringer.Interaction.PickEntry pick = null;

            List<byte[]> frames = new List<byte[]>();
            const float Dt = 1.0f / 30.0f;
            float sinceShot = every;
            foreach (string stepText in seq.Split(','))
            {
                string[] p = stepText.Split(':');
                string cmd = p[0].ToLowerInvariant();
                float secs = p.Length > 1 && cmd != "special" && cmd != "capture" && cmd != "pick" && cmd != "attack" ? float.Parse(p[p.Length - 1], CultureInfo.InvariantCulture) : 0;
                mover.State = MoveState.Idle;
                mover.Speed = 0;
                bool waitAction = false;
                if (cmd == "walk" || cmd == "run")
                {
                    mover.State = cmd == "walk" ? MoveState.Walk : MoveState.Run;
                    mover.Speed = cmd == "walk" ? mover.Params.WalkSpeed : mover.Params.RunSpeed;
                }
                else if (cmd == "draw")
                {
                    anim.Stance = set;
                    anim.PlayAction(lib.Resolve(set, "draw", false), -1, false);
                    weaponShown = true;
                    waitAction = true;
                }
                else if (cmd == "undraw")
                {
                    anim.PlayAction(lib.Resolve(set, "undraw", false), -1, false);
                    waitAction = true;
                }
                else if (cmd == "attack")
                {
                    anim.PlayAction(lib.Resolve(set, p[1], false), -1, false);
                    waitAction = true;
                }
                else if (cmd == "pick")
                {
                    pick = picks.Find(e => e.Name == p[1].ToLowerInvariant());
                    if (pick == null)
                        throw new Exception("no pick clip " + p[1]);
                    anim.PlayAction(pick.Clip, pick.Frame, false);
                    anim.ActionYaw = true;
                    anim.RootMotionClip = pick.Clip;
                    anim.RootFixedHeading = true;
                    anim.RootHeading = AnimationPlayer.NormalizeAngle(mover.Heading - anim.SwayOffset());
                    float hx, hy;
                    Soulbringer.Interaction.PickAction.PredictHand(anim, pick, mover.X, mover.Y, out hx, out hy);
                    item = new Vec3(hx, pick.Height, hy);
                    waitAction = true;
                    secs = 0;
                }
                else if (cmd == "special" || cmd == "capture")
                {
                    ClipRef c = lib.Special(p[1]);
                    if (c == null)
                        throw new Exception("no special clip " + p[1]);
                    if (cmd == "special")
                    {
                        anim.PlayAction(c, -1, false);
                        waitAction = true;
                    }
                    else
                    {
                        anim.Player.Play(c, TransitionBlend.WalkLead);
                        anim.RootMotionClip = c;
                        secs = (c.FrameCount - 1) / AnimationPlayer.FramesPerSecond / GaitMeasure.Rate(anim.SpeedStat, 1.0f) + 0.5f;
                    }
                }
                float t = 0;
                for (int guard = 0; guard < 30 * 120; guard++)
                {
                    if (waitAction ? !anim.Busy() : t >= secs)
                        break;
                    if (mover.State != MoveState.Idle)
                    {
                        mover.X += (float)Math.Sin(mover.Heading) * mover.Speed * Dt;
                        mover.Y += (float)Math.Cos(mover.Heading) * mover.Speed * Dt;
                    }
                    anim.Tick(Dt, mover);
                    t += Dt;
                    sinceShot += Dt;
                    if (sinceShot >= every - 1e-4f || (anim.HitThisTick && pick != null))
                    {
                        sinceShot = 0;
                        anim.Pose(mover.X, mover.Y, mover.Heading, null);
                        bool taken = pick != null && anim.ActionHitFired;
                        fighter.WeaponVisible = weaponShown;
                        fighter.Drawing = cmd == "draw";
                        fighter.Undrawing = cmd == "undraw";
                        byte[] img = RenderFrame(asset, built, skeleton, anim.World, mover, weaponShown ? weapon : null, model,
                                               view, pitch, cell, zoom, centreY, taken ? null : item, item != null ? anim.World[Soulbringer.Interaction.PickMotion.HandPoint] : (Vec3?)null, fighter);
                        if (anim.HitThisTick && pick != null)
                            Border(img, cell, 220, 40, 40);
                        frames.Add(img);
                    }
                }
                if (cmd == "undraw")
                {
                    weaponShown = false;
                    anim.Stance = "norm";
                }
                if (cmd == "capture")
                    anim.RootMotionClip = null;
                if (cmd == "pick")
                {
                    anim.RootMotionClip = null;
                    anim.RootFixedHeading = false;
                    anim.ActionYaw = false;
                    item = null;
                    pick = null;
                }
            }
            int rows = (frames.Count + cols - 1) / cols;
            int w = cols * cell, h = Math.Max(1, rows) * cell;
            byte[] sheet = new byte[w * h * 4];
            for (int i = 0; i < frames.Count; i++)
            {
                int ox = (i % cols) * cell, oy = (i / cols) * cell;
                for (int y = 0; y < cell; y++)
                    Array.Copy(frames[i], y * cell * 4, sheet, ((oy + y) * w + ox) * 4, cell * 4);
                if (framesDir != null)
                {
                    Directory.CreateDirectory(framesDir);
                    PngWriter.Write(Path.Combine(framesDir, string.Format(CultureInfo.InvariantCulture, "f{0:000}.png", i)), cell, cell, frames[i]);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            PngWriter.Write(output, w, h, sheet);
            Console.WriteLine("{0}: {1} frames every {2}s -> {3} (end at {4:F0},{5:F0} heading {6:F3})", dir, frames.Count, every, output,
                mover.X, mover.Y, mover.Heading);
            return 0;
        }

        static byte[] RenderFrame(CharacterAsset asset, CharacterAtlasBuilder built, LimbSkeleton skeleton, Vec3[] world,
                                  PlayerMover mover, ItemDef weapon, ObModel model, int view, float pitch, int size, float zoom, float centreY,
                                  Vec3? marker = null, Vec3? hand = null, Fighter fighter = null)
        {
            // Camera azimuth relative to the actor's heading: view 0 = in front, 2 = its right side.
            float fx = (float)Math.Sin(mover.Heading), fy = (float)Math.Cos(mover.Heading);   // forward in (x, y)
            double az = view * Math.PI / 4.0;
            double el = pitch * Math.PI / 180.0;
            float rx = -fy, ry = fx;   // ... and a side direction
            float dx = (float)(fx * Math.Cos(az) + rx * Math.Sin(az)), dy = (float)(fy * Math.Cos(az) + ry * Math.Sin(az));
            Vec3 toCam = new Vec3((float)(dx * Math.Cos(el)), (float)Math.Sin(el), (float)(dy * Math.Cos(el)));
            Vec3 centre = new Vec3(world[4].X, centreY, world[4].Z);
            Vec3 camera = VecMath.Add(centre, VecMath.Scale(toCam, 100000.0f));
            Vec3 fwd = VecMath.Scale(toCam, -1);
            Vec3 right = VecMath.WithLength(VecMath.Cross(fwd, new Vec3(0, 1, 0)), 1);
            Vec3 up = VecMath.Cross(right, fwd);
            float scale = size / 290.0f * zoom;
            float offX = size / 2.0f - VecMath.Dot(centre, right) * scale;
            float offY = size / 2.0f + VecMath.Dot(centre, up) * scale;
            byte[] img = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++)
            {
                img[i * 4] = 96; img[i * 4 + 1] = 112; img[i * 4 + 2] = 128; img[i * 4 + 3] = 255;
            }
            // ground line
            int gy = (int)(offY - 0 * scale);
            if (gy >= 0 && gy < size)
                for (int x = 0; x < size; x++) { img[(gy * size + x) * 4] = 70; img[(gy * size + x) * 4 + 1] = 80; img[(gy * size + x) * 4 + 2] = 90; }

            List<PartQuad> quads = CharacterPoser.Pose(asset, skeleton, world, camera, fwd, null);
            HeldItemFrame hf = new HeldItemFrame();
            bool hasWeapon = weapon != null && model != null &&
                CombatSystem.WeaponFrame(fighter, out hf);
            float weaponDepth = hasWeapon ? VecMath.Dot(VecMath.Sub(world[30], camera), fwd) : 0;
            bool weaponDrawn = false;
            foreach (PartQuad q in quads)
            {
                float qd = VecMath.Dot(VecMath.Sub(q.Centre, camera), fwd);
                if (hasWeapon && !weaponDrawn && weaponDepth > qd)
                {
                    DrawWeapon(img, size, model, hf, right, up, fwd, offX, offY, scale);
                    weaponDrawn = true;
                }
                CharacterAssetView v = asset.Parts[q.Part].Views[q.View];
                float[] sx = new float[4];
                float[] sy = new float[4];
                for (int k = 0; k < 4; k++)
                {
                    sx[k] = offX + VecMath.Dot(q.Corners[k], right) * scale;
                    sy[k] = offY - VecMath.Dot(q.Corners[k], up) * scale;
                }
                FillTriangle(img, size, built.AtlasRgba, asset.AtlasWidth, sx, sy, v.AtlasUv, 0, 1, 2);
                FillTriangle(img, size, built.AtlasRgba, asset.AtlasWidth, sx, sy, v.AtlasUv, 0, 2, 3);
            }
            if (hasWeapon && !weaponDrawn)
                DrawWeapon(img, size, model, hf, right, up, fwd, offX, offY, scale);
            if (marker.HasValue)
                Square(img, size, offX + VecMath.Dot(marker.Value, right) * scale, offY - VecMath.Dot(marker.Value, up) * scale, 4, 250, 220, 40, true);
            if (hand.HasValue)
                Square(img, size, offX + VecMath.Dot(hand.Value, right) * scale, offY - VecMath.Dot(hand.Value, up) * scale, 6, 40, 230, 230, false);
            return img;
        }

        static void Square(byte[] img, int size, float cx, float cy, int r, byte cr, byte cg, byte cb, bool fill)
        {
            for (int y = (int)cy - r; y <= (int)cy + r; y++)
                for (int x = (int)cx - r; x <= (int)cx + r; x++)
                {
                    if (x < 0 || y < 0 || x >= size || y >= size)
                        continue;
                    if (!fill && Math.Abs(x - (int)cx) != r && Math.Abs(y - (int)cy) != r)
                        continue;
                    int o = (y * size + x) * 4;
                    img[o] = cr; img[o + 1] = cg; img[o + 2] = cb; img[o + 3] = 255;
                }
        }

        static void Border(byte[] img, int size, byte r, byte g, byte b)
        {
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < size; i++)
                    foreach (int o in new[] { (k * size + i) * 4, ((size - 1 - k) * size + i) * 4, (i * size + k) * 4, (i * size + size - 1 - k) * 4 })
                    {
                        img[o] = r; img[o + 1] = g; img[o + 2] = b;
                    }
        }

        // Flat-shaded weapon model: model (x, y, z) at 1/100 -> frame origin + x X + y Y + z Z.
        static void DrawWeapon(byte[] img, int size, ObModel m, HeldItemFrame f, Vec3 right, Vec3 up, Vec3 fwd,
                               float offX, float offY, float scale)
        {
            int n = m.Vertices.Length;
            Vec3[] wv = new Vec3[n];
            for (int i = 0; i < n; i++)
            {
                ObVertex v = m.Vertices[i];
                float s = 0.01f;
                wv[i] = VecMath.Add(f.Origin, VecMath.Add(VecMath.Scale(f.X, v.X * s),
                        VecMath.Add(VecMath.Scale(f.Y, v.Y * s), VecMath.Scale(f.Z, v.Z * s))));
            }
            List<ObFace> faces = new List<ObFace>();
            if (m.Triangles != null) faces.AddRange(m.Triangles);
            if (m.Quads != null) faces.AddRange(m.Quads);
            int baseV = m.Objects != null && m.Objects.Length > 0 ? m.Objects[0].FirstVertex : 0;
            foreach (ObFace face in faces)
            {
                Vec3[] c = new Vec3[face.Corners];
                bool ok = true;
                for (int k = 0; k < face.Corners; k++)
                {
                    int idx = baseV + face.Index[k];
                    if (idx < 0 || idx >= n) { ok = false; break; }
                    c[k] = wv[idx];
                }
                if (!ok)
                    continue;
                Vec3 nrm = VecMath.Cross(VecMath.Sub(c[1], c[0]), VecMath.Sub(c[2], c[0]));
                float lit = Math.Abs(VecMath.Dot(VecMath.WithLength(nrm, 1), fwd));
                // colour: the side of the face nearer the up reference (+model z is away from it for weapons)
                float sideZ = 0;
                for (int k = 0; k < face.Corners; k++)
                    sideZ += VecMath.Dot(VecMath.Sub(c[k], f.Origin), f.Z);
                byte r = (byte)(120 + 120 * lit), g = (byte)(120 + 120 * lit), b = (byte)(130 + 120 * lit);
                if (sideZ / face.Corners < -3) { g = (byte)(g * 0.6f); b = (byte)(b * 0.3f); }
                float[] sx = new float[4], sy = new float[4];
                for (int k = 0; k < face.Corners; k++)
                {
                    sx[k] = offX + VecMath.Dot(c[k], right) * scale;
                    sy[k] = offY - VecMath.Dot(c[k], up) * scale;
                }
                FillFlat(img, size, sx, sy, 0, 1, 2, r, g, b);
                if (face.Corners == 4)
                    FillFlat(img, size, sx, sy, 0, 2, 3, r, g, b);
            }
        }

        static void FillFlat(byte[] img, int size, float[] sx, float[] sy, int i0, int i1, int i2, byte r, byte g, byte b)
        {
            float x0 = sx[i0], y0 = sy[i0], x1 = sx[i1], y1 = sy[i1], x2 = sx[i2], y2 = sy[i2];
            float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
            if (Math.Abs(area) < 1e-6f)
                return;
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
            int maxX = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
            int maxY = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w1 = ((px - x0) * (y2 - y0) - (x2 - x0) * (py - y0)) / area;
                    float w2 = ((x1 - x0) * (py - y0) - (px - x0) * (y1 - y0)) / area;
                    if (w1 < 0 || w2 < 0 || w1 + w2 > 1)
                        continue;
                    int o = (y * size + x) * 4;
                    img[o] = r; img[o + 1] = g; img[o + 2] = b; img[o + 3] = 255;
                }
            }
        }
    }
}

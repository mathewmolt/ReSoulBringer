// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Soulbringer.Import;
using Soulbringer.Character;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Fx;
using Soulbringer.Maths;
using Soulbringer.World;
namespace Soulbringer.Tools
{
    public static partial class CharacterCommands
    {
        // Offline software snapshots, like `anim`: no window, game instance or original executable.
        // sbtool spellfx <decimal spell id> <cast|flight> <output.png>
        public static int SpellFx(GameFileSystem fs, string[] args)
        {
            int id = int.Parse(args[1], CultureInfo.InvariantCulture);
            var level = LevelLoader.Load(fs, "eriv");
            var play = SpellFxShot.Simulate(fs, level, 12930, 20180, id, args[2]);
            var built = CharacterImport.BuildAsset(fs, "data/pcstage1/pcstage1");
            var asset = built.Asset;
            var skeleton = CharacterImport.SkeletonFor(fs, asset.TypeOverride, asset.Name);
            const int size = 1024;
            float zoom = args[2] == "flight" ? 0.22f : 0.6f;
            const float pitch = 25;
            float scale = size / 290f * zoom;
            float centreHeight = play.Hero.Z + (args[2] == "cast" ? 175 : 115);
            var world = play.HeroAnim.World;
            byte[] image = RenderFrame(asset, built, skeleton, world, play.Hero, null, null, 2, pitch, size, zoom, centreHeight);
            // Match AnimSheet's orthographic camera (right side of actor, 25 degree elevation).
            float fx = (float)Math.Sin(play.Hero.Heading), fy = (float)Math.Cos(play.Hero.Heading);
            float elevation = pitch * (float)Math.PI / 180;
            Vec3 toCamera = new Vec3(-fy * (float)Math.Cos(elevation), (float)Math.Sin(elevation), fx * (float)Math.Cos(elevation));
            Vec3 forward = VecMath.Scale(toCamera, -1);
            Vec3 right = VecMath.WithLength(VecMath.Cross(forward, new Vec3(0, 1, 0)), 1);
            Vec3 up = VecMath.Cross(right, forward);
            Vec3 centre = new Vec3(world[4].X, centreHeight, world[4].Z);
            Dictionary<int, byte[]> textures = new Dictionary<int, byte[]>();
            foreach (FxParticle p in play.Combat.Particles.Particles)
                FxSprite(image, size, fs, textures, p.Definition, p.Frame(), p.X, p.Y, p.Height, p.Size, right, up, centre, scale);
            foreach (var p in play.Combat.MagicProjectiles) {
                ParticleDefinition d = SpellFxTable.Head(p.ActionId);
                if (d != null) FxSprite(image, size, fs, textures, d, (int)(p.Age * d.FrameRate) % d.Frames,
                    p.X, p.Y, p.Height, d.MagnitudeSize ? p.Magnitude : d.Size, right, up, centre, scale);
            }
            string output = args[3];
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            PngWriter.Write(output, size, size, image);
            Console.WriteLine("Offline animation/FX snapshot -> " + output);
            return 0;
        }
        static void FxSprite(byte[] image, int size, GameFileSystem fs, Dictionary<int, byte[]> textures,
            ParticleDefinition d, int frame, float x, float y, float height, float radius,
            Vec3 right, Vec3 up, Vec3 centre, float scale)
        {
            byte[] texture;
            if (!textures.TryGetValue(d.Page, out texture)) {
                string path = "data/tpage" + d.Page + ".b16";
                texture = fs.Exists(path) ? PixelDecoder.Decode1555(fs.ReadAllBytes(path), 0, 256, 256) :
                    PixelDecoder.DecodeIndexed(fs.ReadAllBytes("data/tpage" + d.Page + ".bin"), 0, 256, 256,
                        Palette.Read(fs.ReadAllBytes("data/rpg.pal")));
                textures[d.Page] = texture;
            }
            Vec3 relative = VecMath.Sub(new Vec3(x, height, y), centre);
            float cx = size * 0.5f + VecMath.Dot(relative, right) * scale;
            float cy = size * 0.5f - VecMath.Dot(relative, up) * scale;
            float r = Math.Max(1, radius * scale);
            for (int py = Math.Max(0, (int)(cy - r)); py < Math.Min(size, (int)(cy + r)); py++)
                for (int px = Math.Max(0, (int)(cx - r)); px < Math.Min(size, (int)(cx + r)); px++) {
                    int u = d.U + frame * d.Width + Math.Clamp((int)((px - cx + r) * d.Width / (2 * r)), 0, d.Width - 1);
                    int v = d.V + Math.Clamp((int)((py - cy + r) * d.Height / (2 * r)), 0, d.Height - 1);
                    int src = (v * 256 + u) * 4, dst = (py * size + px) * 4;
                    if (texture[src + 3] == 0) continue;
                    for (int c = 0; c < 3; c++) image[dst + c] = (byte)Math.Min(255, image[dst + c] + texture[src + c]);
                }
        }
    }
}

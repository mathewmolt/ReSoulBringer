// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Formats.IO;
using Soulbringer.Gallery;
using Soulbringer.Platform.MonoGame;

namespace Soulbringer.Host
{
    // Soulbringer.Host --gallery [--kind model|character|texture] [--select TEXT] [--clip TEXT] [--frame F]
    //                  [--yaw deg] [--pitch deg] [--size WxH] [--shot file.png]
    // Opens the asset gallery (GalleryViewer) over the game files of SB_GAME_DIR. --select picks the first item of
    // the kind whose source path contains TEXT; --shot renders that one view to a PNG and exits.
    public static class GalleryHost
    {
        public static int Run(string[] args)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            if (fs == null)
            {
                Console.Error.WriteLine("The gallery needs the game files: set SB_GAME_DIR. " + InstallLocator.LastSource);
                return 1;
            }
            int width = 1920, height = 1080;
            GalleryKind kind = GalleryKind.Model;
            string select = null, clip = null, shot = null;
            float frame = -1, yaw = float.NaN, pitch = float.NaN;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--kind")
                {
                    string k = args[++i];
                    if (k.StartsWith("c")) kind = GalleryKind.Character;
                    else if (k.StartsWith("t")) kind = GalleryKind.Texture;
                    else kind = GalleryKind.Model;
                }
                else if (a == "--select") select = args[++i];
                else if (a == "--clip") clip = args[++i];
                else if (a == "--frame") frame = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--yaw") yaw = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--pitch") pitch = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--shot") shot = args[++i];
                else if (a == "--size")
                {
                    string[] wh = args[++i].Split('x');
                    width = int.Parse(wh[0]);
                    height = int.Parse(wh[1]);
                }
            }
            List<GalleryItem> items = GalleryCatalog.Scan(fs);
            Console.WriteLine("gallery: {0} entries", items.Count);
            using (GalleryViewer viewer = new GalleryViewer(fs, items, width, height))
            {
                viewer.SetKind(kind);
                viewer.StartSelect = select;
                viewer.StartClip = clip;
                viewer.StartFrame = frame;
                viewer.StartYaw = yaw;
                viewer.StartPitch = pitch;
                viewer.ShotPath = shot;
                viewer.Run();
            }
            return 0;
        }
    }
}

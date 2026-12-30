// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Combat;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Model;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // Draws the combat fighters (their character art, found by model name under assets/characters) and every
    // visible held weapon: the item's .ob model placed on the sword1 limb (CombatSystem.WeaponFrame).
    public class CombatRenderer
    {
        MagicRenderer magic;
        GraphicsDevice device;
        PlaySession play;
        LevelTerrain level;
        Texture2D[] pages;
        Dictionary<string, CharacterRenderer> characters = new Dictionary<string, CharacterRenderer>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, WeaponModel> weapons = new Dictionary<string, WeaponModel>(StringComparer.OrdinalIgnoreCase);

        class WeaponModel
        {
            public TerrainRenderer One, Two;
        }

        // Bound by the viewer like the hero's renderer: fighters and their weapons fade into the dark mist with
        // the world (docs/mechanics/atmosphere.md).
        public Soulbringer.Atmosphere.DistanceFade Fade;
        public LightGrid Lights;

        public CombatRenderer(GraphicsDevice device, PlaySession play, LevelTerrain level, Texture2D[] pages)
        {
            this.device = device;
            magic = new MagicRenderer(device);
            this.play = play;
            this.level = level;
            this.pages = pages;
        }

        public float HeroShade = 1.0f;   // the hero's brightness this frame (set by the viewer from its renderer)

        public void Draw(Vector3 eye, Matrix view, Matrix projection)
        {
            if (play.Combat == null)
                return;
            foreach (Fighter f in play.Combat.Npcs)
            {
                if (!play.PersonDrawn(f))
                    continue;
                CharacterRenderer r = Character(f.Model);
                float shade = 1.0f;
                if (r != null)
                {
                    r.Fade = Fade;
                    r.Lights = Lights;
                    r.OriginalBlackTiles = play.OriginalBlackTiles;
                    r.ShadeOffset = f.ShadeOffset;   // GameObj +0xa9 (Secumind's Earth flash); renderers are shared per model
                    shade = r.Shade(f.Anim.World);
                    r.WingPhase = (uint)((play.Ticks + play.Alpha) * PlaySession.TickSeconds * 100) & 511;
                    r.Draw(f.Anim.World, eye, view, projection);
                }
                else if (Fade != null)
                    shade = Fade.Factor(f.Mover.X, f.Mover.Y);
                DrawWeapon(f, view, projection, shade);
                DrawLeftHand(f.Actor, view, projection, shade);
            }
            DrawWeapon(play.Combat.Hero, view, projection, HeroShade);
            DrawLeftHand(play.Script != null ? play.Script.Hero : null, view, projection, HeroShade);
            DrawCarran(eye, view, projection);
            magic.Fade = Fade;
            magic.Draw(play.Combat, view, projection);
            // Arrows, bolts and bombs are original page-88/91 billboards, drawn by SpellRenderer.
        }

        void DrawCarran(Vector3 eye, Matrix view, Matrix projection)
        {
            if (play.Script == null || !play.Script.Carran.Visible) return;
            Soulbringer.Fx.CarranEffect head = play.Script.Carran;
            CharacterRenderer r = Character("carran");
            if (r == null) return;
            // The original feeds these three world points to the head's TY7 renderer (0x520490).
            Soulbringer.Maths.Vec3[] points = new Soulbringer.Maths.Vec3[35];
            points[0] = new Soulbringer.Maths.Vec3(head.X, head.Height, head.Y);
            points[3] = new Soulbringer.Maths.Vec3(head.X, head.Height - 60, head.Y);
            points[2] = new Soulbringer.Maths.Vec3(head.X + MathF.Sin(head.Heading) * 10,
                head.Height, head.Y + MathF.Cos(head.Heading) * 10);
            points[4] = points[0];
            r.Draw(points, eye, view, projection);
        }

        // Art of a character model: assets/characters/levels/<this level>/*/<model>, else any level's.
        CharacterRenderer Character(string model)
        {
            if (model == null)
                return null;
            CharacterRenderer r;
            if (characters.TryGetValue(model, out r))
                return r;
            string dir = FindAsset(model);
            r = null;
            if (dir != null)
            {
                Soulbringer.Character.CharacterAsset asset = Soulbringer.Character.CharacterAsset.Load(Path.Combine(dir, "character.json"));
                string type = new Soulbringer.Formats.Character.CharacterTypes(play.Files).Name(model, asset.TypeOverride);
                Soulbringer.Formats.Character.LimbSkeleton skeleton = Soulbringer.Formats.Character.LimbSkeleton.Parse(
                    play.Files.ReadAllText("mcap/" + type + "/SET.TY8"));
                if (type.Equals("spider", StringComparison.OrdinalIgnoreCase) && asset.Parts.Count != skeleton.Limbs.Count)
                {
                    // Old imports used the male skeleton. Rebuild their atlas in memory so those installs also
                    // get all eight legs; never rewrite the user's imported assets during play.
                    Soulbringer.Gallery.GalleryCharacter spider = Soulbringer.Gallery.GalleryCharacter.Load(play.Files, asset.Source);
                    Texture2D atlas = new Texture2D(device, spider.Asset.AtlasWidth, spider.Asset.AtlasHeight);
                    atlas.SetData(spider.AtlasRgba);
                    r = new CharacterRenderer(device, spider.Asset, atlas, spider.Skeleton);
                }
                else
                    r = new CharacterRenderer(device, dir, skeleton);
            }
            characters[model] = r;
            return r;
        }

        string FindAsset(string model)
        {
            string root = Path.Combine(LevelLoader.AssetsDir(), "characters", "levels");
            if (!Directory.Exists(root))
                return null;
            string name = model.ToLowerInvariant();
            string here = Path.Combine(root, level.Directory.ToLowerInvariant());
            List<string> roots = new List<string>();
            if (Directory.Exists(here))
                roots.Add(here);
            roots.Add(root);
            foreach (string r in roots)
            {
                foreach (string d in Directory.GetDirectories(r, name, SearchOption.AllDirectories))
                {
                    if (File.Exists(Path.Combine(d, "character.json")))
                        return d;
                }
            }
            return null;
        }

        void DrawWeapon(Fighter f, Matrix view, Matrix projection, float shade)
        {
            if (shade <= 0.0f)
                return;
            HeldItemFrame fr;
            if (!CombatSystem.WeaponFrame(f, out fr))
                return;
            DrawHeld(f.Weapon.Def.Model, fr, view, projection, shade);
        }

        void DrawLeftHand(Soulbringer.Scripting.ScriptActor actor, Matrix view, Matrix projection, float shade)
        {
            if (actor == null || actor.LeftHand == null || actor.Anim == null) return;
            Soulbringer.Items.Item item = actor.LeftHand;
            HeldItemFrame frame;
            if (!HeldItemFrame.Build(actor.Anim.World[32], actor.Anim.World[33], actor.Anim.World[34],
                item.Def.Group, item.Def.Kind56, item.Charges, out frame)) return;
            DrawHeld(item.Def.Model, frame, view, projection, shade);
        }

        void DrawHeld(string name, HeldItemFrame fr, Matrix view, Matrix projection, float shade)
        {
            WeaponModel m = Weapon(name);
            if (m == null) return;
            float s = PlaySession.ItemModelScale;
            Matrix world = new Matrix(
                fr.X.X * s, fr.X.Y * s, fr.X.Z * s, 0,
                fr.Y.X * s, fr.Y.Y * s, fr.Y.Z * s, 0,
                fr.Z.X * s, fr.Z.Y * s, fr.Z.Z * s, 0,
                fr.Origin.X, fr.Origin.Y, fr.Origin.Z, 1);
            m.One.World = m.Two.World = world;
            m.One.Tint = m.Two.Tint = shade;
            m.One.Draw(view, projection); m.Two.Draw(view, projection);
        }

        // The texture colour (ramp 128): the mesh's own map-corner shade would be meaningless for a held item.
        static void Unlit(TerrainMesh m)
        {
            foreach (List<TerrainVertex> l in m.Triangles)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    TerrainVertex v = l[i];
                    v.Light = TerrainMeshBuilder.LightOf(0);
                    l[i] = v;
                }
            }
        }

        // The model in its own space: (x, y, z) model -> MonoGame (x, y, z) (ObjectMeshBuilder at the origin maps
        // model (x, y, z) to world (x, z, y), TerrainRenderer world (x, y, z) to MonoGame (x, z, y)).
        WeaponModel Weapon(string name)
        {
            if (name == null || play.Models == null)
                return null;
            WeaponModel w;
            if (weapons.TryGetValue(name, out w))
                return w;
            ObModel model = play.Models.Get(name);
            w = null;
            if (model != null)
            {
                ObjectMesh mesh = new ObjectMesh();
                ObjectPlacement p = new ObjectPlacement();
                p.ScaleX = p.ScaleY = p.ScaleZ = 1;
                ObjectMeshBuilder.AddPlacement(mesh, level.Map, model, p);
                Unlit(mesh.OneSided);
                Unlit(mesh.TwoSided);
                w = new WeaponModel();
                w.One = new TerrainRenderer(device, level, mesh.OneSided, pages);
                w.One.Rasterizer = RasterizerState.CullNone;
                w.Two = new TerrainRenderer(device, level, mesh.TwoSided, pages);
            }
            weapons[name] = w;
            return w;
        }
    }
}

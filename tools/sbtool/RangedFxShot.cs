// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Text;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Platform.MonoGame;
using Soulbringer.World;
namespace Soulbringer.Tools
{
    // Rebuild-only scenario: the hero fires/throws ranged action <id> at a dummy 1000 units east.
    // Stages: flight (missile in the air) or impact (resting copy, burst or debris present).
    public static class RangedFxShot
    {
        public static int SettleTicks = 6;   // how long after the burst the impact picture is taken
        public static float Back;            // how far west of the place asked for the shooter stands (1000: the target is there)
        public static string Victim;         // the target's archetype; none: a body without a model

        public static void Configure(TerrainViewer viewer, GameFileSystem fs, LevelTerrain level, float x, float y, int id, string stage)
        {
            viewer.Play = Simulate(fs, level, x, y, id, stage);
            viewer.Files = fs;
            viewer.TexturesDir = Path.Combine(LevelLoader.AssetsDir(), "textures");
        }

        public static PlaySession Simulate(GameFileSystem fs, LevelTerrain level, float x, float y, int id, string stage)
        {
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, level.Directory, null));
            play.Combat.Npcs.Clear();
            play.Collision = null;
            x -= Back;
            play.Hero.X = x; play.Hero.Y = y;
            play.Hero.Z = play.Ground.GroundHeight(x, y);
            ActionDef action = null;
            foreach (ActionDef a in play.Items.Actions.All) if (a.Id == id) action = a;
            if (action == null) throw new ArgumentException("Unknown action id");
            string ammo = RangedActions.AmmoName(id, action);
            Inventory inv = play.World.Player;
            inv.Backpack = new Item[Inventory.BackpackSlots];
            string launcher = id < 220 ? action.Item : id < 225 ? "bow" : id < 230 ? "xbow" : "ebow";
            inv.Backpack[0] = Item.Create(play.Items.Find(launcher), "", 1);
            if (id >= 220) inv.Backpack[1] = Item.Create(play.Items.Find(ammo), "", 1);
            CharacterProfile profile = Victim == null ? new CharacterProfile() : play.Combat.FindProfile(Victim);
            if (Victim == null) profile.Name = "dummy";
            profile.Numbers[2] = profile.Numbers[3] = 1000;
            Fighter target = play.Combat.Spawn("DUMMY", profile, x + 1000, y, 0);
            target.Ai = FighterAi.None;
            target.Hp = target.HpMax = 1000;
            play.Combat.Hero.Target = target;
            play.World.HudItems.Select(inv.Backpack[0], inv, play.Items, play.World.Flags);
            ActionDef entryAction = null;
            foreach (Soulbringer.Items.HudEntry e in play.World.HudItems.Entries)
                if (e.Action.Id == id) entryAction = e.Action;
            if (entryAction == null || !play.Combat.HeroUseRanged(entryAction))
                throw new ArgumentException("Cannot fire this action in the shot scenario");
            bool reached = false;
            int settle = 0;
            for (int i = 0; i < 2400 && !reached; i++)
            {
                play.Combat.Think(1f / 60);
                play.HeroAnim.Tick(1f / 60, play.Hero);
                play.Combat.AfterHero();
                foreach (Projectile p in play.Combat.Projectiles)
                    if (stage == "flight" ? !p.Resting && p.Age >= 8 : p.Resting) reached = true;
                if (stage == "impact" && (play.Combat.Particles.Particles.Count > 10 || play.Combat.SpiderEffects.Count > 0)
                    && play.Combat.Projectiles.Count == 0 && ++settle >= SettleTicks) reached = true; // a few ticks of debris flight
            }
            if (!reached) throw new InvalidOperationException("Ranged FX scenario did not reach " + stage);
            play.HeroAnim.Pose(x, y, play.Hero.Heading, play.Ground);
            target.Anim.Pose(target.Mover.X, target.Mover.Y, target.Mover.Heading, play.Ground);
            Console.WriteLine("Ranged shot: action {0}, {1}, projectiles {2}, particles {3}, rings {4}, ground {5}",
                id, stage, play.Combat.Projectiles.Count, play.Combat.Particles.Particles.Count, play.Combat.SpiderEffects.Count, play.Hero.Z);
            Console.WriteLine("  target at {0:F0},{1:F0} h {2:F0}, {3} hp", target.Mover.X, target.Mover.Y, target.Mover.Z, target.Hp);
            foreach (Soulbringer.Fx.FxParticle p in play.Combat.Particles.Particles)
                Console.WriteLine("  particle page {0} at {1:F0},{2:F0} h {3:F0} size {4:F0}", p.Definition.Page, p.X, p.Y, p.Height, p.Size);
            foreach (Projectile p in play.Combat.Projectiles)
                Console.WriteLine("  missile at {0:F0},{1:F0} h {2:F0} resting {3}", p.X, p.Y, p.Height, p.Resting);
            return play;
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Animation;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Items;
using Soulbringer.Platform.MonoGame;
using Soulbringer.Play;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // Rebuild-only scenario: the hero strikes one blow with a weapon at a person 407 units east of him, the
    // place asked for between them.
    // Stages: swing (Ticks ticks into the attack), hit (Ticks ticks after the contact).
    public static class MeleeFxShot
    {
        public static int Ticks = 6;
        public static int Blood = CombatSystem.BloodNormal;
        public static int Share;                              // the blow's percent of the person's full health; 0: 1000 hp
        public static string Victim = "Mbrigand_Wuss";

        public static void Configure(TerrainViewer viewer, GameFileSystem fs, LevelTerrain level, float x, float y, string weapon, string stage)
        {
            viewer.Play = Simulate(fs, level, x, y, weapon, stage);
            viewer.Files = fs;
            viewer.TexturesDir = Path.Combine(LevelLoader.AssetsDir(), "textures");
        }

        public static PlaySession Simulate(GameFileSystem fs, LevelTerrain level, float x, float y, string weapon, string stage)
        {
            PlaySession play = PlaySession.Start(fs, level, LevelObjects.Load(fs, level.Directory, null));
            CombatSystem c = play.Combat;
            c.Npcs.Clear();
            c.Blood = Blood;
            play.Collision = null;
            x -= 200;
            play.Hero.X = x;
            play.Hero.Y = y;
            play.Hero.Z = play.Ground.GroundHeight(x, y);
            play.Hero.Heading = (float)Math.PI / 2;
            play.Invulnerable = true;
            Fighter target = c.Spawn("DUMMY", c.FindProfile(Victim), x + 407, y, -(float)Math.PI / 2);
            target.Ai = FighterAi.None;
            target.Macro = null;
            target.Hp = target.HpMax = 1000;
            c.Hero.Weapon = Item.Create(play.Items.Find(weapon), "", 1);
            play.World.Player.Equip[9] = c.Hero.Weapon;
            c.SelectTarget(target);
            List<MeleeMove> moves = c.Moves.ForWeapon(weapon, 9999);
            if (moves.Count == 0 || !c.HeroCombo(new List<int> { moves[0].Id }))
                throw new ArgumentException("No move for " + weapon);
            int left = Ticks;
            for (int i = 0; i < 1200 && left >= 0; i++)
            {
                if (Share > 0 && c.Hero.Current != null && !c.Hero.CurrentHit)
                    BeforeBlow(c, target);
                play.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (stage == "swing" ? c.Hero.Current != null : target.Damaged)
                    left--;
            }
            if (left >= 0)
                throw new InvalidOperationException("The scenario did not reach " + stage + ": " + string.Join("; ", c.Log));
            play.HeroAnim.Pose(play.Hero.X, play.Hero.Y, play.Hero.Heading, play.Ground);
            Console.WriteLine("Melee shot: {0} move {1}, {2} + {3} ticks, trail samples {4}, particles {5}, ground marks {6}, victim {7} hp, ground {8}",
                weapon, moves[0].Id, stage, Ticks, c.Trails.Count == 0 ? 0 : c.Trails[0].Count, c.Particles.Particles.Count,
                c.Particles.GroundSprites.Count, target.Hp, play.Hero.Z);
            return play;
        }

        // The person's armour is taken away and its health set to fit the share.
        static void BeforeBlow(CombatSystem c, Fighter target)
        {
            CharacterProfile p = target.Profile;
            for (int i = 0; i < 4; i++)
                p.ArmourLevel[i] = 0;
            target.Hp = target.HpMax = Math.Max(1, c.Hero.Current.Damage.Damage * 100 / Share);
        }
    }
}

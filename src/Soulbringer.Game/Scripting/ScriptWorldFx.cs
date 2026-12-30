// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.Level;
using Soulbringer.Fx;
using Soulbringer.Play;

namespace Soulbringer.Scripting
{
    // The scripts' story effects and small creatures (docs/mechanics/script-fx.md), all of
    // script_handler_world_fx_sound_commands (0x5beb90). Persons are looked up by name in the object table; a missing
    // person or point does nothing.
    public partial class ScriptWorld
    {
        public const string SkornCommand = "FX_SkornDiesInAShowerOfGoreAndMulitcolouredSpiritsAndHisSoulIsSuckedInToTheHeartForever";

        void BindScriptFx(ScriptCommandTable t)
        {
            t.Add(SkornCommand, 2, CmdFxSkornDies);
            t.Add("FX_RevSpiritToPerson", 4, CmdFxRevSpiritToPerson);
            t.Add("FX_RevSpiritToPosid", 4, CmdFxRevSpiritToPosid);
            t.Add("FX_WellOfSouls", 2, CmdFxWellOfSouls);
            t.Add("FX_UpgradeSword", 1, 2, CmdFxUpgradeSword);
            t.Add("FX_Teleport", 2, CmdFxTeleport);
            t.Add("FX_HexStone", 2, CmdFxHexStone);
            t.Add("FX_RainBeetles", 1, CmdFxRainBeetles);
            t.Add("FX_BombExplodes", 2, CmdFxBombExplodes);
            t.Add("FX_CircEffect", 4, CmdFxCircEffect);
            t.Add("FX_DustSnow", 2, CmdFxDustSnow);
            t.Add("FX_SmellyOrb", 1, 99, CmdFxOrb);    // any word count (the keyword alone is matched)
            t.Add("FX_PrettyOrb", 1, 99, CmdFxOrb);
            t.Add("FX_WaterFountain", 4, CmdFxWaterFountain);
            t.Add("MinerEffect", 2, CmdMinerEffect);
            t.Add("FreeMinerEffect", 2, CmdMinerEffect);
            t.Add("SlaverStoneEffect", 1, CmdSlaverStoneEffect);
            t.Add("PlaceBeehive", 3, 4, CmdPlaceBeehive);
            t.Add("PlaceFFlys", 3, CmdPlaceFlys);
            t.Add("PlaceBFlys", 3, CmdPlaceFlys);
            t.Add("PlaceFrog", 2, CmdPlaceFrog);
        }

        void FxSound(int index, float x, float y)
        {
            Play.Sounds.Add(new SoundRequest { Index = index, X = x, Y = y });
        }

        // fx_spawn_ground_particle_between_named_objs (0x519e4c): both persons by name; sound 0x280 at the source;
        // a spirit of kind `kind` from the source's ground to the target.
        void SpiritBetween(string from, string to, int kind)
        {
            Fighter a = FindFighter(from), b = FindFighter(to);
            if (a == null || b == null) return;
            FxSound(ParticleSystem.SpiritSound, a.Mover.X, a.Mover.Y);
            Play.Combat.Particles.Spirit((int)a.Mover.X, (int)a.Mover.Y, (int)b.Mover.X, (int)b.Mover.Y, kind, Play.Ground);
        }

        // FX_SkornDies... person: five spirits, kinds 0 .. 4 (fire, air, earth, spirit, water), from the person to the hero.
        ScriptWait CmdFxSkornDies(string[] w)
        {
            if (Play.Combat == null) return null;
            for (int k = 0; k < 5; k++)
                SpiritBetween(w[1], "P", k);
            return null;
        }

        // FX_RevSpiritToPerson from to kind
        ScriptWait CmdFxRevSpiritToPerson(string[] w)
        {
            if (Play.Combat == null) return null;
            SpiritBetween(w[1], w[2], Atoi(w[3]));
            return null;
        }

        // FX_RevSpiritToPosid from rect kind (fx_spawn_ground_particle_toward_named_rect 0x519c4c): the target is the
        // rect centre trunc(pos + size * 0.5); the sound plays at the rect.
        ScriptWait CmdFxRevSpiritToPosid(string[] w)
        {
            if (Play.Combat == null) return null;
            Fighter a = FindFighter(w[1]);
            PointRecord p = Play.FindPoint(w[2]);
            if (a == null || p == null) return null;
            int cx = (int)(p.X + p.W * 0.5), cy = (int)(p.Y + p.H * 0.5);
            FxSound(ParticleSystem.SpiritSound, cx, cy);
            Play.Combat.Particles.Spirit((int)a.Mover.X, (int)a.Mover.Y, cx, cy, Atoi(w[3]), Play.Ground);
            return null;
        }

        int GroundAt(double x, double y)
        {
            return Play.Ground != null ? (int)Play.Ground.GroundHeight((int)x, (int)y) : 0;
        }

        // FX_WellOfSouls rect (0x523984): the never-ending spark fountain over the rect centre, sound 0x2e4.
        ScriptWait CmdFxWellOfSouls(string[] w)
        {
            if (Play.Combat == null) return null;
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null) return null;
            double cx = p.X + p.W * 0.5, cy = p.Y + p.H * 0.5;
            int h = GroundAt(cx, cy);
            Play.Sounds.Add(new SoundRequest { Index = ParticleSystem.WellSound, X = (float)cx, Y = (float)cy, TrackPosition = true });
            Play.Combat.Particles.WellOfSouls(cx, cy, h);
            return null;
        }

        // FX_UpgradeSword [person] (0x524650 the hero / 0x5245a4 a named person): sound 0x2d2, lightning into the
        // drawn blade for 165 ticks.
        ScriptWait CmdFxUpgradeSword(string[] w)
        {
            if (Play.Combat == null) return null;
            Fighter f = w.Length > 1 ? FindFighter(w[1]) : Play.Combat.Hero;
            if (f == null) return null;
            FxSound(ParticleSystem.SwordSound, f.Mover.X, f.Mover.Y);
            Play.Combat.Particles.SwordBolts(f);
            return null;
        }

        // FX_Teleport person (0x52c804 -> fx_spawn_teleport_effect_at 0x560ec8): sound 0x2e1, the gathering ring.
        ScriptWait CmdFxTeleport(string[] w)
        {
            if (Play.Combat == null) return null;
            Fighter f = FindFighter(w[1]);
            if (f == null) return null;
            FxSound(ParticleSystem.TeleportSound, f.Mover.X, f.Mover.Y);
            Play.Combat.Particles.Teleport((int)f.Mover.X, (int)f.Mover.Y, Play.Ground);
            return null;
        }

        // FX_HexStone rect: sound 0x2d5, the pulsing terrain shade over the rect's cells (HexStonePulses.cs).
        ScriptWait CmdFxHexStone(string[] w)
        {
            if (Play.Combat == null) return null;
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null) return null;
            FxSound(ParticleSystem.HexStoneSound, p.X + p.W * 0.5f, p.Y + p.H * 0.5f);
            Play.Combat.Particles.HexStone(p.X, p.Y, p.W, p.H);
            return null;
        }

        // FX_RainBeetles (0x520530): sound 0x2dd at the hero, beetles raining around him for 330 ticks.
        ScriptWait CmdFxRainBeetles(string[] w)
        {
            if (Play.Combat == null || Play.Combat.Hero == null) return null;
            Fighter h = Play.Combat.Hero;
            FxSound(ParticleSystem.BeetleSound, h.Mover.X, h.Mover.Y);
            Play.Combat.Particles.RainBeetles((int)h.Mover.X, (int)h.Mover.Y, Play.Ground);
            return null;
        }

        // FX_BombExplodes rect (0x527254): the Fire blast on the persons near the rect centre and the burst.
        ScriptWait CmdFxBombExplodes(string[] w)
        {
            if (Play.Combat == null) return null;
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null) return null;
            Play.Combat.BombExplodes(p.X + p.W * 0.5, p.Y + p.H * 0.5);
            return null;
        }

        // FX_CircEffect x y radius (atoi; 0x52990c): sound 0x2d1, a ring of yellow fire.
        ScriptWait CmdFxCircEffect(string[] w)
        {
            if (Play.Combat == null) return null;
            int x = Atoi(w[1]), y = Atoi(w[2]), r = Atoi(w[3]);
            FxSound(0x2d1, x, y);
            Play.Combat.Particles.CircFire(x, y, r, Play.Ground);
            return null;
        }

        // FX_DustSnow person (0x52c750): sound 0x2d2, snow falling from the person's hands for 100 ticks.
        ScriptWait CmdFxDustSnow(string[] w)
        {
            if (Play.Combat == null) return null;
            Fighter f = FindFighter(w[1]);
            if (f == null) return null;
            FxSound(ParticleSystem.DustSound, f.Mover.X, f.Mover.Y);
            Play.Combat.Particles.DustSnow(f);
            return null;
        }

        // FX_SmellyOrb / FX_PrettyOrb (0x51be60 / 0x51c580): sound 0x2df / 0x2d9, sparks rising at the hero's feet.
        ScriptWait CmdFxOrb(string[] w)
        {
            if (Play.Combat == null || Play.Combat.Hero == null) return null;
            bool pretty = string.Equals(w[0], "FX_PrettyOrb", StringComparison.OrdinalIgnoreCase);
            Fighter h = Play.Combat.Hero;
            FxSound(pretty ? ParticleSystem.PrettySound : ParticleSystem.SmellySound, h.Mover.X, h.Mover.Y);
            Play.Combat.Particles.Orb(pretty, (int)h.Mover.X, (int)h.Mover.Y, Play.Ground);
            return null;
        }

        // FX_WaterFountain x y z (atoi): a never-ending spray from that point; no sound.
        ScriptWait CmdFxWaterFountain(string[] w)
        {
            if (Play.Combat == null) return null;
            Play.Combat.Particles.WaterFountain(Atoi(w[1]), Atoi(w[2]), Atoi(w[3]));
            return null;
        }

        // MinerEffect person (0x51e0c4) / FreeMinerEffect person (0x51e034): sparks at the person, rate 0.5, 165 ticks.
        ScriptWait CmdMinerEffect(string[] w)
        {
            if (Play.Combat == null) return null;
            Fighter f = FindFighter(w[1]);
            if (f == null) return null;
            bool free = string.Equals(w[0], "FreeMinerEffect", StringComparison.OrdinalIgnoreCase);
            Play.Combat.Particles.MinerSparks(f, ParticleSystem.MinerRate, free);
            return null;
        }

        // SlaverStoneEffect: fx_spawn_particle_typed(object 0x3532c24, 0xb, 2.0), timer 165, init 0x51e5a0. Behaviour
        // 0xb (0x4ef740) emits at a random vertex of the placed model level_diamond_init_carts (0x689230) found under the
        // id "slaverstone", its height (the vertex x stored as z) kept at most ground + 50. The rebuild emits at the
        // placement point, ground + 50 (the model's vertices are not read).
        ScriptWait CmdSlaverStoneEffect(string[] w)
        {
            if (Play.Combat == null || Play.Objects == null) return null;
            foreach (RtrRecord r in Play.Objects.Rtr) {
                if (!string.Equals(r.Id, "slaverstone", StringComparison.OrdinalIgnoreCase)) continue;
                Play.Combat.Particles.MinerSparksAt(r.X, r.Y, GroundAt(r.X, r.Y) + 50, ParticleSystem.SlaverRate);
                break;
            }
            return null;
        }

        // PlaceBeehive rect z (0x46c658: the rect centre, ground + z) / PlaceBeehive x y z: the hive's swarm.
        ScriptWait CmdPlaceBeehive(string[] w)
        {
            if (Play.Combat == null) return null;
            int x, y, z;
            if (w.Length == 3) {
                PointRecord p = Play.FindPoint(w[1]);
                if (p == null) return null;
                x = (int)(p.X + p.W * 0.5); y = (int)(p.Y + p.H * 0.5);
                z = Atoi(w[2]);
            } else {
                x = Atoi(w[1]); y = Atoi(w[2]); z = Atoi(w[3]);
            }
            Play.Combat.Particles.Beehive(x, y, GroundAt(x, y) + z);
            return null;
        }

        // PlaceFFlys x y (0x46ed68, 8 fireflies) / PlaceBFlys x y (0x46ce18, 6 butterflies).
        ScriptWait CmdPlaceFlys(string[] w)
        {
            if (Play.Combat == null) return null;
            bool butterflies = string.Equals(w[0], "PlaceBFlys", StringComparison.OrdinalIgnoreCase);
            Play.Combat.Particles.Flies(Atoi(w[1]), Atoi(w[2]), butterflies, Play.Ground);
            return null;
        }

        // PlaceFrog rect (0x46c594): a frog sitting at the rect centre.
        ScriptWait CmdPlaceFrog(string[] w)
        {
            if (Play.Combat == null) return null;
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null) return null;
            Play.Combat.Particles.Frog((float)(p.X + p.W * 0.5), (float)(p.Y + p.H * 0.5), Play.Ground);
            return null;
        }
    }
}

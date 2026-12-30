// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // OB-032 (docs/original-bug-fixes.md): Necromicron rises from an unburnt statue drawn at random, clear of its body.
    public class NecromicronRisesTests
    {
        readonly ITestOutputHelper output;
        PlaySession s;
        ScriptWorld w;

        public NecromicronRisesTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        Fighter Him { get { return s.Combat.Find("NECRONOM"); } }

        void Play(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                s.World.Hp = s.World.HpMax;
                s.Combat.Hero.Hp = s.World.Hp;
                s.Tick(new MoveInput(), new CameraInput());
                w.Dialogue.StopSpeech();
            }
        }

        void Enter(bool original, params int[] burnt)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s = PlaySession.Start(fs, LevelLoader.Load(fs, "hadesrim"), LevelObjects.Load(fs, "hadesrim", null));
            s.OriginalNecromicronRises = original;
            w = new ScriptWorld(s);
            w.Dialogue = new DialogueSystem();
            w.EnterLevel();
            Play(60);
            foreach (Fighter f in s.Combat.Npcs.ToList())
                if (f.Name.StartsWith("BK_") || f.Name.StartsWith("HR_")) s.Combat.Damage(f, 99999, null);
            foreach (int n in burnt) w.Engine.Flags.Set("BKSTAT_" + n + "_BURNT", 1);
            s.Teleport(9713, 36095, 0);
            Play(60);
        }

        // Kills him and returns the statue he comes back at (0: he stays dead).
        int Rise()
        {
            s.Combat.Damage(Him, 99999, null);
            for (int i = 0; i < 600 && !Him.Alive(); i++) Play(1);
            if (!Him.Alive()) return 0;
            int best = 0;
            float bd = float.MaxValue;
            for (int n = 1; n <= 8; n++)
            {
                PointRecord p = s.FindPoint("pS_" + n);
                float dx = p.X + p.W / 2 - Him.Mover.X, dy = p.Y + p.H / 2 - Him.Mover.Y;
                if (dx * dx + dy * dy < bd) { bd = dx * dx + dy * dy; best = n; }
            }
            for (int i = 0; i < 900 && w.Engine.Busy(); i++) Play(1);
            return best;
        }

        [GameDataFact]
        public void HeRisesFromDifferentUnburntStatues()
        {
            Enter(false, 1, 4, 6);
            var seen = new List<int>();
            for (int i = 0; i < 14; i++) seen.Add(Rise());
            output.WriteLine(string.Join(" ", seen));
            Assert.All(seen, n => Assert.Contains(n, new[] { 2, 3, 5, 7, 8 }));
            Assert.True(seen.Distinct().Count() >= 3);
            Assert.False(w.Engine.Flags.Has("gt_OB032_RISEN"));
            Assert.Equal(14, w.Engine.Flags.Get("gt_RISE_AGAIN"));
        }

        [GameDataFact]
        public void WithTheSwitchOffItIsAlwaysTheFirst()
        {
            Enter(true, 1);
            for (int i = 0; i < 4; i++) Assert.Equal(2, Rise());
        }

        // The hero stands across the ring from him, too far for his spells.
        [GameDataTheory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        [InlineData(7)]
        [InlineData(8)]
        public void HeGetsAwayFromEachStatue(int statue)
        {
            Enter(false, Enumerable.Range(1, 8).Where(n => n != statue).ToArray());
            Assert.Equal(statue, Rise());
            Fighter him = Him;
            Assert.False(s.Collision.Overlaps(him.Mover.X, him.Mover.Y, him.Mover.Params.Radius));
            s.Teleport(2 * 9713 - him.Mover.X, 2 * 36095 - him.Mover.Y, 0);
            ScriptWorld.ActorOf(him).SightGiven = 60;
            float x = him.Mover.X, y = him.Mover.Y, far = 0;
            for (int i = 0; i < 600; i++)
            {
                Play(1);
                far = Math.Max(far, Math.Abs(him.Mover.X - x) + Math.Abs(him.Mover.Y - y));
            }
            output.WriteLine("walked " + far);
            Assert.True(far > 100);
        }

        [GameDataFact]
        public void HeStaysDeadOnceAllAreBurnt()
        {
            Enter(false, 1, 2, 3, 4, 5, 6, 7, 8);
            Assert.Equal(0, Rise());
            Assert.False(w.Engine.Flags.Has("gt_NECRONOM_OK"));
        }

        [GameDataFact]
        public void OnlyTheShippedChainIsPatched()
        {
            byte[] data = GameFileSystem.FromEnvironment().ReadAllBytes("data/script/hadesrim.s");
            Assert.False(OriginalBugFixes.NecromicronRisesAnywhere(true, ScriptFile.Parse(data, "hadesrim.s")));
            Assert.False(OriginalBugFixes.NecromicronRisesAnywhere(false, ScriptFile.Parse(data, "wsoul1.s")));
            ScriptFile f = ScriptFile.Parse(data, "hadesrim.s");
            Assert.True(OriginalBugFixes.NecromicronRisesAnywhere(false, f));
            Assert.False(OriginalBugFixes.NecromicronRisesAnywhere(false, f));   // not twice
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
using System.Reflection;
using Xunit;

namespace Soulbringer.Tests
{
    public class ArchitectureTests
    {
        static void AssertNoMonoGame(Assembly asm)
        {
            foreach (AssemblyName r in asm.GetReferencedAssemblies())
                Assert.DoesNotContain("MonoGame", r.Name);
        }

        [Fact]
        public void FormatsHasNoMonoGameReference()
        {
            AssertNoMonoGame(typeof(Soulbringer.Formats.Map.MapFile).Assembly);
        }

        [Fact]
        public void GameHasNoMonoGameReference()
        {
            AssertNoMonoGame(typeof(Soulbringer.World.LevelTerrain).Assembly);
        }
    }
}

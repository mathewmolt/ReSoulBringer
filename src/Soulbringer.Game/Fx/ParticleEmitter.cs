// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Magic;
namespace Soulbringer.Fx
{
    public class ParticleEmitter
    {
        public Soulbringer.Maths.Vec3 PreviousRightHand, PreviousLeftHand;
        public Fighter Owner, RecollectionTarget;
        public SpellCast Cast;
        public ParticleDefinition Definition;
        public float Rate, Fraction, Remaining;
        public bool CastDuration, HasPreviousPose, GroundBox, IsPassage, IsHexStake;
        public Soulbringer.Formats.Level.LevelObjects PassageObjects;
        public Soulbringer.World.LevelTerrain PassageLevel;
    }
}

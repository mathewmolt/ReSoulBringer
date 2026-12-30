// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Interaction
{
    // A thing the player can use: a door (by its part placement), a character, a map item or a usable object.
    public struct InteractTarget
    {
        public InteractKind Kind;
        public bool HasAimPoint;
        public float AimX, AimY;    // Ground targeting point
        public Door Door;            // Kind == Door
        public int Placement;        // the picked door part's placement index
        public int Character;        // Kind == Character: index into PlaySession characters (0 = the NPC)
        public Soulbringer.Combat.Fighter Fighter;   // Kind == Character / Fighter
        public WorldThingMesh Thing; // Kind == Item / Object: the item or object (Thing.Item, Thing.Command)
        public string Name;          // label shown next to the cursor (null: none, as for objects)
        public float Distance;       // ray distance (picking) or ground distance from the hero (E)

        public bool IsNone()
        {
            return Kind == InteractKind.None;
        }
    }
}

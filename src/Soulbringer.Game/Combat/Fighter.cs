// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Formats.Text;
using Soulbringer.Items;

namespace Soulbringer.Combat
{
    public enum FighterAi
    {
        None = 0,          // stands where placed (the hero, peaceful persons)
        Wander,            // RestrictedWanderButAttackOnSight before it has seen the hero
        Attack,            // approaching / fighting the hero
        Return,            // walking back to its post (hero out of reach)
    }

    // A person in melee: the hero or a placed character (docs/mechanics/combat-melee.md B). The hero's fighter
    // wraps PlaySession.Hero / HeroAnim and reads hp and stats from the WorldState; NPCs keep their own.
    // A person's SetMCap entry (chars.s): `PlaceC ... mcap` creates it in this special capture at Frame.
    public class PersonMcap
    {
        public string Capture;   // vigmcap.dat key (cM_V5_GET_OFF_BED1)
        public int Frame;        // start frame (npc info +0xc)
        public bool Run;         // "run" (+0x10 = 1): plays when not frozen; "freeze": held for good
    }

    public class Fighter
    {
        public string Name;                // script person name ("ER_BRIG_2"), "P" for the hero
        public bool IsHero;
        public bool SuppressDamageNumbers; // GameObj +0xa8 bit 1 (MakeInvisible / MakeVisible, ISINVISIBLE-): no damage numbers; the hero takes no hits
        public CharacterProfile Profile;   // cinfo.dat archetype, null for the hero
        public string Model;               // character art name ("Brigand1"): the host finds its asset
        public PlayerMover Mover;
        public HeroAnimator Anim;
        // ai actor +0x130 of a kraken body: the controller PlaceKraken installed (renderer +0x290, ai 0x1000b7f0); null
        // for everyone else. Every damage call on the body counts a hit in it (renderer +0xa4, ai 0x10006e50).
        public KrakenController Kraken;
        public int ExperienceValue;         // GameObj +0x34, copied from cinfo +0x4c at spawn
        public int Hp = 100, HpMax = 100;
        public int Strength = 9, Speed = 9; // GameObj attr[5] / attr[6] (9 = the original's default)
        public int Combat = 9;             // GameObj attr[8], the current combat attribute: attack rate, blocks and dodges
        public int MaterialKind = 2;       // npc_get_template_kind_code: hit sound column (2 = cinfo kind 0, flesh)
        public sbyte ShadeOffset;          // GameObj +0xa9: signed brightness added to the actor's cell shade (0x543acc)

        public Item Weapon;                // the held item (GameObj +0x174), null = unarmed
        public bool Drawn;                 // weapon in hand, combat stance
        public bool WeaponVisible;         // between the draw clip's hand frame and the undraw clip's
        public string Set = "norm";        // stance set of the drawn weapon

        // The attack queue: moves waiting to play after the current one (docs B3).
        public List<int> Queue = new List<int>();
        public MeleeMove Current;          // the attack playing, null when none
        public Soulbringer.Magic.SpellCast Casting;
        public RangedAttack Ranged;         // pending ranged animation and release event
        public bool CurrentHit;            // its blow is settled: it touched someone, was blocked, or the clip ended (+0x158)
        public bool InWindow;              // last tick's frame was in its action window (+0x140)
        public float AttackRate = 1;       // its clip rate before the Speed < 10 slowdown (+0x138)
        public Fighter Parrier;            // who blocks it: no body is tested, the weapons meet at the hit frame (+0x178)
        public bool Dodged;                // dodged: no body is tested and it plays out (+0x17c)
        public Fighter OrderTarget;        // whom the attack order is against (the order's +0x1c)
        public bool OrderDone;             // a move of the order has ended and none has started since (the order's +0x3c)
        public bool Defending;             // a block or dodge clip plays
        public bool Approaching;           // walking up to the combat distance
        // Body points of the last contact passes (CombatSystem.PoseForContact)
        public Soulbringer.Maths.Vec3[] PoseNow, PoseBefore;
        public int PoseTick;
        public float PoseFrame, PoseFrameBefore;   // the clip's playhead at PoseNow and PoseBefore
        public bool Undrawing, Drawing;
        public bool Reacting;              // a hit reaction clip plays
        public Fighter Target;
        public float Blade = Soulbringer.Combat.CombatSystem.BladeDefault;   // grip -> tip: the held model's length (units)
        public float BladeMeasured;        // limb 30 -> 29 length seen in the hand (fallback without a model)
        public float SlideX, SlideY, SlideLeft;   // the rest of a cut-off attack step, slid back (CombatSystem.FinishStep)
        public float SpacingWaited;        // s the next queued move has waited for the spacing
        public float TipReach = -1;        // standoff of the spacing move from its clip and blade (CombatSystem.UpdateReach)

        public bool SpiderAggressive, SpiderNear;
        public Soulbringer.Animation.ClipRef McapClip;
        public bool FromSave;     // restored from a loaded save on this entry (PlaySession.RestoreFighter)
        public PersonMcap Mcap;   // placed in its SetMCap capture (PlaceC ... mcap; restored from the save)
        public bool Frozen; // FreezeC render mask 1: suspend the person until UnFreezeC
        // Lock / UnLock: bit 0 of the ai body's flags (+0x98 -> +0x58): ai.dll stops moving the person (pending motion
        // dropped, ai 0x10019550) and no longer writes its position back (ai_actor_submit_host_draw ai 0x10009f90).
        public bool Locked;
        // CannotBeHit / CanBeHit: ai body +0x30 bit 2; the segment hit query skips the body (ai 0x100357b0).
        public bool CannotBeHit;
        public bool Hostile;               // attacks the hero on sight
        public bool FightsPeople;          // MeleeAttack*: fights the nearest person of the other side, not only the hero
        public bool Static;                // Static*Attack: fights from where it stands (attack object +0x10 = 1, ai 0x10005940)
        public Fighter MeleeFoe;           // MeleeAttack*: the foe locked when the fight began (CombatSystem.Enemy)
        public Fighter FoeSeen;            // the person (not the hero: ScriptActor.SightGiven) it saw last
        public float FoeSeenSeconds;       // s it still knows where FoeSeen is (CombatSystem.Sees)
        public bool MeleeFoeDown;          // MeleeAttack*: the locked foe died; idle until struck or a new controller
        public Fighter LastHitBy;          // who last damaged this person (MeleeAttack* retaliation after MeleeFoeDown)
        public bool Good;                  // alignment (npc info +0x18, cinfo +0x24): good persons are not combat targets
        public bool Dead;
        public int Fall;                       // the fall it died in, norm/fall1..8 (0: it never fell)
        public bool Damaged;               // WaitUntilDamaged
        public FighterAi Ai = FighterAi.None;
        public float HomeX, HomeY, HomeHeading;
        public List<float[]> NavRoute;
        public int NavIndex;
        public float NavGoalX, NavGoalY, NavRefresh;
        // The attack half's DontGoFar (RestrictedWander* game 0x5cafa0 / 0x5cac20: filter +0x1b8 over the attack
        // controller, ai 0x1002b550): beyond LeashThreshold of (LeashX, LeashY) the person walks back until inside
        // LeashNear; the threshold starts at LeashFar and after each walk home is LeashFar + rand(0..1100).
        public bool Leashed;
        public float LeashX, LeashY, LeashNear, LeashFar, LeashThreshold;
        public System.Collections.Generic.List<Soulbringer.Progress.StatModifier> SpellModifiers = new System.Collections.Generic.List<Soulbringer.Progress.StatModifier>();
        public int SpellBaseStrength, SpellBaseSpeed;
        public readonly double[] AbilityNext = new double[9];
        public float UtilityWaitSeconds; // ai +0x2b8: an idle child with a deadline (Rest in Peace)
        public float ScrollFearSeconds;     // ai +0x2bc: temporary flee-from-player controller
        public float Cooldown;             // s until the AI queues its next move
        public Macro Macro;                // NPC attack sequence (cinfo +0x6c)
        public int MacroIndex;
        public string SeenFlag;            // AddControl FILTER ... setscriptflagcontrol: set when it sees the hero
        public List<Item> Carried = new List<Item>();   // dropped on death
        public Item Stowed;                // the held weapon while a launcher from the backpack is in hand (CombatSystem.NpcShoot)
        public float Flinch;               // s left of the procedural flinch (attacking fighters)
        public Soulbringer.Scripting.ControlRecord SavedControl;   // a loaded save's controller, replayed on level entry (ScriptWorld.RestoreControl)
        public Soulbringer.Scripting.ScriptActor Actor;   // its script controller (ScriptWorld.Actor), null until a script drives it

        // Carries the item: in hand, put away for a bow, or in the backpack and its bags.
        // was: inv_actor_has_item_by_name (0x4245f8)
        public bool Has(string item)
        {
            return (Weapon != null && string.Equals(Weapon.Def.Name, item, System.StringComparison.OrdinalIgnoreCase))
                || (Stowed != null && string.Equals(Stowed.Def.Name, item, System.StringComparison.OrdinalIgnoreCase))
                || RangedActions.Count(Carried, item) > 0;
        }

        // Removes count units of the item from the person, stack by stack, bags included; count <= 0 removes all of
        // them. The item in hand goes too (it may also be listed in Carried). Hero: Inventory.Remove.
        // was: inv_person_remove_item_count_by_name (0x539b0c), inv_remove_all_items_by_name_from_named_actor (0x53a208)
        public int Remove(string item, int count)
        {
            int left = count <= 0 ? int.MaxValue : count;
            bool weaponListed = Weapon != null && Carried.Contains(Weapon);
            bool stowedListed = Stowed != null && Carried.Contains(Stowed);
            int removed = Inventory.Remove(Carried, item, left);
            Carried.RemoveAll(c => c == null);

            Weapon = RemoveHeld(Weapon, weaponListed, item, left - removed, ref removed);
            Stowed = RemoveHeld(Stowed, stowedListed, item, left - removed, ref removed);
            return removed;
        }

        // A held item after Remove: listed ones follow the Carried list, others are counted here.
        Item RemoveHeld(Item held, bool listed, string item, int left, ref int removed)
        {
            if (listed)
                return Carried.Contains(held) ? held : null;
            if (held == null || left <= 0 || !string.Equals(held.Def.Name, item, System.StringComparison.OrdinalIgnoreCase))
                return held;
            if (held.Quantity > left)
            {
                held.Quantity -= left;
                removed += left;
                return held;
            }
            removed += held.Quantity;
            return null;
        }

        // Still playing (or holding) the capture PlaceC ... mcap created it in.
        public bool InMcap()
        {
            return Mcap != null && McapClip != null && Anim != null && Anim.Action == McapClip;
        }

        public bool Alive()
        {
            return !Dead && Hp > 0;
        }

        public bool Busy()
        {
            return Anim.Busy();
        }
    }
}

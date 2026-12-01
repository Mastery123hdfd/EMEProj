using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// The army's groups, in the order they are laid out and processed.
    /// The five wings are Vanguard, LeftWing, Center, RightWing and RearGuard.
    /// Scouts is a detachment sent ahead of the army, and Command is where the Commander stands.
    /// </summary>
    public enum Wing { Scouts, Vanguard, LeftWing, Center, RightWing, RearGuard, Command }

    /// <summary>
    /// What a unit class is. A role decides which wing(s) the unit can be placed in.
    /// To add a unit type: add a role here (or reuse one) and list it in WingPlan below.
    /// </summary>
    public enum UnitRole
    {
        Commander,
        Scout,
        Cavalry,
        LightInfantry,
        Infantry,
        Crossbow,
        FireWeapon,
        Trebuchet,
        Engineer,
        Reserve
    }

    /// <summary>
    /// Implement this on a unit class to declare its role and to receive the direction the army faces.
    /// </summary>
    public interface IWingUnit
    {
        UnitRole Role { get; }
        float Facing { get; set; }   // radians; set by the General every tick
    }

    /// <summary>
    /// Optional. A unit that can't shoot just anywhere (range limits, straight-ahead weapons)
    /// implements this so the General only gives it targets it can actually hit.
    /// </summary>
    public interface ITargetFilter
    {
        bool CanTarget(Units target);
    }

    /// <summary>
    /// A unit's list of the enemies it is currently fighting. The General clears and refills it every attack tick,
    /// nearest enemy first. Units that don't have one yet still work: the General keeps a spare list for them.
    /// </summary>
    public interface ITargetList
    {
        List<Units> Targets { get; }
    }

    /// <summary>
    /// Finds a unit's role. Classes that implement IWingUnit declare it themselves. Classes that don't yet
    /// (e.g. older Infantry, Cavalry, Trebuchet, Engineer, Patrol classes) are matched by class name below;
    /// anything unknown becomes a Reserve. Use UnitRoles.Map to register more names.
    /// </summary>
    public static class UnitRoles
    {
        static readonly Dictionary<string, UnitRole> byTypeName = new Dictionary<string, UnitRole>
        {
            { "Commander",     UnitRole.Commander },
            { "Scout",         UnitRole.Scout },
            { "Patrol",        UnitRole.Scout },
            { "Cavalry",       UnitRole.Cavalry },
            { "LightInfantry", UnitRole.LightInfantry },
            { "Infantry",      UnitRole.Infantry },
            { "Crossbow",      UnitRole.Crossbow },
            { "Fire",          UnitRole.FireWeapon },
            { "Trebuchet",     UnitRole.Trebuchet },
            { "Engineer",      UnitRole.Engineer },
            { "Reserve",       UnitRole.Reserve },
        };

        public static void Map(string typeName, UnitRole role)
        {
            byTypeName[typeName] = role;
        }

        // Roles that never get targets. They stay in their wings and keep their jobs, but they are not handed enemies
        // and don't fight. Every other role shares the enemy army out between its units (see Commander.AssignTargets).
        // To make a role fight (or stop fighting), add it to or remove it from this list.
        static readonly HashSet<UnitRole> noTargets = new HashSet<UnitRole>
        {
            UnitRole.Commander,
            UnitRole.Scout,
            UnitRole.Engineer,
        };

        public static bool TakesTargets(UnitRole role)
        {
            return !noTargets.Contains(role);
        }

        public static bool TakesTargets(Units u)
        {
            return TakesTargets(Of(u));
        }

        public static UnitRole Of(Units u)
        {
            IWingUnit declared = u as IWingUnit;
            if (declared != null) return declared.Role;

            UnitRole role;
            return byTypeName.TryGetValue(u.GetType().Name, out role) ? role : UnitRole.Reserve;
        }
    }

    /// <summary>
    /// The army's structure, as data. Everything the Commander does with wings comes from the two tables below,
    /// so reshaping the army means editing them, not the Commander.
    /// </summary>
    public static class WingPlan
    {
        public struct Slot
        {
            public readonly UnitRole Role;
            public readonly float Weight;
            public Slot(UnitRole role, float weight) { Role = role; Weight = weight; }
        }

        struct Share
        {
            public Wing Where;
            public float Weight;
        }

        // Distance between rows, and between neighbours in a row, in world units.
        public const float RowSpacing = 1.5f;
        public const float UnitSpacing = 1.5f;

        public static readonly Wing[] Wings = (Wing[])System.Enum.GetValues(typeof(Wing));
        public static int WingCount { get { return Wings.Length; } }

        // ---------------------------------------------------------------------------------------
        // TABLE 1 - THE TREE. For each wing, the roles it contains, FRONT ROW FIRST.
        // The weight says how a role is split when several wings list it: Infantry is 1 : 2 : 1 across
        // Left Wing, Center and Right Wing, so a quarter go left, half stay in the center, a quarter go right.
        // A role listed by only one wing goes entirely there, whatever its weight.
        // ---------------------------------------------------------------------------------------
        static readonly Dictionary<Wing, Slot[]> composition = new Dictionary<Wing, Slot[]>
        {
            { Wing.Command,   new[] { new Slot(UnitRole.Commander, 1f) } },

            { Wing.Scouts,    new[] { new Slot(UnitRole.Scout, 1f) } },

            { Wing.Vanguard,  new[] { new Slot(UnitRole.Cavalry, 1f),
                                      new Slot(UnitRole.LightInfantry, 1f) } },

            { Wing.LeftWing,  new[] { new Slot(UnitRole.Infantry, 1f),
                                      new Slot(UnitRole.Crossbow, 1f) } },

            { Wing.Center,    new[] { new Slot(UnitRole.FireWeapon, 1f),    // Fire stands at the front
                                      new Slot(UnitRole.Infantry, 2f),
                                      new Slot(UnitRole.Crossbow, 2f),      // crossbows behind the infantry
                                      new Slot(UnitRole.Trebuchet, 1f) } },

            { Wing.RightWing, new[] { new Slot(UnitRole.Infantry, 1f),
                                      new Slot(UnitRole.Crossbow, 1f) } },

            { Wing.RearGuard, new[] { new Slot(UnitRole.Engineer, 1f),
                                      new Slot(UnitRole.Trebuchet, 1f),
                                      new Slot(UnitRole.Reserve, 1f) } },
        };

        // ---------------------------------------------------------------------------------------
        // TABLE 2 - WHERE EACH WING STANDS, relative to the army's center point.
        // x = forward (negative = behind), y = sideways (negative = left, positive = right).
        // Each is where the wing's FRONT row stands; its other rows are placed behind it.
        // ---------------------------------------------------------------------------------------
        static readonly Dictionary<Wing, Vector2> anchors = new Dictionary<Wing, Vector2>
        {
            { Wing.Scouts,    new Vector2( 14f,  0f) },
            { Wing.Vanguard,  new Vector2(  7f,  0f) },
            { Wing.LeftWing,  new Vector2(  0f, -6f) },
            { Wing.Center,    new Vector2(  0f,  0f) },
            { Wing.RightWing, new Vector2(  0f,  6f) },
            { Wing.Command,   new Vector2(-6.5f, 0f) },
            { Wing.RearGuard, new Vector2( -9f,  0f) },
        };

        static readonly Slot[] noSlots = new Slot[0];
        static readonly Dictionary<UnitRole, List<Share>> sharesByRole = new Dictionary<UnitRole, List<Share>>();
        static readonly HashSet<UnitRole> warned = new HashSet<UnitRole>();

        static WingPlan()
        {
            // Turn the tree around: for each role, which wings list it and with what weight.
            foreach (Wing wing in Wings)
            {
                Slot[] slots;
                if (!composition.TryGetValue(wing, out slots)) continue;

                foreach (Slot slot in slots)
                {
                    List<Share> list;
                    if (!sharesByRole.TryGetValue(slot.Role, out list))
                    {
                        list = new List<Share>();
                        sharesByRole.Add(slot.Role, list);
                    }
                    list.Add(new Share { Where = wing, Weight = slot.Weight });
                }
            }
        }

        /// <summary>The roles a wing contains, front row first.</summary>
        public static Slot[] Composition(Wing wing)
        {
            Slot[] slots;
            return composition.TryGetValue(wing, out slots) ? slots : noSlots;
        }

        /// <summary>True if the wing lists this role.</summary>
        public static bool Includes(Wing wing, UnitRole role)
        {
            foreach (Slot slot in Composition(wing))
            {
                if (slot.Role == role) return true;
            }
            return false;
        }

        public static Vector2 Anchor(Wing wing)
        {
            Vector2 a;
            return anchors.TryGetValue(wing, out a) ? a : Vector2.zero;
        }

        /// <summary>
        /// Chooses the wing for the next unit of a role. 'assigned' holds how many units of this role each wing
        /// has so far (indexed by (int)Wing). The wing with the most room for its share gets the unit, so units
        /// are split in proportion to the weights, and a lone unit goes to the wing with the biggest share.
        /// </summary>
        public static Wing Pick(UnitRole role, int[] assigned)
        {
            List<Share> shares;
            if (!sharesByRole.TryGetValue(role, out shares) || shares.Count == 0)
            {
                if (warned.Add(role))
                    Debug.LogWarning($"WingPlan: no wing lists the role '{role}', so those units stand in the Rear Guard. Add it to the table in Wings.cs.");
                return Wing.RearGuard;
            }

            Wing best = shares[0].Where;
            float bestScore = -1f;
            foreach (Share s in shares)
            {
                float score = s.Weight / (assigned[(int)s.Where] + 1);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = s.Where;
                }
            }
            return best;
        }
    }
}

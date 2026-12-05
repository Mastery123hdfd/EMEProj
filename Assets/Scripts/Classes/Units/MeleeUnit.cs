using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Base class for hand-to-hand units. Infantry, Engineer, Patrol and Cavalry are all this class with different
    /// stats: a subclass only fills in the numbers (see Infantry.cs).
    ///
    /// Fighting: the General fills Targets with the enemies this unit is fighting (see Commander.AssignTargets).
    /// On every attack tick the unit's AttackPower is DIVIDED EQUALLY across every living enemy in Targets that is
    /// within Reach, so a unit facing five enemies hits each for a fifth of its power.
    /// </summary>
    public abstract class MeleeUnit : MonoBehaviour, Units, IWingUnit, ITargetFilter, ITargetList
    {
        // ---- Stats each unit type fills in -------------------------------------------------------------
        public abstract int AddRadius { get; }
        public abstract int AddCapacity { get; }
        public abstract float DeltaSpeed { get; }
        public abstract float DefaultSpeed { get; }
        public abstract int FoodConsumption { get; }
        public abstract int FoodSupply { get; }
        public abstract int AddDetection { get; }
        public abstract UnitRole Role { get; }

        public string type { get; }

        

        // ---- Shared state ------------------------------------------------------------------------------
        public bool Side { get; set; } = false;
        public bool BypassCapacity { get; set; } = false;
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; } = 100f;
        public int AttackPower { get; set; } = 30;
        public bool Alive { get; set; } = true;
        public float Facing { get; set; }
        private Vector2 lastModelPosition;
        private bool modelPositionInitialized;

        /// <summary>How close an enemy must be to be hit. Subclasses set it in their constructor.</summary>
        public float Reach { get; protected set; } = 3f;

        public GameObject GO { get; set; }
        
        /// <summary>The enemies this unit is fighting, nearest first. Refilled by the General every attack tick.</summary>
        public List<Units> Targets { get; set; } = new List<Units>();

        // The General only hands this unit extra enemies that are within reach.
        public bool CanTarget(Units target)
        {
            return InReach(target);
        }

        // 'u' is just the first entry of Targets; the damage is shared across the whole list.
        public void Attack(Units u)
        {
            if (!Alive) return;

            int inReach = 0;
            foreach (Units t in Targets)
            {
                if (InReach(t)) inReach++;
            }
            if (inReach == 0) return;

            float each = AttackPower / (float)inReach;
            foreach (Units t in Targets)
            {
                if (InReach(t)) t.Health -= each;
            }
        }

        public void Update()
        {
            Alive = Health > 0f;
            UnitBody.SyncModelPosition(transform, X, Y, ref lastModelPosition, ref modelPositionInitialized);
        }
        public void SetCoordinates(float x, float y)
        {
            X = x;
            Y = y;
        }
        public void Move(Vector2 move)
        {
            X += move.x;
            Y += move.y;
        }

        public void Convert()
        {
            Side = !Side;
            Targets.Clear();
        }

        bool InReach(Units t)
        {
            if (t == null || !t.Alive) return false;
            float dx = t.X - X;
            float dy = t.Y - Y;
            return dx * dx + dy * dy <= Reach * Reach;
        }
    }
}
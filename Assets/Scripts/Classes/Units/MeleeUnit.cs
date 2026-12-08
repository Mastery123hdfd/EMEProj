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

            int inReach = CountInReach();
            if (inReach == 0)
            {
                Units approach = FindNearestLivingTarget(u);
                if (approach != null)
                {
                    Vector2 delta = new Vector2(approach.X - X, approach.Y - Y);
                    float dist = delta.magnitude;
                    if (dist > Reach && dist > 0.0001f)
                    {
                        float step = Mathf.Min(dist - Reach * 0.5f, Mathf.Max(DefaultSpeed, 1.5f));
                        if (step > 0f) Move(delta / dist * step);
                    }
                    inReach = CountInReach();
                }
            }
            if (inReach == 0) return;

            float each = AttackPower / (float)inReach;
            foreach (Units t in Targets)
            {
                if (InReach(t)) t.Health -= each;
            }
        }

        int CountInReach()
        {
            int count = 0;
            foreach (Units t in Targets)
            {
                if (InReach(t)) count++;
            }
            return count;
        }

        Units FindNearestLivingTarget(Units fallback)
        {
            Units best = null;
            float bestSq = float.MaxValue;
            foreach (Units t in Targets)
            {
                if (t == null || !t.Alive || t.Health <= 0f) continue;
                float dx = t.X - X;
                float dy = t.Y - Y;
                float sq = dx * dx + dy * dy;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = t;
                }
            }
            if (best != null) return best;
            return (fallback != null && fallback.Alive && fallback.Health > 0f) ? fallback : null;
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
            if (t == null || !t.Alive || t.Health <= 0f) return false;
            float dx = t.X - X;
            float dy = t.Y - Y;
            return dx * dx + dy * dy <= Reach * Reach;
        }
    }
}
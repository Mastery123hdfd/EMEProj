using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Every unit that projectiles can hit (friendly fire included). The General keeps it filled.
    /// </summary>
    public static class UnitRegistry
    {
        // Units may override Equals, so compare by reference.
        sealed class RefComparer : IEqualityComparer<Units>
        {
            public bool Equals(Units a, Units b) { return ReferenceEquals(a, b); }
            public int GetHashCode(Units u) { return RuntimeHelpers.GetHashCode(u); }
        }

        public static readonly IEqualityComparer<Units> Comparer = new RefComparer();
        static readonly HashSet<Units> units = new HashSet<Units>(Comparer);

        public static IEnumerable<Units> All { get { return units; } }
        public static void Register(Units u) { if (u != null) units.Add(u); }
        public static void Unregister(Units u) { if (u != null) units.Remove(u); }
        public static void Clear() { units.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { units.Clear(); }
    }

    /// <summary>
    /// Reusable "fires projectiles" behaviour. A ranged unit class owns one of these, calls TryFire from its
    /// Attack method, and answers ITargetFilter.CanTarget with CanReach.
    /// </summary>
    public class ProjectileWeapon
    {
        public readonly string ProjectileName;   // must match an entry in ProjectileSpawner
        public readonly float ProjectileSpeed;   // units per second
        public readonly float ReloadSeconds;
        public readonly float Range;             // max distance to a target, and how far a projectile flies
        public readonly bool Aimed;              // true: shoots at the target at any angle; false: straight ahead only
        public float AimToleranceDegrees = 15f;  // straight shooters: how far off-axis a target may be
        public float HitRadius = 0.5f;           // how close a projectile must pass to hit a unit

        float cooldown;
        float lastTime = -1f;

        public ProjectileWeapon(string projectileName, float projectileSpeed, float reloadSeconds, float range, bool aimed)
        {
            ProjectileName = projectileName;
            ProjectileSpeed = projectileSpeed;
            ReloadSeconds = reloadSeconds;
            Range = range;
            Aimed = aimed;
        }

        /// <summary>Whether the target is a shot this weapon could take right now (in range, and in front for straight shooters).</summary>
        public bool CanReach(Units shooter, Units target, float facing)
        {
            if (target == null || !target.Alive) return false;

            Vector2 toTarget = new Vector2(target.X - shooter.X, target.Y - shooter.Y);
            if (toTarget.magnitude > Range) return false;

            if (!Aimed && toTarget.sqrMagnitude > 0.0001f)
            {
                // Straight shooters only fire along the army's facing.
                Vector2 forward = new Vector2(Mathf.Cos(facing), Mathf.Sin(facing));
                if (Vector2.Angle(forward, toTarget) > AimToleranceDegrees) return false;
            }
            return true;
        }

        /// <summary>Fires at the target if the weapon is loaded and the shot is possible. Returns true if it fired.</summary>
        public bool TryFire(Units shooter, Units target, float facing, float damage)
        {
            // Reload time passes at game speed, and keeps passing while the unit has nothing to shoot at.
            float now = Time.time;
            if (lastTime < 0f) lastTime = now;
            cooldown -= (now - lastTime) * WorldHandler.SpeedModifier;
            lastTime = now;

            if (cooldown > 0f || !CanReach(shooter, target, facing)) return false;

            Vector2 from = new Vector2(shooter.X, shooter.Y);
            Vector2 toTarget = new Vector2(target.X, target.Y) - from;
            float distance = toTarget.magnitude;
            Vector2 forward = new Vector2(Mathf.Cos(facing), Mathf.Sin(facing));

            // Auto-aim points straight at the target; straight shooters use the army's facing.
            Vector2 direction = (Aimed && distance > 0.0001f) ? toTarget / distance : forward;

            if (!ProjectileSpawner.Launch(ProjectileName, shooter, from, direction, ProjectileSpeed, damage, Range, HitRadius))
                return false;

            cooldown = ReloadSeconds;
            return true;
        }
    }
}

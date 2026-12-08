using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Lobbing weapon (trebuchet, mortar, ...). It throws a projectile on a ballistic arc. The launch SPEED is fixed,
    /// so the launch ANGLE decides how far the projectile lands:
    ///
    ///     distance = LaunchSpeed^2 * sin(2 * angle) / Gravity
    ///
    /// 45 degrees goes furthest (MaxRange). Steeper angles land closer, and 90 degrees drops the projectile straight
    /// back on the thrower. Every distance can be reached by two angles (a flat one and a steep one); the weapon takes
    /// the steep lob if it is within MinAngle..MaxAngle, otherwise the flat one. With 40..90 that is always the steep
    /// one, so in practice the angle runs from 45 (far targets) up to 90 (targets right next to it), and 40 is the
    /// lowest angle the weapon could ever use.
    ///
    /// The projectile lands where the target stood when it was thrown (see ArcProjectile).
    /// </summary>
    public class ArcWeapon
    {
        public readonly string ProjectileName;   // must match an entry in ProjectileSpawner
        public readonly float MaxRange;          // distance reached at 45 degrees
        public readonly float Gravity;           // units per second squared; bigger = faster, flatter flights
        public readonly float LaunchSpeed;       // derived: sqrt(MaxRange * Gravity)
        public readonly float ReloadSeconds;
        public readonly float MinAngle;          // degrees above the ground
        public readonly float MaxAngle;
        public float SplashRadius = 1f;          // every unit this close to where the projectile lands is hit

        float cooldown;
        float lastTime = -1f;
        int rotation;   // which entry of a target list to try first, so a long list gets shot at in turn

        public ArcWeapon(string projectileName, float maxRange, float gravity, float reloadSeconds, float minAngle, float maxAngle)
        {
            ProjectileName = projectileName;
            MaxRange = Mathf.Max(maxRange, 0.01f);
            Gravity = Mathf.Max(gravity, 0.01f);
            LaunchSpeed = Mathf.Sqrt(MaxRange * Gravity);
            ReloadSeconds = reloadSeconds;
            MinAngle = Mathf.Clamp(Mathf.Min(minAngle, maxAngle), 0f, 90f);
            MaxAngle = Mathf.Clamp(Mathf.Max(minAngle, maxAngle), 0f, 90f);
        }

        /// <summary>The launch angle (degrees) that lands a projectile at this distance, or false if no allowed angle does.</summary>
        public bool TryGetAngle(float distance, out float angle)
        {
            angle = 0f;

            float x = distance / MaxRange;          // = sin(2 * angle)
            if (x > 1.0001f) return false;          // further than the weapon can throw

            float flat = 0.5f * Mathf.Asin(Mathf.Clamp01(x)) * Mathf.Rad2Deg;   // 0..45
            float steep = 90f - flat;                                            // 45..90

            if (steep >= MinAngle && steep <= MaxAngle) { angle = steep; return true; }
            if (flat >= MinAngle && flat <= MaxAngle) { angle = flat; return true; }
            return false;
        }

        /// <summary>Whether the target is a throw this weapon could make right now (alive, and within the allowed angles).</summary>
        public bool CanReach(Units shooter, Units target)
        {
            if (target == null || !target.Alive) return false;

            float distance = Vector2.Distance(new Vector2(shooter.X, shooter.Y), new Vector2(target.X, target.Y));
            float angle;
            return TryGetAngle(distance, out angle);
        }

        // Reload time passes at game speed, and keeps passing while the unit has nothing to shoot at.
        bool Loaded()
        {
            float now = Time.time;
            if (lastTime < 0f) lastTime = now;
            cooldown -= (now - lastTime) * WorldHandler.SpeedModifier;
            lastTime = now;
            return cooldown <= 0f;
        }

        /// <summary>Throws at the target if the weapon is loaded and the throw is possible. Returns true if it threw.</summary>
        public bool TryFire(Units shooter, Units target, float damage)
        {
            if (!Loaded() || !CanReach(shooter, target)) return false;
            return Throw(shooter, target, damage);
        }

        /// <summary>
        /// Throws at one target from a list. It takes turns across the list, so a long list is all fought and not
        /// just the nearest enemy, and it skips any target the weapon can't reach right now.
        /// </summary>
        public bool TryFire(Units shooter, IList<Units> targets, float damage)
        {
            if (!Loaded() || targets == null || targets.Count == 0) return false;

            int count = targets.Count;
            for (int i = 0; i < count; i++)
            {
                int index = (rotation + i) % count;
                Units target = targets[index];
                if (!CanReach(shooter, target)) continue;

                rotation = index + 1;
                return Throw(shooter, target, damage);
            }
            return false;
        }

        bool Throw(Units shooter, Units target, float damage)
        {
            Vector2 from = new Vector2(shooter.X, shooter.Y);
            Vector2 landing = new Vector2(target.X, target.Y);

            float angle;
            if (!TryGetAngle(Vector2.Distance(from, landing), out angle)) return false;

            if (!ProjectileSpawner.LaunchArc(ProjectileName, shooter, from, landing, LaunchSpeed, angle, Gravity, damage, SplashRadius))
                return false;

            cooldown = ReloadSeconds;
            return true;
        }
    }

    /// <summary>
    /// A projectile on a ballistic arc. Added by ProjectileSpawner.LaunchArc. It moves in a straight line over the ground
    /// to the landing point while its world height follows the parabola of a real throw. It does NOT hit anything on the way:
    /// it comes down at the landing point and damages every living unit within the splash radius (friendly fire
    /// included; only the thrower is spared).
    /// It also grows as it climbs for a clearer arc cue (see HeightToScale).
    /// Flight time runs at game speed (WorldHandler.SpeedModifier).
    /// </summary>
    public class ArcProjectile : MonoBehaviour
    {
        /// <summary>How much bigger the projectile looks per unit of height, so the arc reads from above. 0 turns it off.</summary>
        public static float HeightToScale = 0.1f;

        Units owner;
        Vector2 start;
        Vector2 landing;
        float flightTime;
        float peakHeight;
        float damage;
        float splashRadius;
        float elapsed;
        Vector3 baseScale;
        bool launched;

        public void Launch(Units owner, Vector2 start, Vector2 landing, float launchSpeed, float angleDegrees,
                           float gravity, float damage, float splashRadius)
        {
            this.owner = owner;
            this.start = start;
            this.landing = landing;
            this.damage = damage;
            this.splashRadius = splashRadius;

            float angle = angleDegrees * Mathf.Deg2Rad;
            float vertical = launchSpeed * Mathf.Sin(angle);                // upward speed at launch
            flightTime = 2f * vertical / Mathf.Max(gravity, 0.01f);         // up and back down to ground level
            peakHeight = vertical * vertical / (2f * Mathf.Max(gravity, 0.01f));

            baseScale = transform.localScale;
            elapsed = 0f;
            launched = true;
        }

        void Update()
        {
            if (!launched) return;

            elapsed += Time.deltaTime * WorldHandler.SpeedModifier;
            float t = flightTime > 0.0001f ? Mathf.Clamp01(elapsed / flightTime) : 1f;   // 0 = thrown, 1 = landed

            // Over the ground at a steady pace; height is a parabola: 0 at both ends, peakHeight halfway.
            Vector2 ground = Vector2.Lerp(start, landing, t);
            float height = 4f * peakHeight * t * (1f - t);

            transform.position = UnitBody.ToWorldPosition(ground.x, ground.y) + Vector3.up * height;
            transform.localScale = baseScale * (1f + height * HeightToScale);

            if (t >= 1f) Impact();
        }

        void Impact()
        {
            launched = false;
            float radiusSquared = splashRadius * splashRadius;

            foreach (Units u in UnitRegistry.All)
            {
                if (u == null || !u.Alive || u.Health <= 0f || ReferenceEquals(u, owner)) continue;

                float dx = u.X - landing.x;
                float dy = u.Y - landing.y;
                if (dx * dx + dy * dy <= radiusSquared) u.Health -= damage;
            }
            Destroy(gameObject);
        }
    }
}

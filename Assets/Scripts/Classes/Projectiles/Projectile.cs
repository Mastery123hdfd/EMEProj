using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Added to a projectile by ProjectileSpawner when it is fired. Flies in a straight line at
    /// speed * WorldHandler.SpeedModifier and damages the first living unit it touches.
    /// Friendly fire is on: only the unit that fired it is ignored.
    /// </summary>
    public class Projectile : MonoBehaviour
    {
        Units owner;
        Vector2 position;
        Vector2 direction;
        float speed;
        float damage;
        float maxDistance;
        float hitRadius;
        float travelled;
        bool launched;

        public void Launch(Units owner, Vector2 from, Vector2 direction, float speed, float damage, float maxDistance, float hitRadius)
        {
            this.owner = owner;
            position = from;
            this.direction = direction.normalized;
            this.speed = speed;
            this.damage = damage;
            this.maxDistance = maxDistance;
            this.hitRadius = hitRadius;
            launched = true;
        }

        void Update()
        {
            if (!launched) return;

            float step = speed * Time.deltaTime * WorldHandler.SpeedModifier;
            Vector2 start = position;
            Vector2 end = start + direction * step;

            // Test the whole path travelled this frame, so a fast projectile can't skip over a unit.
            Units hit = FindHit(start, end);
            if (hit != null)
            {
                hit.Health -= damage;
                Destroy(gameObject);
                return;
            }

            position = end;
            transform.position = UnitBody.ToWorldPosition(end.x, end.y);
            travelled += step;
            if (travelled >= maxDistance) Destroy(gameObject);
        }

        Units FindHit(Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSquared = ab.sqrMagnitude;
            float radiusSquared = hitRadius * hitRadius;

            Units best = null;
            float bestT = float.MaxValue;

            foreach (Units u in UnitRegistry.All)
            {
                if (u == null || !u.Alive || u.Health <= 0f || ReferenceEquals(u, owner)) continue;

                Vector2 p = new Vector2(u.X, u.Y);
                float t = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSquared) : 0f;
                Vector2 closest = a + ab * t;
                if ((p - closest).sqrMagnitude > radiusSquared) continue;

                if (t < bestT)   // the unit met first along the path
                {
                    bestT = t;
                    best = u;
                }
            }
            return best;
        }
    }
}

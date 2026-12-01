using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// The physical GameObject of a unit. It owns no state: every frame it just moves to the unit's X, Y
    /// (the same coordinates the combat code and projectiles use). When the unit dies, the GameObject is destroyed.
    /// UnitSpawnButtons adds one to every unit it spawns; call Bind yourself for units created some other way.
    /// </summary>
    public class UnitBody : MonoBehaviour
    {
        public const float DefaultSpawnZ = 6f;

        public Units Unit { get; private set; }

        float z;

        /// <summary>Starts following this unit. The GameObject keeps its current depth (z).</summary>
        public void Bind(Units unit)
        {
            Unit = unit;
            z = transform.position.z;
            Follow();
        }

        // LateUpdate, so the body shows where the unit ended up after the armies and the General moved it this frame.
        void LateUpdate()
        {
            if (Unit == null) return;

            // Alive is only refreshed by the unit's own Update, so check Health as well.
            if (!Unit.Alive || Unit.Health <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            Follow();
        }

        void Follow()
        {
            transform.position = new Vector3(Unit.X, Unit.Y, z);
        }
    }
}

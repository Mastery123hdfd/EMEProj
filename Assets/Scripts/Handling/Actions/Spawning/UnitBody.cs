using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// The physical GameObject of a unit. It owns no state: every frame it maps the unit's county X/Y coordinates
    /// onto the map's world X/Z plane at a fixed world height. When the unit dies, the GameObject is destroyed.
    /// UnitSpawnButtons adds one to every unit it spawns; call Bind yourself for units created some other way.
    /// </summary>
    public class UnitBody : MonoBehaviour
    {
        public const float WorldHeight = 6f;

        public Units Unit { get; private set; }

        /// <summary>Starts following this unit.</summary>
        public void Bind(Units unit)
        {
            Unit = unit;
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
            transform.position = ToWorldPosition(Unit.X, Unit.Y);
        }

        public static Vector3 ToWorldPosition(float mapX, float mapY)
        {
            return new Vector3(mapX, WorldHeight, mapY);
        }
    }
}

using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// The physical GameObject of a unit. It owns no state: every frame it scales county pixel coordinates onto the
    /// centered Unity map's world X/Z plane at a fixed world height. When the unit dies, the GameObject is destroyed.
    /// UnitSpawnButtons adds one to every unit it spawns; call Bind yourself for units created some other way.
    /// </summary>
    public class UnitBody : MonoBehaviour
    {
        public const float WorldHeight = 6f;
        public const float MapWorldWidth = 32768f;
        public const float MapWorldDepth = 19570f;

        public Units Unit { get; private set; }
        private Renderer[] renderers;
        private bool lastSide;
        private bool ownsUnitComponent;

        /// <summary>Starts following this unit.</summary>
        public void Bind(Units unit)
        {
            Unit = unit;
            ownsUnitComponent = GetComponent<Units>() != null;
            renderers = GetComponentsInChildren<Renderer>(true);
            if (Unit != null)
            {
                lastSide = Unit.Side;
                UnitsStatics.ApplySideMaterial(renderers, lastSide);
            }
            Follow();
        }

        // LateUpdate, so the body shows where the unit ended up after the armies and the General moved it this frame.
        void LateUpdate()
        {
            if (Unit == null) return;

            // Alive is only refreshed by the unit's own Update, so check Health as well.
            if (!Unit.Alive || Unit.Health <= 0f)
            {
                if (ownsUnitComponent)
                    gameObject.SetActive(false);
                else
                    Destroy(gameObject);
                return;
            }

            if (Unit.Side != lastSide)
            {
                lastSide = Unit.Side;
                UnitsStatics.ApplySideMaterial(renderers, lastSide);
            }

            Follow();
        }

        void Follow()
        {
            transform.position = ToWorldPosition(Unit.X, Unit.Y);
        }

        public static Vector3 ToWorldPosition(float mapX, float mapY)
        {
            float sourceWidth = WorldHandler.idMapWidth > 0 ? WorldHandler.idMapWidth : MapWorldWidth;
            float sourceHeight = WorldHandler.idMapHeight > 0 ? WorldHandler.idMapHeight : MapWorldDepth;
            float worldX = (mapX / sourceWidth - 0.5f) * MapWorldWidth;
            float worldZ = (mapY / sourceHeight - 0.5f) * MapWorldDepth;
            return new Vector3(worldX, WorldHeight, worldZ);
        }

        internal static void SyncModelPosition(
            Transform model, float mapX, float mapY, ref Vector2 lastPosition, ref bool initialized)
        {
            if (!model.gameObject.activeInHierarchy) return;
            if (initialized && lastPosition.x == mapX && lastPosition.y == mapY) return;

            model.position = ToWorldPosition(mapX, mapY);
            lastPosition = new Vector2(mapX, mapY);
            initialized = true;
        }
    }
}

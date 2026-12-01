using UnityEngine;

namespace Cty.World
{
    public class CavalrySpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Cavalry"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Cavalry unit = clone.GetComponent<Cavalry>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
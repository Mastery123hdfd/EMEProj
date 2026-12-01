using UnityEngine;

namespace Cty.World
{
    public class CrossbowSpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Crossbow"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Crossbow unit = clone.GetComponent<Crossbow>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
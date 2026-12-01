using UnityEngine;

namespace Cty.World
{
    public class InfantrySpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Infantry"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Infantry unit = clone.GetComponent<Infantry>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
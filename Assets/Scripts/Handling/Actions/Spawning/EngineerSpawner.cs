using UnityEngine;

namespace Cty.World
{
    public class EngineerSpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Engineer"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Engineer unit = clone.GetComponent<Engineer>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
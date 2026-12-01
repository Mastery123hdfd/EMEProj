using UnityEngine;

namespace Cty.World
{
    public class CommanderSpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Commander"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Commander unit = clone.GetComponent<Commander>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
using UnityEngine;

namespace Cty.World
{
    public class PatrolSpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Patrol"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Patrol unit = clone.GetComponent<Patrol>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
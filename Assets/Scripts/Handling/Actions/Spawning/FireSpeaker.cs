using UnityEngine;

namespace Cty.World
{
    public class FireSpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Fire"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Fire unit = clone.GetComponent<Fire>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
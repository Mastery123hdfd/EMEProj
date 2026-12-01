using UnityEngine;

namespace Cty.World
{
    public class TrebuchetSpawner : UnitSpawnerBase
    {
        protected override string UnitName { get { return "Trebuchet"; } }

        protected override bool TrySetCoordinates(GameObject clone, Vector2 position)
        {
            Trebuchet unit = clone.GetComponent<Trebuchet>();
            if (unit == null) return false;
            unit.SetCoordinates(position.x, position.y);
            return true;
        }
    }
}
using Cty.World;
using UnityEngine;

namespace Cty.World
{
    public class Crossbow : Units
    {
        public int AddRadius => 6;
        public int AddCapacity => 0;
        public float DeltaSpeed => 0.3f;
        public float DefaultSpeed => 0.4f;
        public int FoodConsumption => 5;
        public int FoodSupply => 1;
        public bool Side { get; set; } = false;
        public bool BypassCapacity { get; set; } = false;
        public int AddDetection => 3;
        private int AttackRadius;
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; } = 100f;
        public int AttackPower { get; set; } = 50W;
        private Army Commanding;
        public bool Alive { get; set; } = true;
        public void Attack(Units u)
        {

        }
        public void Update() { }
    }
}
using Cty.World;
using UnityEngine;

namespace Cty.World
{
    public class Fire : Units
    {
        public int AddRadius => 6;
        public int AddCapacity => -2;
        public float DeltaSpeed => -0.5f;
        public float DefaultSpeed => 0.1f;
        public int FoodConsumption => 6;
        public int FoodSupply => 2;
        public bool Side { get; set; } = false;
        public bool BypassCapacity { get; set; } = false;
        public int AddDetection => 15;
        private int AttackRadius;
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; } = 100f;
        public int AttackPower { get; set; } = 300;
        private Army Commanding;
        public bool Alive { get; set; } = true;
        public void Attack(Units u)
        {

        }
        public void Update() { }
    }
}
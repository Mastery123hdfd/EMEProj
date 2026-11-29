using JetBrains.Annotations;
using UnityEngine;

namespace Cty.World
{
    public class Infantry : Units
    {
        public int AddRadius => 1;
        public int AddCapacity => 3;
        public float DeltaSpeed => -0.05f;
        public float DefaultSpeed => 0.2f;
        public int FoodConsumption => 3;
        public int FoodSupply => 2;
        public bool Side { get; set; } = false;
        public bool BypassCapacity { get; set; } = false;
        public int AddDetection => 1;
        private int AttackRadius;
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; } = 100f;
        public int AttackPower { get; set; } = 20;
        private Army Commanding;
        public bool Alive { get; set; } = true;
        public void Attack(Units u) { 
            
        }
        public void Update() { }

    }
}
using NUnit.Framework;
using System;
using UnityEngine;
using System.Collections.Generic;
using UnityEditor;

namespace Cty.World
{
    public interface Units
    {
        public int AddRadius { get; }
        public int AddCapacity { get; }
        public float DeltaSpeed { get; }
        public float DefaultSpeed { get; }
        public int FoodConsumption { get; }
        public int FoodSupply { get; }
        public bool Side { get; set; }
        public bool BypassCapacity { get; set; }
        public void Convert() {
            Side = !Side;
        }
        public int AddDetection { get; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; }
        public int AttackPower { get; set; }
        public bool Alive { get; set; }
        public void Attack(Units u);
        public string type { get; }

        public List<Units> Targets { get; set; }
        public void Update();

        public GameObject GO { get; set; }
        public void SetCoordinates(float x, float y);
    }
} 

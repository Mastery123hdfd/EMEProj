using NUnit.Framework;
using UnityEngine;
using Cty.World;
using System.Collections.Generic;
using System;
using Unity.VisualScripting;
using NetTopologySuite.Shape.Fractal;
namespace Cty.World
{
    public class Army
    {
        public List<Units> ContainedUnits = new List<Units>();
        private int Radius;
        private int Capacity;
        private int FoodConsumption;
        private int FoodStorage;
        private int Food;
        private int X;
        private int Y;
        private float Speed;
        public string Name;
        public float Angle;
        public int Hostility;
        private static System.Random Rand = new System.Random();
        private Route r;
        private int stop;
        public int DetectionRadius;
        private bool side;
        public Army enemy;
        public bool Alive;

        private Commander General;
        
        public Army(string Name, bool side) {
            this.Name = Name;
            this.side = side;
        }
        public bool AddUnit(Units u) {

            if (GetCount() == Capacity && !u.BypassCapacity) return false;
            ContainedUnits.Add(u);
            Radius += u.AddRadius;
            Capacity += u.AddCapacity;
            Speed += u.DeltaSpeed;
            FoodStorage += u.FoodSupply;
            FoodConsumption += u.FoodConsumption;
            Speed = Math.Max(Speed - u.DeltaSpeed, 0.00001f);
            DetectionRadius += u.AddDetection;

            if (u is Commander && General == null) { General = (Commander)u; General.SetArmy(this); }

            return true;
        }
        private  void Move() {
            X += (int)Math.Floor(Speed * Mathf.Cos(Angle));
            Y += (int)Math.Floor(Speed * Mathf.Sin(Angle));
        }
        private void SetRoute(Route nr) { r = nr; stop = 0; }
        private void checkAlive() {
            foreach (var u in ContainedUnits) { if (u.Alive) Alive = true; break; }
            Alive = false;
        }
        
        public void Update()
        {
            checkAlive();
            if (General != null) General.Tick(X, Y);
            if (r != null) {
                if (r.GetCounty(stop / 10).x == this.X && r.GetCounty(stop / 10).y == this.Y && stop % 10 == 5)
                {
                    stop += 5;
                }
                else {
                    Move();
                }
            }
            if (stop % 10 == 5) {
                //Higher Population -> Faster feeding, but with a curve
                int amt = Math.Min(r.GetCounty(stop / 10).Population / 100,1)*100;
                r.GetCounty(stop / 10).Grain -= amt;
                if (AddFood(amt)) stop += 5;
                Angle = Mathf.Atan((r.GetCounty(stop / 10).x - X) / (r.GetCounty(stop / 10).y - Y));
            }

            Food -= FoodConsumption;
            if (Food < 0) { Hostility++; }
            if (Rand.Next(0, 100) < Hostility) { this.Convert(); }
        }
        public bool AddFood(int f) { Food += f; Food = Food > FoodStorage ? FoodStorage : Food; return Food == FoodStorage; }
        public void Convert() { foreach(Units u in ContainedUnits) { u.Convert(); side = !side; } }
        public int GetCount() { return ContainedUnits.Count; }
        public bool Equals(Army a)
        {
            if(a == null) return false;
            if(a == this) return true;
            if(a.GetCount() != GetCount()) return false;
            for(int i = 0; i < ContainedUnits.Count; i++) { if (!ContainedUnits[i].Equals(a.ContainedUnits[i])) return false; }
            return true;

        }
        public void Attack() { 
            
        
        }
    }
}

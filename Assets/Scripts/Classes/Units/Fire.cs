using Cty.World;
using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    public class Fire : MonoBehaviour, Units, IWingUnit, ITargetFilter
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
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; } = 100f;

        public string type => "Fire";

        public GameObject GO { get; set; }
        public int AttackPower { get; set; } = 100;   // each Fire projectile deals 100 damage
        public bool Alive { get; set; } = true;
        public List<Units> Targets { get; set; }
        private Vector2 lastModelPosition;
        private bool modelPositionInitialized;

        // Fire weapons stand in the Center wing, in its front row, and can only shoot straight ahead.
        public UnitRole Role => UnitRole.FireWeapon;
        public float Facing { get; set; }

        // Weapon settings: projectile name (see ProjectileSpawner), projectile speed (u/s), reload time (s),
        // range (u), aimed? Reload time and range are placeholders - change them here.
        private readonly ProjectileWeapon weapon = new ProjectileWeapon("FireProjectile", 2f, 4f, 6f, false);

        // The General only hands this unit enemies that are in range and straight ahead.
        public bool CanTarget(Units target)
        {
            return weapon.CanReach(this, target, Facing);
        }

        public void Attack(Units u)
        {
            weapon.TryFire(this, u, Facing, AttackPower);
        }

        public void SetCoordinates(float x, float y)
        {
            X = x;
            Y = y;

        }
        public void Update()
        {
            Alive = Health > 0;
            UnitBody.SyncModelPosition(transform, X, Y, ref lastModelPosition, ref modelPositionInitialized);
        }
    }
}

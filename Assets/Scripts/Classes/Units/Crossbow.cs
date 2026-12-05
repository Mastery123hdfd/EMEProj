using Cty.World;
using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    public class Crossbow : MonoBehaviour, Units, IWingUnit, ITargetFilter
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
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; } = 100f;
        public int AttackPower { get; set; } = 50;    // each Crossbow projectile deals 50 damage
        public bool Alive { get; set; } = true;
        private Vector2 lastModelPosition;
        private bool modelPositionInitialized;
        public List<Units> Target { get; set; }

        // Crossbows are split across the Left Wing, Center and Right Wing, behind the infantry in each,
        // and aim at their target at any angle.
        public UnitRole Role => UnitRole.Crossbow;

        public List<Units> Targets { get; set;}
        public string type => "Crossbow";
        public float Facing { get; set; }

        public GameObject GO { get; set; }

        // Weapon settings: projectile name (see ProjectileSpawner), projectile speed (u/s), reload time (s),
        // range (u), aimed? Reload time and range are placeholders - change them here.
        private readonly ProjectileWeapon weapon = new ProjectileWeapon("CrossbowProjectile", 1f, 2f, 8f, true);

        // The General only hands this unit enemies that are in range.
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

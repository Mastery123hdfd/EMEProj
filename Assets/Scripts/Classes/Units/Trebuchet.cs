using Cty.World;
using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Siege weapon. Lobs "Rock" projectiles (add a "Rock" entry to the ProjectileSpawner) on a high arc, at a launch
    /// angle between 40 and 90 degrees. The angle is chosen for each throw so the rock lands on its target: shallow
    /// (45) for targets at the edge of its range, steeper and steeper for closer ones, straight up (90) for a target
    /// right next to it (see ArcWeapon for the maths). The rock doesn't hit anything on the way; it comes down on
    /// the spot where the target stood and damages everything within its splash radius, friendly units included.
    /// It stands in the Center wing (last row) and the Rear Guard.
    /// The damage, reload time, range and splash radius are placeholders; change them here.
    /// </summary>
    public class Trebuchet : MonoBehaviour, Units, IWingUnit, ITargetFilter, ITargetList
    {
        public int AddRadius => 8;
        public int AddCapacity => -3;
        public float DeltaSpeed => -0.4f;
        public float DefaultSpeed => 0.1f;
        public int FoodConsumption => 7;
        public int FoodSupply => 2;
        public bool Side { get; set; } = false;
        public bool BypassCapacity { get; set; } = false;
        public int AddDetection => 12;
        public float X { get; set; }
        public float Y { get; set; }
        public float Health { get; set; } = 100f;
        public int AttackPower { get; set; } = 150;   // each Rock deals 150 damage
        public bool Alive { get; set; } = true;
        private Vector2 lastModelPosition;
        private bool modelPositionInitialized;

        public UnitRole Role => UnitRole.Trebuchet;
        public float Facing { get; set; }

        public string type => "Trebuchet";
        public GameObject GO { get; set; }
        public void SetCoordinates(float x, float y)
        {
            X = x;
            Y = y;
        }

        // The enemies this unit is fighting, nearest first. Refilled by the General every attack tick.
        public List<Units> Targets { get; set; } = new List<Units>();

        // Projectile name, max range (u, reached at 45 degrees), gravity (u/s^2), reload time (s),
        // lowest launch angle, highest launch angle (degrees).
        private readonly ArcWeapon weapon = new ArcWeapon("Rock", 20f, 2f, 8f, 40f, 90f)
        {
            SplashRadius = 1f   // units this close to where the rock lands are hit
        };

        // The General only hands this unit enemies it can throw a rock onto.
        public bool CanTarget(Units target)
        {
            return weapon.CanReach(this, target);
        }

        // The General fills Targets and passes the nearest one as u. The weapon takes turns across the whole list.
        public void Attack(Units u)
        {
            if (Targets.Count > 0) weapon.TryFire(this, Targets, AttackPower);
            else weapon.TryFire(this, u, AttackPower);
        }

        public void Update()
        {
            Alive = Health > 0;
            UnitBody.SyncModelPosition(transform, X, Y, ref lastModelPosition, ref modelPositionInitialized);
        }

        public void Convert()
        {
            Side = !Side;
            Targets.Clear();
        }
    }
}

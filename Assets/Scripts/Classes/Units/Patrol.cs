namespace Cty.World
{
    /// <summary>The standard foot soldier. The numbers are placeholders; change them here.</summary>
    public class Patrol : MeleeUnit
    {
        public override UnitRole Role => UnitRole.Scout;

        public override int AddRadius => 20;
        public override int AddCapacity => 10;
        public override float DeltaSpeed => 4.0f;
        public override float DefaultSpeed => 6.0f;
        public override int FoodConsumption => 2;
        public override int FoodSupply => 2;
        public override int AddDetection => 1;
        public string type => "Patrol";

        public Patrol()
        {
            Health = 75f;
            AttackPower = 12;
            Reach = 3.0f;
        }
    }
}

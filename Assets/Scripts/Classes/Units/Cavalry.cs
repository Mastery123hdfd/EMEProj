namespace Cty.World
{
    /// <summary>The standard foot soldier. The numbers are placeholders; change them here.</summary>
    public class Cavalry : MeleeUnit
    {
        public override UnitRole Role => UnitRole.Cavalry;

        public override int AddRadius => 13;
        public override int AddCapacity => 10;
        public override float DeltaSpeed => 2.0f;
        public override float DefaultSpeed => 3.0f;
        public override int FoodConsumption => 10;
        public override int FoodSupply => 3;
        public override int AddDetection => 10;
        public string type => "Cavalry";

        public Cavalry()
        {
            Health = 250f;
            AttackPower = 45;
            Reach = 4.5f;
        }
    }
}

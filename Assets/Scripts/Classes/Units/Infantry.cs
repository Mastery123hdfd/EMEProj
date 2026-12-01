namespace Cty.World
{
    /// <summary>The standard foot soldier. The numbers are placeholders; change them here.</summary>
    public class Infantry : MeleeUnit
    {
        public override UnitRole Role => UnitRole.Infantry;

        public override int AddRadius => 4;
        public override int AddCapacity => 0;
        public override float DeltaSpeed => 0.2f;
        public override float DefaultSpeed => 0.4f;
        public override int FoodConsumption => 4;
        public override int FoodSupply => 1;
        public override int AddDetection => 5;
        public string type => "Infantry";

        public Infantry()
        {
            Health = 100f;
            AttackPower = 30;
            Reach = 3f;
        }
    }
}

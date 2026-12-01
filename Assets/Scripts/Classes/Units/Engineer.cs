namespace Cty.World
{
    /// <summary>The standard foot soldier. The numbers are placeholders; change them here.</summary>
    public class Engineer : MeleeUnit
    {
        public override UnitRole Role => UnitRole.Engineer;

        public override int AddRadius => 13;
        public override int AddCapacity => 10;
        public override float DeltaSpeed => 5.0f;
        public override float DefaultSpeed => 1.0f;
        public override int FoodConsumption => 1;
        public override int FoodSupply => 7;
        public override int AddDetection => 8;
        public string type => "Engineer";
        public Engineer()
        {
            Health = 40f;
            AttackPower = 5;
            Reach = 1f;
        }
    }
}

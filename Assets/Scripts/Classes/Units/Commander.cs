using Cty.World;
using System.Collections.Generic;
using UnityEngine;

public class Commander : Units
{
    public int AddRadius => 3;
    public int AddCapacity => 6;
    public float DeltaSpeed => 0.1f;
    public float DefaultSpeed => 0.3f;
    public int FoodConsumption => 2;
    public int FoodSupply => 5;
    public bool Side { get; set; } = false;
    public bool BypassCapacity { get; set; } = true;
    public int AddDetection => -1;
    private int AttackRadius = 4;
    public float X { get; set; }
    public float Y { get; set; }
    public float Health { get; set; } = 100f;
    public int AttackPower { get; set; } = 20;
    public bool Alive { get; set; } = true;
    private Army Commanding = null;
    private List<float> IntList = new List<float>();

    Dictionary<Units, float> EnemyTable = new Dictionary<Units, float>();

    public void PopulateTable(Army E) {
        EnemyTable.Clear();
        IntList.Clear();
        foreach (Units UNIT in Commanding.enemy.ContainedUnits)
        {
            EnemyTable[UNIT] = Mathf.Sqrt(Mathf.Pow(UNIT.X - X, 2) + Mathf.Pow(UNIT.Y - Y, 2));    
        }
        
        foreach (var kvp in EnemyTable) { 
            IntList.Add(kvp.Value);
        }
        IntList.Sort();
    
    }

    public void Attack(Units u) {
        if (Commanding != null)
        {
            AttackPower = 0;
            Army enemy = Commanding.enemy;

            if (IntList.Count > Commanding.ContainedUnits.Count)
            {
                foreach (Units UNIT in enemy.ContainedUnits)
                {

                }
            }
            if (IntList.Count <= Commanding.ContainedUnits.Count)
            {
                int Progress = 0;
                foreach (Units UNIT in enemy.ContainedUnits)
                {
                       
                }
            }
        }
        else {
            //Implement same logic as Infantry but slightly better
            AttackPower = 60;
        }
    }
    public void Update() {
        Alive = Health > 0;
        
       
    }

    
}

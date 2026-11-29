using UnityEngine;
using Cty.World;
using System.Collections.Generic;
public class ArmyHandler : MonoBehaviour
{
    public static Dictionary<string, Army> ArmyPairs = new Dictionary<string, Army>();
    public static Dictionary<string, Units> UnitPairs = new Dictionary<string, Units>();
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {

    }

    // Update is called once per frame
    void Update()
    {
        foreach (var kvp in ArmyPairs)
        {
            kvp.Value.Update();
        }
    }
    public void CreateArmy(string name, bool side) //True, Song, False, Jin
    {
        Army a = new Army(name, side);
        ArmyPairs.Add(name, a);
    }
    public bool UnitTransfer(Units u, string name)
    {
        foreach (var kvp in ArmyPairs)
        {
            if (kvp.Key == name)
            {
                return kvp.Value.AddUnit(u);
            }
        }
        return false;
    }
    public static void AttackTick()
    {
        foreach (var kvp in ArmyPairs)
        {
            kvp.Value.Attack();
        }
        foreach (var kvp in UnitPairs)
        {
            kvp.Value.Attack();
        }
    }
}
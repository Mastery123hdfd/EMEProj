using UnityEngine;
using Cty.World;
using System.Collections.Generic;
public class ArmyHandler : MonoBehaviour
{
    public static Dictionary<string, Army> ArmyPairs = new Dictionary<string, Army>();
    public static Dictionary<string, Units> UnitPairs = new Dictionary<string, Units>();

    [Header("Attack timing")]
    [Tooltip("Seconds between attack ticks at 1.0x game speed. Each attack tick makes every army attack once. Raise it to slow fighting down, lower it to speed it up.")]
    public float attackInterval = 1f;
    [Tooltip("If the game stalls, at most this many attack ticks run in one frame; any backlog is dropped.")]
    public int maxTicksPerFrame = 5;

    float attackTimer;

    // Copies of the army list, so an army can be added or removed while we loop over them.
    static readonly List<Army> updateList = new List<Army>();
    static readonly List<Army> attackList = new List<Army>();

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {

    }

    // Update is called once per frame
    void Update()
    {
        // Armies still update every frame (movement, food).
        updateList.Clear();
        updateList.AddRange(ArmyPairs.Values);
        foreach (Army army in updateList)
        {
            army.Update();
        }

        // Attacks run on a timer instead of every frame. The timer runs at game speed,
        // so the SpeedModifier button also speeds up or slows down the fighting.
        attackTimer += Time.deltaTime * WorldHandler.SpeedModifier;
        float interval = Mathf.Max(attackInterval, 0.01f);
        int maxTicks = Mathf.Max(maxTicksPerFrame, 1);

        int ticks = 0;
        while (attackTimer >= interval)
        {
            if (ticks >= maxTicks)
            {
                attackTimer = 0f;   // drop the backlog instead of fighting in slow motion to catch up
                break;
            }
            attackTimer -= interval;
            AttackTick();
            ticks++;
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

    /// <summary>Makes every army attack once. Called by Update on a timer; you can also call it yourself.</summary>
    public static void AttackTick()
    {
        attackList.Clear();
        attackList.AddRange(ArmyPairs.Values);
        foreach (Army army in attackList)
        {
            army.Attack();
        }
    }
}

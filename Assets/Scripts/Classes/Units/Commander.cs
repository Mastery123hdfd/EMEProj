using Cty.World;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using UnityEngine;

/// <summary>
/// The first Commander added to an Army becomes its General (see Army.AddUnit). Each tick the General:
///   1. refreshes every unit,
///   2. lists the living enemy units, nearest first,
///   3. turns the army to face the nearest enemy,
///   4. sorts every unit into a wing (Scouts, Vanguard, Left Wing, Center, Right Wing, Rear Guard),
///   5. lays each wing out, one row per role, front to back,
///   6. gives every unit a target and tells it to Attack.
/// Which wing holds which roles, how roles are split between wings, and where each wing stands all
/// come from WingPlan (Wings.cs). Nothing here is specific to any unit type. Extra Commanders only add capacity.
/// </summary>
public class Commander : Units, IWingUnit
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

    public UnitRole Role => UnitRole.Commander;
    public float Facing { get; set; }

    // How much a target already chosen by other units counts against it, in world units of distance.
    // Higher spreads fire across more enemies; 0 sends everyone at the nearest one.
    const float SpreadPenalty = 3f;

    private Army Commanding = null;

    // Living enemy units and their distance from the army, nearest first.
    readonly Dictionary<Units, float> EnemyTable = new Dictionary<Units, float>(UnitRegistry.Comparer);
    readonly List<Units> enemiesByDistance = new List<Units>();

    // Which wing each of our units is in (dead units keep their entry), and the living members of each wing.
    readonly Dictionary<Units, Wing> wingOf = new Dictionary<Units, Wing>(UnitRegistry.Comparer);
    readonly Dictionary<Wing, List<Units>> members = new Dictionary<Wing, List<Units>>();

    // Scratch data reused every tick.
    readonly Dictionary<UnitRole, int[]> roleCounts = new Dictionary<UnitRole, int[]>();
    readonly Dictionary<Units, int> hits = new Dictionary<Units, int>(UnitRegistry.Comparer);
    readonly List<Units> rowBuffer = new List<Units>();

    public Commander()
    {
        foreach (Wing wing in WingPlan.Wings) members[wing] = new List<Units>();
    }

    /// <summary>Called by Army.AddUnit when this Commander becomes the Army's General.</summary>
    public void SetArmy(Army army)
    {
        Commanding = army;
    }

    /// <summary>Which wing a unit of this army stands in.</summary>
    public Wing WingOf(Units u)
    {
        Wing wing;
        return wingOf.TryGetValue(u, out wing) ? wing : Wing.RearGuard;
    }

    /// <summary>The living units in a wing as of the last tick.</summary>
    public IReadOnlyList<Units> Members(Wing wing)
    {
        return members[wing];
    }

    /// <summary>Called by Army.Update every update, on the General only. (centerX, centerY) is the army's position.</summary>
    public void Tick(float centerX, float centerY)
    {
        if (Commanding == null || !Alive) return;

        Vector2 center = new Vector2(centerX, centerY);

        foreach (Units u in Commanding.ContainedUnits)
        {
            u.Update();   // refreshes Alive, cooldowns, etc.
            if (u.Alive) UnitRegistry.Register(u); else UnitRegistry.Unregister(u);
        }

        PopulateTable(Commanding.enemy, center);

        // Face the nearest enemy so straight-shooting units (Fire) point the right way.
        float facing = Commanding.Angle;
        if (enemiesByDistance.Count > 0)
        {
            Units nearest = enemiesByDistance[0];
            facing = Mathf.Atan2(nearest.Y - centerY, nearest.X - centerX);
        }
        Facing = facing;

        AssignWings();
        Arrange(center, facing);
        AssignTargets();
    }

    /// <summary>Lists the enemy army's living units, nearest to 'from' first.</summary>
    public void PopulateTable(Army E, Vector2 from)
    {
        EnemyTable.Clear();
        enemiesByDistance.Clear();
        if (E == null) return;

        foreach (Units UNIT in E.ContainedUnits)
        {
            if (!UNIT.Alive)
            {
                UnitRegistry.Unregister(UNIT);
                continue;
            }
            UnitRegistry.Register(UNIT);   // so projectiles can hit it
            EnemyTable[UNIT] = Vector2.Distance(from, new Vector2(UNIT.X, UNIT.Y));
            enemiesByDistance.Add(UNIT);
        }
        enemiesByDistance.Sort((a, b) => EnemyTable[a].CompareTo(EnemyTable[b]));
    }

    // Sorts the army's units into wings. Dead units keep their place in the count, so when one dies the
    // survivors stay in the wings they were in instead of shuffling between wings.
    void AssignWings()
    {
        foreach (int[] counts in roleCounts.Values) System.Array.Clear(counts, 0, counts.Length);
        foreach (List<Units> list in members.Values) list.Clear();
        wingOf.Clear();

        foreach (Units u in Commanding.ContainedUnits)
        {
            UnitRole role = UnitRoles.Of(u);

            int[] counts;
            if (!roleCounts.TryGetValue(role, out counts))
            {
                counts = new int[WingPlan.WingCount];
                roleCounts.Add(role, counts);
            }

            Wing wing = WingPlan.Pick(role, counts);
            counts[(int)wing]++;
            wingOf[u] = wing;
        }

        foreach (Units u in Commanding.ContainedUnits)
        {
            if (u.Alive) members[wingOf[u]].Add(u);
        }
    }

    // Wing by wing, then row by row inside each wing (the front row is the first role the wing lists),
    // centered on the wing's spot and turned to face the enemy.
    void Arrange(Vector2 center, float facing)
    {
        Vector2 forward = new Vector2(Mathf.Cos(facing), Mathf.Sin(facing));
        Vector2 right = new Vector2(forward.y, -forward.x);

        foreach (Wing wing in WingPlan.Wings)
        {
            List<Units> list = members[wing];
            if (list.Count == 0) continue;

            Vector2 anchor = WingPlan.Anchor(wing);
            int row = 0;

            foreach (WingPlan.Slot slot in WingPlan.Composition(wing))
            {
                rowBuffer.Clear();
                foreach (Units u in list)
                {
                    if (UnitRoles.Of(u) == slot.Role) rowBuffer.Add(u);
                }
                if (PlaceRow(center, forward, right, anchor, row, facing)) row++;
            }

            // Safety net: units whose role this wing doesn't list (a role missing from the table) stand in a last row.
            rowBuffer.Clear();
            foreach (Units u in list)
            {
                if (!WingPlan.Includes(wing, UnitRoles.Of(u))) rowBuffer.Add(u);
            }
            PlaceRow(center, forward, right, anchor, row, facing);
        }
    }

    // Puts the units in rowBuffer side by side in one row. Returns false if the row was empty.
    bool PlaceRow(Vector2 center, Vector2 forward, Vector2 right, Vector2 anchor, int row, float facing)
    {
        int count = rowBuffer.Count;
        if (count == 0) return false;

        float along = anchor.x - row * WingPlan.RowSpacing;   // later rows stand further back

        for (int i = 0; i < count; i++)
        {
            float sideways = anchor.y + (i - (count - 1) / 2f) * WingPlan.UnitSpacing;
            Vector2 pos = center + forward * along + right * sideways;

            Units u = rowBuffer[i];
            u.X = pos.x;
            u.Y = pos.y;

            IWingUnit wingUnit = u as IWingUnit;
            if (wingUnit != null) wingUnit.Facing = facing;
        }
        return true;
    }

    // Every unit picks the nearest enemy it can hit, with a small penalty for enemies other units already picked.
    void AssignTargets()
    {
        if (enemiesByDistance.Count == 0) return;
        hits.Clear();

        foreach (Wing wing in WingPlan.Wings)
        {
            if (wing == Wing.Command) continue;   // Commanders direct the army; they don't fight

            foreach (Units u in members[wing])
            {
                Units target = PickTarget(u);
                if (target == null) continue;

                int count;
                hits.TryGetValue(target, out count);
                hits[target] = count + 1;

                u.Attack(target);
            }
        }
    }

    Units PickTarget(Units u)
    {
        ITargetFilter filter = u as ITargetFilter;
        Vector2 from = new Vector2(u.X, u.Y);

        Units best = null;
        float bestScore = float.MaxValue;

        foreach (Units enemy in enemiesByDistance)
        {
            if (filter != null && !filter.CanTarget(enemy)) continue;

            int count;
            hits.TryGetValue(enemy, out count);
            float score = Vector2.Distance(from, new Vector2(enemy.X, enemy.Y)) + SpreadPenalty * count;

            if (score < bestScore)
            {
                bestScore = score;
                best = enemy;
            }
        }
        return best;
    }

    public void Attack(Units u)
    {
        if (Commanding != null)
        {
            // The General directs the army instead of fighting; Tick() hands out the targets.
            AttackPower = 0;
        }
        else
        {
            //Implement same logic as Infantry but slightly better
            AttackPower = 60;
        }
    }

    public void Update()
    {
        Alive = Health > 0;
    }
}

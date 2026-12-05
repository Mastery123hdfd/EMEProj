using Cty.World;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The first Commander added to an Army becomes its General (see Army.AddUnit). Each tick the General:
///   1. refreshes every unit,
///   2. lists the living enemy units, nearest first,
///   3. turns the army to face the nearest enemy,
///   4. sorts every unit into a wing (Scouts, Vanguard, Left Wing, Center, Right Wing, Rear Guard),
///   5. lays each wing out, one row per role, front to back,
///   6. deals the ENEMY ARMY OUT across the target lists of the fighting units (everything except Commanders,
///      Scouts and Engineers, which get no targets), so every living enemy is in at least one list,
///   7. tells every unit that has targets to Attack.
/// Which wing holds which roles, how roles are split between wings, and where each wing stands all
/// come from WingPlan (Wings.cs). Nothing here is specific to any unit type. Extra Commanders only add capacity.
/// </summary>
public class Commander : MonoBehaviour, Units, IWingUnit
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
    private Vector2 lastModelPosition;
    private bool modelPositionInitialized;
    public void SetCoordinates(float x, float y)
    {
        X = x;
        Y = y;
    }
    public GameObject GO { get; set; }
    public string type => "Commander";

    public List<Units> Targets { get; set; }

    public UnitRole Role => UnitRole.Commander;
    public float Facing { get; set; }

    private Army Commanding = null;

    // Living enemy units and their distance from the army, nearest first.
    readonly Dictionary<Units, float> EnemyTable = new Dictionary<Units, float>(UnitRegistry.Comparer);
    readonly List<Units> enemiesByDistance = new List<Units>();

    // Which wing each of our units is in (dead units keep their entry), and the living members of each wing.
    readonly Dictionary<Units, Wing> wingOf = new Dictionary<Units, Wing>(UnitRegistry.Comparer);
    readonly Dictionary<Wing, List<Units>> members = new Dictionary<Wing, List<Units>>();

    // Scratch data reused every tick.
    readonly Dictionary<UnitRole, int[]> roleCounts = new Dictionary<UnitRole, int[]>();
    readonly List<Units> rowBuffer = new List<Units>();

    // Used by AssignTargets.
    readonly List<Units> fighters = new List<Units>();
    readonly List<Units> enemyLine = new List<Units>();
    readonly List<Units> extras = new List<Units>();
    readonly Dictionary<Units, float> sideways = new Dictionary<Units, float>(UnitRegistry.Comparer);
    // Target lists for units whose class doesn't implement ITargetList yet.
    readonly Dictionary<Units, List<Units>> spareLists = new Dictionary<Units, List<Units>>(UnitRegistry.Comparer);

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

    /// <summary>Called by Army.Attack every attack tick, on the General only. (centerX, centerY) is the army's position.</summary>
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
        AssignTargets(center, facing);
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
            float lateral = anchor.y + (i - (count - 1) / 2f) * WingPlan.UnitSpacing;
            Vector2 pos = center + forward * along + right * lateral;

            Units u = rowBuffer[i];
            u.X = pos.x;
            u.Y = pos.y;

            IWingUnit wingUnit = u as IWingUnit;
            if (wingUnit != null) wingUnit.Facing = facing;
        }
        return true;
    }

    // Deals the whole enemy army out across our fighting units, so no enemy is ignored.
    //
    // Both armies are lined up side to side (along the axis across the battlefield), and each of our units is
    // given the next slice of the enemy line, so units fight the enemies directly across from them:
    //   - more enemies than units: every unit gets a slice of about (enemies / units) enemies, and the slices
    //     together are the entire enemy army;
    //   - fewer enemies than units: every unit gets one enemy and the units share the enemies out evenly.
    // Each list is then ordered nearest first. Ranged units (ITargetFilter) also get the other enemies they can
    // hit right now at the end of their list, so a unit whose own slice is out of reach still has something to shoot.
    // The lists are rebuilt from scratch every tick.
    void AssignTargets(Vector2 center, float facing)
    {
        // Every unit starts the tick with an empty list.
        foreach (Units u in Commanding.ContainedUnits)
        {
            ITargetList targetList = u as ITargetList;
            if (targetList != null) targetList.Targets.Clear();
        }
        foreach (List<Units> spare in spareLists.Values) spare.Clear();

        // Only fighting units get targets. Commanders, Scouts and Engineers (see UnitRoles.TakesTargets in Wings.cs)
        // get none, so the whole enemy army is dealt out between the other units.
        fighters.Clear();
        foreach (Wing wing in WingPlan.Wings)
        {
            foreach (Units u in members[wing])
            {
                if (UnitRoles.TakesTargets(u)) fighters.Add(u);
            }
        }
        if (fighters.Count == 0 || enemiesByDistance.Count == 0) return;

        // Line both armies up along the sideways axis (to the right of the way the army faces).
        Vector2 right = new Vector2(Mathf.Sin(facing), -Mathf.Cos(facing));
        sideways.Clear();
        foreach (Units u in fighters)
            sideways[u] = Vector2.Dot(new Vector2(u.X - center.x, u.Y - center.y), right);

        enemyLine.Clear();
        enemyLine.AddRange(enemiesByDistance);
        foreach (Units e in enemyLine)
            sideways[e] = Vector2.Dot(new Vector2(e.X - center.x, e.Y - center.y), right);

        fighters.Sort(BySideways);
        enemyLine.Sort(BySideways);

        int unitCount = fighters.Count;
        int enemyCount = enemyLine.Count;

        for (int i = 0; i < unitCount; i++)
        {
            Units unit = fighters[i];
            List<Units> list = ListFor(unit);

            // This unit's slice of the enemy line: from 'from' up to, but not including, 'to'. Slices are back to back, so together they cover
            // every enemy. With more units than enemies a slice would be empty, so it is widened to one enemy.
            int from = (int)((long)i * enemyCount / unitCount);
            int to = (int)((long)(i + 1) * enemyCount / unitCount);
            if (to <= from) to = from + 1;

            for (int k = from; k < to; k++) list.Add(enemyLine[k]);
            SortNearestFirst(unit, list);

            // Ranged units: after their own slice, add the other enemies they can hit right now.
            ITargetFilter filter = unit as ITargetFilter;
            if (filter != null)
            {
                extras.Clear();
                for (int k = 0; k < enemyCount; k++)
                {
                    if (k >= from && k < to) continue;
                    if (filter.CanTarget(enemyLine[k])) extras.Add(enemyLine[k]);
                }
                SortNearestFirst(unit, extras);
                list.AddRange(extras);
            }
        }

        // Every unit with targets attacks. The nearest target is passed in; units with a target list work through
        // the whole list themselves.
        foreach (Units unit in fighters)
        {
            List<Units> list = ListFor(unit);
            if (list.Count > 0) unit.Attack(list[0]);
        }
    }

    int BySideways(Units a, Units b)
    {
        return sideways[a].CompareTo(sideways[b]);
    }

    // The unit's own target list if its class has one, otherwise a spare list kept here.
    List<Units> ListFor(Units u)
    {
        ITargetList targetList = u as ITargetList;
        if (targetList != null) return targetList.Targets;

        List<Units> spare;
        if (!spareLists.TryGetValue(u, out spare))
        {
            spare = new List<Units>();
            spareLists.Add(u, spare);
        }
        return spare;
    }

    static void SortNearestFirst(Units from, List<Units> list)
    {
        list.Sort((a, b) => SqDistance(from, a).CompareTo(SqDistance(from, b)));
    }

    static float SqDistance(Units a, Units b)
    {
        float dx = a.X - b.X;
        float dy = a.Y - b.Y;
        return dx * dx + dy * dy;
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
        UnitBody.SyncModelPosition(transform, X, Y, ref lastModelPosition, ref modelPositionInitialized);
    }
}

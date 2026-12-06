using UnityEngine;
using Cty.World;
using System;
using System.Collections.Generic;

public class ArmyHandler : MonoBehaviour
{
    public static Dictionary<string, Army> ArmyPairs = new Dictionary<string, Army>();
    /// <summary>Units that belong to no army yet: freshly spawned units on their way to join one.</summary>
    public static Dictionary<string, Units> UnitPairs = new Dictionary<string, Units>();

    /// <summary>Raised whenever an army is created or merged away.</summary>
    public static event Action ArmiesChanged;

    [Header("Attack timing")]
    [Tooltip("Seconds between attack ticks at 1.0x game speed. Each attack tick makes every army attack once. Raise it to slow fighting down, lower it to speed it up.")]
    public float attackInterval = 1f;
    [Tooltip("If the game stalls, at most this many attack ticks run in one frame; any backlog is dropped.")]
    public int maxTicksPerFrame = 5;

    float attackTimer;

    // Copies of the lists, so an army can be added or removed while we loop over them.
    static readonly List<Army> updateList = new List<Army>();
    static readonly List<Army> attackList = new List<Army>();
    static readonly List<Reinforcement> reinforcements = new List<Reinforcement>();
    static int unitCounter;

    /// <summary>Groups of new units that are still travelling to their army.</summary>
    public static IReadOnlyList<Reinforcement> InTransit { get { return reinforcements; } }

    // Static data survives entering play mode when domain reload is switched off, so start every play clean.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        ArmyPairs.Clear();
        UnitPairs.Clear();
        reinforcements.Clear();
        unitCounter = 0;
        ArmiesChanged = null;
    }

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

        // Armies sent to other armies: merge them when they touch.
        SendToArmy.UpdateAll();

        // New units travelling to their army.
        float dt = Time.deltaTime * WorldHandler.SpeedModifier;
        for (int i = reinforcements.Count - 1; i >= 0; i--)
        {
            reinforcements[i].Update(dt);
            if (reinforcements[i].Finished) reinforcements.RemoveAt(i);
        }

        // Attacks run on a timer instead of every frame. The timer runs at game speed,
        // so the SpeedModifier button also speeds up or slows down the fighting.
        attackTimer += dt;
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

    // ------------------------------------------------------------------
    // Armies
    // ------------------------------------------------------------------

    public void CreateArmy(string name, bool side) //True, Song, False, Jin
    {
        Create(name, side, null);
    }

    /// <summary>
    /// Creates an army, standing in the county 'at' if one is given. Returns it, or null if the name is empty or
    /// already used.
    /// </summary>
    public static Army Create(string name, bool side, County at)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            Debug.LogWarning("ArmyHandler: an army needs a name.");
            return null;
        }
        name = name.Trim();
        if (ArmyPairs.ContainsKey(name))
        {
            Debug.LogWarning($"ArmyHandler: an army named '{name}' already exists.");
            return null;
        }

        Army army = new Army(name, side);
        if (at != null) army.PlaceAt(at);
        ArmyPairs.Add(name, army);
        if (ArmiesChanged != null) ArmiesChanged();
        return army;
    }

    public static void NotifyArmiesChanged()
    {
        if (ArmiesChanged != null) ArmiesChanged();
    }

    /// <summary>
    /// Puts the county's own army (County.central) on the map so it can be sent places: it is placed in the county and
    /// added to ArmyPairs, so it is updated every frame and units can be spawned into it. The Military menu omits these
    /// county armies from its army roster.
    /// It is registered under the county's name, or "name Garrison", "name Garrison 2", ... if that name is taken
    /// (county names are not unique). Does nothing if it is already registered. Returns it.
    /// </summary>
    public static Army EnsureCentral(County county, bool notifyChanges = true)
    {
        if (county == null) return null;

        Army central = county.central;
        central.IsCountyArmy = true;
        if (!string.IsNullOrEmpty(central.Name) &&
            ArmyPairs.TryGetValue(central.Name, out Army registered) &&
            ReferenceEquals(registered, central))
            return central;

        string baseName = string.IsNullOrWhiteSpace(central.Name) ? "Garrison" : central.Name.Trim();
        string name = baseName;
        for (int n = 1; ArmyPairs.ContainsKey(name); n++)
        {
            name = n == 1 ? baseName + " Garrison" : baseName + " Garrison " + n;
        }

        central.Name = name;
        central.PlaceAt(county);
        ArmyPairs.Add(name, central);
        if (notifyChanges) NotifyArmiesChanged();
        return central;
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

    /// <summary>
    /// Merges the army 'from' into the army 'into'. Its living units move across, its food is added to the survivor's,
    /// and it leaves the map and ArmyPairs. Units that were travelling to it now travel to 'into', and any army that
    /// had it as its enemy now has 'into'. The dead aren't moved; they go with the army that is removed.
    /// Commanders go first, because they add capacity. If some units still don't fit the survivor's capacity they
    /// stay in 'from', which then stays on the map, and this returns false (the units that did fit have moved).
    /// </summary>
    public static bool Merge(Army into, Army from)
    {
        if (into == null || from == null || ReferenceEquals(into, from)) return false;

        string fromKey = KeyOf(from);
        if (fromKey == null || KeyOf(into) == null || into.Side != from.Side || from.AliveCount == 0) return false;

        float food = from.FoodStock;   // read it before the units leave: FoodStorage shrinks with them
        int foodCapacity = from.FoodCapacity;

        if (into.GetCount() == 0)
            into.SetPosition(from.Position);

        List<Units> movers = new List<Units>();
        foreach (Units u in from.ContainedUnits)
        {
            if (u.Alive && u is Commander) movers.Add(u);
        }
        foreach (Units u in from.ContainedUnits)
        {
            if (u.Alive && !(u is Commander)) movers.Add(u);
        }

        int stayed = 0;
        int movedFoodSupply = 0;
        List<Units> moved = new List<Units>();
        foreach (Units u in movers)
        {
            if (into.AddUnit(u))
            {
                moved.Add(u);
                movedFoodSupply += u.FoodSupply;
            }
            else
            {
                stayed++;
            }
        }

        float foodToMove = foodCapacity > 0
            ? food * movedFoodSupply / foodCapacity
            : 0f;
        float room = Mathf.Max(into.FoodCapacity - into.FoodStock, 0f);
        float transferredFood = from.TakeFood(Mathf.Min(foodToMove, room));
        foreach (Units u in moved) from.RemoveUnit(u);
        into.AddFood(transferredFood);

        if (stayed > 0)
        {
            Debug.LogWarning($"Merging '{from.Name}' into '{into.Name}': {stayed} units don't fit its capacity and stay in '{from.Name}'. " +
                             "Commanders add capacity.");
            if (moved.Count > 0 && ArmiesChanged != null) ArmiesChanged();
            return false;
        }

        foreach (Reinforcement group in reinforcements)
        {
            if (ReferenceEquals(group.Army, from)) group.Redirect(into);
        }
        foreach (Army other in ArmyPairs.Values)
        {
            if (ReferenceEquals(other.enemy, from)) other.enemy = into;
        }

        from.Disband();
        ArmyPairs.Remove(fromKey);
        if (ArmiesChanged != null) ArmiesChanged();
        return true;
    }

    /// <summary>
    /// Moves a selected living subset into a new army at the source's current position. If the source is stationed,
    /// the new army is stationed in the same county; a split made while moving remains idle at that location.
    /// </summary>
    public static Army Split(Army source, string newName, IList<Units> units)
    {
        if (source == null || KeyOf(source) == null)
            return RefuseSplit("the source army must exist in ArmyHandler");
        if (string.IsNullOrWhiteSpace(newName))
            return RefuseSplit("the new army needs a name");

        newName = newName.Trim();
        if (ArmyPairs.ContainsKey(newName))
            return RefuseSplit($"an army named '{newName}' already exists");
        if (units == null || units.Count == 0)
            return RefuseSplit("select at least one unit to split");
        if (source.Held || SendToArmy.IsSender(source) || SendToArmy.IsTarget(source))
            return RefuseSplit($"'{source.Name}' is part of a Send To Army order");

        List<Units> selected = new List<Units>();
        foreach (Units unit in units)
        {
            if (unit == null || !unit.Alive || !ContainsUnit(source, unit))
                return RefuseSplit("every selected unit must be alive and belong to the source army");

            foreach (Units existing in selected)
            {
                if (ReferenceEquals(existing, unit))
                    return RefuseSplit("a unit was selected more than once");
            }
            selected.Add(unit);
        }

        if (selected.Count >= source.AliveCount)
            return RefuseSplit("the source army must keep at least one living unit");

        selected.Sort((a, b) =>
        {
            int bypassOrder = b.BypassCapacity.CompareTo(a.BypassCapacity);
            return bypassOrder != 0 ? bypassOrder : b.AddCapacity.CompareTo(a.AddCapacity);
        });

        int newCount = 0;
        int newCapacity = 0;
        int movedFoodSupply = 0;
        foreach (Units unit in selected)
        {
            if (!unit.BypassCapacity && newCount + 1 > newCapacity + unit.AddCapacity)
                return RefuseSplit("the selected units exceed their new army's capacity");

            newCount++;
            newCapacity += unit.AddCapacity;
            movedFoodSupply += unit.FoodSupply;
        }

        Army split = new Army(newName, source.Side);
        if (source.Stationed != null) split.PlaceAt(source.Stationed);
        else split.PlaceAt(source.Position);

        int sourceFoodCapacity = source.FoodCapacity;
        float foodToMove = sourceFoodCapacity > 0
            ? source.FoodStock * movedFoodSupply / sourceFoodCapacity
            : 0f;
        float transferredFood = source.TakeFood(foodToMove);

        List<Units> moved = new List<Units>();
        foreach (Units unit in selected)
        {
            if (!split.AddUnit(unit))
            {
                foreach (Units movedUnit in moved)
                {
                    split.RemoveUnit(movedUnit);
                    source.AddUnit(movedUnit);
                }
                source.AddFood(transferredFood);
                split.Disband();
                Debug.LogError($"ArmyHandler.Split: capacity validation failed while moving units from '{source.Name}'.");
                return null;
            }
            source.RemoveUnit(unit);
            moved.Add(unit);
        }

        split.AddFood(transferredFood);
        ArmyPairs.Add(newName, split);
        if (ArmiesChanged != null) ArmiesChanged();
        return split;
    }

    static bool ContainsUnit(Army army, Units unit)
    {
        foreach (Units candidate in army.ContainedUnits)
        {
            if (ReferenceEquals(candidate, unit)) return true;
        }
        return false;
    }

    static Army RefuseSplit(string reason)
    {
        Debug.LogWarning($"ArmyHandler.Split: {reason}.");
        return null;
    }

    static string KeyOf(Army army)
    {
        foreach (var kvp in ArmyPairs)
        {
            if (ReferenceEquals(kvp.Value, army)) return kvp.Key;
        }
        return null;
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

    // ------------------------------------------------------------------
    // Spawning units
    // ------------------------------------------------------------------

    /// <summary>How far from a county's center (in map pixels) SpawnUnit places a unit.</summary>
    public const float DefaultSpawnRadius = 5f;

    /// <summary>
    /// Creates one unit of this type at a random spot within 'radius' map pixels of the county's center (x, y), on the
    /// county's side. It belongs to no army: it is kept in UnitPairs under 'key' (e.g. "Infantry-12") until something
    /// adds it to an army (ArmyHandler.UnitTransfer, Army.AddUnit). Returns null if the type or county is missing.
    /// </summary>
    public static Units SpawnUnit(string unitType, County at, float radius, out string key)
    {
        key = null;
        if (at == null) return null;
        if (!UnitFactory.Has(unitType))
        {
            Debug.LogWarning($"ArmyHandler: there is no unit type '{unitType}'. Register it in UnitFactory.");
            return null;
        }

        Vector2 offset = UnityEngine.Random.insideUnitCircle * Mathf.Max(radius, 0f);
        return CreateUnit(unitType, at.side, at.x + offset.x, at.y + offset.y, out key);
    }

    /// <summary>
    /// Spawns 'count' units of a type in a county. They travel together to the army's next stop, or to the stop where
    /// they can meet the army if it has already left (see Reinforcement.Plan), and join it there.
    /// </summary>
    public static Reinforcement SpawnUnits(string unitType, Army army, County at, int count = 10)
    {
        if (army == null || at == null || count <= 0) return null;
        if (!UnitFactory.Has(unitType))
        {
            Debug.LogWarning($"ArmyHandler: there is no unit type '{unitType}'. Register it in UnitFactory.");
            return null;
        }

        Reinforcement group = new Reinforcement(unitType, army, new Vector2(at.x, at.y));
        for (int i = 0; i < count; i++)
        {
            Units unit = CreateUnit(unitType, army.Side, at.x, at.y, out string key);
            group.Add(key, unit);
        }

        reinforcements.Add(group);
        group.Begin();
        return group;
    }

    /// <summary>Adds initial population units directly to a county army, without creating a travelling group.</summary>
    public static int AddPopulationUnits(string unitType, Army army, County at, int count)
    {
        if (army == null || at == null || count <= 0) return 0;
        if (!UnitFactory.Has(unitType))
        {
            Debug.LogWarning($"ArmyHandler: there is no unit type '{unitType}'. Register it in UnitFactory.");
            return 0;
        }

        int added = 0;
        for (int i = 0; i < count; i++)
        {
            Units unit = CreateUnit(unitType, army.Side, at.x, at.y, out string key);
            bool originalBypassCapacity = unit.BypassCapacity;
            unit.BypassCapacity = true;
            bool joined = army.AddPopulationUnit(unit);
            unit.BypassCapacity = originalBypassCapacity;
            UnitPairs.Remove(key);

            if (joined)
                added++;
            else
                Debug.LogWarning($"ArmyHandler: couldn't add population {unitType} to '{army.Name}'.");
        }

        return added;
    }

    static Units CreateUnit(string unitType, bool side, float x, float y, out string key)
    {
        Units unit = UnitFactory.Create(unitType);
        unit.Side = side;
        unit.X = x;
        unit.Y = y;

        key = unitType + "-" + (++unitCounter);
        UnitPairs[key] = unit;
        return unit;
    }
}

/// <summary>
/// A group of newly spawned units of one type travelling to join an army.
///
/// Where it goes (Plan): the army's route is checked stop by stop, starting with the stop the army is at or heading
/// for. The group picks the FIRST stop it can reach no later than the army, using the group's speed (the units'
/// DefaultSpeed), the army's speed and the army's direction along its route. If the group is too slow to catch the
/// army before its route ends, it goes to the last stop and waits there. If the army has no route or has finished
/// it, the group walks to the army where it stands.
///
/// It plans again whenever the army's route changes or the army has already passed the chosen stop. On arriving,
/// it waits for the army if the army isn't there yet, then the units join (Army.AddUnit).
/// </summary>
public class Reinforcement
{
    /// <summary>The army counts as here if it is within this many pixels of the group.</summary>
    public const float JoinDistance = 1f;

    public readonly string UnitType;
    public Army Army { get; private set; }
    public readonly List<Units> Members = new List<Units>();
    readonly List<string> keys = new List<string>();

    public Vector2 Position { get; private set; }
    public bool Finished { get; private set; }

    /// <summary>Stop number the group is heading for on PlannedRoute, or -1 if it is heading for the army itself.</summary>
    public int PlannedStop { get { return plannedStop; } }
    public Route PlannedRoute { get { return plannedRoute; } }

    Route plannedRoute;
    int plannedStop = -1;
    Vector2 target;
    float speed;   // map pixels per second

    public Reinforcement(string unitType, Army army, Vector2 start)
    {
        UnitType = unitType;
        Army = army;
        Position = start;
        target = start;
    }

    public void Add(string key, Units unit)
    {
        keys.Add(key);
        Members.Add(unit);
    }

    /// <summary>Works out the group's speed and first destination, and joins at once if the army is already here.</summary>
    public void Begin()
    {
        // The group moves at its slowest member's speed.
        float slowest = float.MaxValue;
        foreach (Units u in Members) slowest = Mathf.Min(slowest, u.DefaultSpeed);
        if (slowest == float.MaxValue) slowest = 0f;
        speed = Mathf.Max(slowest * Army.PixelsPerSpeed, 0.01f);

        Plan();
        Update(0f);
    }

    /// <summary>Chooses where to go. See the class comment.</summary>
    public void Plan()
    {
        plannedRoute = null;
        plannedStop = -1;

        Army a = Army;
        if (!IsRunning(a))
        {
            target = a.Position;
            return;
        }

        Route route = a.Route;
        int best = -1;
        for (int j = a.NextStop; j < route.Count; j++)
        {
            float secondsForUs = Vector2.Distance(Position, route.StopPosition(j)) / speed;
            float secondsForArmy = a.SecondsToStop(j);
            if (secondsForUs <= secondsForArmy)
            {
                best = j;
                break;
            }
        }
        if (best < 0) best = route.Count - 1;   // can't catch it before the route ends: wait at the last stop

        plannedRoute = route;
        plannedStop = best;
        target = route.StopPosition(best);
    }

    /// <summary>Sends the group to another army instead. Used when its army merges into that one.</summary>
    public void Redirect(Army newArmy)
    {
        if (Finished || newArmy == null) return;
        Army = newArmy;
        Plan();
    }

    public void Update(float dt)
    {
        if (Finished) return;

        Army a = Army;
        if (a == null || !ArmyHandler.ArmyPairs.ContainsValue(a))
        {
            Finished = true;   // the army is gone; the units stay where they are in UnitPairs
            return;
        }

        if (NeedsReplan()) Plan();
        if (plannedStop < 0) target = a.Position;   // heading for the army itself: follow it

        Vector2 delta = target - Position;
        float step = speed * dt;
        if (delta.magnitude > step)
        {
            Position += delta.normalized * step;
            SyncMembers();
            return;
        }

        Position = target;
        SyncMembers();

        // At the destination. Join if the army is here, otherwise wait for it.
        if (Vector2.Distance(a.Position, Position) <= JoinDistance) Join();
    }

    static bool IsRunning(Army a)
    {
        return a.Route != null && a.State != Army.Phase.Idle;
    }

    bool NeedsReplan()
    {
        Army a = Army;
        bool running = IsRunning(a);
        if (plannedStop < 0) return running;     // we were heading for its position and it has set off
        if (!running) return true;               // it finished its route
        return a.Route != plannedRoute || a.NextStop > plannedStop;   // new route, or it already passed our stop
    }

    void SyncMembers()
    {
        foreach (Units u in Members)
        {
            u.X = Position.x;
            u.Y = Position.y;
        }
    }

    void Join()
    {
        int total = Members.Count;
        for (int i = Members.Count - 1; i >= 0; i--)
        {
            if (Army.AddUnit(Members[i]))
            {
                ArmyHandler.UnitPairs.Remove(keys[i]);
                Members.RemoveAt(i);
                keys.RemoveAt(i);
            }
        }

        if (Members.Count > 0)
        {
            Debug.LogWarning($"Army '{Army.Name}' is full: {Members.Count} of {total} {UnitType} could not join and stay outside. " +
                             "Commanders add capacity, so add a Commander first.");
        }
        Finished = true;
    }
}

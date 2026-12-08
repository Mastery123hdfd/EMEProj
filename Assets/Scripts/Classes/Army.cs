using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// A group of units. It stands in a county or travels along a Route, feeding from each county it stops in.
    /// Positions are in id map pixels, the same as County.x / County.y. Everything runs at game speed
    /// (WorldHandler.SpeedModifier).
    ///
    /// Route rules: SetRoute starts the route at once if the army is idle. If the army is already running a route,
    /// the new one is stored and takes over when the army next arrives at a stop (it finishes feeding there first,
    /// then heads for the new route's first county).
    /// </summary>
    public class Army
    {
        public enum Phase { Idle, Moving, Feeding }

        public struct UnitCount
        {
            public string Type;
            public int Alive;
            public int Dead;
        }

        // ---- Tuning (placeholders) -----------------------------------------------------------------------
        /// <summary>Map pixels travelled per second for each point of Speed.</summary>
        public static float PixelsPerSpeed = 20f;
        /// <summary>Army speed before the units' DeltaSpeed values are added.</summary>
        public static float BaseSpeed = 0.3f;
        public const float MinSpeed = 0.05f;
        // Unit detection values were authored at map-pixel scale; reduce their effective reach tenfold.
        const float DetectionRangeScale = 0.1f;
        /// <summary>Food is eaten once every this many game seconds.</summary>
        public const float FoodSecondsPerTick = 10f;
        /// <summary>Within this many pixels of a stop counts as arrived.</summary>
        public const float ArriveDistance = 0.5f;
        /// <summary>Minimum detection range (in map pixels) for active armies to engage an enemy army.</summary>
        public const float MinCombatEngageRange = 8f;
        /// <summary>Target center-to-center distance (in map pixels) when closing into melee combat.</summary>
        public const float CombatCloseDistance = 2f;
        /// <summary>Distance beyond which an army disengages from a distant enemy.</summary>
        public const float CombatDisengageRange = 25f;

        public List<Units> ContainedUnits = new List<Units>();
        private int Radius;                // 'radar range' this army uses to detect other armies
        private int Capacity;
        private int aliveCount;
        private int FoodConsumption;
        private int FoodStorage;
        private float Food;
        public string Name;
        public float Angle;                // direction of travel, radians
        public int Hostility;
        public float DetectionRadius;      // how far away other armies can detect this one
        private bool side;
        public Army enemy;

        private Commander General;
        private float foodTimer;

        public Army(string Name, bool side)
        {
            this.Name = Name;
            this.side = side;
        }

        // ---- State ---------------------------------------------------------------------------------------
        public bool Side { get { return side; } }
        public bool Alive { get; private set; }
        public bool IsCountyArmy { get; internal set; }
        public int RadarRadius { get { return Radius; } }
        public Vector2 Position { get; private set; }
        /// <summary>The county the army is standing in, or null while it is travelling.</summary>
        public County Stationed { get; private set; }

        public Route Route { get; private set; }
        /// <summary>A route waiting to take over when the army reaches its next stop.</summary>
        public Route PendingRoute { get; private set; }
        /// <summary>Index of the stop the army is at (Feeding) or heading to (Moving).</summary>
        public int NextStop { get; private set; }
        public Phase State { get; private set; } = Phase.Idle;

        /// <summary>
        /// True while another army has been sent to this one (see SendToArmy). A held army carries on to its next stop,
        /// waits there instead of moving on (it still feeds), and takes no new routes, until every hold is released.
        /// An army with no route just stays where it is and takes no routes.
        /// </summary>
        public bool Held { get { return holds > 0; } }
        int holds;

        /// <summary>How much food the army is carrying right now (FoodStorage is the most it can hold).</summary>
        public float FoodStock { get { return Food; } }
        public int FoodCapacity { get { return FoodStorage; } }

        /// <summary>The county the army is at or heading to on its route.</summary>
        public County NextStopCounty { get { return Route != null ? Route.GetCounty(NextStop) : null; } }

        /// <summary>Army speed: BaseSpeed plus every living unit's DeltaSpeed, never below MinSpeed.</summary>
        public float Speed
        {
            get
            {
                float s = BaseSpeed;
                foreach (Units u in ContainedUnits)
                {
                    if (u.Alive) s += u.DeltaSpeed;
                }
                return Mathf.Max(s, MinSpeed);
            }
        }

        public int GetCount() { return ContainedUnits.Count; }

        public int AliveCount { get { return aliveCount; } }

        // ---- Units ---------------------------------------------------------------------------------------
        public bool AddUnit(Units u)
        {
            return AddUnit(u, true);
        }

        internal void SetSideFromCounty(bool countySide)
        {
            side = countySide;
            enemy = null;
            foreach (Units unit in ContainedUnits)
                unit.Side = countySide;
        }

        internal bool AddPopulationUnit(Units u)
        {
            return AddUnit(u, false);
        }

        bool AddUnit(Units u, bool checkForDuplicate)
        {
            if (u == null || (checkForDuplicate && ContainsUnit(u))) return false;
            // Let the first unit seed an army; later additions must fit its capacity.
            if (GetCount() > 0 && GetCount() + 1 > Capacity + u.AddCapacity && !u.BypassCapacity) return false;

            ContainedUnits.Add(u);
            if (u.Alive) aliveCount++;
            Radius += u.AddRadius;
            Capacity += u.AddCapacity;
            FoodStorage += u.FoodSupply;
            FoodConsumption += u.FoodConsumption;
            DetectionRadius += u.AddDetection * DetectionRangeScale;
            u.Side = side;
            u.X = Position.x;
            u.Y = Position.y;

            // The first Commander becomes the General; any more only add capacity.
            Commander commander = u as Commander;
            if (commander != null && General == null)
            {
                General = commander;
                General.SetArmy(this);
            }
            return true;
        }

        bool ContainsUnit(Units u)
        {
            foreach (Units own in ContainedUnits)
            {
                if (ReferenceEquals(own, u)) return true;
            }
            return false;
        }

        /// <summary>Takes a unit out of the army and takes back what it added (radius, capacity, food, detection).</summary>
        public bool RemoveUnit(Units u)
        {
            int index = ContainedUnits.FindIndex(own => ReferenceEquals(own, u));
            if (index < 0) return false;

            ContainedUnits.RemoveAt(index);
            if (u.Alive) aliveCount--;
            Radius -= u.AddRadius;
            Capacity -= u.AddCapacity;
            FoodStorage -= u.FoodSupply;
            FoodConsumption -= u.FoodConsumption;
            DetectionRadius -= u.AddDetection * DetectionRangeScale;
            Food = Mathf.Min(Food, FoodStorage);

            if (ReferenceEquals(u, General))
            {
                General = null;
                PromoteGeneral();   // another living Commander takes over, if there is one
            }
            return true;
        }

        /// <summary>Takes the army off the map: it leaves its county, drops its routes and stops. Used when it merges into another.</summary>
        public void Disband()
        {
            Unstation();
            Route = null;
            PendingRoute = null;
            State = Phase.Idle;
            enemy = null;
            General = null;
            Alive = false;
            holds = 0;
        }

        /// <summary>Unit counts by type, alive and dead, in the order the types first joined.</summary>
        public List<UnitCount> Summary()
        {
            List<UnitCount> list = new List<UnitCount>();
            foreach (Units u in ContainedUnits)
            {
                string type = u.GetType().Name;
                int index = list.FindIndex(c => c.Type == type);
                UnitCount count = index >= 0 ? list[index] : new UnitCount { Type = type };
                if (u.Alive) count.Alive++; else count.Dead++;
                if (index >= 0) list[index] = count; else list.Add(count);
            }
            return list;
        }

        // ---- Place and route -----------------------------------------------------------------------------
        /// <summary>Puts the army in this county (used when it is created).</summary>
        public void PlaceAt(County county)
        {
            if (county == null) return;
            Unstation();
            Position = new Vector2(county.x, county.y);
            Stationed = county;
            if (!county.Armies.Contains(this)) county.Armies.Add(this);
            SyncUnitPositions();
        }

        /// <summary>Places a newly-created army at a map position without assigning it to a county.</summary>
        public void PlaceAt(Vector2 position)
        {
            Unstation();
            Route = null;
            PendingRoute = null;
            NextStop = 0;
            State = Phase.Idle;
            Position = position;
            SyncUnitPositions();
        }

        internal void SetPosition(Vector2 position)
        {
            if (Position == position) return;
            Unstation();
            Position = position;
            SyncUnitPositions();
        }

        void Unstation()
        {
            if (Stationed == null) return;
            Stationed.Armies.Remove(this);
            Stationed = null;
        }

        void SyncUnitPositions()
        {
            foreach (Units u in ContainedUnits)
            {
                u.X = Position.x;
                u.Y = Position.y;
            }
        }

        public void SetRoute(Route route)
        {
            if (route == null || route.Count == 0) return;

            if (Held)
            {
                Debug.LogWarning($"Army '{Name}' is waiting for another army to reach it, so it takes no new route yet.");
                return;
            }

            if (State == Phase.Idle)
            {
                StartRoute(route);
            }
            else
            {
                // Already running a route: the change takes effect at the next stop.
                PendingRoute = route;
            }
        }

        void StartRoute(Route route)
        {
            Route = route;
            PendingRoute = null;
            NextStop = 0;
            if (Stationed != null && route.GetCounty(0) == Stationed) NextStop = 1;   // already at its first stop

            if (NextStop >= route.Count)
            {
                State = Phase.Idle;
                return;
            }
            Unstation();
            State = Phase.Moving;
        }

        /// <summary>
        /// Starts this route right now, dropping the current route and any waiting one, wherever the army is
        /// (SetRoute would wait for the next stop). Used for temporary routes such as SendToArmy's.
        /// </summary>
        public void Redirect(Route route)
        {
            if (route == null || route.Count == 0) return;
            StartRoute(route);
        }

        /// <summary>Holds the army (see Held). Every Hold needs a matching Release.</summary>
        public void Hold()
        {
            holds++;
        }

        public void Release()
        {
            if (holds > 0) holds--;
        }

        /// <summary>Seconds until the army reaches stop j of its current route, or infinity if it never will.</summary>
        public float SecondsToStop(int j)
        {
            if (Route == null || State == Phase.Idle || j < NextStop || j >= Route.Count) return float.PositiveInfinity;

            float pixelsPerSecond = Speed * PixelsPerSpeed;
            if (pixelsPerSecond <= 0f) return float.PositiveInfinity;

            float distance;
            if (State == Phase.Feeding)
            {
                if (j == NextStop) return 0f;   // it is there now
                distance = Route.LengthBetween(NextStop, j);
            }
            else
            {
                distance = Vector2.Distance(Position, Route.StopPosition(NextStop)) + Route.LengthBetween(NextStop, j);
            }
            return distance / pixelsPerSecond;
        }

        // ---- Per-frame update ------------------------------------------------------------------------------
        public void Update()
        {
            float dt = Time.deltaTime * WorldHandler.SpeedModifier;

            UpdateAlive();
            if (ContainedUnits.Count == 0)
            {
                enemy = null;
                return;
            }

            TickFood(dt);

            bool engaged = HasValidEnemy();
            if (engaged)
            {
                UpdateCombatMovement(dt);
                if (State == Phase.Feeding && Stationed != null) Feed(dt);
                return;
            }

            switch (State)
            {
                case Phase.Moving:
                    if (Alive) UpdateMoving(dt);
                    break;
                case Phase.Feeding:
                    if (Feed(dt) && !Held) Depart();   // a held army waits at its stop
                    break;
                default:
                    if (Stationed != null) Feed(dt);   // an idle army still eats from the county it stands in
                    break;
            }
        }

        public bool HasValidEnemy()
        {
            if (enemy == null) return false;
            if (!enemy.Alive || enemy.AliveCount <= 0 || enemy.Side == side || !ArmyHandler.ArmyPairs.ContainsValue(enemy))
            {
                enemy = null;
                return false;
            }

            bool sameCounty = Stationed != null && Stationed == enemy.Stationed;
            float maxRange = Mathf.Max(CombatDisengageRange, DetectionRadius + enemy.DetectionRadius + 5f);
            if (!sameCounty && Vector2.Distance(Position, enemy.Position) > maxRange)
            {
                enemy = null;
                return false;
            }
            return true;
        }

        void UpdateCombatMovement(float dt)
        {
            if (!Alive || enemy == null) return;

            Vector2 delta = enemy.Position - Position;
            float dist = delta.magnitude;
            if (delta.sqrMagnitude > 0.0001f)
                Angle = Mathf.Atan2(delta.y, delta.x);

            bool canAdvance = State == Phase.Moving || (!IsCountyArmy && !Held);
            if (!canAdvance || dist <= CombatCloseDistance || dt <= 0f) return;

            float step = Mathf.Min(dist - CombatCloseDistance, Speed * PixelsPerSpeed * dt);
            if (step <= 0f) return;

            Unstation();
            Position += delta.normalized * step;
            SyncUnitPositions();
        }

        void UpdateAlive()
        {
            int living = 0;
            foreach (Units u in ContainedUnits)
            {
                u.Update();   // refreshes Alive from Health
                if (u.Alive) living++;
            }
            aliveCount = living;
            Alive = aliveCount > 0;

            if (General != null && !General.Alive) PromoteGeneral();
        }

        void PromoteGeneral()
        {
            General = null;
            foreach (Units u in ContainedUnits)
            {
                Commander c = u as Commander;
                if (c != null && c.Alive)
                {
                    General = c;
                    General.SetArmy(this);
                    return;
                }
            }
        }

        void UpdateMoving(float dt)
        {
            County target = NextStopCounty;
            if (target == null)
            {
                State = Phase.Idle;
                return;
            }

            Vector2 goal = new Vector2(target.x, target.y);
            Vector2 delta = goal - Position;
            float step = Speed * PixelsPerSpeed * dt;

            if (delta.sqrMagnitude > 0.0001f) Angle = Mathf.Atan2(delta.y, delta.x);

            if (delta.magnitude <= step + ArriveDistance)
            {
                // Arrived: stand in the county and start feeding.
                Position = goal;
                Stationed = target;
                if (!target.Armies.Contains(this)) target.Armies.Add(this);
                SyncUnitPositions();
                State = Phase.Feeding;
            }
            else
            {
                Position += delta.normalized * step;
                SyncUnitPositions();
            }
        }

        // Takes food from the county. Returns true when the army is full or the county has nothing left to give.
        bool Feed(float dt)
        {
            if (Food >= FoodStorage) return true;
            if (dt <= 0f) return false;

            County county = Stationed;
            if (county == null || county.Population <= 0 || county.Grain <= 0) return true;

            // Higher population -> faster feeding, with a curve.
            float want = Mathf.Min(Mathf.Sqrt(county.Population) * dt, FoodStorage - Food);
            float got = county.TakeGrain(want);
            Food += got;
            return got <= 0f || Food >= FoodStorage;
        }

        // Done feeding: take on a waiting route, then head for the next stop (or finish the route).
        void Depart()
        {
            if (PendingRoute != null)
            {
                Route = PendingRoute;
                PendingRoute = null;
                NextStop = 0;
                if (Route.GetCounty(0) == Stationed) NextStop = 1;
            }
            else
            {
                NextStop++;
            }

            if (Route == null || NextStop >= Route.Count)
            {
                State = Phase.Idle;   // route finished; the army stays in this county
                return;
            }

            Unstation();
            State = Phase.Moving;
        }

        // ---- Food, hunger and conversion -----------------------------------------------------------------
        void TickFood(float dt)
        {
            foodTimer += dt;
            while (foodTimer >= FoodSecondsPerTick)
            {
                foodTimer -= FoodSecondsPerTick;
                Food -= FoodConsumption;
                if (Food < 0f)
                {
                    Food = 0f;
                    Hostility++;   // starving
                }
            }
        }

        public bool AddFood(float amount)
        {
            Food = Mathf.Min(Food + Mathf.Max(amount, 0f), FoodStorage);
            return Food >= FoodStorage;
        }

        public float TakeFood(float amount)
        {
            float taken = Mathf.Min(Mathf.Max(amount, 0f), Food);
            Food -= taken;
            return taken;
        }

        public void Convert()
        {
            foreach (Units u in ContainedUnits) u.Convert();
            side = !side;
            enemy = null;
            Hostility = 0;
        }

        // ---- Fighting ------------------------------------------------------------------------------------
        static readonly List<Units> combatEnemies = new List<Units>();

        /// <summary>One attack tick (called by ArmyHandler on a timer). The General lines the army up and hands out targets.</summary>
        public void Attack()
        {
            UpdateAlive();
            if (!Alive || !HasValidEnemy()) return;

            if (General != null)
            {
                General.Tick(Position.x, Position.y);
                return;
            }

            AttackWithoutGeneral();
        }

        void AttackWithoutGeneral()
        {
            combatEnemies.Clear();
            foreach (Units u in ContainedUnits)
            {
                u.Update();
                if (u.Alive) UnitRegistry.Register(u);
                else UnitRegistry.Unregister(u);
            }

            foreach (Units e in enemy.ContainedUnits)
            {
                if (e != null && e.Alive && e.Health > 0f)
                {
                    UnitRegistry.Register(e);
                    combatEnemies.Add(e);
                }
                else if (e != null)
                {
                    UnitRegistry.Unregister(e);
                }
            }
            if (combatEnemies.Count == 0) return;

            bool hasDedicatedFighters = false;
            foreach (Units u in ContainedUnits)
            {
                if (u.Alive && UnitRoles.TakesTargets(u))
                {
                    hasDedicatedFighters = true;
                    break;
                }
            }

            foreach (Units u in ContainedUnits)
            {
                if (!u.Alive) continue;
                if (hasDedicatedFighters && !UnitRoles.TakesTargets(u)) continue;

                ITargetList targetList = u as ITargetList;
                if (targetList != null)
                {
                    targetList.Targets.Clear();
                    foreach (Units e in combatEnemies)
                    {
                        if (e.Alive && e.Health > 0f) targetList.Targets.Add(e);
                    }
                    targetList.Targets.Sort((a, b) =>
                    {
                        float da = (a.X - u.X) * (a.X - u.X) + (a.Y - u.Y) * (a.Y - u.Y);
                        float db = (b.X - u.X) * (b.X - u.X) + (b.Y - u.Y) * (b.Y - u.Y);
                        return da.CompareTo(db);
                    });
                }

                Units chosen = PickNearestEnemy(u);
                if (chosen == null) continue;

                IWingUnit wingUnit = u as IWingUnit;
                if (wingUnit != null)
                    wingUnit.Facing = Mathf.Atan2(chosen.Y - u.Y, chosen.X - u.X);

                u.Attack(chosen);
            }
        }

        Units PickNearestEnemy(Units attacker)
        {
            ITargetFilter filter = attacker as ITargetFilter;
            Units nearestReachable = null;
            float bestReachableSq = float.MaxValue;
            Units nearestAny = null;
            float bestAnySq = float.MaxValue;

            foreach (Units e in combatEnemies)
            {
                if (!e.Alive || e.Health <= 0f) continue;
                float dx = e.X - attacker.X;
                float dy = e.Y - attacker.Y;
                float sq = dx * dx + dy * dy;

                if (sq < bestAnySq)
                {
                    bestAnySq = sq;
                    nearestAny = e;
                }
                if (filter != null && filter.CanTarget(e) && sq < bestReachableSq)
                {
                    bestReachableSq = sq;
                    nearestReachable = e;
                }
            }

            return nearestReachable != null ? nearestReachable : nearestAny;
        }

        public bool Equals(Army a)
        {
            if (a == null) return false;
            if (ReferenceEquals(a, this)) return true;
            if (a.GetCount() != GetCount()) return false;
            for (int i = 0; i < ContainedUnits.Count; i++)
            {
                if (!ContainedUnits[i].Equals(a.ContainedUnits[i])) return false;
            }
            return true;
        }

        public override string ToString()
        {
            return Name;
        }
    }
}

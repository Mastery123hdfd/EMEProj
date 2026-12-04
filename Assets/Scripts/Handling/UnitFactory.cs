using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// Builds units by name. The unit buttons under armyActions use these names, so a button labeled "Infantry"
    /// spawns Infantry. To add a unit type: write the class, then add one Register line below
    /// (or call UnitFactory.Register from anywhere before the game starts).
    /// </summary>
    public static class UnitFactory
    {
        static readonly List<string> names = new List<string>();
        static readonly Dictionary<string, Func<Units>> makers =
            new Dictionary<string, Func<Units>>(StringComparer.OrdinalIgnoreCase);
        static GameObject modelHost;

        static UnitFactory()
        {
            Register("Commander", () => CreateModel<Commander>());
            Register("Infantry", () => CreateModel<Infantry>());
            Register("Engineer", () => CreateModel<Engineer>());
            Register("Patrol", () => CreateModel<Patrol>());
            Register("Cavalry", () => CreateModel<Cavalry>());
            Register("Fire", () => CreateModel<Fire>());
            Register("Crossbow", () => CreateModel<Crossbow>());
            Register("Trebuchet", () => CreateModel<Trebuchet>());
        }

        private static T CreateModel<T>() where T : MonoBehaviour, Units
        {
            if (modelHost == null)
            {
                modelHost = new GameObject("Unit Models");
                modelHost.hideFlags = HideFlags.HideInHierarchy;
                modelHost.SetActive(false);
            }

            return modelHost.AddComponent<T>();
        }

        /// <summary>Every registered unit name, in the order they were registered.</summary>
        public static IReadOnlyList<string> Names { get { return names; } }

        public static bool Has(string name)
        {
            return name != null && makers.ContainsKey(name);
        }

        public static void Register(string name, Func<Units> maker)
        {
            if (!makers.ContainsKey(name)) names.Add(name);
            makers[name] = maker;
        }

        /// <summary>A new unit of that type, or null if the name isn't registered.</summary>
        public static Units Create(string name)
        {
            Func<Units> maker;
            return (name != null && makers.TryGetValue(name, out maker)) ? maker() : null;
        }
    }
}

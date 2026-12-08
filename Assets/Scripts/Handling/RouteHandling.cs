using System;
using System.Collections.Generic;
using UnityEngine;
using Cty.World;

/// <summary>
/// Every route that has been created. The Route menu lists Routes; the route creation menu adds to it with Add.
/// </summary>
public static class RouteHandler
{
    /// <summary>Every route, in the order they were created. Treat it as read-only; use Add / Remove to change it.</summary>
    public static readonly List<Route> Routes = new List<Route>();

    /// <summary>Raised whenever a route is added or removed.</summary>
    public static event Action Changed;

    public static bool NameTaken(string name)
    {
        return Find(name) != null;
    }

    /// <summary>The route with this name (ignoring upper/lower case), or null.</summary>
    public static Route Find(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (Player.HasSideAssignment) return Find(name, Player.Side);

        string wanted = name.Trim();
        foreach (Route r in Routes)
        {
            if (string.Equals(r.Name, wanted, StringComparison.OrdinalIgnoreCase)) return r;
        }
        return null;
    }

    public static Route Find(string name, bool side)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string wanted = name.Trim();
        foreach (Route route in Routes)
        {
            if (route != null && route.Side == side &&
                string.Equals(route.Name, wanted, StringComparison.OrdinalIgnoreCase))
                return route;
        }
        return null;
    }

    /// <summary>
    /// Stores a new route under this name. Returns it, or null if the name is empty or already used, or there are
    /// no counties. The county list is copied, so the caller can reuse its list.
    /// </summary>
    public static Route Add(string name, IEnumerable<County> counties, bool? routeSide = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            Debug.LogWarning("RouteHandler: a route needs a name.");
            return null;
        }
        name = name.Trim();

        List<County> stops = counties != null ? new List<County>(counties) : new List<County>();
        if (stops.Count == 0)
        {
            Debug.LogWarning("RouteHandler: a route needs at least one county.");
            return null;
        }

        if (stops[0] == null)
        {
            Debug.LogWarning("RouteHandler: a route cannot contain an invalid county.");
            return null;
        }

        bool side = routeSide ?? (Player.HasSideAssignment ? Player.Side : stops[0].side);
        foreach (County county in stops)
        {
            if (county == null)
            {
                Debug.LogWarning("RouteHandler: a route cannot contain an invalid county.");
                return null;
            }
        }

        if (Find(name, side) != null)
        {
            Debug.LogWarning($"RouteHandler: a route named '{name}' already exists on this side.");
            return null;
        }

        Route route = new Route(name, stops, side);

        Routes.Add(route);
        if (Changed != null) Changed();
        return route;
    }

    public static bool Remove(Route route)
    {
        bool removed = Routes.Remove(route);
        if (removed && Changed != null) Changed();
        return removed;
    }

    // Static data survives entering play mode when domain reload is switched off, so start every play clean.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Routes.Clear();
        Changed = null;
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Cty.World
{
    /// <summary>
    /// An ordered list of counties an army travels through, one after another. The army stops at the last one.
    /// Stops are positioned at County.x / County.y (id map pixel coordinates).
    /// </summary>
    public class Route
    {
        public string Name { get; }
        public bool Side { get; }
        public List<County> Stops { get; } = new List<County>();

        public Route(string name)
        {
            Name = name;
            Side = Player.HasSideAssignment && Player.Side;
        }

        public Route(string name, IEnumerable<County> stops) : this(name)
        {
            if (stops != null) Stops.AddRange(stops);
            if (Stops.Count > 0 && Stops[0] != null) Side = Stops[0].side;
        }

        public Route(string name, IEnumerable<County> stops, bool side)
        {
            Name = name;
            Side = side;
            if (stops != null) Stops.AddRange(stops);
        }

        public int Count { get { return Stops.Count; } }

        /// <summary>The county at this stop number (0 = first), or null if there isn't one.</summary>
        public County GetCounty(int index)
        {
            return (index >= 0 && index < Stops.Count) ? Stops[index] : null;
        }

        public Vector2 StopPosition(int index)
        {
            County c = GetCounty(index);
            return c == null ? Vector2.zero : new Vector2(c.x, c.y);
        }

        /// <summary>Straight-line distance travelled going from stop 'from' to stop 'to' (from &lt;= to), in map pixels.</summary>
        public float LengthBetween(int from, int to)
        {
            float total = 0f;
            for (int i = from; i < to; i++)
            {
                total += Vector2.Distance(StopPosition(i), StopPosition(i + 1));
            }
            return total;
        }

        public override string ToString()
        {
            return Name;
        }
    }
}

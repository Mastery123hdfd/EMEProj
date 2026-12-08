using Unity.VisualScripting;
using UnityEngine;
using System.Collections.Generic;

namespace Cty.World
{
    public class Player
    {
        public static County selected;
        public static bool HasSideAssignment;
        public static bool Side;
        public static bool RouteSelection;
        public static List<County> RouteSel=new List<County>();

        public static bool CanControl(County county)
        {
            return county != null && HasSideAssignment && county.side == Side;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            selected = null;
            HasSideAssignment = false;
            Side = false;
            RouteSelection = false;
            RouteSel.Clear();
        }
    }
}

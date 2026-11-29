using System;
using System.Collections.Generic;
using UnityEngine;
namespace Cty.World
{
    public class Route
    {
        private List<County> counties = new List<County>();
        private string name;
        public Route(List<County> counties, string name)
        {
            this.counties = counties;
            this.name = name;
        }
        public County GetCounty(int stop) {
            return counties[stop];
        }
    }
}
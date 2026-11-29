using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;

namespace Cty.World
{
    public class County
    {
        [JsonIgnore] private byte r;
        [JsonIgnore] private byte g;
        [JsonIgnore] private byte b;
        // Settable, with a parameterless constructor below. With a get-only name and only the
        // 4-argument constructor, Json.NET matches constructor parameters to the JSON key names
        // ("County", not "name"), so name can silently stay null.
        [JsonProperty("County")]
        public string name { get; set; }
        [JsonProperty("Type")]
        private string type { get; set; }


        [JsonIgnore] public int id { get; set; }

        [JsonIgnore] public Prefecture ParentPrefecture { get; set; }
        [JsonIgnore] public Province ParentProvince { get; set; }
        //LOADING PURPOSES ONLY
        [JsonProperty("District")]
        public string ParentPrefectureName { get; set; }
        [JsonProperty("Province")]
        public string ParentProvinceName { get; set; }

        // ---- Filled in at load time by WorldHandler from the id map raster; never read from the JSON. ----

        // Footprint on the id map, in pixels.
        [JsonIgnore] public float Area { get; set; }
        // Starts equal to Area (1 pixel = 1 person), then changes as the game runs.
        [JsonIgnore] public int Population { get; set; }
        // WorldHandler sets this to 100. Grain stock shown to the player = Grain / 100 * Population.
        [JsonIgnore] public int Grain { get; set; }
        // Center of the county in id map pixel coordinates (origin bottom-left, like Unity textures).
        // Divide by the id map's width / height to get UV coordinates.
        [JsonIgnore] public float x { get; set; }
        [JsonIgnore] public float y { get; set; }

        // Armies currently stationed at this county (shown by CountyHandler).
        [JsonIgnore] public List<Army> Armies { get; } = new List<Army>();


        public County() { }

        public County(Prefecture ParentPrefecture, Province ParentProvince, string name, int id)
        {
            this.ParentPrefecture = ParentPrefecture;
            this.ParentProvince = ParentProvince;
            this.id = id;
            this.name = name;
            this.calcColors();
        }

        // Stores the county's footprint on the id map in one call:
        // Area = pixel count, Population = Area (1-to-1), x / y = center of those pixels.
        public void SetMapArea(long pixels, float centerX, float centerY)
        {
            Area = pixels;
            Population = (int)System.Math.Min(pixels, int.MaxValue);
            x = centerX;
            y = centerY;
        }

        // Id -> color bytes: R = low byte, G = middle byte, B = high byte.
        // WorldHandler logs which channel order your id map really uses. If it reports
        // "R=mid G=low B=high", swap r and g here.
        public void calcColors()
        {
            this.r = (byte)((id) & 0xFF);
            this.g = (byte)((id >> 8) & 0xFF);
            this.b = (byte)((id >> 16) & 0xFF);
        }

    }
    public class Prefecture
    {
        public List<County> counties { get; } = new List<County>();
        public string name { get; }
        public Province ParentProvince { get; }
        public Prefecture(string name, Province Parent)
        {
            this.name = name;
            this.ParentProvince = Parent;
        }
    }
    public class Province
    {
        public string name { get; }
        public List<Prefecture> prefectures { get; } = new List<Prefecture>();
        public Province(string name)
        {
            this.name = name;
        }
    }
}

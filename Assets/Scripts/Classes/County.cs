using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;

namespace Cty.World
{
    public class County
    {
        // Counties with y above this on the id map (origin bottom-left) are in the north, which is Jin (side = false).
        // Everything else is Song (side = true).
        public const float NorthBorderY = 10000f;
        private const float NorthBorderReferenceMapHeight = 19570f;

        public static event System.Action<County> OwnershipChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOwnershipChanged()
        {
            OwnershipChanged = null;
        }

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
        public float grainGain { get; set; }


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
        [JsonIgnore] public int Hostility { get; private set; }

        // Center of the county as a point, in id map pixels.
        [JsonIgnore] public Vector2 Position { get { return new Vector2(x, y); } }

        // Armies currently stationed at this county (shown by CountyHandler).
        [JsonIgnore] public List<Army> Armies { get; } = new List<Army>();

        // Which side holds the county: true = Song, false = Jin. Until it is set (for example when the county is
        // conquered), it follows the county's position: north of NorthBorderY is Jin. It is worked out on use, not at
        // construction, because x / y are only filled in after the county is loaded.
        [JsonIgnore]
        public bool side
        {
            get
            {
                if (sideSet) return sideValue;

                return SideAtY(y);
            }
            set
            {
                bool previousSide = side;
                sideValue = value;
                sideSet = true;
                if (previousSide != value)
                    OwnershipChanged?.Invoke(this);
            }
        }
        private bool sideValue;
        private bool sideSet;

        private static bool SideAtY(float countyY)
        {
            float mapHeight = WorldHandler.idMapHeight;
            float borderY = mapHeight > 0
                ? NorthBorderY * mapHeight / NorthBorderReferenceMapHeight
                : NorthBorderY;
            return countyY <= borderY;
        }

        // The county's own army. Created the first time it is used (so counties loaded from the JSON have one too, and
        // not every county builds an army at start-up), on the county's side. It is not placed in the county or added to
        // ArmyHandler.ArmyPairs; whoever uses it does that.
        [JsonIgnore]
        public Army central
        {
            get
            {
                if (centralArmy == null) centralArmy = new Army(name, side);
                return centralArmy;
            }
            set { centralArmy = value; }
        }
        private Army centralArmy;

        // Part of a Grain point already taken but not yet subtracted (Grain is a whole number).
        private float grainDebt;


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
            uint seed = (uint)id;
            seed ^= seed >> 16;
            seed *= 0x7feb352d;
            seed ^= seed >> 15;
            seed *= 0x846ca68b;
            seed ^= seed >> 16;
            float populationScale = 0.75f + (seed & 0x00ffffff) / 16777215f * 1.25f;
            Population = (int)(System.Math.Min(pixels, int.MaxValue) * populationScale);
            x = centerX;
            y = centerY;
            sideSet = false;
            sideValue = false;

            bool locationSide = SideAtY(centerY);
            List<Army> stationedArmies = new List<Army>(Armies);
            foreach (Army army in stationedArmies)
            {
                if (army == null || army.Stationed != this) continue;
                army.SetSideFromCounty(locationSide);
                army.PlaceAt(this);
            }

            if (centralArmy != null)
                centralArmy.SetSideFromCounty(locationSide);
        }

        public void IncreaseHostility()
        {
            Hostility = Mathf.Min(Hostility + 1, 75);
        }

        public void DecreaseHostility()
        {
            Hostility = Mathf.Max(Hostility - 1, 0);
        }

        public void ResetHostility()
        {
            Hostility = 0;
        }

        // Takes grain out of the county's stock, for an army to eat. The stock is Grain / 100 * Population;
        // returns how much was actually taken (less than asked if the stock runs out).
        public float TakeGrain(float units)
        {
            if (units <= 0f || Population <= 0 || Grain <= 0) return 0f;

            float stock = Grain / 100f * Population;
            float taken = Mathf.Min(units, stock);

            float points = taken * 100f / Population + grainDebt;
            int whole = (int)points;
            grainDebt = points - whole;
            Grain = Mathf.Max(0, Grain - whole);
            return taken;
        }

        public bool CanAffordUnitCost()
        {
            return Population >= 200 && Grain / 100f * Population >= 300f;
        }

        public bool TryPayUnitCost()
        {
            if (!CanAffordUnitCost()) return false;
            if (TakeGrain(300f) < 299.99f) return false;
            Population -= 200;
            return true;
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

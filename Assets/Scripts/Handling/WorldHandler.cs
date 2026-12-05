using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;
using Cty.World;
using Cty.Handler;

public class WorldHandler : MonoBehaviour
{
    static public Dictionary<string, Prefecture> prefectures = new Dictionary<string, Prefecture>();
    static public Dictionary<string, Province> provinces = new Dictionary<string, Province>();
    static public Dictionary<int, County> counties;
    static public bool logged = false;
    static public int idMapWidth;   // id map size in pixels, set when the map is loaded.
    static public int idMapHeight;  // County.x / County.y are in these pixel units.
    static Transform countyCitiesContainer;
    private readonly Dictionary<County, Renderer[]> countyCityRenderers = new Dictionary<County, Renderer[]>();
    private readonly Dictionary<County, float> cityHostilityTimers = new Dictionary<County, float>();
    private readonly Dictionary<County, int> cityUnitStates = new Dictionary<County, int>();
    private readonly Dictionary<County, RectInt> countyBounds = new Dictionary<County, RectInt>();

    [SerializeField] public int height = 5;
    static public float SpeedModifier {get; set;}

    const int StartingGrain = 100;
    const float UnstaffedHostilityInterval = 5f;
    const float GarrisonedHostilityInterval = 4f;
    const int HostilityChancePercent = 100;

    static readonly string[] CountyUnitSpawnOrder =
    {
        "Commander", "Engineer", "Patrol", "Cavalry",
        "Infantry", "Crossbow", "Fire", "Trebuchet"
    };

    static readonly Dictionary<string, float> CountyUnitPopulationRatios =
        new Dictionary<string, float>
        {
            { "Infantry", 0.005f },
            { "Crossbow", 0.002f },
            { "Fire", 0.003f },
            { "Cavalry", 0.00075f },
            { "Commander", 0.0002f },
            { "Engineer", 0.001f },
            { "Patrol", 0.003f },
            { "Trebuchet", 0.002f }
        };

    [Header("County id map (each county is a flat color that encodes its id)")]
    [Tooltip("Needs Read/Write enabled and Compression set to None in its import settings. If empty, it is loaded from a Resources folder using the name below.")]
    public Texture2D idMap;
    public string idMapResourceName = "id_map";

    [Header("County ownership colors")]
    [Tooltip("Visual map texture to color by county ownership.")]
    public Texture2D texturemap;
    [Tooltip("Renderer displaying texturemap.")]
    public Renderer mapRenderer;

    private static int[] idMapChannelOrder;
    private Texture2D coloredTexturemap;

    [Header("County cities")]
    [Tooltip("Optional City object to clone for each county. A cylinder marker is used when this is empty.")]
    [SerializeField] private GameObject cityPrefab;
    private Material allyCityMaterial;
    private Material enemyCityMaterial;

    // Which raster channel holds the low / middle / high byte of the id: { low, mid, high }, 0 = R, 1 = G, 2 = B.
    // The right one is detected automatically by checking which decoding matches the ids in the JSON.
    static readonly int[][] ChannelOrders = {
        new[] { 0, 1, 2 },  // R = low,  G = mid,  B = high  (what County.calcColors writes)
        new[] { 1, 0, 2 },  // R = mid,  G = low,  B = high  (what the comment in County.cs describes)
        new[] { 0, 2, 1 },
        new[] { 1, 2, 0 },
        new[] { 2, 0, 1 },
        new[] { 2, 1, 0 },
    };
    static readonly string[] ChannelOrderNames = {
        "R=low G=mid B=high",
        "R=mid G=low B=high",
        "R=low G=high B=mid",
        "R=high G=low B=mid",
        "R=mid G=high B=low",
        "R=high G=mid B=low",
    };

    class RegionStats
    {
        public long count;
        public double sumX;
        public double sumY;
        public int minX = int.MaxValue;
        public int minY = int.MaxValue;
        public int maxX = -1;
        public int maxY = -1;
    }

    void OnEnable()
    {
        County.OwnershipChanged += OnCountyOwnershipChanged;
    }

    void OnDisable()
    {
        County.OwnershipChanged -= OnCountyOwnershipChanged;
    }

    void Update()
    {
        if (counties == null || counties.Count == 0) return;

        float deltaTime = Time.deltaTime * Mathf.Max(SpeedModifier, 0f);
        if (deltaTime <= 0f) return;

        foreach (County county in counties.Values)
        {
            if (county == null) continue;

            int unitCount = 0;
            foreach (Army army in county.Armies)
            {
                if (army != null && army.Stationed == county)
                    unitCount += army.AliveCount;
            }

            int state = unitCount == 0 ? 0 : unitCount > 1 ? 2 : 1;
            if (!cityUnitStates.TryGetValue(county, out int previousState) || previousState != state)
            {
                cityUnitStates[county] = state;
                cityHostilityTimers[county] = 0f;
            }

            if (state == 1) continue;

            float interval = state == 0
                ? UnstaffedHostilityInterval
                : GarrisonedHostilityInterval;
            float timer = cityHostilityTimers[county] + deltaTime;
            while (timer >= interval)
            {
                timer -= interval;
                if (state == 0)
                    county.IncreaseHostility();
                else
                    county.DecreaseHostility();

                if (Random.Range(0, HostilityChancePercent) < county.Hostility)
                    SwitchCountySide(county);
            }
            cityHostilityTimers[county] = timer;
        }
    }

    IEnumerator Start()
    {
        CountyHandler ch = new CountyHandler(); //Awaken
        // Already loaded (a second WorldHandler in the scene, or domain reload is disabled).
        if (logged)
        {
            yield return StartCoroutine(SpawnCountyUnits());
            ColorFill();
            SpawnCountyCities();
            yield break;
        }

        TextAsset file = Resources.Load<TextAsset>("province_data");
        if (file == null)
        {
            Debug.LogError("Resources/province_data not found");
            yield break;
        }
        counties = JsonConvert.DeserializeObject<Dictionary<int, County>>(file.text);
        if (counties == null)
        {
            Debug.LogError("province_data.json deserialized to null");
            yield break;
        }

        provinces.Clear();
        prefectures.Clear();
        int minId = int.MaxValue;
        int maxId = int.MinValue;
        int unnamed = 0;

        foreach (var item in counties)
        {
            County county = item.Value;
            county.id = item.Key;
            county.calcColors();
            
            if (item.Key < minId) minId = item.Key;
            if (item.Key > maxId) maxId = item.Key;
            if (string.IsNullOrEmpty(county.name)) unnamed++;

            string provinceName = county.ParentProvinceName ?? "(none)";
            string prefectureName = county.ParentPrefectureName ?? "(none)";

            if (!provinces.TryGetValue(provinceName, out Province province))
            {
                province = new Province(provinceName);
                provinces.Add(province.name, province);
            }
            string prefecturekey = province.name + "/" + prefectureName;
            if (!prefectures.TryGetValue(prefecturekey, out Prefecture prefecture))
            {
                prefecture = new Prefecture(prefectureName, province);
                prefectures.Add(prefecturekey, prefecture);
                province.prefectures.Add(prefecture);
            }
            county.ParentProvince = province;
            county.ParentPrefecture = prefecture;
            prefecture.counties.Add(county);
        }

        // Population = area in id map pixels (1 pixel = 1 person); x, y = center of that area.
        ApplyMapAreas();
        yield return StartCoroutine(SpawnCountyUnits());
        SpawnCountyCities();

        logged = true;

        Debug.Log($"Completed JSON loading: {counties.Count} counties, ids {minId}..{maxId}, {unnamed} without a name");
        if (minId <= 0) Debug.LogWarning("A county has id 0 or lower. Id 0 is black in the raster, which is also the background.");
        if (maxId > 0xFFFFFF) Debug.LogWarning("A county id is above 16777215 and can't be stored in an RGB color.");
        if (unnamed == counties.Count) Debug.LogError("No county has a name, so the JSON isn't filling County.name. Use the County.cs with the parameterless constructor.");

        int shown = 0;
        foreach (var item in counties)
        {
            Debug.Log($"  sample: id {item.Key} = {item.Value.name} | {item.Value.ParentPrefectureName} | {item.Value.ParentProvinceName} | pop {item.Value.Population} | grain {item.Value.Grain} | center ({item.Value.x:F1}, {item.Value.y:F1})");
            if (++shown >= 3) break;
        }
    }

    private IEnumerator SpawnCountyUnits()
    {
        if (counties == null) yield break;

        const int unitsPerFrame = 128;
        int unitsSinceYield = 0;
        foreach (County county in counties.Values)
        {
            if (county == null || county.Area <= 0 || county.Population <= 0) continue;

            Dictionary<string, int> targetCounts = new Dictionary<string, int>();
            int totalTargetCount = 0;
            foreach (string unitType in CountyUnitSpawnOrder)
            {
                int targetCount = Mathf.FloorToInt(
                    county.Population * CountyUnitPopulationRatios[unitType]);
                targetCounts[unitType] = targetCount;
                totalTargetCount += targetCount;
            }
            if (totalTargetCount == 0) continue;

            Dictionary<string, int> currentCounts = new Dictionary<string, int>();
            Army existingArmy = county.central;
            foreach (Army.UnitCount count in existingArmy.Summary())
                currentCounts[count.Type] = count.Alive + count.Dead;

            Army army = ArmyHandler.EnsureCentral(county);
            if (army == null) continue;

            foreach (string unitType in CountyUnitSpawnOrder)
            {
                int targetCount = targetCounts[unitType];
                currentCounts.TryGetValue(unitType, out int existingCount);
                int countToSpawn = Mathf.Max(0, targetCount - existingCount);
                while (countToSpawn > 0)
                {
                    int batchCount = Mathf.Min(countToSpawn, unitsPerFrame - unitsSinceYield);
                    int added = ArmyHandler.AddPopulationUnits(unitType, army, county, batchCount);
                    if (added == 0)
                    {
                        Debug.LogError($"WorldHandler: failed to add population units to '{county.name}'. Garrison spawning stopped.", this);
                        yield break;
                    }

                    countToSpawn -= added;
                    unitsSinceYield += added;
                    if (unitsSinceYield >= unitsPerFrame)
                    {
                        unitsSinceYield = 0;
                        yield return null;
                    }
                }
            }
        }
    }

    private void SwitchCountySide(County county)
    {
        county.side = !county.side;
        foreach (Army army in county.Armies)
        {
            if (army != null && army.Stationed == county)
                army.Convert();
        }
    }

    private void OnCountyOwnershipChanged(County county)
    {
        if (county != null && countyCityRenderers.TryGetValue(county, out Renderer[] renderers))
        {
            Material material = county.side ? allyCityMaterial : enemyCityMaterial;
            if (material != null)
            {
                foreach (Renderer renderer in renderers)
                {
                    if (renderer != null) renderer.sharedMaterial = material;
                }
            }
        }

        RecolorCounty(county);
    }

    private void RecolorCounty(County county)
    {
        if (county == null || coloredTexturemap == null ||
            idMapChannelOrder == null ||
            !countyBounds.TryGetValue(county, out RectInt sourceBounds))
        {
            ColorFill();
            return;
        }

        Texture2D sourceMap = idMap != null ? idMap : Resources.Load<Texture2D>(idMapResourceName);
        if (sourceMap == null || !sourceMap.isReadable)
        {
            Debug.LogError("WorldHandler: readable id map is required to update a county's ownership color.", this);
            return;
        }

        int sourceWidth = sourceMap.width;
        int sourceHeight = sourceMap.height;
        int targetWidth = coloredTexturemap.width;
        int targetHeight = coloredTexturemap.height;
        int targetX = Mathf.FloorToInt((float)sourceBounds.xMin * targetWidth / sourceWidth);
        int targetY = Mathf.FloorToInt((float)sourceBounds.yMin * targetHeight / sourceHeight);
        int targetMaxX = Mathf.Min(targetWidth - 1,
            Mathf.CeilToInt((float)sourceBounds.xMax * targetWidth / sourceWidth) - 1);
        int targetMaxY = Mathf.Min(targetHeight - 1,
            Mathf.CeilToInt((float)sourceBounds.yMax * targetHeight / sourceHeight) - 1);
        int targetBlockWidth = targetMaxX - targetX + 1;
        int targetBlockHeight = targetMaxY - targetY + 1;
        if (targetBlockWidth <= 0 || targetBlockHeight <= 0) return;

        Color[] sourcePixels;
        Color[] targetColors;
        try
        {
            sourcePixels = sourceMap.GetPixels(
                sourceBounds.xMin, sourceBounds.yMin, sourceBounds.width, sourceBounds.height);
            targetColors = coloredTexturemap.GetPixels(
                targetX, targetY, targetBlockWidth, targetBlockHeight);
        }
        catch (System.Exception e)
        {
            Debug.LogError($"WorldHandler: couldn't read the county map region for '{county.name}' ({e.Message}).", this);
            return;
        }

        Color32[] targetPixels = new Color32[targetColors.Length];
        for (int i = 0; i < targetColors.Length; i++)
            targetPixels[i] = targetColors[i];

        Color32 fill = county.side ? new Color32(0, 255, 0, 255) : new Color32(255, 0, 0, 255);
        for (int y = 0; y < targetBlockHeight; y++)
        {
            int globalY = targetY + y;
            int sourceY = Mathf.Min(sourceHeight - 1,
                (int)((globalY + 0.5f) * sourceHeight / targetHeight));
            int localSourceY = sourceY - sourceBounds.yMin;
            if (localSourceY < 0 || localSourceY >= sourceBounds.height) continue;

            for (int x = 0; x < targetBlockWidth; x++)
            {
                int globalX = targetX + x;
                int sourceX = Mathf.Min(sourceWidth - 1,
                    (int)((globalX + 0.5f) * sourceWidth / targetWidth));
                int localSourceX = sourceX - sourceBounds.xMin;
                if (localSourceX < 0 || localSourceX >= sourceBounds.width) continue;

                Color32 idColor = sourcePixels[localSourceY * sourceBounds.width + localSourceX];
                int key = idColor.r | (idColor.g << 8) | (idColor.b << 16);
                if (key == 0 || DecodeId(key, idMapChannelOrder) != county.id) continue;

                targetPixels[y * targetBlockWidth + x] = fill;
            }
        }

        coloredTexturemap.SetPixels32(
            targetX, targetY, targetBlockWidth, targetBlockHeight, targetPixels);
        coloredTexturemap.Apply(false, false);
    }

    void SpawnCountyCities()
    {
        if (countyCitiesContainer != null || counties == null || counties.Count == 0) return;

        allyCityMaterial = Resources.Load<Material>("Materials/Ally");
        enemyCityMaterial = Resources.Load<Material>("Materials/Enemy");
        if (allyCityMaterial == null || enemyCityMaterial == null)
        {
            Debug.LogError("County cities require Materials/Ally and Materials/Enemy in a Resources folder.", this);
            return;
        }

        GameObject source = cityPrefab;
        bool destroySource = false;
        if (source == null)
        {
            source = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            source.name = "City";
            source.transform.localScale = Vector3.one * 10f;
            source.SetActive(false);
            Collider cityCollider = source.GetComponent<Collider>();
            if (cityCollider != null) cityCollider.enabled = false;
            destroySource = true;
        }

        countyCitiesContainer = new GameObject("County Cities").transform;
        countyCitiesContainer.SetParent(transform, false);

        foreach (County county in counties.Values)
        {
            if (county == null || county.Area <= 0) continue;

            Vector3 position = UnitBody.ToWorldPosition(county.x, county.y);
            position.y = height;
            GameObject city = Instantiate(source, position, source.transform.rotation, countyCitiesContainer);
            city.name = $"City ({county.name})";

            Renderer[] renderers = city.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogError($"City prefab '{source.name}' has no Renderer.", source);
            }
            else
            {
                Material material = county.side ? allyCityMaterial : enemyCityMaterial;
                foreach (Renderer renderer in renderers)
                    renderer.sharedMaterial = material;
                countyCityRenderers[county] = renderers;
            }

            city.SetActive(true);
        }

        if (destroySource) Destroy(source);
    }

    // Counts each county's pixels in the id map and stores:
    //   Population = number of pixels (area, 1-to-1)
    //   x, y       = center (average position) of those pixels, in id map pixel coordinates,
    //                origin at the bottom-left like Unity textures. Divide by the texture
    //                width / height to get UV coordinates.
    // For a very curved county the center can land outside its borders.
    void ApplyMapAreas()
    {
        countyBounds.Clear();

        Texture2D map = idMap != null ? idMap : Resources.Load<Texture2D>(idMapResourceName);
        if (map == null)
        {
            Debug.LogError($"Id map texture not found. Assign WorldHandler.idMap, or put a texture named '{idMapResourceName}' in a Resources folder. Population and centers were not calculated.");
            return;
        }
        if (!map.isReadable)
        {
            Debug.LogError($"Id map '{map.name}' isn't readable. In its import settings enable Read/Write and set Compression to None. Population and centers were not calculated.");
            return;
        }

        Color32[] px;
        try
        {
            px = map.GetPixels32();
        }
        catch (System.Exception e)
        {
            Debug.LogError($"Couldn't read id map '{map.name}' ({e.Message}). Set Compression to None in its import settings. Population and centers were not calculated.");
            return;
        }

        int w = map.width;
        int h = map.height;
        idMapWidth = w;
        idMapHeight = h;

        // One pass over the raster, grouping pixels by their raw RGB value.
        var stats = new Dictionary<int, RegionStats>();
        int lastKey = 0;
        RegionStats last = null;
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                Color32 c = px[row + x];
                int key = c.r | (c.g << 8) | (c.b << 16);
                if (key == 0)
                {          // black = background
                    last = null;
                    continue;
                }
                if (last == null || key != lastKey)
                {
                    if (!stats.TryGetValue(key, out last))
                    {
                        last = new RegionStats();
                        stats.Add(key, last);
                    }
                    lastKey = key;
                }
                last.count++;
                last.sumX += x + 0.5;
                last.sumY += y + 0.5;
                if (x < last.minX) last.minX = x;
                if (y < last.minY) last.minY = y;
                if (x > last.maxX) last.maxX = x;
                if (y > last.maxY) last.maxY = y;
            }
        }

        // Find which channel order turns the raster colors into the ids from the JSON.
        int bestOrder = 0;
        int bestMatches = -1;
        for (int o = 0; o < ChannelOrders.Length; o++)
        {
            int matches = 0;
            foreach (int key in stats.Keys)
            {
                if (counties.ContainsKey(DecodeId(key, ChannelOrders[o]))) matches++;
            }
            if (matches > bestMatches)
            {
                bestMatches = matches;
                bestOrder = o;
            }
        }
        if (bestMatches <= 0)
        {
            Debug.LogError($"None of the {stats.Count} colors in id map '{map.name}' match a county id under any channel order. Check that this is the id map and that it isn't compressed or filtered. Population and centers were not calculated.");
            return;
        }
        if (bestOrder != 0)
        {
            Debug.LogWarning($"The id map decodes to county ids as {ChannelOrderNames[bestOrder]}, which doesn't match County.calcColors (R=low G=mid B=high). Update calcColors if you use it.");
        }

        int[] order = ChannelOrders[bestOrder];
        idMapChannelOrder = order;
        var seen = new HashSet<int>();
        int unmatchedColors = 0;
        foreach (var item in stats)
        {
            int id = DecodeId(item.Key, order);
            if (!counties.TryGetValue(id, out County county))
            {
                unmatchedColors++;
                continue;
            }
            RegionStats s = item.Value;
            county.Area = (int)System.Math.Min(s.count,int.MaxValue);
            county.Population = (int)(county.Area * Random.Range(0.7f, 1.6f));

            
            county.Grain = (int)(county.Population * county.Area / 100);
            county.SetMapArea(s.count, (float)(s.sumX / s.count), (float)(s.sumY / s.count));
            countyBounds[county] = new RectInt(
                s.minX,
                s.minY,
                s.maxX - s.minX + 1,
                s.maxY - s.minY + 1);
            seen.Add(id);
        }

        // Counties that don't appear on the map have no area.
        int missing = 0;
        foreach (var item in counties)
        {
            if (seen.Contains(item.Key)) continue;
            item.Value.Population = 0;
            if (missing++ < 3) Debug.LogWarning($"County {item.Key} ({item.Value.name}) has no pixels in the id map, so its population is 0.");
        }

        Debug.Log($"Id map '{map.name}' ({w}x{h}, {ChannelOrderNames[bestOrder]}): {seen.Count} counties found, {missing} counties with no pixels, {unmatchedColors} raster colors with no county.");

        ColorFill(px, order);
    }

    /// <summary>
    /// Recolors all county pixels on texturemap using each county's current side.
    /// Green represents side=true; red represents side=false.
    /// </summary>
    public void ColorFill()
    {
        if (idMapChannelOrder == null)
        {
            Debug.LogError("WorldHandler: county id-map channel order is unavailable. Load the id map before coloring counties.", this);
            return;
        }

        Texture2D map = idMap != null ? idMap : Resources.Load<Texture2D>(idMapResourceName);
        if (map == null)
        {
            Debug.LogError($"WorldHandler: id map texture '{idMapResourceName}' is unavailable.", this);
            return;
        }
        if (!map.isReadable)
        {
            Debug.LogError($"WorldHandler: id map '{map.name}' must have Read/Write enabled.", this);
            return;
        }

        Color32[] idPixels;
        try
        {
            idPixels = map.GetPixels32();
        }
        catch (System.Exception e)
        {
            Debug.LogError($"WorldHandler: couldn't read id map '{map.name}' ({e.Message}).", this);
            return;
        }

        ColorFill(idPixels, idMapChannelOrder);
    }

    private void ColorFill(Color32[] idPixels, int[] channelOrder)
    {
        if (counties == null || counties.Count == 0)
        {
            Debug.LogError("WorldHandler: counties are not loaded, so texturemap cannot be colored.", this);
            return;
        }
        if (texturemap == null)
        {
            Debug.LogError("WorldHandler: assign the texturemap texture before coloring counties.", this);
            return;
        }
        if (!texturemap.isReadable)
        {
            Debug.LogError($"WorldHandler: texturemap '{texturemap.name}' must have Read/Write enabled.", this);
            return;
        }
        if (mapRenderer == null)
        {
            Debug.LogError("WorldHandler: assign the renderer that displays texturemap.", this);
            return;
        }

        Color32[] pixels;
        try
        {
            pixels = texturemap.GetPixels32();
        }
        catch (System.Exception e)
        {
            Debug.LogError($"WorldHandler: couldn't read texturemap '{texturemap.name}' ({e.Message}).", this);
            return;
        }

        int sourceWidth = idMap != null ? idMap.width : WorldHandler.idMapWidth;
        int sourceHeight = idMap != null ? idMap.height : WorldHandler.idMapHeight;
        if (sourceWidth <= 0 || sourceHeight <= 0 ||
            idPixels.Length != sourceWidth * sourceHeight)
        {
            Debug.LogError("WorldHandler: id map dimensions are invalid; texturemap was not colored.", this);
            return;
        }

        int width = texturemap.width;
        int height = texturemap.height;
        Color32 green = new Color32(0, 255, 0, 255);
        Color32 red = new Color32(255, 0, 0, 255);

        for (int y = 0; y < height; y++)
        {
            int sourceY = Mathf.Min(sourceHeight - 1, (int)((y + 0.5f) * sourceHeight / height));
            int sourceRow = sourceY * sourceWidth;
            int destinationRow = y * width;

            for (int x = 0; x < width; x++)
            {
                int sourceX = Mathf.Min(sourceWidth - 1, (int)((x + 0.5f) * sourceWidth / width));
                Color32 mapColor = idPixels[sourceRow + sourceX];
                int key = mapColor.r | (mapColor.g << 8) | (mapColor.b << 16);
                if (key == 0) continue;

                int countyId = DecodeId(key, channelOrder);
                if (counties.TryGetValue(countyId, out County county))
                    pixels[destinationRow + x] = county.side ? green : red;
            }
        }

        if (coloredTexturemap == null ||
            coloredTexturemap.width != width ||
            coloredTexturemap.height != height)
        {
            if (coloredTexturemap != null)
                Destroy(coloredTexturemap);

            coloredTexturemap = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = $"{texturemap.name} (County Colors)",
                filterMode = texturemap.filterMode,
                wrapMode = texturemap.wrapMode
            };
        }

        coloredTexturemap.SetPixels32(pixels);
        coloredTexturemap.Apply(false, false);
        mapRenderer.material.mainTexture = coloredTexturemap;
    }

    static int DecodeId(int key, int[] order)
    {
        return ((key >> (8 * order[0])) & 0xFF)
             | (((key >> (8 * order[1])) & 0xFF) << 8)
             | (((key >> (8 * order[2])) & 0xFF) << 16);
    }
}
 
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

    [SerializeField] public int height = 5;
    static public float SpeedModifier {get; set;}

    const int StartingGrain = 100;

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
    }

    void Start()
    {
        CountyHandler ch = new CountyHandler(); //Awaken
        // Already loaded (a second WorldHandler in the scene, or domain reload is disabled).
        if (logged)
        {
            ColorFill();
            SpawnCountyCities();
            return;
        }

        TextAsset file = Resources.Load<TextAsset>("province_data");
        if (file == null)
        {
            Debug.LogError("Resources/province_data not found");
            return;
        }
        counties = JsonConvert.DeserializeObject<Dictionary<int, County>>(file.text);
        if (counties == null)
        {
            Debug.LogError("province_data.json deserialized to null");
            return;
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

    void SpawnCountyCities()
    {
        if (countyCitiesContainer != null || counties == null || counties.Count == 0) return;

        Material allyMaterial = Resources.Load<Material>("Materials/Ally");
        Material enemyMaterial = Resources.Load<Material>("Materials/Enemy");
        if (allyMaterial == null || enemyMaterial == null)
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

            Material material = county.side ? allyMaterial : enemyMaterial;
            Renderer[] renderers = city.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogError($"City prefab '{source.name}' has no Renderer.", source);
            }
            else
            {
                foreach (Renderer renderer in renderers)
                    renderer.sharedMaterial = material;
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
 
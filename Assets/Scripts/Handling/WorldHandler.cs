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
    private static bool mapDataReady;
    public static bool MapDataReady { get { return mapDataReady; } }
    private IdMap countyIdMap;
    private readonly Dictionary<County, Renderer[]> countyCityRenderers = new Dictionary<County, Renderer[]>();
    private readonly Dictionary<County, float> cityHostilityTimers = new Dictionary<County, float>();
    private readonly Dictionary<County, int> cityUnitStates = new Dictionary<County, int>();
    private readonly Dictionary<County, RectInt> countyBounds = new Dictionary<County, RectInt>();
    private readonly HashSet<County> pendingCountyRecolors = new HashSet<County>();
    private bool fullColorFillRunning;
    private bool fullColorFillRequested;
    private bool pendingCountyRecolorRoutineRunning;
    public int counter { get; set; }
    public int sideCounter { get; private set; }
    private bool gameWinnerDeclared;
    private string gameWinner;

    [SerializeField] public int height = 5;
    [SerializeField] private float grainMultiplier = 0.001f;
    static public float SpeedModifier {get; set;}

    const int MaxMapPixelsPerBatch = 65536;
    const float UnstaffedHostilityInterval = 5f;
    const float GarrisonedHostilityInterval = 4f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        counties = null;
        prefectures.Clear();
        provinces.Clear();
        logged = false;
        idMapWidth = 0;
        idMapHeight = 0;
        countyCitiesContainer = null;
        mapDataReady = false;
        SpeedModifier = 0f;
    }

    static readonly string[] CountyUnitSpawnOrder =
    {
        "Commander", "Engineer", "Patrol", "Cavalry",
        "Infantry", "Crossbow", "Fire", "Trebuchet"
    };

    static readonly Dictionary<string, float> CountyUnitPopulationRatios =
        new Dictionary<string, float>
        {
            { "Infantry", 0.0005f },
            { "Crossbow", 0.0002f },
            { "Fire", 0.0003f },
            { "Cavalry", 0.000075f },
            { "Commander", 0.00002f },
            { "Engineer", 0.0001f },
            { "Patrol", 0.0003f },
            { "Trebuchet", 0.0002f }
        };

    [Header("County id map (each county is a flat color that encodes its id)")]
    [Tooltip("Needs Read/Write enabled and Compression set to None in its import settings. If empty, it is loaded from a Resources folder using the name below.")]
    public Texture2D idMap;
    public string idMapResourceName = "id_map";

    [Header("County ownership colors")]
    [Tooltip("Renderer displaying the ownership-colored map.")]
    public Renderer mapRenderer;

    private Texture2D coloredMap;
    private Texture2D baseMapTexture;

    private static readonly Color32 AllyCountyColor = new Color32(0, 255, 0, 255);
    private static readonly Color32 EnemyCountyColor = new Color32(255, 0, 0, 255);
    private static readonly Color32 BorderCountyColor = new Color32(0, 0, 0, 255);

    [Header("County cities")]
    [Tooltip("Optional City object to clone for each county. A cylinder marker is used when this is empty.")]
    [SerializeField] private GameObject cityPrefab;
    private Material allyCityMaterial;
    private Material enemyCityMaterial;

    private Texture2D GetColorSourceTexture()
    {
        if (baseMapTexture != null && baseMapTexture.isReadable) return baseMapTexture;

        Texture2D sourceTexture = GetDisplayedMapTexture();
        if (sourceTexture != null && sourceTexture != coloredMap && sourceTexture.isReadable)
        {
            baseMapTexture = sourceTexture;
            return baseMapTexture;
        }

        if (idMap != null && idMap.isReadable)
        {
            baseMapTexture = idMap;
            return baseMapTexture;
        }

        Texture2D resourceTexture = Resources.Load<Texture2D>(idMapResourceName);
        if (resourceTexture != null && resourceTexture.isReadable)
        {
            baseMapTexture = resourceTexture;
            return baseMapTexture;
        }
        return null;
    }

    private Texture2D GetDisplayedMapTexture()
    {
        Material sourceMaterial = mapRenderer != null ? mapRenderer.sharedMaterial : null;
        return sourceMaterial != null
            ? sourceMaterial.mainTexture as Texture2D
            : null;
    }

    private static int MapSourceEdgeToTarget(int sourceEdge, int sourceSize, int targetSize)
    {
        return Mathf.Clamp(
            Mathf.CeilToInt(sourceEdge * (float)targetSize / sourceSize - 0.5f),
            0,
            targetSize);
    }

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
        if (!mapDataReady || counties == null || counties.Count == 0) return;

        float deltaTime = Time.deltaTime * Mathf.Max(SpeedModifier, 0f);
        if (deltaTime <= 0f) return;

        foreach (County county in counties.Values)
        {
            if (county == null) continue;

            int defenderUnits = 0;
            int attackerUnits = 0;
            bool attackerSide = county.side;
            foreach (Army army in county.Armies)
            {
                if (army == null || army.Stationed != county) continue;
                int alive = army.AliveCount;
                if (alive <= 0) continue;

                if (army.Side == county.side)
                {
                    defenderUnits += alive;
                }
                else
                {
                    attackerUnits += alive;
                    attackerSide = army.Side;
                }
            }

            if (defenderUnits == 0 && attackerUnits > 0)
            {
                CaptureCounty(county, attackerSide);
                cityUnitStates[county] = 1;
                cityHostilityTimers[county] = 0f;
                continue;
            }

            int state = defenderUnits == 0 ? 0 : 1;
            if (!cityUnitStates.TryGetValue(county, out int previousState) || previousState != state)
            {
                cityUnitStates[county] = state;
                cityHostilityTimers[county] = 0f;
            }

            float interval = state == 0
                ? UnstaffedHostilityInterval
                : GarrisonedHostilityInterval;
            float timer = cityHostilityTimers[county] + deltaTime;
            while (timer >= interval)
            {
                timer -= interval;
                if (state == 0)
                {
                    county.IncreaseHostility();
                }
                else
                    county.DecreaseHostility();
            }
            cityHostilityTimers[county] = timer;

            county.grainGain += Mathf.Max(0f, county.Area * grainMultiplier) * deltaTime;
            int wholeGrain = Mathf.FloorToInt(county.grainGain);
            if (wholeGrain > 0)
            {
                county.Grain += wholeGrain;
                county.grainGain -= wholeGrain;
            }
        }
    }

    IEnumerator Start()
    {
        CountyHandler ch = new CountyHandler(); //Awaken
        countyIdMap = IdMap.Load("idmap");
        if (countyIdMap == null) yield break;

        // Already loaded (a second WorldHandler in the scene, or domain reload is disabled).
        if (logged)
        {
            StartCoroutine(ColorFillRoutine());
            yield return StartCoroutine(SpawnCountyUnits());
            yield return StartCoroutine(SpawnCountyCities());
            mapDataReady = true;
            EvaluateWinner();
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
        counter = 0;
        sideCounter = 0;
        gameWinnerDeclared = false;

        provinces.Clear();
        prefectures.Clear();
        int minId = int.MaxValue;
        int maxId = int.MinValue;
        int unnamed = 0;

        foreach (var item in counties)
        {
            counter++;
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
        yield return StartCoroutine(ApplyMapAreas());
        StartCoroutine(ColorFillRoutine());
        yield return StartCoroutine(SpawnCountyUnits());
        yield return StartCoroutine(SpawnCountyCities());

        logged = true;
        mapDataReady = true;
        EvaluateWinner();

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

        int initialArmyCount = ArmyHandler.ArmyPairs.Count;
        const int unitsPerFrame = 64;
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
            if (totalTargetCount == 0)
            {
                targetCounts["Infantry"] = 1;
                totalTargetCount = 1;
            }

            Army army = ArmyHandler.EnsureCentral(county, false);
            if (army == null) continue;
            if (totalTargetCount == 0) continue;

            Dictionary<string, int> currentCounts = new Dictionary<string, int>();
            foreach (Army.UnitCount count in army.Summary())
                currentCounts[count.Type] = count.Alive + count.Dead;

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
                        Debug.LogError($"WorldHandler: failed to add {unitType} units to '{county.name}'. Skipping this unit type.", this);
                        break;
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

        if (ArmyHandler.ArmyPairs.Count != initialArmyCount)
            ArmyHandler.NotifyArmiesChanged();
    }

    private void CaptureCounty(County county, bool newSide)
    {
        county.side = newSide;
        county.ResetHostility();
        foreach (Army army in county.Armies)
        {
            if (army != null && army.Stationed == county && army.AliveCount == 0 && army.Side != newSide)
                army.SetSideFromCounty(newSide);
        }
        if (county.central != null && county.central.AliveCount == 0 && county.central.Side != newSide)
            county.central.SetSideFromCounty(newSide);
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

        if (county == null) return;

        EvaluateWinner();

        pendingCountyRecolors.Add(county);
        if (!fullColorFillRunning && coloredMap != null &&
            !pendingCountyRecolorRoutineRunning)
        {
            StartCoroutine(RecolorPendingCountiesRoutine());
        }
    }

    private void EvaluateWinner()
    {
        if (gameWinnerDeclared || !mapDataReady || counties == null || counter <= 0) return;

        sideCounter = 0;
        foreach (County ownedCounty in counties.Values)
            sideCounter += ownedCounty != null && ownedCounty.side ? 1 : -1;

        if (sideCounter != counter && sideCounter != -counter) return;

        gameWinnerDeclared = true;
        string winner = sideCounter == counter ? "ally" : "enemy";
        gameWinner = winner;
        DragCamera.SetWinnerBlur(true);
        Debug.Log("Winner: " + winner);
        MultiplayerClient.NotifyGameEnded(winner);
    }

    private void OnGUI()
    {
        if (!gameWinnerDeclared || string.IsNullOrEmpty(gameWinner)) return;

        GUIStyle style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(32, Screen.height / 12),
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = gameWinner == "ally" ? Color.green : Color.red;
        GUI.Label(new Rect(0f, Screen.height * 0.35f, Screen.width, Screen.height * 0.25f),
            gameWinner + " wins", style);
    }

    public void ShowNetworkWinner(string winner)
    {
        gameWinner = winner;
        gameWinnerDeclared = !string.IsNullOrEmpty(winner);
        if (gameWinnerDeclared) DragCamera.SetWinnerBlur(true);
    }

    private IEnumerator RecolorPendingCountiesRoutine()
    {
        if (fullColorFillRunning || pendingCountyRecolorRoutineRunning || coloredMap == null)
            yield break;

        pendingCountyRecolorRoutineRunning = true;
        while (pendingCountyRecolors.Count > 0 && coloredMap != null)
        {
            List<County> countiesToRecolor = new List<County>(pendingCountyRecolors);
            pendingCountyRecolors.Clear();
            foreach (County county in countiesToRecolor)
                yield return StartCoroutine(RecolorCountyPixels(county));

            coloredMap.Apply(false, false);
            if (mapRenderer != null)
                mapRenderer.material.mainTexture = coloredMap;
        }

        pendingCountyRecolorRoutineRunning = false;
        if (fullColorFillRequested)
        {
            fullColorFillRequested = false;
            StartCoroutine(ColorFillRoutine());
        }
    }

    private void SampleTargetRowIds(int targetY, int sampleStartX, int sampleWidth, int targetWidth, int targetHeight, int[] outIds)
    {
        if (targetY < 0 || targetY >= targetHeight)
        {
            System.Array.Clear(outIds, 0, sampleWidth);
            return;
        }

        int sourceY = Mathf.Min(countyIdMap.Height - 1,
            (int)((targetY + 0.5f) * countyIdMap.Height / targetHeight));
        int runIndex = 0;
        for (int i = 0; i < sampleWidth; i++)
        {
            int tx = sampleStartX + i;
            int sourceX = Mathf.Min(countyIdMap.Width - 1,
                (int)((tx + 0.5f) * countyIdMap.Width / targetWidth));
            outIds[i] = countyIdMap.GetIdAtX(sourceX, sourceY, ref runIndex);
        }
    }

    private Color32 GetCountyPixelColor(
        County county, int tx, int ty, int targetWidth, int targetHeight,
        int sampleStartX, int[] prevRowIds, int[] currRowIds, int[] nextRowIds)
    {
        int idx = tx - sampleStartX;
        int id = county.id;
        int leftId = tx > 0 ? currRowIds[idx - 1] : 0;
        int rightId = tx < targetWidth - 1 ? currRowIds[idx + 1] : 0;
        int downId = ty > 0 ? prevRowIds[idx] : 0;
        int upId = ty < targetHeight - 1 ? nextRowIds[idx] : 0;

        bool isBorder = leftId != id ||
                        downId != id ||
                        (rightId != id && !counties.ContainsKey(rightId)) ||
                        (upId != id && !counties.ContainsKey(upId));
        if (isBorder) return BorderCountyColor;
        return county.side ? AllyCountyColor : EnemyCountyColor;
    }

    private IEnumerator RecolorCountyPixels(County county)
    {
        if (county == null || countyIdMap == null ||
            !countyBounds.TryGetValue(county, out RectInt sourceBounds))
            yield break;

        int targetWidth = coloredMap.width;
        int targetHeight = coloredMap.height;
        int targetX = MapSourceEdgeToTarget(sourceBounds.xMin, countyIdMap.Width, targetWidth);
        int targetY = MapSourceEdgeToTarget(sourceBounds.yMin, countyIdMap.Height, targetHeight);
        int targetMaxX = MapSourceEdgeToTarget(sourceBounds.xMax + 1, countyIdMap.Width, targetWidth) - 1;
        int targetMaxY = MapSourceEdgeToTarget(sourceBounds.yMax + 1, countyIdMap.Height, targetHeight) - 1;
        int targetBlockWidth = targetMaxX - targetX + 1;
        if (targetBlockWidth <= 0 || targetMaxY < targetY) yield break;

        int sampleStartX = Mathf.Max(0, targetX - 1);
        int sampleEndX = Mathf.Min(targetWidth - 1, targetX + targetBlockWidth);
        int sampleWidth = sampleEndX - sampleStartX + 1;
        int[] prevRowIds = new int[sampleWidth];
        int[] currRowIds = new int[sampleWidth];
        int[] nextRowIds = new int[sampleWidth];

        int rowsPerBatch = Mathf.Max(1, MaxMapPixelsPerBatch / targetBlockWidth);
        for (int batchY = targetY; batchY <= targetMaxY; batchY += rowsPerBatch)
        {
            int batchHeight = Mathf.Min(rowsPerBatch, targetMaxY - batchY + 1);
            Color[] targetColors = coloredMap.GetPixels(
                targetX, batchY, targetBlockWidth, batchHeight);
            Color32[] targetPixels = new Color32[targetColors.Length];
            for (int i = 0; i < targetColors.Length; i++)
                targetPixels[i] = targetColors[i];

            SampleTargetRowIds(batchY - 1, sampleStartX, sampleWidth, targetWidth, targetHeight, prevRowIds);
            SampleTargetRowIds(batchY, sampleStartX, sampleWidth, targetWidth, targetHeight, currRowIds);

            for (int row = 0; row < batchHeight; row++)
            {
                int y = batchY + row;
                SampleTargetRowIds(y + 1, sampleStartX, sampleWidth, targetWidth, targetHeight, nextRowIds);

                int sourceY = Mathf.Min(countyIdMap.Height - 1,
                    (int)((y + 0.5f) * countyIdMap.Height / targetHeight));
                int runCount = countyIdMap.GetRunCount(sourceY);
                for (int run = 0; run < runCount; run++)
                {
                    if (countyIdMap.GetRunId(sourceY, run) != county.id) continue;

                    int sourceStartX = countyIdMap.GetRunStartX(sourceY, run);
                    int sourceEndX = run + 1 < runCount
                        ? countyIdMap.GetRunStartX(sourceY, run + 1)
                        : countyIdMap.Width;
                    int spanStartX = Mathf.Max(targetX,
                        MapSourceEdgeToTarget(sourceStartX, countyIdMap.Width, targetWidth));
                    int spanEndX = Mathf.Min(targetX + targetBlockWidth,
                        MapSourceEdgeToTarget(sourceEndX, countyIdMap.Width, targetWidth));
                    for (int x = spanStartX; x < spanEndX; x++)
                    {
                        targetPixels[row * targetBlockWidth + x - targetX] = GetCountyPixelColor(
                            county, x, y, targetWidth, targetHeight,
                            sampleStartX, prevRowIds, currRowIds, nextRowIds);
                    }
                }

                int[] recycled = prevRowIds;
                prevRowIds = currRowIds;
                currRowIds = nextRowIds;
                nextRowIds = recycled;
            }

            coloredMap.SetPixels32(targetX, batchY, targetBlockWidth, batchHeight, targetPixels);
            yield return null;
        }
    }

    IEnumerator SpawnCountyCities()
    {
        if (countyCitiesContainer != null || counties == null || counties.Count == 0) yield break;

        allyCityMaterial = Resources.Load<Material>("Materials/Ally");
        enemyCityMaterial = Resources.Load<Material>("Materials/Enemy");
        if (allyCityMaterial == null || enemyCityMaterial == null)
        {
            Debug.LogError("County cities require Materials/Ally and Materials/Enemy in a Resources folder.", this);
            yield break;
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

        int citiesSinceYield = 0;
        foreach (County county in counties.Values)
        {
            if (county == null || county.Area <= 0) continue;

            Vector3 position = UnitBody.ToWorldPosition(county.x, county.y);
            position.y = Mathf.Max(height, UnitBody.WorldHeight);
            GameObject city = Instantiate(source, position, source.transform.rotation, countyCitiesContainer);
            city.name = $"City ({county.name})";

            foreach (Collider cityCollider in city.GetComponentsInChildren<Collider>(true))
                cityCollider.enabled = false;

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
            if (++citiesSinceYield >= 32)
            {
                citiesSinceYield = 0;
                yield return null;
            }
        }

        if (destroySource) Destroy(source);
    }

    // Summarizes the compressed county raster in bounded row batches so Play mode can keep rendering.
    private IEnumerator ApplyMapAreas()
    {
        countyBounds.Clear();

        if (countyIdMap == null)
        {
            Debug.LogError("WorldHandler: compressed county map did not load. Population and centers were not calculated.", this);
            yield break;
        }

        idMapWidth = countyIdMap.Width;
        idMapHeight = countyIdMap.Height;
        Texture2D map = idMap != null ? idMap : GetDisplayedMapTexture();
        double textureScale = map != null
            ? (double)map.width * map.height / ((double)countyIdMap.Width * countyIdMap.Height)
            : 1d;
        var stats = new Dictionary<int, RegionStats>();
        var unmatchedIds = new HashSet<int>();
        const int rowsPerBatch = 128;

        for (int y = 0; y < countyIdMap.Height; y++)
        {
            int runCount = countyIdMap.GetRunCount(y);
            for (int run = 0; run < runCount; run++)
            {
                int id = countyIdMap.GetRunId(y, run);
                if (id == 0) continue;

                int startX = countyIdMap.GetRunStartX(y, run);
                int endX = run + 1 < runCount
                    ? countyIdMap.GetRunStartX(y, run + 1)
                    : countyIdMap.Width;
                if (endX <= startX) continue;
                if (!counties.ContainsKey(id))
                {
                    unmatchedIds.Add(id);
                    continue;
                }

                if (!stats.TryGetValue(id, out RegionStats region))
                {
                    region = new RegionStats();
                    stats.Add(id, region);
                }

                int runWidth = endX - startX;
                region.count += runWidth;
                region.sumX += ((double)startX + endX) * runWidth * 0.5;
                region.sumY += (y + 0.5) * runWidth;
                region.minX = Mathf.Min(region.minX, startX);
                region.maxX = Mathf.Max(region.maxX, endX - 1);
                region.minY = Mathf.Min(region.minY, y);
                region.maxY = Mathf.Max(region.maxY, y);
            }

            if ((y + 1) % rowsPerBatch == 0)
                yield return null;
        }

        var seen = new HashSet<int>();
        foreach (var item in stats)
        {
            if (!counties.TryGetValue(item.Key, out County county)) continue;

            RegionStats region = item.Value;
            long scaledArea = (long)System.Math.Min(region.count * textureScale, int.MaxValue);
            county.SetMapArea(scaledArea,
                (float)(region.sumX / region.count),
                (float)(region.sumY / region.count));
            county.Grain = Mathf.Max(0, county.Population);
            county.grainGain = 0f;
            countyBounds[county] = new RectInt(
                region.minX,
                region.minY,
                region.maxX - region.minX + 1,
                region.maxY - region.minY + 1);
            seen.Add(item.Key);
        }

        int missing = 0;
        foreach (var item in counties)
        {
            if (seen.Contains(item.Key)) continue;
            item.Value.Area = 0;
            item.Value.Population = 0;
            if (missing++ < 3)
                Debug.LogWarning($"County {item.Key} ({item.Value.name}) has no pixels in the id map, so its population is 0.");
        }

        Debug.Log($"Id map ({countyIdMap.Width}x{countyIdMap.Height}, area scale {textureScale:F4}): {seen.Count} counties found, {missing} counties with no pixels, {unmatchedIds.Count} raster ids with no county.");
    }

    /// <summary>Starts a batched repaint, coalescing requests made while one is already running.</summary>
    public void ColorFill()
    {
        if (fullColorFillRunning || pendingCountyRecolorRoutineRunning)
        {
            fullColorFillRequested = true;
            return;
        }
        StartCoroutine(ColorFillRoutine());
    }

    private IEnumerator ColorFillRoutine()
    {
        if (fullColorFillRunning)
        {
            fullColorFillRequested = true;
            yield break;
        }
        fullColorFillRunning = true;

        Texture2D map = GetColorSourceTexture();
        if (counties == null || counties.Count == 0 || countyIdMap == null ||
            map == null || !map.isReadable || mapRenderer == null)
        {
            Debug.LogError("WorldHandler: counties, a readable map, its county data, and the map renderer are required to color the map.", this);
            fullColorFillRunning = false;
            yield break;
        }

        int width = map.width;
        int height = map.height;
        if (width <= 0 || height <= 0)
        {
            Debug.LogError("WorldHandler: map dimensions are invalid; the map was not colored.", this);
            fullColorFillRunning = false;
            yield break;
        }

        if (coloredMap == null || coloredMap.width != width || coloredMap.height != height)
        {
            if (coloredMap != null) Destroy(coloredMap);
            coloredMap = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = $"{map.name} (County Colors)",
                filterMode = map.filterMode,
                wrapMode = map.wrapMode
            };
        }

        int rowsPerBatch = Mathf.Max(1, MaxMapPixelsPerBatch / width);
        int[] prevRowIds = new int[width];
        int[] currRowIds = new int[width];
        int[] nextRowIds = new int[width];
        do
        {
            fullColorFillRequested = false;
            for (int startY = 0; startY < height; startY += rowsPerBatch)
            {
                int batchHeight = Mathf.Min(rowsPerBatch, height - startY);
                Color[] sourcePixels;
                try
                {
                    sourcePixels = map.GetPixels(0, startY, width, batchHeight);
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"WorldHandler: couldn't read map '{map.name}' ({e.Message}).", this);
                    fullColorFillRunning = false;
                    yield break;
                }

                Color32[] pixels = new Color32[sourcePixels.Length];
                for (int i = 0; i < sourcePixels.Length; i++)
                    pixels[i] = sourcePixels[i];

                SampleTargetRowIds(startY - 1, 0, width, width, height, prevRowIds);
                SampleTargetRowIds(startY, 0, width, width, height, currRowIds);

                for (int row = 0; row < batchHeight; row++)
                {
                    int targetY = startY + row;
                    SampleTargetRowIds(targetY + 1, 0, width, width, height, nextRowIds);

                    int sourceY = Mathf.Min(countyIdMap.Height - 1,
                        (int)((targetY + 0.5f) * countyIdMap.Height / height));
                    int rowOffset = row * width;
                    int runCount = countyIdMap.GetRunCount(sourceY);
                    for (int run = 0; run < runCount; run++)
                    {
                        int id = countyIdMap.GetRunId(sourceY, run);
                        if (!counties.TryGetValue(id, out County county)) continue;

                        int sourceStartX = countyIdMap.GetRunStartX(sourceY, run);
                        int sourceEndX = run + 1 < runCount
                            ? countyIdMap.GetRunStartX(sourceY, run + 1)
                            : countyIdMap.Width;
                        int spanStartX = MapSourceEdgeToTarget(
                            sourceStartX, countyIdMap.Width, width);
                        int spanEndX = MapSourceEdgeToTarget(
                            sourceEndX, countyIdMap.Width, width);
                        for (int x = spanStartX; x < spanEndX; x++)
                        {
                            pixels[rowOffset + x] = GetCountyPixelColor(
                                county, x, targetY, width, height,
                                0, prevRowIds, currRowIds, nextRowIds);
                        }
                    }

                    int[] recycled = prevRowIds;
                    prevRowIds = currRowIds;
                    currRowIds = nextRowIds;
                    nextRowIds = recycled;
                }

                coloredMap.SetPixels32(0, startY, width, batchHeight, pixels);
                yield return null;
            }

            coloredMap.Apply(false, false);
            mapRenderer.material.mainTexture = coloredMap;
        }
        while (fullColorFillRequested);

        fullColorFillRunning = false;
        if (pendingCountyRecolors.Count > 0 && !pendingCountyRecolorRoutineRunning)
            StartCoroutine(RecolorPendingCountiesRoutine());
    }
}
 

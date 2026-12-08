using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.World
{
    /// <summary>
    /// Put this on the same GameObject as the UIDocument (or assign the UIDocument below). It finds one Button for
    /// every unit type in UnitFactory (Commander, Infantry, Engineer, Patrol, Cavalry, Fire, Crossbow, Trebuchet): a
    /// Button whose name OR label is the unit's name, ignoring upper/lower case ("Infantry", or "InfantryButton" as a name).
    ///
    /// Clicking a button spawns ONE unit of that type at a random spot within spawnRadius (10) map pixels of the x, y of
    /// the selected county (Player.selected). The unit is created by ArmyHandler.SpawnUnit and belongs to no army yet.
    /// Its physical GameObject is a copy of a template, and follows the unit's county X/Y on the world X/Z plane
    /// at world height y=6 (see UnitBody).
    ///
    /// Where the template for a unit comes from, first match wins:
    ///   1. an entry in the Templates list below (name = unit name),
    ///   2. an active GameObject in the scene named after the unit (e.g. "Infantry"),
    ///   3. a prefab named after the unit in a Resources folder.
    /// Spawned unit bodies use world y=6 regardless of the template's height. A unit is not spawned if no template is found.
    ///
    /// Don't use this together with GameUI's UnitMenuController: both would react to the same buttons.
    /// </summary>
    public class UnitSpawnButtons : MonoBehaviour
    {
        [Serializable]
        public class Entry
        {
            public string name;
            public GameObject template;
        }

        [SerializeField] private UIDocument uiDocument;
        [Tooltip("How far from the county's center (in map pixels) a new unit can appear.")]
        [SerializeField] private float spawnRadius = ArmyHandler.DefaultSpawnRadius;
        [Tooltip("Optional. Unit name -> the GameObject to copy. Unlisted units use a scene object or Resources prefab with the unit's name.")]
        public List<Entry> templates = new List<Entry>();

        private readonly List<KeyValuePair<Button, Action>> bound = new List<KeyValuePair<Button, Action>>();
        private readonly HashSet<string> reported = new HashSet<string>();
        private Transform container;
        private bool isBound;

        // ------------------------------------------------------------------
        // Setup
        // ------------------------------------------------------------------

        private void OnEnable()
        {
            // The UIDocument may not have built its elements yet; Start tries again if so.
            Bind(false);
        }

        private void Start()
        {
            Bind(true);
        }

        private void OnDisable()
        {
            foreach (KeyValuePair<Button, Action> pair in bound)
            {
                pair.Key.clicked -= pair.Value;
            }
            bound.Clear();
            isBound = false;
        }

        private void Bind(bool report)
        {
            if (isBound || !isActiveAndEnabled) return;

            VisualElement root = GetRoot(report);
            if (root == null) return;
            if (!report && root.childCount == 0) return;   // not built yet

            isBound = true;

            List<Button> buttons = root.Query<Button>().ToList();
            List<string> missing = new List<string>();

            foreach (string type in UnitFactory.Names)
            {
                Button button = FindButton(buttons, type);
                if (button == null)
                {
                    missing.Add(type);
                    continue;
                }

                string captured = type;
                Action handler = () => Spawn(captured);
                button.clicked += handler;
                bound.Add(new KeyValuePair<Button, Action>(button, handler));
            }

            if (!report) return;

            if (missing.Count == 0)
            {
                Debug.Log($"UnitSpawnButtons: found all {bound.Count} unit buttons.");
                return;
            }

            StringBuilder names = new StringBuilder();
            foreach (Button b in buttons)
            {
                if (names.Length > 0) names.Append(", ");
                names.Append("'").Append(string.IsNullOrEmpty(b.name) ? b.text : b.name).Append("'");
            }
            Debug.LogWarning($"UnitSpawnButtons: no button for {string.Join(", ", missing)}. Name or label a Button after the unit. " +
                             $"Buttons in the UIDocument: {names}.");
        }

        private VisualElement GetRoot(bool report)
        {
            if (uiDocument == null)
                uiDocument = GetComponent<UIDocument>();

            if (uiDocument == null)
            {
                GameObject menu = GameObject.Find("MainMenu");
                if (menu != null)
                    uiDocument = menu.GetComponent<UIDocument>();
            }

            if (uiDocument == null)
            {
                if (report)
                    Debug.LogError("UnitSpawnButtons: no UIDocument. Assign one in the Inspector, or put this script on the UIDocument's GameObject.");
                return null;
            }

            return uiDocument.rootVisualElement;
        }

        private static bool Same(string a, string b)
        {
            return a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static Button FindButton(List<Button> buttons, string type)
        {
            foreach (Button b in buttons)
            {
                if (Same(b.name, type) || Same(b.text, type) || Same(b.name, type + "Button")) return b;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Spawning
        // ------------------------------------------------------------------

        private void Spawn(string type)
        {
            County at = Player.selected;
            if (!Player.CanControl(at))
            {
                Debug.LogWarning("UnitSpawnButtons: select one of your own counties first.");
                return;
            }

            Spawn(type, at, null, true);
        }

        public void SpawnFromNetwork(string type, County at, Vector2 position)
        {
            Spawn(type, at, position, false);
        }

        private bool Spawn(string type, County at, Vector2? networkPosition, bool sendToServer)
        {
            if (!Player.CanControl(at) && sendToServer)
            {
                Debug.LogWarning("UnitSpawnButtons: you can only deploy units to your own counties.");
                return false;
            }

            GameObject template = FindTemplate(type);
            if (template == null)
            {
                if (reported.Add(type))
                    Debug.LogError($"UnitSpawnButtons: no GameObject to copy for '{type}'. Add an entry to Templates, name a GameObject in the scene '{type}', " +
                                   "or put a prefab with that name in a Resources folder.");
                return false;
            }

            string key;
            Vector2 spawnPosition;
            Units unit;
            if (networkPosition.HasValue)
            {
                unit = ArmyHandler.SpawnUnit(type, at, 0f, out key);
                if (unit != null) unit.SetCoordinates(networkPosition.Value.x, networkPosition.Value.y);
                spawnPosition = networkPosition.Value;
            }
            else
            {
                unit = ArmyHandler.SpawnUnit(type, at, spawnRadius, out key);
                spawnPosition = unit != null ? new Vector2(unit.X, unit.Y) : Vector2.zero;
            }
            if (unit == null) return false;

            // The physical GameObject: a copy of the template, which then follows the unit on the map's X/Z plane.
            Vector3 position = UnitBody.ToWorldPosition(spawnPosition.x, spawnPosition.y);
            GameObject body = Instantiate(template, position, template.transform.rotation, Container());
            body.name = key;
            foreach (Collider unitCollider in body.GetComponentsInChildren<Collider>(true))
                unitCollider.enabled = false;
            unit.GO = body;
            UnitsStatics.ApplySideMaterial(body, at.side);
            body.SetActive(true);   // a scene object used as a template may be switched off

            UnitBody follower = body.GetComponent<UnitBody>();
            if (follower == null) follower = body.AddComponent<UnitBody>();
            follower.Bind(unit);

            Debug.Log($"UnitSpawnButtons: spawned {key} at ({unit.X:F1}, {unit.Y:F1}), near {at.name} ({at.x:F1}, {at.y:F1}).");

            if (sendToServer)
            {
                MultiplayerClient.SendAction(new MultiplayerPacket
                {
                    type = "deploy unit",
                    unitType = type,
                    spawnMode = "independent",
                    countyId = at.id,
                    x = spawnPosition.x,
                    y = spawnPosition.y
                });
            }
            return true;
        }

        private GameObject FindTemplate(string type)
        {
            foreach (Entry entry in templates)
            {
                if (entry != null && entry.template != null && Same(entry.name, type)) return entry.template;
            }

            GameObject inScene = GameObject.Find(type);
            if (inScene != null) return inScene;

            return Resources.Load<GameObject>(type);
        }

        // Keeps the Hierarchy tidy: every spawned unit goes under one empty GameObject.
        private Transform Container()
        {
            if (container == null) container = new GameObject("Spawned Units").transform;
            return container;
        }
    }
}

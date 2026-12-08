using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Cty.World;
using Unity.Burst.Intrinsics;

namespace Cty.Handler
{
    /// <summary>
    /// Call CountyHandler.ProcessCounty(county) every time the player left-clicks a county.
    /// On a double click it:
    ///   - shows a red dot at the county's center (County.x / County.y) on the screen, and
    ///   - fills the ListView named "countyAttributes" with the county's name, population, grain,
    ///     an Army Actions dropdown and the armies stationed there.
    ///
    /// If your own code already detects double clicks, call CountyHandler.ShowCounty(county) instead.
    /// </summary>
    public class CountyHandler : MonoBehaviour
    {
        static private CountyHandler instance;
        static private VisualElement root = null;
        static private ListView countyAttributes;

        [Header("Red dot placement")]
        [Tooltip("The quad that displays the map. If empty, the GameObject named below is used.")]
        public Transform mapQuad;
        public string mapQuadName = "Empty";
        [Tooltip("The camera that renders the map. If empty, Camera.main is used.")]
        public Camera mapCamera;
        public float dotSize = 12f;

        [Header("Double click")]
        [Tooltip("Max seconds between two clicks on the same county.")]
        public float doubleClickTime = 0.3f;

        // Raised when the player picks an option in the Army Actions dropdown.
        public static event System.Action<County, string> ArmyActionSelected;

        static readonly List<string> ArmyActions = new List<string> {
            "Defense 1", "Defense 2", "Defense 3", "Defense 4", "Defense 5"
        };

        enum RowKind { Text, Actions, Army }

        class Row
        {
            public RowKind Kind;
            public string Text;
            public bool Bold;
            public Army Army;
        }

        readonly List<Row> rows = new List<Row>();
        // The action picked for each county, so the dropdown remembers it.
        static readonly Dictionary<County, string> chosenAction = new Dictionary<County, string>();

        VisualElement dot;
        County selected;
        County lastClicked;
        float lastClickTime;

        void Awake()
        {
            instance = this;
        }

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            root = GameObject.Find("MainMenu").GetComponent<UIDocument>().rootVisualElement;

            if (mapCamera == null) mapCamera = Camera.main;
            if (mapQuad == null)
            {
                GameObject go = GameObject.Find(mapQuadName);
                if (go != null) mapQuad = go.transform;
            }

            SetUpList();
            SetUpDot();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        // Update is called once per frame
        void Update()
        {
            // Keep the dot on the county if the camera moves or the window is resized.
            if (selected != null) PositionDot();
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        /// <summary>Call on every left click on a county. Shows the county when it is a double click.</summary>
        public static void ProcessCounty(County C)
        {
            if (instance == null)
            {
                Debug.LogError("CountyHandler: no CountyHandler is active in the scene.");
                return;
            }
            instance.HandleClick(C);
        }

        /// <summary>Shows the county's dot and attributes immediately, without double click detection.</summary>
        public static void ShowCounty(County C)
        {
            if (instance == null)
            {
                Debug.LogError("CountyHandler: no CountyHandler is active in the scene.");
                return;
            }
            instance.Display(C);
        }

        /// <summary>Hides the dot and empties the attributes list.</summary>
        public static void HideCounty()
        {
            if (instance != null) instance.Clear();
        }

        // ------------------------------------------------------------------
        // Double click handling
        // ------------------------------------------------------------------
        void HandleClick(County C)
        {
            if (!Player.CanControl(C))
            {
                lastClicked = null;
                return;
            }

            float now = Time.unscaledTime;
            bool isDoubleClick = C == lastClicked && now - lastClickTime <= doubleClickTime;

            if (isDoubleClick)
            {
                lastClicked = null;   // a third click starts a new sequence
                Display(C);
            }
            else
            {
                lastClicked = C;
                lastClickTime = now;
            }
        }

        // ------------------------------------------------------------------
        // Attributes list
        // ------------------------------------------------------------------
        void SetUpList()
        {
            countyAttributes = root.Q<ListView>("countyAttributes");
            if (countyAttributes == null)
            {
                Debug.LogWarning("CountyHandler: no ListView named 'countyAttributes' in the UI Document, so one was created.");
                countyAttributes = new ListView { name = "countyAttributes" };
                IStyle s = countyAttributes.style;
                s.position = Position.Absolute;
                s.top = 8;
                s.right = 8;
                s.width = 300;
                s.height = 280;
                s.backgroundColor = new Color(0.15f, 0.15f, 0.15f, 0.9f);
                root.Add(countyAttributes);
            }

            countyAttributes.selectionType = SelectionType.None;
            countyAttributes.fixedItemHeight = 28;
            countyAttributes.makeItem = MakeRow;
            countyAttributes.bindItem = BindRow;
            countyAttributes.itemsSource = rows;
        }

        VisualElement MakeRow()
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.paddingLeft = 6;
            row.style.paddingRight = 6;

            Label label = new Label { name = "text" };
            row.Add(label);

            DropdownField dropdown = new DropdownField(ArmyActions, 0) { name = "actions" };
            dropdown.style.flexGrow = 1;
            dropdown.style.marginLeft = 6;
            dropdown.RegisterValueChangedCallback(evt =>
            {
                if (selected == null) return;
                chosenAction[selected] = evt.newValue;
                ArmyActionSelected?.Invoke(selected, evt.newValue);
            });
            row.Add(dropdown);

            return row;
        }

        void BindRow(VisualElement element, int index)
        {
            Row row = rows[index];
            Label label = element.Q<Label>("text");
            DropdownField dropdown = element.Q<DropdownField>("actions");

            label.text = row.Text;
            label.style.unityFontStyleAndWeight = row.Bold ? FontStyle.Bold : FontStyle.Normal;

            // Rows are recycled, so set the dropdown's visibility and value every time.
            bool isActions = row.Kind == RowKind.Actions;
            dropdown.style.display = isActions ? DisplayStyle.Flex : DisplayStyle.None;
            if (isActions)
            {
                string value;
                if (selected == null || !chosenAction.TryGetValue(selected, out value)) value = ArmyActions[0];
                dropdown.SetValueWithoutNotify(value);
            }
        }

        void Display(County C)
        {
            if (!Player.CanControl(C))
            {
                Clear();
                return;
            }
            selected = C;

            rows.Clear();
            rows.Add(new Row { Kind = RowKind.Text, Text = string.IsNullOrEmpty(C.name) ? "(unnamed county)" : C.name, Bold = true });
            rows.Add(new Row { Kind = RowKind.Text, Text = $"Population: {C.Population:N0}" });

            float grain = C.Grain / 100f * C.Population;
            rows.Add(new Row { Kind = RowKind.Text, Text = $"Grain: {grain:#,0.##}" });

            rows.Add(new Row { Kind = RowKind.Actions, Text = "Army Actions:" });

            rows.Add(new Row { Kind = RowKind.Text, Text = "Armies stationed:", Bold = true });
            if (C.Armies == null || C.Armies.Count == 0)
            {
                rows.Add(new Row { Kind = RowKind.Text, Text = "None" });
            }
            else
            {
                bool hasOwnArmy = false;
                foreach (Army army in C.Armies)
                {
                    if (army == null || army.Side != Player.Side) continue;
                    rows.Add(new Row { Kind = RowKind.Army, Text = ArmyLabel(army), Army = army });
                    hasOwnArmy = true;
                }
                if (!hasOwnArmy) rows.Add(new Row { Kind = RowKind.Text, Text = "None" });
            }

            countyAttributes.Rebuild();
            PositionDot();
        }

        void Clear()
        {
            selected = null;
            rows.Clear();
            if (countyAttributes != null) countyAttributes.Rebuild();
            if (dot != null) dot.style.display = DisplayStyle.None;
        }

        // Change this once the Army class exists (e.g. $"{army.Name} ({army.Size})").
        static string ArmyLabel(Army army)
        {
            return army != null ? army.ToString() : "(missing army)";
        }

        // ------------------------------------------------------------------
        // Red dot
        // ------------------------------------------------------------------
        void SetUpDot()
        {
            dot = new VisualElement { name = "countyDot" };
            IStyle s = dot.style;
            s.position = Position.Absolute;
            s.width = dotSize;
            s.height = dotSize;
            s.backgroundColor = Color.red;
            s.borderTopLeftRadius = dotSize / 2f;
            s.borderTopRightRadius = dotSize / 2f;
            s.borderBottomLeftRadius = dotSize / 2f;
            s.borderBottomRightRadius = dotSize / 2f;
            s.display = DisplayStyle.None;
            dot.pickingMode = PickingMode.Ignore;   // never blocks clicks on the map
            root.Add(dot);
        }

        // County.x / County.y are pixel coordinates in the id map (origin bottom-left). Convert:
        // pixel -> UV -> point on the quad -> screen point -> UI Toolkit panel position.
        void PositionDot()
        {
            if (dot == null || selected == null) return;

            if (mapQuad == null || mapCamera == null || root.panel == null ||
                WorldHandler.idMapWidth <= 0 || WorldHandler.idMapHeight <= 0)
            {
                dot.style.display = DisplayStyle.None;
                return;
            }

            float u = selected.x / WorldHandler.idMapWidth;
            float v = selected.y / WorldHandler.idMapHeight;

            // A Unity Quad spans -0.5..0.5 in local X/Y, with UVs 0..1.
            Vector3 world = mapQuad.TransformPoint(new Vector3(u - 0.5f, v - 0.5f, 0f));
            Vector3 screen = mapCamera.WorldToScreenPoint(world);

            // Hide the dot if the county is behind the camera or outside the camera's viewport.
            if (screen.z < 0f || !mapCamera.pixelRect.Contains(screen))
            {
                dot.style.display = DisplayStyle.None;
                return;
            }

            // Screen space is bottom-up, UI Toolkit is top-down.
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            Vector2 local = root.WorldToLocal(panelPos);

            dot.style.left = local.x - dotSize / 2f;
            dot.style.top = local.y - dotSize / 2f;
            dot.style.display = DisplayStyle.Flex;
        }
    }
}

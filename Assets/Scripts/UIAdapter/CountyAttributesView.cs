using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.World
{
    /// <summary>
    /// The county info panel. Call DisplayCounty(county) when a county is selected (null clears the panel).
    ///
    /// Elements it looks for in the UI Document (names are case sensitive):
    ///   countyAttributes       ListView  - the panel itself. An Army dropdown, a "Send To Army" button and a status line
    ///                                      are added right under it.
    ///   createArmy             Button    - opens ArmyCreationMenu
    ///   ArmyCreationMenu       element   - holds TextField ArmyCreationName, Buttons ArmyCreateConfirm / ArmyCreateCancel
    ///   createRoute            Button    - opens RouteCreationMenu and turns route selection on
    ///   RouteCreationMenu      element   - holds TextField RouteCreationName; Buttons RouteCreationCancel / RouteCreationEnd /
    ///                                      RouteCreationConfirm
    /// Anything that is missing is reported in the Console (once, from Start) and skipped; it no longer stops the
    /// rest of the panel from working.
    ///
    /// Keep only ONE script that fills the countyAttributes ListView (this one or CountyHandler), because they would
    /// replace each other's rows.
    /// </summary>
    public class CountyAttributesView : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [Tooltip("Seconds between refreshes of the county on show (population, grain, armies). 0 = only when DisplayCounty is called.")]
        [SerializeField] private float refreshSeconds = 0.5f;

        private ListView countyAttributes;
        private readonly List<string> attributeItems = new List<string>();
        private readonly List<string> newItems = new List<string>();
        private County shownCounty;
        private float refreshTimer;
        private bool bound;

        private VisualElement armyControls;
        private DropdownField armyDropdown;
        private Button sendToArmyButton;
        private Label statusLabel;

        private VisualElement armyCreationMenu;
        private TextField armyCreationName;
        private Button createArmyButton;
        private Button armyCreateConfirm;
        private Button armyCreateCancel;

        private VisualElement routeCreationMenu;
        private TextField routeCreationName;
        private Button routeMenuOpen;
        private Button routeCreationCancel;
        private Button routeCreationEnd;
        private Button routeCreationConfirm;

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
            Unbind();
        }

        private void Bind(bool report)
        {
            if (bound || !isActiveAndEnabled) return;

            VisualElement root = GetRoot(report);
            if (root == null) return;
            if (!report && root.childCount == 0) return;   // not built yet

            bound = true;

            BindArmyCreation(root, report);
            BindRouteCreation(root, report);
            BindList(root, report);

            ArmyHandler.ArmiesChanged += OnArmiesChanged;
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
                    Debug.LogError("CountyAttributesView: no UIDocument. Assign one in the Inspector, or put this script on the UIDocument's GameObject.");
                return null;
            }

            return uiDocument.rootVisualElement;
        }

        private void Unbind()
        {
            if (!bound) return;
            bound = false;

            ArmyHandler.ArmiesChanged -= OnArmiesChanged;

            if (createArmyButton != null) createArmyButton.clicked -= OpenArmyCreationMenu;
            if (armyCreateConfirm != null) armyCreateConfirm.clicked -= ConfirmArmyCreation;
            if (armyCreateCancel != null) armyCreateCancel.clicked -= CancelArmyCreation;

            if (routeMenuOpen != null) routeMenuOpen.clicked -= OnCreateRoute;
            if (routeCreationCancel != null) routeCreationCancel.clicked -= OnRouteCreationCancel;
            if (routeCreationEnd != null) routeCreationEnd.clicked -= OnRouteCreationEnd;
            if (routeCreationConfirm != null) routeCreationConfirm.clicked -= OnRouteCreationConfirm;

            if (sendToArmyButton != null) sendToArmyButton.clicked -= OnSendToArmyClicked;
        }

        // ------------------------------------------------------------------
        // The county list
        // ------------------------------------------------------------------

        private void BindList(VisualElement root, bool report)
        {
            countyAttributes = root.Q<ListView>("countyAttributes");
            if (countyAttributes == null)
            {
                if (report)
                    Debug.LogError("CountyAttributesView: no ListView named 'countyAttributes' in the UIDocument on '" + uiDocument.name + "'.");
                return;
            }

            ApplyListBinding();
            CreateArmyControls();
        }

        private void ApplyListBinding()
        {
            countyAttributes.makeItem = () =>
            {
                Label label = new Label();

                label.style.color = Color.white;
                label.style.fontSize = 22;
                label.style.unityFontStyleAndWeight = FontStyle.Bold;

                return label;
            };

            countyAttributes.bindItem = (element, index) =>
            {
                Label label = element as Label;
                if (label != null && index >= 0 && index < attributeItems.Count)
                    label.text = attributeItems[index];
            };

            countyAttributes.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            countyAttributes.itemsSource = attributeItems;
        }

        public void DisplayCounty(County county)
        {
            Bind(true);

            if (countyAttributes == null)
            {
                Debug.LogError("CountyAttributesView: The ListView is not initialized.");
                return;
            }

            if (!ReferenceEquals(shownCounty, county))
                SetStatus("");

            shownCounty = county;
            Redisplay(true);
        }

        // Rebuilds the rows for the county on show. Unless 'force' is set, the list is only touched if a row changed,
        // so a refresh doesn't reset the scroll position.
        private void Redisplay(bool force)
        {
            if (countyAttributes == null) return;

            // Another script (CountyHandler) may have replaced the ListView's rows: take them back.
            if (!ReferenceEquals(countyAttributes.itemsSource, attributeItems))
            {
                ApplyListBinding();
                force = true;
            }

            BuildLines(shownCounty, newItems);

            if (force || !SameLines(newItems, attributeItems))
            {
                attributeItems.Clear();
                attributeItems.AddRange(newItems);
                countyAttributes.Rebuild();
            }

            RefreshArmyDropdown();
        }

        private static bool SameLines(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static void BuildLines(County county, List<string> lines)
        {
            lines.Clear();
            if (county == null) return;

            // Basic county information
            lines.Add($"Name: {county.name}");
            lines.Add($"Population: {county.Population.ToString("N0", CultureInfo.InvariantCulture)}");
            lines.Add($"Grain: {county.Grain}");

            // Truncate Area to 2 decimal places instead of rounding.
            float truncatedArea = Mathf.Floor(county.Area * 100f) / 100f;
            lines.Add($"Area: {truncatedArea.ToString("F2", CultureInfo.InvariantCulture)}");

            // Every army standing here, with its units counted by type.
            for (int i = 0; i < county.Armies.Count; i++)
            {
                Army army = county.Armies[i];
                if (army == null) continue;

                lines.Add(army.Name);
                lines.Add("--- Units ---");

                List<Army.UnitCount> counts = army.Summary();
                if (counts.Count == 0)
                {
                    lines.Add("No units");
                    continue;
                }

                foreach (Army.UnitCount c in counts)
                {
                    lines.Add(c.Dead > 0
                        ? $"{c.Type}: {c.Alive} ({c.Dead} dead)"
                        : $"{c.Type}: {c.Alive}");
                }
            }
        }

        private void Update()
        {
            if (!bound || shownCounty == null || refreshSeconds <= 0f) return;

            refreshTimer += Time.unscaledDeltaTime;
            if (refreshTimer < refreshSeconds) return;
            refreshTimer = 0f;

            Redisplay(false);
        }

        private void OnArmiesChanged()
        {
            Redisplay(false);
        }

        // ------------------------------------------------------------------
        // Army dropdown and Send To Army
        // ------------------------------------------------------------------

        private void CreateArmyControls()
        {
            // Remove existing controls if they were already created.
            if (armyControls != null) armyControls.RemoveFromHierarchy();
            if (statusLabel != null) statusLabel.RemoveFromHierarchy();
            if (sendToArmyButton != null) sendToArmyButton.clicked -= OnSendToArmyClicked;

            armyControls = new VisualElement();

            armyControls.style.flexDirection = FlexDirection.Row;
            armyControls.style.alignItems = Align.Center;
            armyControls.style.marginTop = 10;

            // Create dropdown.
            armyDropdown = new DropdownField("Army");
            armyDropdown.name = "armyDropdown";

            armyDropdown.style.flexGrow = 1;
            armyDropdown.style.color = Color.white;
            armyDropdown.style.fontSize = 18;

            // Create button.
            sendToArmyButton = new Button();
            sendToArmyButton.text = "Send To Army";

            sendToArmyButton.style.fontSize = 18;
            sendToArmyButton.style.color = Color.white;
            sendToArmyButton.clicked += OnSendToArmyClicked;

            armyControls.Add(armyDropdown);
            armyControls.Add(sendToArmyButton);

            // Says what happened when Send To Army is pressed.
            statusLabel = new Label();
            statusLabel.style.color = Color.white;
            statusLabel.style.fontSize = 16;
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
            statusLabel.style.marginTop = 4;

            // Insert controls immediately after the ListView.
            VisualElement parent = countyAttributes.parent;
            if (parent != null)
            {
                int index = parent.IndexOf(countyAttributes);
                parent.Insert(index + 1, armyControls);
                parent.Insert(index + 2, statusLabel);
            }

            RefreshArmyDropdown();
        }

        // Populate dropdown using ArmyPairs dictionary keys.
        public void RefreshArmyDropdown()
        {
            if (armyDropdown == null)
                return;

            List<string> keys = new List<string>();

            if (ArmyHandler.ArmyPairs != null)
            {
                foreach (string key in ArmyHandler.ArmyPairs.Keys)
                {
                    keys.Add(key);
                }
            }

            string previousSelection = armyDropdown.value;

            // Only touch the choices when they changed, so a refresh doesn't disturb an open dropdown.
            List<string> current = armyDropdown.choices;
            if (current == null || !SameLines(keys, current))
                armyDropdown.choices = keys;

            if (keys.Count > 0)
            {
                armyDropdown.SetValueWithoutNotify(
                    keys.Contains(previousSelection)
                        ? previousSelection
                        : keys[0]
                );
            }
            else
            {
                armyDropdown.SetValueWithoutNotify(null);
            }
        }

        private void SetStatus(string text)
        {
            if (statusLabel != null) statusLabel.text = text;
        }

        // Sends the selected county's own army (County.central) to the army picked in the dropdown.
        private void OnSendToArmyClicked()
        {
            County county = Player.selected;
            if (county == null)
            {
                SetStatus("Select a county first.");
                return;
            }

            string key = armyDropdown != null ? armyDropdown.value : null;
            Army target;
            if (string.IsNullOrEmpty(key) || !ArmyHandler.ArmyPairs.TryGetValue(key, out target))
            {
                SetStatus("Pick an army to send to.");
                return;
            }

            // The county's army only exists on the map (and can be sent) once it is registered in ArmyHandler.
            Army sender = ArmyHandler.EnsureCentral(county);
            if (ReferenceEquals(sender, target))
            {
                SetStatus("An army can't be sent to itself.");
                return;
            }

            SendToArmy order = SendToArmy.Send(sender, target);
            SetStatus(order != null
                ? $"Sent '{sender.Name}' to '{target.Name}'."
                : $"Couldn't send '{sender.Name}' to '{target.Name}'. The Console says why.");

            Redisplay(false);
        }

        // ------------------------------------------------------------------
        // Army creation menu
        // ------------------------------------------------------------------

        private void BindArmyCreation(VisualElement root, bool report)
        {
            armyCreationMenu = root.Q<VisualElement>("ArmyCreationMenu");

            if (armyCreationMenu == null)
            {
                if (report) Debug.LogError("CountyAttributesView: 'ArmyCreationMenu' not found.");
                createArmyButton = null;
                armyCreateConfirm = null;
                armyCreateCancel = null;
                armyCreationName = null;
                return;
            }

            // Search INSIDE ArmyCreationMenu to avoid duplicate-name conflicts.
            armyCreationName = armyCreationMenu.Q<TextField>("ArmyCreationName");
            armyCreateConfirm = armyCreationMenu.Q<Button>("ArmyCreateConfirm");
            armyCreateCancel = armyCreationMenu.Q<Button>("ArmyCreateCancel");

            // Find the Create Army button.
            createArmyButton = root.Q<Button>("createArmy");

            if (report)
            {
                if (armyCreationName == null) Debug.LogError("CountyAttributesView: 'ArmyCreationName' not found in ArmyCreationMenu.");
                if (armyCreateConfirm == null) Debug.LogError("CountyAttributesView: 'ArmyCreateConfirm' not found in ArmyCreationMenu.");
                if (armyCreateCancel == null) Debug.LogError("CountyAttributesView: 'ArmyCreateCancel' not found in ArmyCreationMenu.");
                if (createArmyButton == null) Debug.LogError("CountyAttributesView: 'createArmy' button not found.");
            }

            // Hide menu initially.
            armyCreationMenu.style.display = DisplayStyle.None;

            // Connect buttons.
            if (createArmyButton != null) createArmyButton.clicked += OpenArmyCreationMenu;
            if (armyCreateConfirm != null) armyCreateConfirm.clicked += ConfirmArmyCreation;
            if (armyCreateCancel != null) armyCreateCancel.clicked += CancelArmyCreation;
        }

        // CREATE ARMY BUTTON
        private void OpenArmyCreationMenu()
        {
            armyCreationMenu.style.display = DisplayStyle.Flex;

            if (armyCreationName != null)
            {
                armyCreationName.value = "";
                armyCreationName.Focus();
            }
        }

        // CANCEL BUTTON
        private void CancelArmyCreation()
        {
            if (armyCreationName != null) armyCreationName.value = "";

            armyCreationMenu.style.display = DisplayStyle.None;
        }

        // CONFIRM BUTTON
        private void ConfirmArmyCreation()
        {
            string armyName = armyCreationName != null ? armyCreationName.value : "";

            if (string.IsNullOrWhiteSpace(armyName))
            {
                Debug.LogWarning("Army name cannot be empty!");
                if (armyCreationName != null) armyCreationName.Focus();
                return;
            }

            County county = Player.selected;
            if (county == null)
            {
                Debug.LogWarning("Select the county the army should start in first.");
                return;
            }

            // The army starts in the selected county, so it shows up in that county's list.
            // Create returns null (and says why in the Console) if the name is already used.
            Army army = ArmyHandler.Create(armyName, county.side, county);
            if (army == null) return;

            // Close menu.
            if (armyCreationName != null) armyCreationName.value = "";
            armyCreationMenu.style.display = DisplayStyle.None;

            Redisplay(false);
        }

        // ------------------------------------------------------------------
        // Route creation menu
        // ------------------------------------------------------------------

        private void BindRouteCreation(VisualElement root, bool report)
        {
            routeMenuOpen = root.Q<Button>("createRoute");
            routeCreationCancel = root.Q<Button>("RouteCreationCancel");
            routeCreationEnd = root.Q<Button>("RouteCreationEnd");
            routeCreationConfirm = root.Q<Button>("RouteCreationConfirm");
            routeCreationMenu = root.Q<VisualElement>("RouteCreationMenu");

            routeCreationName = routeCreationMenu != null
                ? routeCreationMenu.Q<TextField>("RouteCreationName")
                : root.Q<TextField>("RouteCreationName");

            if (report && routeCreationMenu == null)
                Debug.LogError("CountyAttributesView: 'RouteCreationMenu' not found.");

            if (routeMenuOpen != null) routeMenuOpen.clicked += OnCreateRoute;
            if (routeCreationCancel != null) routeCreationCancel.clicked += OnRouteCreationCancel;
            if (routeCreationEnd != null) routeCreationEnd.clicked += OnRouteCreationEnd;
            if (routeCreationConfirm != null) routeCreationConfirm.clicked += OnRouteCreationConfirm;
        }

        private void HideRouteMenu()
        {
            if (routeCreationMenu != null) routeCreationMenu.style.display = DisplayStyle.None;
        }

        private void OnRouteCreationCancel()
        {
            HideRouteMenu();
        }

        private void OnRouteCreationEnd()
        {
            HideRouteMenu();
            Player.RouteSelection = false;
            Player.RouteSel.Clear();
        }

        private void OnRouteCreationConfirm()
        {
            HideRouteMenu();

            Player.RouteSelection = false;

            string routeName = routeCreationName != null ? routeCreationName.value : "";
            RouteHandler.Add(routeName, Player.RouteSel);
        }

        private void OnCreateRoute()
        {
            if (routeCreationMenu != null)
            {
                if (routeCreationMenu.style.display == DisplayStyle.None) routeCreationMenu.style.display = DisplayStyle.Flex;
                else routeCreationMenu.style.display = DisplayStyle.None;
            }
            Player.RouteSelection = true;
        }
    }
}


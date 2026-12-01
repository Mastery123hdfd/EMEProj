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
    ///   countyAttributes       ListView  - the county information panel.
    ///   sendFromArmy           DropdownField - source army for Send To Army.
    ///   sendToArmy             DropdownField - destination army for Send To Army.
    ///   SendToArmyButton       Button    - sends the selected source army to the destination.
    ///   sendToArmyStatus       Label     - result of the last send command.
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

        private DropdownField sendFromArmyDropdown;
        private DropdownField sendToArmyDropdown;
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
            if (sendFromArmyDropdown != null) sendFromArmyDropdown.UnregisterValueChangedCallback(OnSendFromArmyChanged);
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
            CreateArmyControls(root, report);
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

        private void CreateArmyControls(VisualElement root, bool report)
        {
            sendFromArmyDropdown = root.Q<DropdownField>("sendFromArmy");
            sendToArmyDropdown = root.Q<DropdownField>("sendToArmy");
            sendToArmyButton = root.Q<Button>("SendToArmyButton");
            statusLabel = root.Q<Label>("sendToArmyStatus");

            if (report)
            {
                if (sendFromArmyDropdown == null) Debug.LogError("CountyAttributesView: 'sendFromArmy' DropdownField not found.");
                if (sendToArmyDropdown == null) Debug.LogError("CountyAttributesView: 'sendToArmy' DropdownField not found.");
                if (sendToArmyButton == null) Debug.LogError("CountyAttributesView: 'SendToArmyButton' not found.");
                if (statusLabel == null) Debug.LogError("CountyAttributesView: 'sendToArmyStatus' Label not found.");
            }

            if (sendToArmyButton != null) sendToArmyButton.clicked += OnSendToArmyClicked;
            if (sendFromArmyDropdown != null) sendFromArmyDropdown.RegisterValueChangedCallback(OnSendFromArmyChanged);

            RefreshArmyDropdown();
        }

        // Populate both dropdowns using registered armies; the destination excludes the selected source.
        public void RefreshArmyDropdown()
        {
            List<string> keys = new List<string>();
            foreach (string key in ArmyHandler.ArmyPairs.Keys) keys.Add(key);

            if (sendFromArmyDropdown != null)
            {
                string previousSource = sendFromArmyDropdown.value;
                SetChoices(sendFromArmyDropdown, keys);
                string source = keys.Contains(previousSource) ? previousSource : DefaultSource(keys);
                sendFromArmyDropdown.SetValueWithoutNotify(source);
            }

            if (sendToArmyDropdown != null)
            {
                List<string> targets = new List<string>();
                foreach (string key in keys)
                {
                    if (sendFromArmyDropdown == null || key != sendFromArmyDropdown.value)
                        targets.Add(key);
                }

                string previousTarget = sendToArmyDropdown.value;
                SetChoices(sendToArmyDropdown, targets);
                sendToArmyDropdown.SetValueWithoutNotify(
                    targets.Contains(previousTarget) ? previousTarget : targets.Count > 0 ? targets[0] : null);
            }

            if (sendToArmyButton != null)
            {
                Army source;
                bool canSend = sendFromArmyDropdown != null &&
                    sendToArmyDropdown != null &&
                    !string.IsNullOrEmpty(sendFromArmyDropdown.value) &&
                    ArmyHandler.ArmyPairs.TryGetValue(sendFromArmyDropdown.value, out source) &&
                    source.AliveCount > 0 &&
                    sendToArmyDropdown.choices != null &&
                    sendToArmyDropdown.choices.Count > 0;
                sendToArmyButton.SetEnabled(canSend);
            }
        }

        private static void SetChoices(DropdownField dropdown, List<string> choices)
        {
            if (dropdown.choices == null || !SameLines(choices, dropdown.choices))
                dropdown.choices = choices;
        }

        private static string DefaultSource(List<string> keys)
        {
            County county = Player.selected;
            if (county != null)
            {
                foreach (Army army in county.Armies)
                {
                    if (army == null || army.AliveCount == 0) continue;
                    foreach (string key in keys)
                    {
                        if (ArmyHandler.ArmyPairs.TryGetValue(key, out Army registered) &&
                            ReferenceEquals(registered, army))
                            return key;
                    }
                }
            }

            foreach (string key in keys)
            {
                if (ArmyHandler.ArmyPairs[key].AliveCount > 0) return key;
            }
            return keys.Count > 0 ? keys[0] : null;
        }

        private void OnSendFromArmyChanged(ChangeEvent<string> evt)
        {
            RefreshArmyDropdown();
        }

        private void SetStatus(string text)
        {
            if (statusLabel != null) statusLabel.text = text;
        }

        // Sends the selected source army to the selected destination.
        private void OnSendToArmyClicked()
        {
            string sourceKey = sendFromArmyDropdown != null ? sendFromArmyDropdown.value : null;
            string targetKey = sendToArmyDropdown != null ? sendToArmyDropdown.value : null;
            Army sender;
            Army target;
            if (string.IsNullOrEmpty(sourceKey) || !ArmyHandler.ArmyPairs.TryGetValue(sourceKey, out sender))
            {
                SetStatus("Pick a source army.");
                return;
            }
            if (string.IsNullOrEmpty(targetKey) || !ArmyHandler.ArmyPairs.TryGetValue(targetKey, out target))
            {
                SetStatus("Pick a destination army.");
                return;
            }
            if (ReferenceEquals(sender, target))
            {
                SetStatus("An army can't be sent to itself.");
                return;
            }

            SendToArmy order = SendToArmy.Send(sender, target);
            SetStatus(order != null
                ? $"Sent '{sender.Name}' to '{target.Name}'."
                : $"Couldn't send '{sender.Name}' to '{target.Name}'. The Console says why.");

            RefreshArmyDropdown();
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


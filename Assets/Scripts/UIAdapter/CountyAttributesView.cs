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
    ///   countyAttributes       ListView  - the county information panel, with Send To Army controls below it.
    ///   createArmy             Button    - opens ArmyCreationMenu
    ///   ArmyCreationMenu       element   - holds TextField ArmyCreationName, Buttons ArmyCreateConfirm / ArmyCreateCancel
    ///   createRoute            Button    - opens RouteCreationMenu and turns route selection on
    ///   RouteCreationMenu      element   - holds TextField RouteCreationName; Buttons RouteCreateCancel / RouteCreateEnd /
    ///                                      RouteCreateConfirm
    /// Anything that is missing is reported in the Console (once, from Start) and skipped; it no longer stops the
    /// rest of the panel from working.
    ///
    /// Keep only ONE script that fills the countyAttributes ListView (this one or CountyHandler), because they would
    /// replace each other's rows.
    /// </summary>
    public class CountyAttributesView : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;
        [SerializeField] private Texture2D routeMap;
        [Tooltip("Seconds between refreshes of the county on show (population, grain, armies). 0 = only when DisplayCounty is called.")]
        [SerializeField] private float refreshSeconds = 0.5f;

        private ListView countyAttributes;
        private readonly List<string> attributeItems = new List<string>();
        private readonly List<string> newItems = new List<string>();
        private County shownCounty;
        private float refreshTimer;
        private bool bound;
        private ArmyRouteMenusController armyRouteMenus;

        private VisualElement armyControls;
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

        private int color = 0xBCBCBC;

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
            if (root.childCount == 0)
            {
                if (report)
                    Debug.LogWarning("CountyAttributesView: the UI document has not built its visual tree yet; binding will retry.");
                return;
            }

            bound = true;

            BindArmyCreation(root, report);
            BindRouteCreation(root, report);
            BindList(root, report);
            armyRouteMenus = new ArmyRouteMenusController(root, routeMap);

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
            if (armyRouteMenus != null)
            {
                armyRouteMenus.Dispose();
                armyRouteMenus = null;
            }

            if (createArmyButton != null) createArmyButton.clicked -= OpenArmyCreationMenu;
            if (armyCreateConfirm != null) armyCreateConfirm.clicked -= ConfirmArmyCreation;
            if (armyCreateCancel != null) armyCreateCancel.clicked -= CancelArmyCreation;

            if (routeMenuOpen != null) routeMenuOpen.clicked -= OnCreateRoute;
            if (routeCreationCancel != null) routeCreationCancel.clicked -= OnRouteCreationCancel;
            if (routeCreationEnd != null) routeCreationEnd.clicked -= OnRouteCreationEnd;
            if (routeCreationConfirm != null) routeCreationConfirm.clicked -= OnRouteCreationConfirm;

            Player.RouteSelection = false;
            Player.RouteSel.Clear();
            HideRouteMenu();

            if (sendToArmyButton != null) sendToArmyButton.clicked -= OnSendToArmyClicked;
            if (armyControls != null) armyControls.RemoveFromHierarchy();
            armyControls = null;
            sendToArmyDropdown = null;
            sendToArmyButton = null;
            statusLabel = null;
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
            CreateArmyControls(root);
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
            bool canControl = Player.CanControl(shownCounty);
            if (armyControls != null)
                armyControls.style.display = canControl ? DisplayStyle.Flex : DisplayStyle.None;
            if (createArmyButton != null)
                createArmyButton.style.display = canControl ? DisplayStyle.Flex : DisplayStyle.None;
            if (!canControl && armyCreationMenu != null)
                armyCreationMenu.style.display = DisplayStyle.None;

            if (force || !SameLines(newItems, attributeItems))
            {
                attributeItems.Clear();
                attributeItems.AddRange(newItems);
                countyAttributes.Rebuild();
            }

            RefreshArmyDropdown();
            armyControls.style.display = DisplayStyle.None;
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

            lines.Add($"Name: {county.name}");
            float truncatedArea = Mathf.Floor(county.Area * 100f) / 100f;
            lines.Add($"Area: {truncatedArea.ToString("F2", CultureInfo.InvariantCulture)}");
            if (!Player.CanControl(county)) return;

            lines.Add($"Population: {county.Population.ToString("N0", CultureInfo.InvariantCulture)}");
            float availableGrain = county.Grain / 100f * county.Population;
            lines.Add($"Grain: {availableGrain.ToString("N0", CultureInfo.InvariantCulture)}");

            // Every army standing here, with its units counted by type.
            for (int i = 0; i < county.Armies.Count; i++)
            {
                Army army = county.Armies[i];
                if (army == null || !Player.HasSideAssignment || army.Side != Player.Side) continue;

                lines.Add(army.Name);
                lines.Add("--- Units ---");

                List<Army.UnitCount> counts = army.Summary();
                bool hasLivingUnits = false;
                foreach (Army.UnitCount count in counts)
                {
                    if (count.Alive <= 0) continue;
                    hasLivingUnits = true;
                    lines.Add($"{count.Type}: {count.Alive}");
                }

                if (!hasLivingUnits)
                {
                    lines.Add("No living units");
                }
            }
        }

        private void Update()
        {
            if (!bound)
            {
                Bind(false);
                return;
            }

            if (armyRouteMenus != null) armyRouteMenus.Update();
            if (shownCounty == null || refreshSeconds <= 0f) return;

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

        private void CreateArmyControls(VisualElement root)
        {
            if (armyControls != null) armyControls.RemoveFromHierarchy();

            armyControls = new VisualElement();
            armyControls.style.position = Position.Absolute;
            armyControls.style.left = 1410;
            armyControls.style.top = 680;
            armyControls.style.width = 510;
            armyControls.style.height = 72;
            armyControls.style.paddingLeft = 8;
            armyControls.style.paddingRight = 8;
            armyControls.style.backgroundColor = new Color(54f / 255f, 54f / 255f, 54f / 255f);

            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.height = 44;

            sendToArmyDropdown = new DropdownField("To Army");
            sendToArmyDropdown.name = "sendToArmy";
            sendToArmyDropdown.style.flexGrow = 1;
            sendToArmyDropdown.style.color = Color.white;

            sendToArmyButton = new Button();
            sendToArmyButton.name = "SendToArmyButton";
            sendToArmyButton.text = "Send To Army";
            sendToArmyButton.style.width = 160;
            sendToArmyButton.style.height = 40;
            sendToArmyButton.style.color = Color.white;
            sendToArmyButton.clicked += OnSendToArmyClicked;

            statusLabel = new Label();
            statusLabel.name = "sendToArmyStatus";
            statusLabel.style.height = 24;
            statusLabel.style.color = Color.white;
            statusLabel.style.whiteSpace = WhiteSpace.Normal;

            row.Add(sendToArmyDropdown);
            row.Add(sendToArmyButton);
            armyControls.Add(row);
            armyControls.Add(statusLabel);
            root.Add(armyControls);

            RefreshArmyDropdown();
        }

        // The selected county's central army is the sender; its own entry is excluded as a destination.
        public void RefreshArmyDropdown()
        {
            if (sendToArmyDropdown == null) return;

            List<string> targets = new List<string>();
            Army central = Player.CanControl(shownCounty) ? shownCounty.central : null;
            if (Player.CanControl(shownCounty))
            {
                foreach (KeyValuePair<string, Army> entry in ArmyHandler.ArmyPairs)
                {
                    if (entry.Value != null && entry.Value.Side == Player.Side && !entry.Value.IsCountyArmy && !ReferenceEquals(entry.Value, central))
                        targets.Add(entry.Key);
                }
            }

            string previousTarget = sendToArmyDropdown.value;
            SetChoices(sendToArmyDropdown, targets);
            sendToArmyDropdown.SetValueWithoutNotify(
                targets.Contains(previousTarget) ? previousTarget : targets.Count > 0 ? targets[0] : null);
        }

        private static void SetChoices(DropdownField dropdown, List<string> choices)
        {
            if (dropdown.choices == null || !SameLines(choices, dropdown.choices))
                dropdown.choices = choices;
        }

        private void SetStatus(string text)
        {
            if (statusLabel != null) statusLabel.text = text;
        }

        // Sends the selected county's central army to the selected destination.
        private void OnSendToArmyClicked()
        {
            string targetKey = sendToArmyDropdown != null ? sendToArmyDropdown.value : null;
            Army target;
            if (shownCounty == null)
            {
                SetStatus("Select a county first.");
                return;
            }
            if (!Player.CanControl(shownCounty))
            {
                SetStatus("You can only command counties on your assigned side.");
                return;
            }

            if (string.IsNullOrEmpty(targetKey) || !ArmyHandler.ArmyPairs.TryGetValue(targetKey, out target))
            {
                SetStatus("Pick an army to send to.");
                return;
            }
            if (!Player.HasSideAssignment || target.Side != Player.Side)
            {
                SetStatus("You can only command armies on your assigned side.");
                return;
            }

            Army sender = shownCounty.central;
            if (sender.AliveCount == 0)
            {
                SetStatus("The selected county has no army with living units. Spawn units there first.");
                return;
            }
            sender = ArmyHandler.EnsureCentral(shownCounty);
            if (sender == null)
            {
                SetStatus("Couldn't prepare the selected county's army.");
                return;
            }
            if (ReferenceEquals(sender, target))
            {
                SetStatus("An army can't be sent to itself.");
                return;
            }

            SendToArmy order = SendToArmy.Send(sender, target);
            if (order != null)
            {
                MultiplayerClient.SendAction(new MultiplayerPacket
                {
                    type = "send to army",
                    senderArmy = sender.Name,
                    targetArmy = target.Name
                });
            }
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
            if (createArmyButton != null) createArmyButton.style.display = DisplayStyle.None;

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
            if (!Player.CanControl(county))
            {
                Debug.LogWarning("Select one of your own counties before creating an army.");
                return;
            }

            // The army starts in the selected county, so it shows up in that county's list.
            // Create returns null (and says why in the Console) if the name is already used.
            Army army = ArmyHandler.Create(armyName, county.side, county);
            if (army == null) return;
            MultiplayerClient.SendAction(new MultiplayerPacket
            {
                type = "army creation",
                armyName = army.Name,
                countyId = county.id
            });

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
            routeCreationCancel = root.Q<Button>("RouteCreateCancel");
            routeCreationEnd = root.Q<Button>("RouteCreateEnd");
            routeCreationConfirm = root.Q<Button>("RouteCreateConfirm");
            routeCreationMenu = root.Q<VisualElement>("RouteCreationMenu");

            routeCreationName = routeCreationMenu != null
                ? routeCreationMenu.Q<TextField>("RouteCreationName")
                : root.Q<TextField>("RouteCreationName");

            if (report && routeCreationMenu == null)
                Debug.LogError("CountyAttributesView: 'RouteCreationMenu' not found.");
            if (report && routeMenuOpen == null)
                Debug.LogError("CountyAttributesView: 'createRoute' button not found.");
            if (report && routeCreationCancel == null)
                Debug.LogError("CountyAttributesView: 'RouteCreateCancel' button not found.");
            if (report && routeCreationEnd == null)
                Debug.LogError("CountyAttributesView: 'RouteCreateEnd' button not found.");
            if (report && routeCreationConfirm == null)
                Debug.LogError("CountyAttributesView: 'RouteCreateConfirm' button not found.");
            if (report && routeCreationName == null)
                Debug.LogError("CountyAttributesView: 'RouteCreationName' field not found.");

            HideRouteMenu();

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
            Player.RouteSelection = false;
            Player.RouteSel.Clear();
            if (routeCreationName != null) routeCreationName.value = "";
            routeMenuOpen.style.backgroundColor = new Color(
                ((color >> 16) & 0xFF) / 255f,
                ((color >> 8) & 0xFF) / 255f,
                (color & 0xFF) / 255f
            );
            HideRouteMenu();
        }

        private void OnRouteCreationConfirm()
        {
            Player.RouteSelection = false;
            routeMenuOpen.style.backgroundColor = new Color(
                ((color >> 16) & 0xFF) / 255f,
                ((color >> 8) & 0xFF) / 255f,
                (color & 0xFF) / 255f
            );

            string routeName = routeCreationName != null ? routeCreationName.value : "";
            Route route = RouteHandler.Add(routeName, Player.RouteSel);
            if (route == null) return;

            int[] countyIds = new int[route.Count];
            for (int i = 0; i < route.Count; i++) countyIds[i] = route.GetCounty(i).id;
            MultiplayerClient.SendAction(new MultiplayerPacket
            {
                type = "route creation",
                routeName = route.Name,
                countyIds = countyIds
            });

            Player.RouteSel.Clear();
            if (routeCreationName != null) routeCreationName.value = "";
            HideRouteMenu();
        }

        private void OnCreateRoute()
        {
            if (routeCreationMenu == null) return;

            /*
            if (routeCreationMenu.style.display == DisplayStyle.None)
            {
                Player.RouteSel.Clear();
                if (routeCreationName != null) routeCreationName.value = "";
            }
            */

            //routeCreationMenu.style.display = DisplayStyle.Flex;
            //routeCreationMenu.style.backgroundColor = Color.orange;
            
            if(!Player.RouteSelection)
            {
                routeMenuOpen.style.backgroundColor = Color.orange;
                Player.RouteSelection = true;
            }

            if (Player.RouteSelection)
            {
                if (routeCreationMenu.style.display == DisplayStyle.None)
                {
                    routeCreationMenu.style.display = DisplayStyle.Flex;
                    routeCreationName.value = "";
                }
                else 
                {
                    routeCreationMenu.style.display = DisplayStyle.None;
                    routeCreationName.value = "";
                }
            }
            routeCreationMenu.BringToFront();

        }
    }
}


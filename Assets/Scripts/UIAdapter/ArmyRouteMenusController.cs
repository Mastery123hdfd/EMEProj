using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cty.World
{
    internal sealed class ArmyRouteMenusController : IDisposable
    {
        private readonly VisualElement root;
        private readonly Texture2D routeMap;
        private readonly List<Route> routes = new List<Route>();
        private readonly List<Army> armies = new List<Army>();
        private readonly List<Army> allArmies = new List<Army>();
        private readonly List<string> routeChoices = new List<string>();

        private Button militaryTab;
        private Button routesTab;
        private VisualElement militaryMenu;
        private VisualElement routeMenu;
        private ListView routeList;
        private ListView militaryList;
        private Label routeStatus;
        private Label militaryStatus;
        private Label routeTitle;
        private ListView routeCounties;
        private ListView routeArmies;
        private RoutePathElement routePath;
        private Label armyTitle;
        private Label armyRoute;
        private ListView armyUnits;
        private DropdownField armyRouteDropdown;
        private Button changeArmyRoute;
        private Label armyRouteStatus;
        private Route selectedRoute;
        private Army selectedArmy;
        private float refreshTimer;
        private bool disposed;

        public ArmyRouteMenusController(VisualElement root, Texture2D routeMap)
        {
            this.root = root;
            this.routeMap = routeMap;
            Bind();
        }

        private void Bind()
        {
            militaryTab = root.Q<Button>("Army");
            routesTab = root.Q<Button>("Routes");
            militaryMenu = root.Q<VisualElement>("MilitaryMenu");
            routeMenu = root.Q<VisualElement>("RouteMenu");
            routeList = root.Q<ListView>("RouteListView");
            militaryList = root.Q<ListView>("MilitaryListView");

            if (militaryTab == null || routesTab == null || militaryMenu == null ||
                routeMenu == null || routeList == null || militaryList == null)
            {
                Debug.LogError("ArmyRouteMenusController: one or more existing menu elements are missing.");
                return;
            }

            militaryTab.clicked += ShowMilitaryMenu;
            routesTab.clicked += ShowRouteMenu;
            RouteHandler.Changed += OnRoutesChanged;
            ArmyHandler.ArmiesChanged += OnArmiesChanged;

            ConfigureButtonList(routeList, routes, route => SelectRoute(route));
            ConfigureButtonList(militaryList, armies, army => SelectArmy(army));
            BuildRouteDisplay();
            BuildMilitaryDisplay();
            RefreshLists();
            ShowEmptyMenus();
        }

        public void Update()
        {
            if (disposed || militaryMenu == null || routeMenu == null) return;

            refreshTimer += Time.unscaledDeltaTime;
            if (refreshTimer < 0.5f) return;
            refreshTimer = 0f;

            if (routeMenu.style.display != DisplayStyle.None) RefreshRouteDisplay();
            if (militaryMenu.style.display != DisplayStyle.None) RefreshArmyDisplay();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;

            if (militaryTab != null) militaryTab.clicked -= ShowMilitaryMenu;
            if (routesTab != null) routesTab.clicked -= ShowRouteMenu;
            RouteHandler.Changed -= OnRoutesChanged;
            ArmyHandler.ArmiesChanged -= OnArmiesChanged;
            if (changeArmyRoute != null) changeArmyRoute.clicked -= OnChangeArmyRoute;
        }

        private static void ConfigureButtonList<T>(ListView list, List<T> source, Action<T> select) where T : class
        {
            list.selectionType = SelectionType.None;
            list.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            list.makeItem = () =>
            {
                Button button = new Button();
                button.style.height = 48;
                button.style.marginBottom = 3;
                button.style.color = Color.white;
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                button.clicked += () =>
                {
                    T item = button.userData is T ? (T)button.userData : default(T);
                    if (item != null) select(item);
                };
                return button;
            };
            list.bindItem = (element, index) =>
            {
                Button button = element as Button;
                if (button == null || index < 0 || index >= source.Count) return;
                button.userData = source[index];
                button.text = source[index].ToString();
            };
            list.itemsSource = source;
        }

        private void BuildRouteDisplay()
        {
            VisualElement display = root.Q<VisualElement>("RouteMenuDisplay");
            if (display == null)
            {
                Debug.LogError("ArmyRouteMenusController: 'RouteMenuDisplay' not found.");
                return;
            }

            display.Clear();
            display.style.flexDirection = FlexDirection.Column;
            display.style.paddingLeft = 18;
            display.style.paddingRight = 18;
            display.style.paddingTop = 12;

            routeStatus = AddLabel(display, "Select a route to view its stops and armies.", 22);
            routeTitle = AddLabel(display, "", 28);

            VisualElement upper = new VisualElement();
            upper.style.flexDirection = FlexDirection.Row;
            upper.style.height = 520;
            display.Add(upper);

            VisualElement mapPanel = new VisualElement();
            mapPanel.style.width = 650;
            mapPanel.style.height = 390;
            mapPanel.style.marginRight = 20;
            mapPanel.style.backgroundColor = new Color(0.12f, 0.12f, 0.12f);
            mapPanel.style.alignSelf = Align.FlexStart;
            upper.Add(mapPanel);

            if (routeMap != null)
            {
                Image image = new Image { image = routeMap, scaleMode = ScaleMode.ScaleToFit };
                image.style.width = Length.Percent(100);
                image.style.height = Length.Percent(100);
                mapPanel.Add(image);
                routePath = new RoutePathElement(routeMap);
                routePath.style.position = Position.Absolute;
                routePath.style.left = 0;
                routePath.style.top = 0;
                routePath.style.right = 0;
                routePath.style.bottom = 0;
                mapPanel.Add(routePath);
            }
            else
            {
                AddLabel(mapPanel, "Map texture unavailable.", 20);
            }

            VisualElement countyPanel = new VisualElement();
            countyPanel.style.flexGrow = 1;
            countyPanel.style.height = 500;
            upper.Add(countyPanel);
            AddLabel(countyPanel, "Counties on this route", 22);
            routeCounties = CreateTextList(countyPanel, "routeCountyList");

            VisualElement armyPanel = new VisualElement();
            armyPanel.style.height = 230;
            armyPanel.style.marginTop = 10;
            display.Add(armyPanel);
            AddLabel(armyPanel, "Armies running this route", 22);
            routeArmies = CreateTextList(armyPanel, "routeArmyList");
        }

        private void BuildMilitaryDisplay()
        {
            VisualElement display = root.Q<VisualElement>("MilitaryMenuDisplay");
            if (display == null)
            {
                Debug.LogError("ArmyRouteMenusController: 'MilitaryMenuDisplay' not found.");
                return;
            }

            display.Clear();
            display.style.flexDirection = FlexDirection.Column;
            display.style.paddingLeft = 24;
            display.style.paddingRight = 24;
            display.style.paddingTop = 20;

            militaryStatus = AddLabel(display, "Select an army to view its units and route.", 22);
            armyTitle = AddLabel(display, "", 30);
            armyRoute = AddLabel(display, "", 22);

            VisualElement routeRow = new VisualElement();
            routeRow.style.flexDirection = FlexDirection.Row;
            routeRow.style.alignItems = Align.Center;
            routeRow.style.marginTop = 14;
            routeRow.style.flexShrink = 0;
            display.Add(routeRow);

            armyRouteDropdown = new DropdownField("Change route");
            armyRouteDropdown.style.width = 500;
            armyRouteDropdown.style.marginRight = 12;
            armyRouteDropdown.style.color = Color.white;
            routeRow.Add(armyRouteDropdown);

            changeArmyRoute = new Button(OnChangeArmyRoute) { text = "Set route" };
            changeArmyRoute.style.width = 180;
            changeArmyRoute.style.height = 48;
            changeArmyRoute.style.flexShrink = 0;
            changeArmyRoute.style.color = Color.white;
            routeRow.Add(changeArmyRoute);

            armyRouteStatus = AddLabel(display, "", 18);
            AddLabel(display, "Units in this army", 22);
            armyUnits = CreateTextList(display, "armyUnitList");
        }

        private static Label AddLabel(VisualElement parent, string text, int fontSize)
        {
            Label label = new Label(text);
            label.style.color = Color.white;
            label.style.fontSize = fontSize;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginBottom = 8;
            parent.Add(label);
            return label;
        }

        private static ListView CreateTextList(VisualElement parent, string name)
        {
            List<string> lines = new List<string>();
            ListView list = new ListView();
            list.name = name;
            list.style.flexGrow = 1;
            list.style.minHeight = 100;
            list.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            list.makeItem = () =>
            {
                Label label = new Label();
                label.style.color = Color.white;
                label.style.fontSize = 18;
                label.style.paddingTop = 5;
                label.style.paddingBottom = 5;
                return label;
            };
            list.bindItem = (element, index) =>
            {
                Label label = element as Label;
                if (label != null && index >= 0 && index < lines.Count)
                    label.text = lines[index];
            };
            list.userData = lines;
            list.itemsSource = lines;
            parent.Add(list);
            return list;
        }

        private void ShowEmptyMenus()
        {
            militaryMenu.style.display = DisplayStyle.None;
            routeMenu.style.display = DisplayStyle.None;
            militaryMenu.style.visibility = Visibility.Hidden;
            routeMenu.style.visibility = Visibility.Hidden;
        }

        private void ShowMilitaryMenu()
        {
            if (militaryMenu.style.display != DisplayStyle.None)
            {
                militaryMenu.style.display = DisplayStyle.None;
                militaryMenu.style.visibility = Visibility.Hidden;
                return;
            }
            militaryMenu.style.display = DisplayStyle.Flex;
            militaryMenu.style.visibility = Visibility.Visible;
            routeMenu.style.display = DisplayStyle.None;
            routeMenu.style.visibility = Visibility.Hidden;
            RefreshArmyDisplay();
        }

        private void ShowRouteMenu()
        {
            if (routeMenu.style.display != DisplayStyle.None)
            {
                routeMenu.style.display = DisplayStyle.None;
                routeMenu.style.visibility = Visibility.Hidden;
                return;
            }
            routeMenu.style.display = DisplayStyle.Flex;
            routeMenu.style.visibility = Visibility.Visible;
            militaryMenu.style.display = DisplayStyle.None;
            militaryMenu.style.visibility = Visibility.Hidden;
            RefreshRouteDisplay();
        }

        private void OnRoutesChanged()
        {
            RefreshLists();
            if (selectedRoute != null && !routes.Contains(selectedRoute))
                SelectRoute(null);
            RefreshArmyDisplay();
        }

        private void OnArmiesChanged()
        {
            RefreshLists();
            if (selectedArmy != null && !armies.Contains(selectedArmy))
                SelectArmy(null);
            RefreshRouteDisplay();
            RefreshArmyDisplay();
        }

        private void RefreshLists()
        {
            Route previousRoute = selectedRoute;
            Army previousArmy = selectedArmy;

            routes.Clear();
            foreach (Route route in RouteHandler.Routes)
            {
                if (route != null && Player.HasSideAssignment && route.Side == Player.Side) routes.Add(route);
            }
            armies.Clear();
            allArmies.Clear();
            foreach (Army army in ArmyHandler.ArmyPairs.Values)
            {
                if (army == null) continue;
                if (!Player.HasSideAssignment || army.Side != Player.Side) continue;
                allArmies.Add(army);
                if (!army.IsCountyArmy) armies.Add(army);
            }

            if (routeList != null) routeList.Rebuild();
            if (militaryList != null) militaryList.Rebuild();
            if (previousRoute != null && !routes.Contains(previousRoute)) selectedRoute = null;
            if (previousArmy != null && !armies.Contains(previousArmy)) selectedArmy = null;
        }

        private void SelectRoute(Route route)
        {
            selectedRoute = route != null && route.Side == Player.Side && routes.Contains(route) ? route : null;
            RefreshRouteDisplay();
        }

        private void SelectArmy(Army army)
        {
            selectedArmy = army != null && Player.HasSideAssignment && army.Side == Player.Side && armies.Contains(army) ? army : null;
            RefreshArmyDisplay();

            if (armyRouteDropdown == null || routeChoices.Count == 0) return;

            Route route = selectedArmy != null
                ? selectedArmy.PendingRoute ?? selectedArmy.Route
                : null;
            string routeName = route != null && routeChoices.Contains(route.Name)
                ? route.Name
                : routeChoices[0];
            armyRouteDropdown.SetValueWithoutNotify(routeName);
        }

        private void RefreshRouteDisplay()
        {
            if (routeStatus == null || routeTitle == null) return;

            routeTitle.text = selectedRoute != null ? selectedRoute.Name : "";
            routeStatus.text = routes.Count == 0
                ? "No routes yet. Use Create Route to add one."
                : selectedRoute == null ? "Select a route to view its stops and armies." : "";

            if (routePath != null) routePath.SetStops(selectedRoute != null ? selectedRoute.Stops : null);
            FillRouteCounties();
            FillRouteArmies();
        }

        private void FillRouteCounties()
        {
            if (routeCounties == null) return;
            List<string> nextLines = new List<string>();
            if (selectedRoute != null)
            {
                for (int i = 0; i < selectedRoute.Count; i++)
                {
                    County county = selectedRoute.GetCounty(i);
                    if (county != null) nextLines.Add((i + 1) + ". " + county.name);
                }
            }
            ReplaceLines(routeCounties, nextLines);
        }

        private void FillRouteArmies()
        {
            if (routeArmies == null) return;
            List<string> nextLines = new List<string>();
            if (selectedRoute != null)
            {
                foreach (Army army in allArmies)
                {
                    if (ReferenceEquals(army.Route, selectedRoute) && army.State != Army.Phase.Idle)
                        nextLines.Add(army.Name + (army.PendingRoute != null ? " (route change pending)" : ""));
                }
            }
            if (selectedRoute != null && nextLines.Count == 0)
                nextLines.Add("No armies are currently running this route.");
            ReplaceLines(routeArmies, nextLines);
        }

        private void RefreshArmyDisplay()
        {
            if (armyTitle == null || armyUnits == null) return;

            armyTitle.text = selectedArmy != null ? selectedArmy.Name : "";
            militaryStatus.text = armies.Count == 0
                ? "No armies yet."
                : selectedArmy == null ? "Select an army to view its units and route." : "";

            List<string> nextUnitLines = new List<string>();
            if (selectedArmy != null)
            {
                foreach (Army.UnitCount count in selectedArmy.Summary())
                {
                    nextUnitLines.Add(count.Type + ": " + count.Alive +
                        (count.Dead > 0 ? " (" + count.Dead + " dead)" : ""));
                }
                if (nextUnitLines.Count == 0) nextUnitLines.Add("No units in this army.");
                armyRoute.text = "Route: " + (selectedArmy.Route != null ? selectedArmy.Route.Name : "None") +
                    (selectedArmy.State == Army.Phase.Idle ? " (idle)" : " (" + selectedArmy.State + ")") +
                    (selectedArmy.PendingRoute != null ? " | Pending: " + selectedArmy.PendingRoute.Name : "");
            }
            else
            {
                armyRoute.text = "";
            }
            ReplaceLines(armyUnits, nextUnitLines);

            RefreshRouteChoices();
            bool waitingForMerge = selectedArmy != null && IsWaitingForMerge(selectedArmy);
            bool canChangeRoute = selectedArmy != null && routeChoices.Count > 0 &&
                !waitingForMerge;
            changeArmyRoute.SetEnabled(canChangeRoute);
            armyRouteDropdown.SetEnabled(canChangeRoute);
            if (selectedArmy == null)
                armyRouteStatus.text = "";
            else if (routeChoices.Count == 0)
                armyRouteStatus.text = "Create a route before assigning one.";
            else if (waitingForMerge)
                armyRouteStatus.text = "Route changes are disabled while this army is part of a pending merge.";
            else if (selectedArmy.Route != null && selectedArmy.State != Army.Phase.Idle)
                armyRouteStatus.text = "A new route takes effect when the army reaches its next stop.";
            else
                armyRouteStatus.text = "";
        }

        private void RefreshRouteChoices()
        {
            if (armyRouteDropdown == null) return;

            string previous = armyRouteDropdown.value;
            routeChoices.Clear();
            foreach (Route route in routes)
            {
                if (route != null) routeChoices.Add(route.Name);
            }
            if (armyRouteDropdown.choices == null || !SameStrings(armyRouteDropdown.choices, routeChoices))
                armyRouteDropdown.choices = new List<string>(routeChoices);

            if (routeChoices.Count > 0)
                armyRouteDropdown.SetValueWithoutNotify(routeChoices.Contains(previous) ? previous : routeChoices[0]);
            else
                armyRouteDropdown.SetValueWithoutNotify("");
        }

        private static bool SameStrings(IList<string> left, IList<string> right)
        {
            if (left.Count != right.Count) return false;
            for (int i = 0; i < left.Count; i++)
            {
                if (left[i] != right[i]) return false;
            }
            return true;
        }

        private static void ReplaceLines(ListView list, List<string> nextLines)
        {
            List<string> lines = list.userData as List<string>;
            if (lines == null || SameStrings(lines, nextLines)) return;

            lines.Clear();
            lines.AddRange(nextLines);
            list.Rebuild();
        }

        private static bool IsWaitingForMerge(Army army)
        {
            if (army.Held || SendToArmy.IsSender(army) || SendToArmy.IsTarget(army))
                return true;

            foreach (Reinforcement group in ArmyHandler.InTransit)
            {
                if (ReferenceEquals(group.Army, army) && !group.Finished) return true;
            }
            return false;
        }

        private void OnChangeArmyRoute()
        {
            if (selectedArmy == null || !Player.HasSideAssignment || selectedArmy.Side != Player.Side || IsWaitingForMerge(selectedArmy)) return;
            Route route = RouteHandler.Find(armyRouteDropdown.value);
            if (route == null || route.Side != Player.Side) return;

            selectedArmy.SetRoute(route);
            MultiplayerClient.SendAction(new MultiplayerPacket
            {
                type = "route set",
                armyName = selectedArmy.Name,
                routeName = route.Name
            });
            RefreshArmyDisplay();
            RefreshRouteDisplay();
        }

        private sealed class RoutePathElement : VisualElement
        {
            private readonly Texture2D texture;
            private readonly List<County> stops = new List<County>();
            private readonly List<VisualElement> markers = new List<VisualElement>();

            public RoutePathElement(Texture2D texture)
            {
                this.texture = texture;
                generateVisualContent += DrawPath;
                RegisterCallback<GeometryChangedEvent>(_ => PositionMarkers());
            }

            public void SetStops(IList<County> routeStops)
            {
                int incomingCount = 0;
                if (routeStops != null)
                {
                    foreach (County county in routeStops)
                    {
                        if (county != null) incomingCount++;
                    }
                }

                bool changed = stops.Count != incomingCount;
                if (!changed && routeStops != null)
                {
                    int index = 0;
                    foreach (County county in routeStops)
                    {
                        if (county == null) continue;
                        if (!ReferenceEquals(stops[index++], county))
                        {
                            changed = true;
                            break;
                        }
                    }
                }
                if (!changed) return;

                stops.Clear();
                if (routeStops != null)
                {
                    foreach (County county in routeStops)
                    {
                        if (county != null) stops.Add(county);
                    }
                }
                UpdateMarkers();
                PositionMarkers();
                MarkDirtyRepaint();
            }

            private void DrawPath(MeshGenerationContext context)
            {
                if (stops.Count == 0 || texture == null) return;

                Rect bounds = FittedMapRect(contentRect, (float)texture.width / texture.height);
                if (bounds.width <= 0 || bounds.height <= 0) return;

                Painter2D painter = context.painter2D;
                painter.lineWidth = 4;
                painter.strokeColor = Color.red;
                painter.BeginPath();
                painter.MoveTo(ToMapPoint(stops[0], bounds));
                for (int i = 1; i < stops.Count; i++)
                    painter.LineTo(ToMapPoint(stops[i], bounds));
                painter.Stroke();
            }

            private void UpdateMarkers()
            {
                while (markers.Count > stops.Count)
                {
                    VisualElement marker = markers[markers.Count - 1];
                    marker.RemoveFromHierarchy();
                    markers.RemoveAt(markers.Count - 1);
                }
                while (markers.Count < stops.Count)
                {
                    VisualElement marker = new VisualElement();
                    marker.pickingMode = PickingMode.Ignore;
                    marker.style.position = Position.Absolute;
                    marker.style.width = 14;
                    marker.style.height = 14;
                    marker.style.backgroundColor = Color.red;
                    marker.style.borderTopLeftRadius = 7;
                    marker.style.borderTopRightRadius = 7;
                    marker.style.borderBottomLeftRadius = 7;
                    marker.style.borderBottomRightRadius = 7;
                    markers.Add(marker);
                    Add(marker);
                }
            }

            private void PositionMarkers()
            {
                Rect bounds = FittedMapRect(contentRect, (float)texture.width / texture.height);
                for (int i = 0; i < stops.Count && i < markers.Count; i++)
                {
                    Vector2 center = ToMapPoint(stops[i], bounds);
                    markers[i].style.left = center.x - 7;
                    markers[i].style.top = center.y - 7;
                }
            }

            private static Rect FittedMapRect(Rect area, float aspect)
            {
                float width = Mathf.Min(area.width, area.height * aspect);
                float height = width / aspect;
                return new Rect((area.width - width) * 0.5f, (area.height - height) * 0.5f, width, height);
            }

            private static Vector2 ToMapPoint(County county, Rect bounds)
            {
                float mapWidth = WorldHandler.idMapWidth > 0 ? WorldHandler.idMapWidth : 32768f;
                float mapHeight = WorldHandler.idMapHeight > 0 ? WorldHandler.idMapHeight : 19570f;
                float x = Mathf.Clamp01(county.x / mapWidth);
                float y = 1f - Mathf.Clamp01(county.y / mapHeight);
                return new Vector2(bounds.x + x * bounds.width, bounds.y + y * bounds.height);
            }
        }
    }
}

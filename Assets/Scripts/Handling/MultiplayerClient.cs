using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Cty.World;

[Serializable]
public sealed class MultiplayerPacket
{
    public string type;
    public string actionId;
    public string side;
    public string winner;
    public string unitType;
    public string spawnMode;
    public int countyId;
    public int[] countyIds;
    public float x;
    public float y;
    public string armyName;
    public string routeName;
    public string senderArmy;
    public string targetArmy;
}

/// <summary>Connects to the relay, assigns the local side, and applies relayed game actions.</summary>
public sealed class MultiplayerClient : MonoBehaviour
{
    private const string ServerUrl = "wss://emerelay.onrender.com";
    private const int MaxRememberedActionIds = 2048;

    private static MultiplayerClient instance;
    private readonly ConcurrentQueue<string> incoming = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<string> outgoing = new ConcurrentQueue<string>();
    private readonly List<string> pendingActions = new List<string>();
    private readonly HashSet<string> seenActionIds = new HashSet<string>();
    private readonly Queue<string> actionIdOrder = new Queue<string>();
    private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);

    private CancellationTokenSource lifetime;
    private ClientWebSocket socket;
    private UIDocument menuDocument;
    private Button startButton;
    private Label statusLabel;
    private string connectionStatus = "Connecting";
    private string connectionDetail;
    private bool shuttingDown;
    private bool gameEndReceived;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        GameObject clientObject = new GameObject("Multiplayer Client");
        DontDestroyOnLoad(clientObject);
        instance = clientObject.AddComponent<MultiplayerClient>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        lifetime = new CancellationTokenSource();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        BindStartMenu();
        _ = ConnectLoopAsync();
    }

    private void Update()
    {
        if (WorldHandler.MapDataReady && pendingActions.Count > 0)
        {
            string[] waiting = pendingActions.ToArray();
            pendingActions.Clear();
            foreach (string json in waiting) HandlePacket(json);
        }

        while (incoming.TryDequeue(out string json))
            HandlePacket(json);

        if (SceneManager.GetActiveScene().name == "MainMenu" &&
            (menuDocument == null || startButton == null || statusLabel == null))
            BindStartMenu();
        RefreshStartMenu();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        menuDocument = null;
        startButton = null;
        statusLabel = null;
        BindStartMenu();
    }

    private void BindStartMenu()
    {
        if (SceneManager.GetActiveScene().name != "MainMenu") return;
        GameObject menu = GameObject.Find("StartMenu");
        UIDocument document = menu != null ? menu.GetComponent<UIDocument>() : null;
        if (document == null || document.rootVisualElement == null) return;

        menuDocument = document;
        startButton = document.rootVisualElement.Q<Button>("StartButton");
        statusLabel = document.rootVisualElement.Q<Label>("ConnectionLog");
        if (startButton != null)
        {
            startButton.clicked -= StartGame;
            startButton.clicked += StartGame;
        }
    }

    private void RefreshStartMenu()
    {
        if (statusLabel != null)
        {
            string side = !Player.HasSideAssignment
                ? "Waiting for side assignment"
                : Player.Side ? "Side: Ally" : "Side: Enemy";
            statusLabel.text = $"Connection: {connectionStatus}\n{side}" +
                (string.IsNullOrEmpty(connectionDetail) ? "" : $"\n{connectionDetail}");
        }

        if (startButton != null)
            startButton.SetEnabled(Player.HasSideAssignment && socket != null && socket.State == WebSocketState.Open);
    }

    private void StartGame()
    {
        if (!Player.HasSideAssignment || socket == null || socket.State != WebSocketState.Open) return;
        SceneManager.LoadScene("MainScene");
    }

    private async Task ConnectLoopAsync()
    {
        while (!shuttingDown && lifetime != null && !lifetime.IsCancellationRequested)
        {
            ClientWebSocket current = new ClientWebSocket();
            socket = current;
            connectionStatus = "Connecting";
            connectionDetail = ServerUrl;

            try
            {
                await current.ConnectAsync(new Uri(ServerUrl), lifetime.Token);
                connectionStatus = "Connected";
                connectionDetail = null;
                _ = FlushOutgoingAsync();
                await ReceiveLoopAsync(current, lifetime.Token);
                if (!gameEndReceived)
                {
                    connectionStatus = "Disconnected";
                    connectionDetail = "Connection closed by server";
                    Player.HasSideAssignment = false;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception exception)
            {
                connectionStatus = "Disconnected";
                connectionDetail = exception.Message;
                Player.HasSideAssignment = false;
                Debug.LogWarning("Multiplayer connection failed: " + exception.Message);
            }
            finally
            {
                if (ReferenceEquals(socket, current)) socket = null;
                current.Dispose();
            }

            if (!shuttingDown && lifetime != null && !lifetime.IsCancellationRequested)
            {
                connectionStatus = "Reconnecting";
                try
                {
                    await Task.Delay(3000, lifetime.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private static async Task ReceiveLoopAsync(ClientWebSocket current, CancellationToken token)
    {
        byte[] buffer = new byte[8192];
        while (current.State == WebSocketState.Open && !token.IsCancellationRequested)
        {
            using (MemoryStream message = new MemoryStream())
            {
                WebSocketReceiveResult result;
                do
                {
                    result = await current.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    message.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);

                if (instance != null)
                    instance.incoming.Enqueue(Encoding.UTF8.GetString(message.ToArray()));
            }
        }
    }

    public static string SendAction(MultiplayerPacket packet)
    {
        if (instance == null || packet == null || !Player.HasSideAssignment) return null;

        packet.actionId = Guid.NewGuid().ToString("N");
        packet.side = Player.Side ? "ally" : "enemy";
        instance.RememberActionId(packet.actionId);
        string json = JsonUtility.ToJson(packet);
        instance.outgoing.Enqueue(json);
        _ = instance.FlushOutgoingAsync();
        return packet.actionId;
    }

    /// <summary>Notifies the relay that this match has ended so it can close both clients.</summary>
    public static void NotifyGameEnded(string winner)
    {
        if (instance == null || instance.gameEndReceived) return;
        instance.gameEndReceived = true;
        SendAction(new MultiplayerPacket { type = "game end", winner = winner });
        instance.connectionStatus = "Game ended";
        instance.connectionDetail = string.IsNullOrEmpty(winner) ? null : "Winner: " + winner;
    }

    private void RememberActionId(string actionId)
    {
        if (string.IsNullOrEmpty(actionId) || !seenActionIds.Add(actionId)) return;
        actionIdOrder.Enqueue(actionId);
        while (actionIdOrder.Count > MaxRememberedActionIds)
            seenActionIds.Remove(actionIdOrder.Dequeue());
    }

    private async Task FlushOutgoingAsync()
    {
        if (lifetime == null || lifetime.IsCancellationRequested) return;
        try
        {
            await sendLock.WaitAsync(lifetime.Token);
            try
            {
                ClientWebSocket current = socket;
                while (current != null && current.State == WebSocketState.Open && outgoing.TryPeek(out string json))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    await current.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, lifetime.Token);
                    outgoing.TryDequeue(out _);
                }
            }
            finally
            {
                sendLock.Release();
            }
        }
        catch (Exception exception)
        {
            if (!shuttingDown) Debug.LogWarning("Multiplayer send failed: " + exception.Message);
        }
    }

    private void HandlePacket(string json)
    {
        MultiplayerPacket packet;
        try
        {
            packet = JsonUtility.FromJson<MultiplayerPacket>(json);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Ignored invalid multiplayer packet: " + exception.Message);
            return;
        }

        if (packet == null || string.IsNullOrEmpty(packet.type)) return;
        string type = packet.type.Trim().ToLowerInvariant();
        if (type == "game end" || type == "opponent disconnected")
        {
            gameEndReceived = true;
            connectionStatus = type == "game end" ? "Game ended" : "Opponent disconnected";
            connectionDetail = string.IsNullOrEmpty(packet.winner) ? null : "Winner: " + packet.winner;
            Player.HasSideAssignment = false;
            WorldHandler handler = FindFirstObjectByType<WorldHandler>();
            if (handler != null) handler.ShowNetworkWinner(packet.winner);
            return;
        }
        if (type == "side assignment")
        {
            if (string.Equals(packet.side, "ally", StringComparison.OrdinalIgnoreCase))
            {
                Player.Side = true;
                Player.HasSideAssignment = true;
                connectionDetail = "Server assignment received";
            }
            else if (string.Equals(packet.side, "enemy", StringComparison.OrdinalIgnoreCase))
            {
                Player.Side = false;
                Player.HasSideAssignment = true;
                connectionDetail = "Server assignment received";
            }
            else
            {
                Debug.LogWarning("Ignored side assignment with unknown side: " + packet.side);
            }
            return;
        }

        if (!WorldHandler.MapDataReady)
        {
            pendingActions.Add(json);
            return;
        }

        if (!string.IsNullOrEmpty(packet.actionId) && seenActionIds.Contains(packet.actionId)) return;
        RememberActionId(packet.actionId);

        switch (type)
        {
            case "deploy unit":
                ApplyDeployUnit(packet);
                break;
            case "army creation":
                ApplyArmyCreation(packet);
                break;
            case "route creation":
                ApplyRouteCreation(packet);
                break;
            case "route set":
                ApplyRouteSet(packet);
                break;
            case "send to army":
                ApplySendToArmy(packet);
                break;
            default:
                Debug.LogWarning("Ignored unknown multiplayer packet type: " + packet.type);
                break;
        }
    }

    private static County FindCounty(int id)
    {
        return WorldHandler.counties != null && WorldHandler.counties.TryGetValue(id, out County county)
            ? county
            : null;
    }

    private static bool SideMatches(bool side, string sideName)
    {
        return string.Equals(sideName, side ? "ally" : "enemy", StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyDeployUnit(MultiplayerPacket packet)
    {
        County county = FindCounty(packet.countyId);
        if (county == null || !SideMatches(county.side, packet.side)) return;
        Vector2 position = new Vector2(packet.x, packet.y);

        if (packet.spawnMode == "county army")
        {
            UnitSpawnerBase[] spawners = FindObjectsByType<UnitSpawnerBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (UnitSpawnerBase spawner in spawners)
            {
                if (spawner != null && string.Equals(spawner.UnitTypeName, packet.unitType, StringComparison.OrdinalIgnoreCase))
                {
                    spawner.SpawnFromNetwork(county, position);
                    return;
                }
            }
        }
        else
        {
            UnitSpawnButtons spawner = FindFirstObjectByType<UnitSpawnButtons>();
            if (spawner != null)
            {
                spawner.SpawnFromNetwork(packet.unitType, county, position);
                return;
            }
        }

        Debug.LogWarning("No matching unit spawner was available for incoming deployment: " + packet.unitType);
    }

    private static void ApplyArmyCreation(MultiplayerPacket packet)
    {
        County county = FindCounty(packet.countyId);
        if (county == null || !SideMatches(county.side, packet.side) || string.IsNullOrWhiteSpace(packet.armyName) || ArmyHandler.ArmyPairs.ContainsKey(packet.armyName)) return;
        ArmyHandler.Create(packet.armyName, county.side, county);
    }

    private static void ApplyRouteCreation(MultiplayerPacket packet)
    {
        if (string.IsNullOrWhiteSpace(packet.routeName) || packet.countyIds == null) return;

        bool routeSide;
        if (string.Equals(packet.side, "ally", StringComparison.OrdinalIgnoreCase)) routeSide = true;
        else if (string.Equals(packet.side, "enemy", StringComparison.OrdinalIgnoreCase)) routeSide = false;
        else return;

        List<County> stops = new List<County>();
        foreach (int id in packet.countyIds)
        {
            County county = FindCounty(id);
            if (county == null) return;
            stops.Add(county);
        }
        if (stops.Count == 0) return;
        RouteHandler.Add(packet.routeName, stops, routeSide);
    }

    private static void ApplyRouteSet(MultiplayerPacket packet)
    {
        if (!ArmyHandler.ArmyPairs.TryGetValue(packet.armyName, out Army army)) return;
        Route route = RouteHandler.Find(packet.routeName, army.Side);
        if (route == null || !SideMatches(army.Side, packet.side) || route.Side != army.Side) return;
        army.SetRoute(route);
    }

    private static void ApplySendToArmy(MultiplayerPacket packet)
    {
        if (!ArmyHandler.ArmyPairs.TryGetValue(packet.senderArmy, out Army sender) ||
            !ArmyHandler.ArmyPairs.TryGetValue(packet.targetArmy, out Army target) ||
            !SideMatches(sender.Side, packet.side) || !SideMatches(target.Side, packet.side)) return;
        SendToArmy.Send(sender, target);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        shuttingDown = true;
        if (lifetime != null)
        {
            lifetime.Cancel();
            lifetime.Dispose();
            lifetime = null;
        }
        if (socket != null)
        {
            socket.Abort();
            socket.Dispose();
            socket = null;
        }
        if (instance == this) instance = null;
    }
}

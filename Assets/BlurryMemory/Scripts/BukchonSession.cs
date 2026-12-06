using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace BlurryMemory
{
    public sealed class BukchonSession : MonoBehaviour
    {
        public const int Capacity = 5;
        public const ushort Port = 17776;
        public NetworkManager manager;
        public Camera preview;
        public Texture2D titleCard;
        public static BukchonSession Current { get; private set; }
        public static readonly Vector3[] SpawnPoints = {
            new(-4f, .13f, -5.8f), new(-2f, .13f, -6.8f), new(0f, .13f, -7.3f),
            new(2f, .13f, -6.8f), new(4f, .13f, -5.8f)
        };

        /// <summary>
        /// Optional, per scene: where the player of a seat appears. Unset (the plaza scenes) the SpawnPoints above are used.
        /// The host answers the approval with it, so server, owner and everyone else start from the same place.
        /// </summary>
        public delegate bool SeatSpawn(int seat, out Vector3 position, out Quaternion rotation);
        public SeatSpawn SpawnOverride;

        readonly Dictionary<ulong, int> seats = new();
        /// <summary>The seat (0..4) the host gave this client when approving it, or -1. Host only.</summary>
        public int SeatOf(ulong clientId) => seats.TryGetValue(clientId, out int seat) ? seat : -1;
        bool connecting;
        bool inWorld;
        string message = "";
        Font font;
        GUIStyle heading, body, button, caption;
        int playerCount;

        void Awake()
        {
            Current = this;
            Application.runInBackground = true;
            if (!Application.isBatchMode)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 24);
            manager.ConnectionApprovalCallback = Approve;
            manager.OnClientConnectedCallback += Connected;
            manager.OnClientDisconnectCallback += Disconnected;
            manager.OnTransportFailure += TransportFailed;
        }

        public void Host() => Connect(true, "127.0.0.1", "127.0.0.1");
        public void Join() => Connect(false, "127.0.0.1", "127.0.0.1");
        /// <summary>Same room as Host(), but listening on every interface of this PC (same port). False if it could not open.</summary>
        public bool HostLan() => Connect(true, "127.0.0.1", "0.0.0.0");
        /// <summary>Same as Join(), to a room on another PC. The caller checks that the address is one it wants to allow.</summary>
        public bool JoinAt(string address) => !string.IsNullOrEmpty(address) && Connect(false, address, "127.0.0.1");
        public bool IsBusy => connecting || manager.IsListening || manager.ShutdownInProgress;

        bool Connect(bool hosting, string address, string listen)
        {
            if (connecting || manager.IsListening || manager.ShutdownInProgress) return false;
            message = "";
            connecting = true;
            var transport = (UnityTransport)manager.NetworkConfig.NetworkTransport;
            transport.SetConnectionData(address, Port, listen);
            if (hosting) seats.Clear();
            if (hosting ? manager.StartHost() : manager.StartClient()) return true;
            BackToMenu("연결을 열지 못했습니다. 방이 열려 있는지 확인하세요.");
            return false;
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int seat = 0;
            while (seat < Capacity && seats.ContainsValue(seat)) seat++;
            response.Approved = seat < Capacity;
            response.Pending = false;
            if (!response.Approved)
            {
                response.CreatePlayerObject = false;
                response.Reason = "이 방은 이미 5명이 모였습니다.";
                return;
            }
            seats[request.ClientNetworkId] = seat;
            response.CreatePlayerObject = true;
            if (SpawnOverride != null && SpawnOverride(seat, out var position, out var rotation))
            {
                response.Position = position;
                response.Rotation = rotation;
                return;
            }
            response.Position = SpawnPoints[seat];
            response.Rotation = Quaternion.Euler(0, -10, 0);
        }

        void Connected(ulong id)
        {
            if (id == manager.LocalClientId) EnterWorld();
        }

        public void EnterWorld()
        {
            connecting = false;
            inWorld = true;
            preview.gameObject.SetActive(false);
        }

        void Disconnected(ulong id)
        {
            seats.Remove(id);
            if (!manager.IsServer || id == manager.LocalClientId)
                BackToMenu(string.IsNullOrEmpty(manager.DisconnectReason) ? "방 연결이 종료되었습니다." : manager.DisconnectReason);
        }

        void TransportFailed() => BackToMenu("방에 연결할 수 없습니다. 먼저 다른 창에서 방을 만드세요.");

        void BackToMenu(string text)
        {
            connecting = false;
            inWorld = false;
            message = text;
            if (preview != null) preview.gameObject.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Leave()
        {
            if (manager.IsListening) manager.Shutdown();
            BackToMenu("");
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (manager != null)
            {
                manager.OnClientConnectedCallback -= Connected;
                manager.OnClientDisconnectCallback -= Disconnected;
                manager.OnTransportFailure -= TransportFailed;
                manager.ConnectionApprovalCallback = null;
            }
            if (font != null) Destroy(font);
        }

        static void Panel(Rect r, Color color)
        {
            var prior = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prior;
        }

        GUIStyle Text(int size, Color color, FontStyle weight = FontStyle.Normal)
        {
            var style = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, fontStyle = weight, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            style.normal.textColor = color;
            return style;
        }

        void MakeStyles()
        {
            heading = Text(43, new Color(.94f,.93f,.88f), FontStyle.Bold);
            body = Text(16, new Color(.90f,.88f,.83f));
            caption = Text(13, new Color(.76f,.76f,.72f));
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 16, alignment = TextAnchor.MiddleCenter };
        }

        void OnGUI()
        {
            if (Application.isBatchMode) return;
            if (body == null) MakeStyles();
            var oldMatrix = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), .48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w = Screen.width / scale, h = Screen.height / scale;
            if (!inWorld)
            {
                const float panelWidth = 386f, panelHeight = 274f;
                float x = Mathf.Max(28, w*.055f), y = h - panelHeight - Mathf.Max(30,h*.09f);
                Panel(new Rect(x,y,panelWidth,panelHeight),new Color(.067f,.073f,.081f,.95f));
                Panel(new Rect(x+27,y+29,34,2),new Color(.78f,.72f,.55f));
                GUI.Label(new Rect(x+25,y+40,325,27),"경성  ·  북촌",caption);
                GUI.Label(new Rect(x+23,y+68,345,65),"흐릿한 기억",heading);
                GUI.Label(new Rect(x+26,y+143,340,32),"한 대의 PC에서 최대 5명이 함께 탐색합니다.",body);
                GUI.enabled = !connecting;
                if (GUI.Button(new Rect(x+27,y+194,154,43),"방 만들기",button)) Host();
                if (GUI.Button(new Rect(x+193,y+194,165,43),"같은 PC의 방 참가",button)) Join();
                GUI.enabled = true;
                if (connecting || message.Length>0) GUI.Label(new Rect(x+27,y+237,337,32),connecting?"방에 접속하는 중…":message,caption);
            }
            else
            {
                if (Event.current.type == EventType.Repaint && manager.SpawnManager != null)
                {
                    playerCount = 0;
                    foreach (var obj in manager.SpawnManager.SpawnedObjectsList) if (obj.IsPlayerObject) playerCount++;
                }
                Panel(new Rect(19,17,171,37),new Color(.055f,.06f,.07f,.78f));
                GUI.Label(new Rect(30,19,150,32),"북촌   ·   "+playerCount+" / 5명",body);
                var game = DuskLiarGame.Current;
                var scroll = game != null ? game.GetComponent<DuskScroll>() : null;
                bool captured = Cursor.lockState == CursorLockMode.Locked;
                if (scroll == null || !scroll.IsLocking)
                {
                    Panel(new Rect(w*.5f-2,h*.5f-2,4,4),new Color(.95f,.94f,.88f,.82f));
                    string hint = captured ? "WASD 이동   Shift 달리기   마우스 시점   Esc 커서" : "화면 클릭 · 둘러보기   WASD 이동   Shift 달리기";
                    Panel(new Rect(19,h-55,356,36),new Color(.055f,.06f,.07f,.78f));
                    GUI.Label(new Rect(30,h-53,342,32),hint,caption);
                }
                if (!captured && GUI.Button(new Rect(w-108,18,89,34),"방 나가기",button)) Leave();
            }
            GUI.matrix = oldMatrix;
        }
    }
}

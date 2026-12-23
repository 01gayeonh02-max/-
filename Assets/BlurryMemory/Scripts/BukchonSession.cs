using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// 방 하나의 연결과 첫 화면. 방장은 방 이름과 인원(2~5)을 정해 방을 만들고(이 PC의 모든 주소에서 듣는다),
    /// 방을 만들면 중계(DuskRelay)에서 여섯 글자 참가 코드를 받아, 다른 집에 있는 사람도 코드만 적으면 들어온다.
    /// 코드를 못 받으면(인터넷·Unity Cloud 연결 없음) 예전처럼 방장 PC의 주소로 들어오는 방으로 연다. 같은 공유기 안의 주소 방은 목록에 뜬다(DuskLanRoom).
    /// 들어온 뒤에는 화면에 아무것도 그리지 않고, Esc 로 커서를 풀었을 때만 방 정보·조작법·방 나가기를 보여 준다.
    /// </summary>
    public sealed class BukchonSession : MonoBehaviour
    {
        public const int Capacity = 5;
        public const int MinRoomSize = 2;
        public const ushort Port = 17776;
        /// <summary>
        /// 빌드 번호. 방장과 참가자가 다르면 방장이 거절한다(서로 다른 날의 빌드끼리는 주고받는 내용이 달라 접속이 멈출 수 있다).
        /// **팀에 나눠 줄 빌드를 새로 만들 때마다 올린다.** 첫 화면 아래와 Esc 창에 보인다.
        /// </summary>
        public const string Build = "1223a";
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
        /// <summary>방장 쪽: 지금 들어올 수 없으면 그 까닭(들어와도 되면 null). 판이 도는 동안 막는 데 쓴다.</summary>
        public System.Func<string> JoinGate;

        /// <summary>방장이 정한 인원(2~5). 방장 쪽에서만 뜻이 있다(다른 화면은 DuskLiarGame.RoomSize 를 본다).</summary>
        public int RoomSize { get; private set; } = Capacity;
        /// <summary>방 이름. 방장은 자기가 지은 이름, 참가자는 들어갈 때 적은(또는 목록에서 고른) 이름.</summary>
        public string RoomName { get; private set; } = "";
        /// <summary>이 화면이 방을 연 쪽이고 다른 PC에서도 들어올 수 있게 열었는가.</summary>
        public bool IsOpenHost { get; private set; }
        /// <summary>참가자: 들어온 방의 주소.</summary>
        public string JoinedAddress { get; private set; } = "";
        /// <summary>중계로 연(또는 들어간) 방의 참가 코드. 주소로 연 방이면 빈 글.</summary>
        public string JoinCode { get; private set; } = "";
        /// <summary>방장: 참가 코드를 못 받아 주소 방으로 물러났을 때 그 까닭(Esc 창에 보인다).</summary>
        public string HostNote { get; private set; } = "";
        /// <summary>Esc 로 커서를 풀어 방 메뉴가 떠 있는 동안 true. 그 위를 누른 것은 시점 잡기로 치지 않는다(BukchonWalker).</summary>
        public static bool PointerOnMenu(Vector2 screen)
        {
            if (Current == null || !Current.inWorld || Cursor.lockState == CursorLockMode.Locked) return false;
            var p = new Vector2(screen.x, Screen.height - screen.y);
            return Current.menuRect.Contains(p);
        }

        readonly Dictionary<ulong, int> seats = new();
        /// <summary>The seat (0..4) the host gave this client when approving it, or -1. Host only.</summary>
        public int SeatOf(ulong clientId) => seats.TryGetValue(clientId, out int seat) ? seat : -1;
        bool connecting, leaving;
        bool inWorld;
        string message = "", waiting = "";
        Font font;
        GUIStyle heading, body, button, caption, field, picked;
        Rect menuRect;

        // 첫 화면에서 적는 것
        string hostName = "", joinName = "", joinAddress = "";
        int hostSize = Capacity;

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
            hostName = PlayerPrefs.GetString("Dusk.RoomName", "북촌 " + Random.Range(10, 100));
            hostSize = Mathf.Clamp(PlayerPrefs.GetInt("Dusk.RoomSize", Capacity), MinRoomSize, Capacity);
            joinAddress = PlayerPrefs.GetString("Dusk.JoinAddress", "");
        }

        /// <summary>이 PC 안에서만 쓰는 방(에디터 자동 시작, 검수용 -duskHost).</summary>
        public void Host() => Connect(true, "127.0.0.1", "127.0.0.1", "북촌", Capacity);
        public void Join() => Connect(false, "127.0.0.1", "127.0.0.1", "", 0);
        /// <summary>Same room as Host(), but listening on every interface of this PC (same port). False if it could not open.</summary>
        public bool HostLan() => HostRoom("북촌", Capacity);
        /// <summary>방 이름과 인원(2~5)을 정해 방을 연다. 다른 PC에서도 이 PC 주소로 들어올 수 있다.</summary>
        public bool HostRoom(string roomName, int size) => Connect(true, "127.0.0.1", "0.0.0.0", CleanName(roomName), size);

        /// <summary>참가 코드가 나오는 방을 연다(다른 집에서도 들어온다). 코드를 못 받으면 주소로 여는 방으로 물러난다.</summary>
        public async void HostOnline(string roomName, int size)
        {
            if (IsBusy) return;
            size = Mathf.Clamp(size, MinRoomSize, Capacity);
            connecting = true;
            message = "";
            waiting = "참가 코드를 받는 중…";
            var (data, code, error) = await DuskRelay.Host(size - 1);
            if (this == null || !connecting || manager.IsListening) return;      // 그사이 나갔다
            connecting = false;
            waiting = "";
            if (error != null)
            {
                Debug.Log("[DuskSession] 참가 코드를 받지 못함: " + error);
                if (HostRoom(roomName, size)) HostNote = error + " 주소로 들어오는 방으로 열었습니다.";
                return;
            }
            Debug.Log("[DuskSession] 참가 코드 " + code + " (인원 " + size + ")");
            Connect(true, "", "", CleanName(roomName), size, data, code);
        }

        /// <summary>참가 코드로 다른 집의 방에 들어간다.</summary>
        public async void JoinByCode(string code, string roomName = "")
        {
            if (IsBusy) return;
            connecting = true;
            message = "";
            waiting = "참가 코드로 방을 찾는 중…";
            var (data, error) = await DuskRelay.Join(code);
            if (this == null || !connecting || manager.IsListening) return;
            connecting = false;
            waiting = "";
            if (error != null) { BackToMenu(error); return; }
            Connect(false, "", "", CleanName(roomName), 0, data, code.Trim().ToUpperInvariant());
        }
        /// <summary>Same as Join(), to a room on another PC. roomName 을 적으면 방장이 이름이 맞는지 확인한다(비우면 확인하지 않는다).</summary>
        public bool JoinAt(string address, string roomName = "") => !string.IsNullOrWhiteSpace(address) && Connect(false, address.Trim(), "127.0.0.1", CleanName(roomName), 0);
        public bool IsBusy => connecting || manager.IsListening || manager.ShutdownInProgress;

        public static string CleanName(string text)
        {
            text = (text ?? "").Replace('\n', ' ').Replace('\r', ' ').Replace('|', ' ').Trim();
            return text.Length > 16 ? text.Substring(0, 16) : text;
        }

        bool Connect(bool hosting, string address, string listen, string roomName, int size, RelayServerData? relay = null, string code = "")
        {
            if (connecting || manager.IsListening || manager.ShutdownInProgress) return false;
            leaving = false;
            message = "";
            connecting = true;
            var transport = (UnityTransport)manager.NetworkConfig.NetworkTransport;
            // 중계를 거치는 방이면 중계 서버로, 아니면 주소로(주소를 정하면 수송 방식도 직접 연결로 돌아간다)
            if (relay.HasValue) transport.SetRelayServerData(relay.Value);
            else transport.SetConnectionData(address, Port, listen);
            RoomName = hosting && roomName.Length == 0 ? "북촌" : roomName;
            IsOpenHost = hosting && !relay.HasValue && listen != "127.0.0.1";      // 주소 방만 공유기 안에 알린다
            JoinedAddress = hosting ? "" : address;
            JoinCode = relay.HasValue ? code : "";
            HostNote = "";
            if (hosting)
            {
                seats.Clear();
                RoomSize = Mathf.Clamp(size, MinRoomSize, Capacity);
            }
            // 참가자는 들어가려는 방 이름을 함께 보낸다(방장이 맞는지 본다)
            manager.NetworkConfig.ConnectionData = hosting ? System.Array.Empty<byte>() : Encoding.UTF8.GetBytes(roomName + "|" + Build);
            Debug.Log("[DuskSession] " + (hosting ? "방 열기" : "방 들어가기") + (relay.HasValue ? " · 중계(참가 코드 " + code + ")" : " · 주소 " + address) + " · " + Application.platform + " " + Application.version);
            connectStarted = Time.realtimeSinceStartup;
            if (hosting ? manager.StartHost() : manager.StartClient()) return true;
            BackToMenu(hosting ? "방을 열지 못했습니다. 포트 " + Port + "을 다른 창이 쓰고 있는지 확인하세요." : "연결을 시작하지 못했습니다. 주소를 확인하세요.");
            return false;
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Pending = false;
            string refused = null;
            bool own = request.ClientNetworkId == NetworkManager.ServerClientId;
            // 참가자가 보낸 것: "방 이름|빌드 번호" (옛 빌드는 방 이름만 보낸다)
            string sent = request.Payload != null && request.Payload.Length > 0 ? Encoding.UTF8.GetString(request.Payload) : "";
            int bar = sent.LastIndexOf('|');
            string theirs = bar >= 0 ? sent.Substring(bar + 1) : "";
            string wanted = CleanName(bar >= 0 ? sent.Substring(0, bar) : sent);
            int seat = 0;
            while (seat < RoomSize && seats.ContainsValue(seat)) seat++;
            if (!own && theirs != Build)
                refused = "빌드가 서로 다릅니다. 방장은 " + Build + ", 참가자는 " + (theirs.Length > 0 ? theirs : "옛 빌드") + "입니다. 같은 빌드를 받아 주세요.";
            else if (!own && wanted.Length > 0 && !string.Equals(wanted, RoomName, System.StringComparison.OrdinalIgnoreCase))
                refused = "방 이름이 다릅니다. 이 주소에 열린 방은 “" + RoomName + "”입니다.";
            else if (seat >= RoomSize) refused = "이 방은 이미 " + RoomSize + "명이 모였습니다.";
            else if (!own && JoinGate != null) refused = JoinGate();
            response.Approved = refused == null;
            if (refused != null)
            {
                Debug.Log("[DuskSession] 거절: 손님 " + request.ClientNetworkId + " · " + refused);
                response.CreatePlayerObject = false;
                response.Reason = refused;
                return;
            }
            seats[request.ClientNetworkId] = seat;
            Debug.Log("[DuskSession] 들어옴: 손님 " + request.ClientNetworkId + " → " + (seat + 1) + "번 자리");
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
            Debug.Log("[DuskSession] 연결 완료 알림: " + id + (id == manager.LocalClientId ? " (나)" : ""));
            if (id == manager.LocalClientId) EnterWorld();
        }

        float connectStarted;
        /// <summary>참가자: 방장에게 닿은 뒤 방 정보를 다 받기까지 기다리는 시간(초). 넘으면 멈춘 것으로 보고 첫 화면으로 돌아간다.</summary>
        public const float ConnectTimeout = 30f;

        void Update()
        {
            // 접속이 끝나지 않고 멈춰 있으면 까닭을 알리고 돌아간다(예전에는 "방에 접속하는 중…"에서 끝없이 기다렸다)
            if (!connecting || inWorld || waiting.Length > 0 || manager == null || manager.IsServer || !manager.IsListening) return;
            if (manager.IsConnectedClient) { Debug.Log("[DuskSession] 연결은 끝났는데 알림이 없었다: 들어간다"); EnterWorld(); return; }
            if (Time.realtimeSinceStartup - connectStarted < ConnectTimeout) return;
            Debug.LogWarning("[DuskSession] " + ConnectTimeout + "초 동안 방 정보를 받지 못했다. approved=" + manager.IsApproved + " connected=" + manager.IsConnectedClient);
            leaving = true;
            manager.Shutdown();
            BackToMenu("방장에게는 닿았지만 방 정보를 받지 못했습니다. 방장과 같은 날짜의 빌드인지 확인하고 다시 시도하세요.");
        }

        public void EnterWorld()
        {
            if (!inWorld) Debug.Log("[DuskSession] 방에 들어왔다");
            connecting = false;
            inWorld = true;
            preview.gameObject.SetActive(false);
        }

        void Disconnected(ulong id)
        {
            seats.Remove(id);
            Debug.Log("[DuskSession] 끊김 알림: " + id + " · " + manager.DisconnectReason);
            if (leaving) { if (id == manager.LocalClientId) leaving = false; return; }
            if (!manager.IsServer || id == manager.LocalClientId)
                BackToMenu(string.IsNullOrEmpty(manager.DisconnectReason) ? (connecting ? "방에 들어가지 못했습니다. 참가 코드(또는 주소)와 방 이름, 방이 열려 있는지 확인하세요." : "방 연결이 종료되었습니다.") : manager.DisconnectReason);
        }

        void TransportFailed()
        {
            Debug.LogWarning("[DuskSession] 수송 실패");
            TransportFailedMenu();
        }

        void TransportFailedMenu() => BackToMenu("방에 연결할 수 없습니다. 주소를 확인하고, 방장이 먼저 방을 만들었는지 보세요.");

        void BackToMenu(string text)
        {
            connecting = false;
            waiting = "";
            inWorld = false;
            IsOpenHost = false;
            JoinCode = "";
            message = text;
            if (preview != null) preview.gameObject.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Leave()
        {
            leaving = true;      // 스스로 나간 것이다: 뒤따라 오는 "연결 종료" 알림을 오류처럼 보여 주지 않는다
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
            heading = Text(34, new Color(.94f,.93f,.88f), FontStyle.Bold);
            body = Text(15, new Color(.90f,.88f,.83f));
            caption = Text(12, new Color(.76f,.76f,.72f));
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 15, alignment = TextAnchor.MiddleCenter };
            picked = new GUIStyle(button) { fontStyle = FontStyle.Bold };
            picked.normal.textColor = new Color(1f, .82f, .5f);
            field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 15, alignment = TextAnchor.MiddleLeft };
        }

        static readonly Color Ink = new(.067f,.073f,.081f,.95f), Rule = new(.78f,.72f,.55f);

        void OnGUI()
        {
            if (Application.isBatchMode) return;
            if (body == null) MakeStyles();
            var oldMatrix = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), .48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w = Screen.width / scale, h = Screen.height / scale;
            if (!inWorld) FirstScreen(w, h);
            else if (Cursor.lockState != CursorLockMode.Locked) RoomMenu(w, h, scale);
            else menuRect = default;
            GUI.matrix = oldMatrix;
        }

        // ---- 첫 화면: 왼쪽에 방 만들기, 오른쪽에 방 참가
        void FirstScreen(float w, float h)
        {
            var lan = DuskLanRoom.Current;
            const float pw = 330f, ph = 316f, gap = 12f;
            float x = Mathf.Max(20, (w - pw * 2f - gap) * .5f), y = Mathf.Max(10, h - ph - Mathf.Max(24, h * .08f));
            GUI.enabled = !connecting;

            // 방 만들기
            Panel(new Rect(x, y, pw, ph), Ink);
            Panel(new Rect(x + 22, y + 20, 34, 2), Rule);
            GUI.Label(new Rect(x + 20, y + 26, pw - 40, 22), "경성  ·  북촌", caption);
            GUI.Label(new Rect(x + 19, y + 46, pw - 30, 48), "흐릿한 기억", heading);
            GUI.Label(new Rect(x + 22, y + 104, 70, 28), "방 이름", body);
            hostName = GUI.TextField(new Rect(x + 96, y + 104, pw - 118, 28), hostName ?? "", 16, field);
            GUI.Label(new Rect(x + 22, y + 142, 70, 28), "인원", body);
            for (int n = MinRoomSize; n <= Capacity; n++)
                if (GUI.Button(new Rect(x + 96 + (n - MinRoomSize) * 53f, y + 142, 49, 28), n + "명", hostSize == n ? picked : button)) hostSize = n;
            Panel(new Rect(x + 96 + (hostSize - MinRoomSize) * 53f, y + 171, 49, 2), Rule);
            if (GUI.Button(new Rect(x + 22, y + 186, pw - 44, 42), "방 만들기", button))
            {
                PlayerPrefs.SetString("Dusk.RoomName", CleanName(hostName));
                PlayerPrefs.SetInt("Dusk.RoomSize", hostSize);
                HostOnline(hostName, hostSize);
            }
            string mine = lan != null && lan.Addresses.Length > 0 ? string.Join("   ", lan.Addresses) : "찾지 못함";
            GUI.Label(new Rect(x + 22, y + 234, pw - 40, 20), "이 PC 주소:  " + mine, caption);
            GUI.Label(new Rect(x + 22, y + 254, pw - 40, 54), DuskRelay.Linked
                ? "방을 만들면 화면 위에 여섯 글자 참가 코드가 뜹니다. 친구들에게 그 코드만 알려 주면 각자 집에서 들어옵니다."
                : "참가 코드는 아직 쓸 수 없습니다(Unity Cloud 연결 전). 지금은 같은 공유기나 가상 LAN 에서 이 주소로 들어옵니다.", caption);

            // 방 참가
            float jx = x + pw + gap;
            Panel(new Rect(jx, y, pw, ph), Ink);
            Panel(new Rect(jx + 22, y + 20, 34, 2), Rule);
            GUI.Label(new Rect(jx + 20, y + 26, pw - 40, 22), "방 참가", body);
            GUI.Label(new Rect(jx + 22, y + 54, 70, 28), "참가 코드", body);
            joinAddress = GUI.TextField(new Rect(jx + 96, y + 54, pw - 118, 28), joinAddress ?? "", 64, field);
            GUI.Label(new Rect(jx + 22, y + 88, 70, 28), "방 이름", body);
            joinName = GUI.TextField(new Rect(jx + 96, y + 88, pw - 118, 28), joinName ?? "", 16, field);
            if (GUI.Button(new Rect(jx + 22, y + 124, pw - 44, 36), string.IsNullOrWhiteSpace(joinAddress) ? "이 PC의 방에 참가" : DuskRelay.LooksLikeCode(joinAddress) ? "참가 코드로 들어가기" : "주소로 참가", button))
                JoinFromMenu(string.IsNullOrWhiteSpace(joinAddress) ? "127.0.0.1" : joinAddress, joinName);
            GUI.Label(new Rect(jx + 22, y + 166, pw - 40, 20), "같은 공유기에서 열린 방", caption);
            int shown = 0;
            if (lan != null)
                foreach (var room in lan.Found)
                {
                    if (shown >= 3) break;
                    bool full = room.players >= room.size;
                    GUI.enabled = !connecting && !full && !room.playing;
                    string text = room.name + "   " + room.players + " / " + room.size + "명" + (room.playing ? "  · 게임 중" : full ? "  · 가득 참" : "") + "   " + room.address;
                    if (GUI.Button(new Rect(jx + 22, y + 188 + shown * 30f, pw - 44, 27), text, button)) JoinFromMenu(room.address, room.name);
                    shown++;
                }
            GUI.enabled = !connecting;
            if (shown == 0) GUI.Label(new Rect(jx + 22, y + 188, pw - 40, 40), "방장이 알려 준 여섯 글자 참가 코드를 위에 적으세요. (같은 공유기라면 주소를 적어도 됩니다.)", caption);
            GUI.enabled = true;
            GUI.Label(new Rect(x + 22, y + ph + 4, 300, 18), "빌드 " + Build + "  ·  " + Application.platform, caption);
            if (connecting || message.Length > 0)
            {
                Panel(new Rect(jx + 14, y + ph - 42, pw - 28, 34), new Color(.42f,.25f,.09f,.88f));
                GUI.Label(new Rect(jx + 22, y + ph - 42, pw - 44, 34), connecting ? (waiting.Length > 0 ? waiting : "방에 접속하는 중…") : message, caption);
            }
        }

        void JoinFromMenu(string address, string roomName)
        {
            if (DuskRelay.LooksLikeCode(address)) { JoinByCode(address, roomName); return; }
            if (DuskLanRoom.Current != null && !DuskLanRoom.Current.JoinAt(address, roomName)) message = DuskLanRoom.Current.LastError;
            else if (DuskLanRoom.Current == null) JoinAt(address, roomName);
            if (!string.IsNullOrWhiteSpace(address) && address != "127.0.0.1") PlayerPrefs.SetString("Dusk.JoinAddress", address.Trim());
        }

        // ---- 방 안: Esc 로 커서를 풀었을 때만. 방 정보, 조작법, 방 나가기
        static readonly string[] Keys =
        {
            "WASD  이동", "Shift  달리기", "Ctrl  천천히 걷기", "Space  점프", "C  앉기", "V  1인칭 ↔ 3인칭", "Alt + 마우스  둘러보기",
            "F  줍기 · 내놓기 · 놀잇감", "G  내려놓기", "E  전차 타고 내리기", "Tab  두루마리 다시 보기", "T  누르고 말하기", "Y  글 채팅", "`  감정 표현 (누르고 있기)", "N  마을 놀이 수첩"
        };

        void RoomMenu(float w, float h, float scale)
        {
            var game = DuskLiarGame.Current;
            var lan = DuskLanRoom.Current;
            const float pw = 300f;
            float ph = 150f + Keys.Length * 19f, x = w - pw - 16f, y = 16f;
            menuRect = new Rect(x * scale, y * scale, pw * scale, ph * scale);
            Panel(new Rect(x, y, pw, ph), Ink);
            Panel(new Rect(x + 18, y + 16, 34, 2), Rule);
            string name = RoomName.Length > 0 ? RoomName : "북촌";
            int players = game != null ? game.OccupiedSeats : 0, size = game != null ? game.RoomSize : RoomSize;
            GUI.Label(new Rect(x + 18, y + 22, pw - 36, 26), "방  “" + name + "”   " + players + " / " + size + "명", body);
            string where = JoinCode.Length > 0 ? "참가 코드:  " + JoinCode
                : HostNote.Length > 0 ? HostNote
                : manager.IsServer
                ? (IsOpenHost ? "내 주소:  " + (lan != null && lan.Addresses.Length > 0 ? string.Join("   ", lan.Addresses) : "찾지 못함") : "이 PC 안에서만 열린 방")
                : "방장 주소:  " + JoinedAddress;
            GUI.Label(new Rect(x + 18, y + 46, pw - 36, HostNote.Length > 0 && JoinCode.Length == 0 ? 0 : 20), where, caption);
            if (HostNote.Length > 0 && JoinCode.Length == 0) GUI.Label(new Rect(x + 18, y + 110, pw - 36, 20), "참가 코드를 못 받아 주소 방으로 열었습니다", caption);
            if (GUI.Button(new Rect(x + 18, y + 72, pw - 36, 32), "방 나가기", button)) Leave();
            GUI.Label(new Rect(x + 18, y + 110, pw - 36, 20), "화면을 누르면 다시 걷습니다 (Esc: 이 창)   빌드 " + Build, caption);
            for (int i = 0; i < Keys.Length; i++) GUI.Label(new Rect(x + 18, y + 134 + i * 19f, pw - 36, 19), Keys[i], caption);
        }
    }
}

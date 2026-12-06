using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// Optional private-LAN room for five separate PCs. The existing "방 만들기 / 같은 PC의 방 참가" buttons and
    /// BukchonSession are unchanged (loopback, port 17776). Only when a player presses "LAN 방 열기" does the host
    /// listen on the LAN, and others join by typing that host's private IPv4 address. No outside service is used.
    /// </summary>
    public sealed class DuskLanRoom : MonoBehaviour
    {
        public string joinAddress = "";
        public bool IsLanHost { get; private set; }
        public string LastError { get; private set; } = "";

        Font font;
        GUIStyle label, small, button, field;
        string[] addresses = Array.Empty<string>();

        void Awake()
        {
            if (!Application.isBatchMode)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 24);
        }

        IEnumerator Start()
        {
            addresses = LocalAddresses().ToArray();
            yield return null;
            yield return null;
            // Launch arguments for multi-process checks:  -duskHost | -duskLanHost | -duskJoin [private IPv4]
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (Is(args[i], "-duskHost")) { if (BukchonSession.Current != null) BukchonSession.Current.Host(); }
                else if (Is(args[i], "-duskLanHost")) HostLan();
                else if (Is(args[i], "-duskJoin"))
                {
                    bool hasAddress = i + 1 < args.Length && !args[i + 1].StartsWith("-");
                    if (hasAddress) JoinAt(args[i + 1]);
                    else if (BukchonSession.Current != null) BukchonSession.Current.Join();
                }
            }
        }

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        void OnDestroy()
        {
            if (font != null) Destroy(font);
        }

        void Update()
        {
            var m = NetworkManager.Singleton;
            if (IsLanHost && (m == null || !m.IsListening)) IsLanHost = false;
        }

        /// <summary>Opens the room to the private LAN on the usual port. The same-PC join keeps working against it.</summary>
        public bool HostLan()
        {
            if (!Ready()) return false;
            // the session's own room start (seat table, menu state, approval), only listening on the LAN as well
            if (!BukchonSession.Current.HostLan()) { LastError = "LAN 방을 열지 못했습니다. 포트 " + BukchonSession.Port + "을 다른 창이 쓰고 있는지 확인하세요."; return false; }
            IsLanHost = true;
            addresses = LocalAddresses().ToArray();
            LastError = "";
            return true;
        }

        /// <summary>Joins a LAN room by the host's private IPv4 address (10.x, 172.16-31.x, 192.168.x, 169.254.x or 127.x).</summary>
        public bool JoinAt(string address)
        {
            if (!IsPrivateAddress(address, out string clean)) { LastError = "사설 LAN 주소(예: 192.168.0.12)만 입력할 수 있습니다."; return false; }
            if (!Ready()) return false;
            if (!BukchonSession.Current.JoinAt(clean)) { LastError = "연결을 시작하지 못했습니다."; return false; }
            joinAddress = clean;
            LastError = "";
            return true;
        }

        bool Ready()
        {
            var session = BukchonSession.Current;
            if (session == null || session.manager == null) { LastError = "방 관리자를 찾지 못했습니다."; return false; }
            if (session.IsBusy) { LastError = "이미 방에 들어와 있거나 접속하는 중입니다."; return false; }
            return true;
        }

        public static bool IsPrivateAddress(string text, out string clean)
        {
            clean = (text ?? "").Trim();
            if (!IPAddress.TryParse(clean, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            clean = ip.ToString();
            return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        }

        /// <summary>This PC's private IPv4 addresses, to read out to the others.</summary>
        public static List<string> LocalAddresses()
        {
            var result = new List<string>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                    {
                        string s = a.Address.ToString();
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && !s.StartsWith("127.") && IsPrivateAddress(s, out _) && !result.Contains(s))
                            result.Add(s);
                    }
                }
            }
            catch (Exception) { }
            return result;
        }

        static void Panel(Rect r, Color colour)
        {
            var prior = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prior;
        }

        void OnGUI()
        {
            if (Application.isBatchMode || BukchonSession.Current == null) return;
            var manager = BukchonSession.Current.manager;
            if (manager == null) return;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, alignment = TextAnchor.MiddleLeft, wordWrap = true };
                label.normal.textColor = new Color(0.92f, 0.90f, 0.85f);
                small = new GUIStyle(label) { fontSize = 12 };
                small.normal.textColor = new Color(0.76f, 0.76f, 0.72f);
                button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 14, alignment = TextAnchor.MiddleCenter };
                field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 15, alignment = TextAnchor.MiddleLeft };
            }
            var oldMatrix = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            string mine = addresses.Length > 0 ? string.Join("  ·  ", addresses) : "찾지 못함";
            if (!manager.IsListening)
            {
                // beside the session's own menu panel, bottom-aligned with it
                const float pw = 300f, ph = 186f;
                float x = Mathf.Max(28, w * 0.055f) + 386f + 12f, y = h - ph - Mathf.Max(30, h * 0.09f);
                if (x + pw > w - 8) { x = w - pw - 8; y -= 286f; }
                Panel(new Rect(x, y, pw, ph), new Color(0.067f, 0.073f, 0.081f, 0.95f));
                GUI.Label(new Rect(x + 18, y + 10, pw - 30, 24), "다른 PC와 함께 (사설 LAN)", label);
                GUI.Label(new Rect(x + 18, y + 34, pw - 30, 34), "같은 공유기에 있는 PC끼리만 연결됩니다. 이 PC 주소: " + mine, small);
                if (GUI.Button(new Rect(x + 18, y + 74, pw - 36, 34), "LAN 방 열기", button)) HostLan();
                joinAddress = GUI.TextField(new Rect(x + 18, y + 118, 150, 30), joinAddress ?? "", 15, field);
                if (GUI.Button(new Rect(x + 176, y + 118, pw - 194, 30), "IP로 참가", button)) JoinAt(joinAddress);
                GUI.Label(new Rect(x + 18, y + 152, pw - 30, 30), LastError.Length > 0 ? LastError : "방을 연 PC의 주소를 입력하세요. 포트 " + BukchonSession.Port, small);
            }
            else if (IsLanHost)
            {
                Panel(new Rect(196, 17, 300, 37), new Color(0.055f, 0.06f, 0.07f, 0.78f));
                GUI.Label(new Rect(206, 19, 286, 32), "LAN 방  ·  " + mine + "  :  " + BukchonSession.Port, small);
            }
            GUI.matrix = oldMatrix;
        }
    }
}

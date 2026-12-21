using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// 방 찾기와 주소. 방을 연 PC는 1초마다 같은 공유기 안에 "방 이름 · 인원"을 알리고(UDP 17777, 바깥 서비스는 쓰지 않는다),
    /// 첫 화면은 그렇게 들린 방을 목록으로 보여 준다. 다른 집에 있는 사람은 방장 PC의 주소를 직접 적어 들어온다
    /// (그 주소는 공유기 포트 열기나 Tailscale·Radmin VPN 같은 가상 LAN 으로 닿아야 한다). 화면은 BukchonSession 이 그린다.
    /// </summary>
    public sealed class DuskLanRoom : MonoBehaviour
    {
        public const int BeaconPort = 17777;
        const string Magic = "BLURRY1";

        public struct Room
        {
            public string name, address;
            public int players, size;
            public bool playing;
            public float heardAt;
        }

        public static DuskLanRoom Current { get; private set; }
        public string joinAddress = "";
        public bool IsLanHost => BukchonSession.Current != null && BukchonSession.Current.IsOpenHost;
        public string LastError { get; private set; } = "";
        /// <summary>이 PC의 사설 주소(친구에게 불러 줄 것).</summary>
        public string[] Addresses { get; private set; } = Array.Empty<string>();
        /// <summary>최근 3초 안에 들린 방.</summary>
        public readonly List<Room> Found = new List<Room>();

        UdpClient listener, sender;
        float nextBeacon, nextAddresses;

        void Awake()
        {
            Current = this;
        }

        IEnumerator Start()
        {
            Addresses = LocalAddresses().ToArray();
            Listen();
            yield return null;
            yield return null;
            // Launch arguments for multi-process checks:
            //   -duskHost | -duskLanHost | -duskRoom <이름> [-duskSize n] | -duskJoin [주소] [-duskRoomName <이름>]
            //   중계(참가 코드): -duskOnline <이름> [-duskSize n] | -duskCode <코드> [-duskRoomName <이름>]   (한 PC에서 여럿이면 창마다 -duskProfile <이름>)
            var args = Environment.GetCommandLineArgs();
            int size = BukchonSession.Capacity;
            string roomName = "";
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (Is(args[i], "-duskSize")) int.TryParse(args[i + 1], out size);
                else if (Is(args[i], "-duskRoomName")) roomName = args[i + 1];
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (Is(args[i], "-duskHost")) { if (BukchonSession.Current != null) BukchonSession.Current.Host(); }
                else if (Is(args[i], "-duskLanHost")) HostLan();
                else if (Is(args[i], "-duskRoom") && i + 1 < args.Length) { if (Ready()) BukchonSession.Current.HostRoom(args[i + 1], size); }
                else if (Is(args[i], "-duskOnline") && i + 1 < args.Length) { if (Ready()) BukchonSession.Current.HostOnline(args[i + 1], size); }
                else if (Is(args[i], "-duskCode") && i + 1 < args.Length) { if (Ready()) BukchonSession.Current.JoinByCode(args[i + 1], roomName); }
                else if (Is(args[i], "-duskJoin"))
                {
                    bool hasAddress = i + 1 < args.Length && !args[i + 1].StartsWith("-");
                    if (hasAddress) JoinAt(args[i + 1], roomName);
                    else if (BukchonSession.Current != null) BukchonSession.Current.Join();
                }
            }
        }

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        void OnDestroy()
        {
            if (Current == this) Current = null;
            try { listener?.Close(); } catch (Exception) { }
            try { sender?.Close(); } catch (Exception) { }
        }

        void Listen()
        {
            try
            {
                listener = new UdpClient();
                listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                listener.Client.Bind(new IPEndPoint(IPAddress.Any, BeaconPort));
                listener.Client.Blocking = false;
            }
            catch (Exception) { listener = null; }      // 목록 없이도 주소로는 들어갈 수 있다
        }

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (now >= nextAddresses)
            {
                nextAddresses = now + 5f;
                Addresses = LocalAddresses().ToArray();
            }
            Hear(now);
            for (int i = Found.Count - 1; i >= 0; i--) if (now - Found[i].heardAt > 3.2f) Found.RemoveAt(i);
            var session = BukchonSession.Current;
            if (session != null && session.IsOpenHost && session.manager != null && session.manager.IsServer && now >= nextBeacon)
            {
                nextBeacon = now + 1f;
                Shout(session);
            }
        }

        void Shout(BukchonSession session)
        {
            try
            {
                if (sender == null) sender = new UdpClient { EnableBroadcast = true };
                var game = DuskLiarGame.Current;
                int players = game != null ? game.OccupiedSeats : 1;
                bool playing = game != null && game.Phase != DuskPhase.Waiting;
                byte[] data = Encoding.UTF8.GetBytes(Magic + "|" + session.RoomName + "|" + players + "|" + session.RoomSize + "|" + (playing ? 1 : 0));
                sender.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, BeaconPort));
                // 공유기마다 255.255.255.255 를 한 어댑터로만 내보내기도 한다: 각 사설 주소의 /24 로도 알린다
                foreach (string a in Addresses)
                {
                    int dot = a.LastIndexOf('.');
                    if (dot > 0 && IPAddress.TryParse(a.Substring(0, dot) + ".255", out var subnet)) sender.Send(data, data.Length, new IPEndPoint(subnet, BeaconPort));
                }
            }
            catch (Exception) { }
        }

        void Hear(float now)
        {
            if (listener == null) return;
            try
            {
                for (int guard = 0; guard < 16 && listener.Available > 0; guard++)
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = listener.Receive(ref from);
                    var part = Encoding.UTF8.GetString(data).Split('|');
                    if (part.Length < 5 || part[0] != Magic) continue;
                    string address = from.Address.ToString();
                    if (Array.IndexOf(Addresses, address) >= 0) address = "127.0.0.1";      // 이 PC에서 연 방
                    int.TryParse(part[2], out int players);
                    int.TryParse(part[3], out int size);
                    var room = new Room { name = BukchonSession.CleanName(part[1]), address = address, players = players, size = size, playing = part[4] == "1", heardAt = now };
                    int at = Found.FindIndex(r => r.address == address);
                    if (at >= 0) Found[at] = room; else Found.Add(room);
                }
            }
            catch (Exception) { }
        }

        /// <summary>Opens the room to the private LAN on the usual port. The same-PC join keeps working against it.</summary>
        public bool HostLan()
        {
            if (!Ready()) return false;
            if (!BukchonSession.Current.HostLan()) { LastError = "방을 열지 못했습니다. 포트 " + BukchonSession.Port + "을 다른 창이 쓰고 있는지 확인하세요."; return false; }
            LastError = "";
            return true;
        }

        /// <summary>방장 PC의 주소로 들어간다. IPv4 주소나 호스트 이름(예: 192.168.0.12, 100.x.y.z, my-pc)을 받는다.</summary>
        public bool JoinAt(string address, string roomName = "")
        {
            if (!Resolve(address, out string clean)) { LastError = "주소를 알아볼 수 없습니다. 예: 192.168.0.12"; return false; }
            if (!Ready()) return false;
            if (!BukchonSession.Current.JoinAt(clean, roomName)) { LastError = "연결을 시작하지 못했습니다."; return false; }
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

        /// <summary>적은 주소를 IPv4 로 바꾼다(숫자 주소는 그대로, 이름은 찾아본다).</summary>
        public static bool Resolve(string text, out string clean)
        {
            clean = (text ?? "").Trim();
            if (clean.Length == 0) return false;
            int colon = clean.LastIndexOf(':');
            if (colon > 0 && clean.IndexOf('.') >= 0) clean = clean.Substring(0, colon);       // "주소:포트"로 적어도 주소만 쓴다
            if (IPAddress.TryParse(clean, out var ip)) { if (ip.AddressFamily != AddressFamily.InterNetwork) return false; clean = ip.ToString(); return true; }
            try
            {
                foreach (var a in Dns.GetHostAddresses(clean))
                    if (a.AddressFamily == AddressFamily.InterNetwork) { clean = a.ToString(); return true; }
            }
            catch (Exception) { }
            return false;
        }

        public static bool IsPrivateAddress(string text, out string clean)
        {
            clean = (text ?? "").Trim();
            if (!IPAddress.TryParse(clean, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            clean = ip.ToString();
            // 10.x, 172.16-31.x, 192.168.x, 169.254.x, 127.x 와 Tailscale 같은 가상 LAN(100.64-127.x)
            return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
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
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && !s.StartsWith("127.") && !s.StartsWith("169.254.") && IsPrivateAddress(s, out _) && !result.Contains(s))
                            result.Add(s);
                    }
                }
            }
            catch (Exception) { }
            return result;
        }
    }
}

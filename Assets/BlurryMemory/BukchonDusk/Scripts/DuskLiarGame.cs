using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>Briefing (added last so the older numbers keep their meaning) comes between Starting and Collect:
    /// everyone has their scroll and the collecting clock has not started.</summary>
    /// Guess(끝에 추가)는 Vote와 Result 사이: 라이어가 지목되었을 때만, 라이어가 시민의 지령을 맞혀 볼 마지막 기회.
    public enum DuskPhase : byte { Waiting, Starting, Collect, Return, Reveal, Speech, FreeTalk, Vote, Result, Briefing, Guess }
    public enum DuskAct : byte { Ready, Pick, Drop, Submit, Skip, Vote, Rematch, Stow, Guess, Emote, Start }

    /// <summary>Words of the round. There is no single right object: several props fit every directive.</summary>
    public static class DuskLiarContent
    {
        public static readonly string[] ItemNames =
        {
            "붓", "벼루", "서책", "주판", "등잔", "짚신", "보따리", "표주박", "갓", "엽전 꾸러미", "놋그릇", "부채"
        };

        public static readonly string[] Categories =
        {
            "과거 시험 전날 밤",
            "새벽에 몰래 집을 떠나던 날",
            "장터에서 값을 흥정하던 때",
            "귀한 손님이 오시는 날",
            "한여름 대청마루의 낮잠",
            "서당에서 혼나던 날",
            "혼례 날 아침",
            "비 오는 밤, 손님 없는 주막",
            "빚을 갚으러 가던 길",
            "아버지의 유품을 정리하던 날",
            "나룻배를 기다리던 강가",
            "글 모르는 어머니께 편지를 읽어 드리던 밤"
        };

        // Two per directive (index = directive * 2 + variant). Only the liar ever receives one.
        public static readonly string[] Memories =
        {
            "먹 가는 소리가 밤새 그치지 않았다. 누군가 고개를 숙이고 오래 앉아 있었다.",
            "종이 위로 불빛 그림자가 흔들렸다. 눈이 몹시 아팠다.",
            "문을 소리 없이 닫았다. 등이 무거웠다.",
            "아직 어두운 길. 발끝이 젖어 있었고, 뒤를 돌아보지 않았다.",
            "손가락이 바쁘게 움직였다. 누가 큰 소리를 질렀다.",
            "쇳소리와 사람 냄새. 손에 쥔 것이 묵직했다.",
            "가장 좋은 것을 꺼내 닦던 손. 누가 오기로 한 날이었을까.",
            "대문 밖에서 헛기침 소리가 들렸다. 온 집안이 숨을 죽였다.",
            "매미 소리, 마루에 닿던 서늘한 감촉.",
            "땀이 식던 그늘. 손에 무언가 들려 있었다.",
            "회초리 소리. 손바닥이 얼얼했다.",
            "글 읽는 소리가 갑자기 멈췄다. 모두가 나를 보았다.",
            "온 집안이 분주했다. 누군가 울고 있었다.",
            "새 옷 냄새. 마당에 깔린 멍석.",
            "빗소리. 기름 타는 냄새와 식어 버린 그릇.",
            "젖은 신발 한 켤레가 문가에 놓여 있었다. 아무도 오지 않았다.",
            "셈을 몇 번이나 다시 했다. 맞지 않았다.",
            "무거운 것을 품에 안고 고개를 숙인 채 걸었다.",
            "먼지 냄새. 오래 닫혀 있던 함.",
            "손때 묻은 것을 차마 버리지 못했다.",
            "물소리. 발이 몹시 아팠다.",
            "강바람에 무언가 날아갈 뻔했다. 배는 오지 않았다.",
            "누군가 내 입만 바라보았다.",
            "불빛 아래 글자가 흐려졌다. 목이 메었다."
        };

        // The same directives as they are written on the scroll (index = directive).
        public static readonly string[] ScrollDirectives =
        {
            "과거 시험 전날 밤에 곁에 두었을\n물건 하나를 생각하여 찾아오시오.",
            "새벽에 몰래 집을 떠나던 날 챙겼을\n물건 하나를 생각하여 찾아오시오.",
            "장터에서 값을 흥정하던 때 손에 있던\n물건 하나를 생각하여 찾아오시오.",
            "귀한 손님이 오시는 날 내놓았을\n물건 하나를 생각하여 찾아오시오.",
            "한여름 대청마루에서 낮잠 들 적에\n곁에 있던 물건 하나를 찾아오시오.",
            "서당에서 혼나던 날 손에 있었을\n물건 하나를 생각하여 찾아오시오.",
            "혼례 날 아침에 집 안에 있었을\n물건 하나를 생각하여 찾아오시오.",
            "비 오는 밤 손님 없는 주막에 있었을\n물건 하나를 생각하여 찾아오시오.",
            "빚을 갚으러 가던 길에 지녔을\n물건 하나를 생각하여 찾아오시오.",
            "아버지의 유품을 정리하던 날 나온\n물건 하나를 생각하여 찾아오시오.",
            "나룻배를 기다리던 강가에서 지녔을\n물건 하나를 생각하여 찾아오시오.",
            "글 모르는 어머니께 편지를 읽어 드리던\n밤에 곁에 있던 물건 하나를 찾아오시오."
        };

        public const string ScrollTitle = "은밀히 전하는 글";
        public const string ScrollCitizen = "그대는 시민이오.";
        public const string ScrollCitizenClose = "정한 답은 따로 없으니 뜻에 맞는 것을 고르시오.\n다 읽었거든 말아서 허리춤에 갈무리하시오.";
        public const string ScrollLiar = "그대는 라이어이오.";
        public const string ScrollLiarOpen = "남들이 받은 글은 그대에게 닿지 않았소.\n다만 흐릿한 기억 하나가 남아 있소.";
        public const string ScrollLiarClose = "남의 걸음과 손을 살펴 그럴듯한 물건을 고르고,\n까닭을 지어 시민인 양 말하시오.\n다 읽었거든 말아서 허리춤에 갈무리하시오.";

        // ---- the shops. Index = theme: 0 printing house, 1 tailor, 2 bakery. Anchors ShopProp_/ShopSign_ 01..03 follow the theme.
        public const int ShopCount = 3;
        public static readonly string[] ShopNames = { "인쇄소", "양복점", "제과점" };
        /// <summary>NN of the HouseDoor_/HouseInside_/PickupShelf_ anchors of each shop. Every other house is an ordinary room.</summary>
        public static readonly int[] ShopHouseNumbers = { 1, 2, 5 };
        /// <summary>Resources names of the supplied models; the colour map is the same name + "Color".</summary>
        public static readonly string[] ShopModels = { "BukchonPress", "BukchonSewingMachine", "BukchonBakeryCase" };
        /// <summary>The three kinds laid in each shop (indices into ItemNames): 서책·붓·벼루 / 보따리·갓·짚신 / 주판·놋그릇·엽전 꾸러미.</summary>
        public static readonly int[][] ShopKinds = { new[] { 2, 0, 1 }, new[] { 6, 8, 5 }, new[] { 3, 10, 9 } };
        /// <summary>Kinds a citizen could reasonably bring for each directive (index = Categories). Not a rule of the game: only a guarantee that every directive has many candidates on the shelves.</summary>
        public static readonly int[][] DirectiveKinds =
        {
            new[] { 0, 1, 2, 4 },           // 과거 전날 밤: 붓 벼루 서책 등잔
            new[] { 5, 6, 7, 9 },           // 새벽 가출: 짚신 보따리 표주박 엽전
            new[] { 3, 9, 6, 10 },          // 장터 흥정: 주판 엽전 보따리 놋그릇
            new[] { 10, 11, 8, 4 },         // 귀한 손님: 놋그릇 부채 갓 등잔
            new[] { 11, 7, 5 },             // 여름 낮잠: 부채 표주박 짚신
            new[] { 0, 2, 1, 3 },           // 서당: 붓 서책 벼루 주판
            new[] { 8, 10, 11, 6 },         // 혼례: 갓 놋그릇 부채 보따리
            new[] { 4, 7, 10, 5 },          // 주막: 등잔 표주박 놋그릇 짚신
            new[] { 9, 3, 6, 8 },           // 빚: 엽전 주판 보따리 갓
            new[] { 8, 0, 2, 1, 4 },        // 유품: 갓 붓 서책 벼루 등잔
            new[] { 5, 7, 6, 8 },           // 강가: 짚신 표주박 보따리 갓
            new[] { 0, 2, 4, 11 }           // 편지 읽어 드리던 밤: 붓 서책 등잔 부채
        };
        /// <summary>Theme (0..2) of a house number, or -1 for an ordinary room.</summary>
        public static int ShopOfHouse(int houseNumber) => Array.IndexOf(ShopHouseNumbers, houseNumber);
        /// <summary>Theme (0..2) whose shop a kind belongs to, or -1 for the kinds kept in the ordinary rooms (등잔·표주박·부채).</summary>
        public static int ShopOfKind(int kind)
        {
            for (int s = 0; s < ShopKinds.Length; s++) if (Array.IndexOf(ShopKinds[s], kind) >= 0) return s;
            return -1;
        }

        public static string ItemName(int kind) => kind >= 0 && kind < ItemNames.Length ? ItemNames[kind] : "빈손";
    }

    /// <summary>
    /// 4 citizens + 1 liar round for the dusk alley. The host runs the rules; clients only ask.
    /// Everything travels as NGO named messages, so the existing BukchonPlayer prefab, BukchonSession and the
    /// NetworkManager settings (loopback, port, approval) stay exactly as they are.
    /// </summary>
    public sealed class DuskLiarGame : MonoBehaviour
    {
        public const int SeatCount = 5;
        public const byte None = 255;
        public const ulong NoClient = ulong.MaxValue;
        public const byte FlagReady = 1, FlagSubmitted = 2, FlagSkip = 4, FlagVoted = 8, FlagRematch = 16, FlagStowed = 32;
        public const float PickRange = 2.4f, SubmitRange = 1.3f;
        /// <summary>한 판을 시작할 수 있는 가장 적은 인원. 방 인원(2~5)은 방장이 방을 만들 때 정한다.</summary>
        public const int MinPlayers = 2;
        const string MsgState = "Dusk.State", MsgRole = "Dusk.Role", MsgAct = "Dusk.Act";
        internal const string MsgVoiceUp = "Dusk.VoiceUp", MsgVoiceDown = "Dusk.VoiceDown";
        const string MsgEmote = "Dusk.Emote";
        const string MsgChatUp = "Dusk.ChatUp", MsgChat = "Dusk.Chat";      // 글 채팅: 자리 → 호스트, 호스트 → 다섯 자리
        internal const string MsgBlastUp = "Dusk.BlastUp", MsgBlast = "Dusk.Blast";      // 딱총·지팡이: 자리 → 호스트, 호스트 → 다섯 자리
        internal const string MsgToyUp = "Dusk.ToyUp", MsgToy = "Dusk.Toy"; // 놀잇감: 자리 → 호스트, 호스트 → 다섯 자리

        public static DuskLiarGame Current { get; private set; }

        [Header("Scene frame (same anchors as BukchonDuskArrival)")]
        public Transform walkStart;
        public Transform walkTurn;
        public float anchorEyeHeight = 1.6f;
        // The first yard was a 1.25 m ring at (-2.3, 5.9): neighbours 1.47 m apart. It is now three times that, 3.75 m
        // (neighbours 4.41 m apart), at (-1.5, 7.5) on the open bend of the road just north of the lane mouth (checked in the editor: five bodies, five walks to the middle, ten sight lines), so that no mat
        // meets the gatehouse, the compound wall, the poles or the shop front. (New field names on purpose: values
        // saved in a scene built for the small ring are not picked up.)
        // That bend is where the tram line comes through: its centre line passed 1.0 m from mat 2 and across the middle of
        // the ring, so the car drove over the seated players. The ring now lies on the open square between the five
        // houses (world 2.5, -20.5): every mat at least 7 m from the track, 2.8 m clear of walls and trees, and no door
        // further than 21 m away. The tram keeps its whole run and passes behind the meeting instead of through it.
        [Tooltip("Middle of the meeting ring in alley metres: x to the right of WalkStart, y ahead of it.")]
        public Vector2 ringCentre = new(-2.5f, 20.5f);
        [Tooltip("Middle of the ring to each mat. Neighbouring mats are 1.1756 times this apart.")]
        public float ringRadius = 3.75f;
        [Tooltip("Turn of the five mats round the middle, degrees.")]
        public float ringTurn = 36f;
        public const float FirstRingRadius = 1.25f;

        [Header("Round lengths (seconds)")]
        // 2026-12-07 값 조정: 수집 180→120, 발언 30→15, 자유 토의 180→90, 투표 30→20, 종류당 3→2개(24개).
        // 지금 씬에는 이 컴포넌트가 직렬화되어 있지 않아(BukchonDuskArrival.Awake가 붙인다) 아래 기본값이 그대로 쓰인다.
        // 씬에 직접 붙여 저장하면 그때부터는 씬의 값이 이긴다.
        public float startSeconds = 5f;
        public float collectSeconds = 120f;
        public float returnSeconds = 20f;
        public float revealSeconds = 8f;
        public float speechSeconds = 15f;
        public float freeTalkSeconds = 90f;
        public float voteSeconds = 20f;
        [Tooltip("라이어가 지목된 뒤 지령을 맞혀 볼 시간(초). 넘기면 틀린 것으로 친다.")]
        public float guessSeconds = 20f;
        [Range(1, 4)] public int copiesPerItem = 2;

        public struct SeatInfo
        {
            public ulong client;
            public byte flags;
            public byte votesReceived;          // filled in only at Result
            public bool Occupied => client != NoClient;
            public bool Has(byte flag) => (flags & flag) != 0;
        }

        public struct ItemInfo
        {
            public byte kind;
            public byte holder;                 // seat carrying it, or None
            public byte shownAt;                // seat it was handed in at, or None
            public Vector3 position;            // where it lies when nobody carries it
        }

        // ------------------------------------------------------------------ replicated state (read-only for callers)
        public DuskPhase Phase { get; private set; }
        public int Round { get; private set; }
        public byte SpeakerSeat { get; private set; } = None;
        /// <summary>0 none, 1 a participant left and the table went back to waiting.</summary>
        public byte Notice { get; private set; }
        public byte ResultLiarSeat { get; private set; } = None;
        public byte ResultAccusedSeat { get; private set; } = None;
        public bool ResultCitizensWin { get; private set; }
        public int ResultCategory { get; private set; } = -1;
        /// <summary>결과에서만: 지목된 라이어가 고른 지령(Categories 번호). 고르지 못했거나 그 단계가 없었으면 -1.</summary>
        public int ResultGuess { get; private set; } = -1;
        /// <summary>결과에서만: 라이어가 지목되어 지령 맞히기까지 갔는가.</summary>
        public bool ResultLiarCaught => ResultLiarSeat != None && ResultAccusedSeat == ResultLiarSeat;
        /// <summary>결과에서만: 지목된 라이어가 지령을 맞혔는가(맞히면 라이어 승).</summary>
        public bool ResultGuessRight => ResultLiarCaught && ResultGuess >= 0 && ResultGuess == ResultCategory;
        public readonly SeatInfo[] SeatTable = new SeatInfo[SeatCount];
        public ItemInfo[] Items { get; private set; } = Array.Empty<ItemInfo>();
        public int StateVersion { get; private set; }
        /// <summary>방장이 정한 방 인원(2~5). 호스트가 알린 값.</summary>
        public int RoomSize { get; private set; } = SeatCount;
        /// <summary>이 화면이 방장(호스트)인가. 대기 중에 게임을 시작할 수 있는 사람.</summary>
        public bool LocalIsHost => manager != null && manager.IsListening && manager.IsServer;
        /// <summary>방장의 자리(없으면 -1).</summary>
        public int HostSeat { get { for (int i = 0; i < SeatCount; i++) if (SeatTable[i].Occupied && SeatTable[i].client == NetworkManager.ServerClientId) return i; return -1; } }
        /// <summary>대기 중: 방장이 시작할 수 있는가(둘 이상이 자리에 섰다).</summary>
        public bool CanStart => Phase == DuskPhase.Waiting && OccupiedSeats >= MinPlayers && CountFlag(FlagReady) == OccupiedSeats;
        public float SecondsLeft => Mathf.Max(0f, phaseEndsAt - Time.realtimeSinceStartup);

        // ---- the round's sky: one start time on the network's server clock, decided by the host, the same for everyone
        [Tooltip("Seconds from the directive (five players) until the apricot sunset is complete. The host's value is sent to everyone.")]
        [Range(240f, 360f)] public float skySeconds = 330f;
        /// <summary>Host's NetworkManager.ServerTime.Time when it handed out the directive; -1 while waiting or before a rematch's directive.</summary>
        public double SkyStartServerTime { get; private set; } = -1;
        /// <summary>The host's skySeconds for this round.</summary>
        public float SkyDurationSeconds { get; private set; } = 330f;
        /// <summary>This client's reading of the shared server clock (seconds).</summary>
        public double ServerClock => manager != null && manager.IsListening ? manager.ServerTime.Time : 0.0;
        public bool SkyRunning => SkyStartServerTime >= 0 && manager != null && manager.IsListening;
        /// <summary>Seconds of the round's sky that have passed; 0 while it is not running.</summary>
        public float SkyElapsed => SkyRunning ? (float)System.Math.Max(0.0, ServerClock - SkyStartServerTime) : 0f;
        /// <summary>0 = the waiting morning, through full day, 1 = the approved apricot sunset (and it stays there). Never moves before five players have their scrolls.</summary>
        public float SkyProgress => SkyRunning ? Mathf.Clamp01(SkyElapsed / Mathf.Max(1f, SkyDurationSeconds)) : 0f;

        // ------------------------------------------------------------------ private to this client
        public int LocalSeat { get; private set; } = -1;
        /// <summary>-1 not dealt yet, 0 citizen, 1 liar.</summary>
        public int LocalRole { get; private set; } = -1;
        public int LocalCategory { get; private set; } = -1;
        public int LocalMemory { get; private set; } = -1;
        public bool LocalIsLiar => LocalRole == 1;

        public event Action StateChanged;
        public event Action<int> SeatArrived;
        /// <summary>자리, 감정 표현 종류(DuskVillager.Emote*). 호스트가 알린 것만 온다.</summary>
        public event Action<int, int> SeatEmoted;
        /// <summary>자리, 글. 호스트가 알린 것만 온다(DuskChat 이 그린다).</summary>
        public event Action<int, string> SeatChatted;

        NetworkManager manager;
        CustomMessagingManager registered;
        bool online, firstSnapshot = true, layoutDone;
        float phaseEndsAt;
        Vector3 origin, forward = Vector3.back, right = Vector3.left;
        readonly Vector3[] seatPos = new Vector3[SeatCount];
        readonly Quaternion[] seatRot = new Quaternion[SeatCount];
        Camera localCamera;
        NetworkObject localCameraOwner;

        void Awake()
        {
            Current = this;
            for (int i = 0; i < SeatCount; i++) SeatTable[i].client = NoClient;
            if (GetComponent<DuskLiarVoice>() == null) gameObject.AddComponent<DuskLiarVoice>();
            if (GetComponent<DuskLiarStage>() == null) gameObject.AddComponent<DuskLiarStage>();
            if (GetComponent<DuskLiarHud>() == null) gameObject.AddComponent<DuskLiarHud>();
            if (GetComponent<DuskLanRoom>() == null) gameObject.AddComponent<DuskLanRoom>();
            if (GetComponent<DuskSkyClock>() == null) gameObject.AddComponent<DuskSkyClock>();
            if (GetComponent<DuskScroll>() == null) gameObject.AddComponent<DuskScroll>();
            if (GetComponent<DuskShops>() == null) gameObject.AddComponent<DuskShops>();
            if (GetComponent<DuskPickGlow>() == null) gameObject.AddComponent<DuskPickGlow>();
            if (GetComponent<DuskEmotes>() == null) gameObject.AddComponent<DuskEmotes>();
            if (GetComponent<DuskChat>() == null) gameObject.AddComponent<DuskChat>();
            if (GetComponent<DuskToys>() == null) gameObject.AddComponent<DuskToys>();
            if (GetComponent<DuskStamps>() == null) gameObject.AddComponent<DuskStamps>();
            if (GetComponent<DuskBlasters>() == null) gameObject.AddComponent<DuskBlasters>();
            if (GetComponent<DuskPalette>() == null) gameObject.AddComponent<DuskPalette>();
        }

        void Start()
        {
            EnsureLayout();
            HookSession();
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (hooked != null && hooked.SpawnOverride == spawnOnMat) hooked.SpawnOverride = null;
        }

        // The room's approval answers with the mat of the seat it has just given out, so the very first network frame
        // already has the player on it for the host, the owner and everyone watching.
        BukchonSession hooked;
        BukchonSession.SeatSpawn spawnOnMat;

        void HookSession()
        {
            var session = BukchonSession.Current;
            if (session == null || ReferenceEquals(session, hooked)) return;
            hooked = session;
            spawnOnMat ??= SpawnOnMat;
            session.SpawnOverride = spawnOnMat;
            session.JoinGate = () => serverStarted && sPhase != DuskPhase.Waiting ? "게임이 진행 중입니다. 이번 판이 끝난 뒤 다시 들어오세요." : null;
        }

        bool SpawnOnMat(int seat, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (seat < 0 || seat >= SeatCount) return false;
            position = SpawnPosition(seat);
            rotation = SeatRotation(seat);
            return true;
        }

        /// <summary>Where the feet of the player of a seat stand on the mat (approval, arrival and gathering all use this).</summary>
        public Vector3 SpawnPosition(int seat) => SeatPosition(seat) + Vector3.up * 0.06f;

        // ------------------------------------------------------------------ layout
        public Vector3 YardCenter { get; private set; }
        public Vector3 SeatPosition(int seat) { EnsureLayout(); return seatPos[Mathf.Clamp(seat, 0, SeatCount - 1)]; }
        public Quaternion SeatRotation(int seat) { EnsureLayout(); return seatRot[Mathf.Clamp(seat, 0, SeatCount - 1)]; }
        /// <summary>Top of the small tray in front of a seat, where the handed-in object is shown.</summary>
        public Vector3 TrayPosition(int seat) => SeatPosition(seat) + SeatRotation(seat) * new Vector3(0f, 0.2f, 0.72f);
        public Vector3 AlleyPoint(float x, float y) => origin + right * x + forward * y;

        public void EnsureLayout()
        {
            if (layoutDone) return;
            layoutDone = true;
            if (walkStart != null)
            {
                origin = walkStart.position - Vector3.up * anchorEyeHeight;
                if (walkTurn != null)
                {
                    Vector3 f = walkTurn.position - walkStart.position;
                    f.y = 0;
                    if (f.sqrMagnitude > 0.0001f) forward = f.normalized;
                }
            }
            right = Vector3.Cross(Vector3.up, forward);
            // The configured place first. Should anything solid stand on a mat or between a mat and the middle (a scene
            // that was changed), the nearest place and turn where all five are free is taken instead. Only the scene's
            // own colliders are asked, before anyone has joined, so every copy of the game finds the same answer.
            float bestCost = float.MaxValue;
            Vector2 bestCentre = ringCentre;
            float bestTurn = ringTurn;
            bool found = false;
            for (int step = 0; step < 7 && !found; step++)
            {
                for (int ix = -step; ix <= step; ix++)
                    for (int iy = -step; iy <= step; iy++)
                    {
                        if (Mathf.Max(Mathf.Abs(ix), Mathf.Abs(iy)) != step) continue;
                        for (int it = 0; it < 12; it++)
                        {
                            float turn = ringTurn + (it % 2 == 0 ? 1 : -1) * ((it + 1) / 2) * 6f;
                            var centre = ringCentre + new Vector2(ix, iy) * 0.5f;
                            float cost = new Vector2(ix, iy).magnitude + it * 0.05f;
                            if (cost >= bestCost || !RingIsFree(centre, turn)) continue;
                            bestCost = cost; bestCentre = centre; bestTurn = turn; found = true;
                        }
                    }
            }
            FindHouses();
            RingCentreUsed = bestCentre;
            RingTurnUsed = bestTurn;
            RingMoved = !found || bestCentre != ringCentre || !Mathf.Approximately(bestTurn, ringTurn);
            RingFree = found;
            PlaceRing(bestCentre, bestTurn);
        }

        // ------------------------------------------------------------------ houses: the objects are indoors
        // The alley model (ArtSource/BukchonDusk/build_alley.py) opens its hanok and marks them with empties:
        //   HouseDoor_NN      middle of the doorway, on the floor line of the front wall
        //   HouseInside_NN    a standing place 1.6 m inside that door
        //   PickupShelf_NN_MM a place on top of a shelf or table in house NN
        // Everything here is read from those names; nothing is hard-coded per building.
        public struct House
        {
            public int number;                  // NN of the anchors
            public Vector3 door, inside;        // world, feet height
            public Vector3 forward, side;       // into the house from the door, and along its front wall
            public float sideMin, sideMax;      // room extent along `side`, measured from the door
            public float depthMin, depthMax;    // room extent along `forward`, measured from the door
            public float floor;                 // world height of the floor
            public int shelves;
        }

        readonly List<House> houses = new();
        readonly List<Vector3> shelfSpots = new();
        readonly List<int> shelfHouse = new();
        /// <summary>The houses that can be entered, in anchor order.</summary>
        public IReadOnlyList<House> Houses { get { EnsureLayout(); return houses; } }
        /// <summary>Every place an object can lie on a shelf or table (world), and the index in Houses it belongs to.</summary>
        public IReadOnlyList<Vector3> ShelfSpots { get { EnsureLayout(); return shelfSpots; } }
        public IReadOnlyList<int> ShelfHouses { get { EnsureLayout(); return shelfHouse; } }
        /// <summary>True when the scene has enterable houses with shelves. Objects are laid there and nowhere else.</summary>
        public bool IndoorReady { get { EnsureLayout(); return houses.Count > 0 && shelfSpots.Count > 0; } }

        bool shelfWarned;
        int doorAnchors, insideAnchors, shelfAnchors;
        /// <summary>Anchors found in the scene by name, before pairing them into houses.</summary>
        public int DoorAnchors { get { EnsureLayout(); return doorAnchors; } }
        public int InsideAnchors { get { EnsureLayout(); return insideAnchors; } }
        public int ShelfAnchors { get { EnsureLayout(); return shelfAnchors; } }
        /// <summary>How many objects a round wants, and whether the scene's shelf places cover that.</summary>
        public int ItemsWanted => copiesPerItem * DuskLiarContent.ItemNames.Length;
        public bool ShelvesComplete { get { EnsureLayout(); return shelfSpots.Count >= ItemsWanted; } }
        /// <summary>One line: what the scene offers for laying objects and what is missing. Nothing is laid outside the anchors.</summary>
        public string ShelfDiagnosis
        {
            get
            {
                EnsureLayout();
                string s = "shelf anchors: PickupShelf=" + shelfAnchors + " HouseDoor=" + doorAnchors + " HouseInside=" + insideAnchors +
                           " -> houses=" + houses.Count + " usable places=" + shelfSpots.Count + " wanted=" + ItemsWanted;
                if (shelfSpots.Count >= ItemsWanted) return s + " OK";
                if (shelfAnchors == 0) return s + " | NO PickupShelf_NN_MM in the scene: no objects this round";
                if (shelfSpots.Count < shelfAnchors) return s + " | " + (shelfAnchors - shelfSpots.Count) + " shelf anchors have no HouseDoor_NN + HouseInside_NN pair and are ignored";
                return s + " | fewer places than objects: only " + shelfSpots.Count + " are laid";
            }
        }

        /// <summary>Lamps this component hung at the HouseLight_NN anchors (run time only, nothing saved in the scene).</summary>
        public int HouseLights { get; private set; }

        void FindHouses()
        {
            houses.Clear(); shelfSpots.Clear(); shelfHouse.Clear();
            var doors = new SortedDictionary<int, Vector3>();
            var insides = new SortedDictionary<int, Vector3>();
            var shelves = new SortedDictionary<string, (int house, Vector3 at)>(StringComparer.Ordinal);
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = t.name;
                if (n.StartsWith("HouseDoor_") && int.TryParse(n.Substring(10), out int d)) doors[d] = t.position;
                else if (n.StartsWith("HouseInside_") && int.TryParse(n.Substring(12), out int i)) insides[i] = t.position;
                else if (n.StartsWith("PickupShelf_") && n.Length >= 14 && int.TryParse(n.Substring(12, 2), out int s)) shelves[n] = (s, t.position);
                else if (Application.isPlaying && n.StartsWith("HouseLight_") && t.GetComponentInChildren<Light>() == null)
                {
                    // a soft lamp under the ceiling so the shelves read at any hour; the sky clock leaves it alone
                    var lamp = new GameObject("House Light").AddComponent<Light>();
                    lamp.transform.SetParent(t, false);
                    lamp.type = LightType.Point;
                    lamp.color = new Color(1f, 0.82f, 0.62f);
                    lamp.intensity = 2.2f;
                    lamp.range = 6.5f;
                    lamp.shadows = LightShadows.None;
                    HouseLights++;
                }
            }
            doorAnchors = doors.Count; insideAnchors = insides.Count; shelfAnchors = shelves.Count;
            foreach (var pair in doors)
            {
                if (!insides.TryGetValue(pair.Key, out var inside)) continue;
                Vector3 f = inside - pair.Value;
                f.y = 0;
                if (f.sqrMagnitude < 0.01f) continue;
                f.Normalize();
                var house = new House
                {
                    number = pair.Key, door = pair.Value, inside = inside, forward = f, side = Vector3.Cross(Vector3.up, f),
                    floor = pair.Value.y, sideMin = float.MaxValue, sideMax = float.MinValue, depthMin = 0.2f, depthMax = 0f
                };
                foreach (var shelf in shelves.Values)
                {
                    if (shelf.house != pair.Key) continue;
                    Vector3 r = shelf.at - house.door;
                    house.sideMin = Mathf.Min(house.sideMin, Vector3.Dot(r, house.side));
                    house.sideMax = Mathf.Max(house.sideMax, Vector3.Dot(r, house.side));
                    house.depthMax = Mathf.Max(house.depthMax, Vector3.Dot(r, house.forward));
                    house.shelves++;
                }
                if (house.shelves == 0) continue;
                // the shelves stand against the walls: the room is a little wider and deeper than they reach
                house.sideMin -= 0.75f; house.sideMax += 0.75f; house.depthMax += 0.75f;
                int index = houses.Count;
                houses.Add(house);
                foreach (var shelf in shelves.Values)
                    if (shelf.house == pair.Key) { shelfSpots.Add(shelf.at); shelfHouse.Add(index); }
            }
        }

        /// <summary>Index in Houses of the room this point is in (past the threshold, under the roof), or -1 for outdoors.</summary>
        public int HouseAt(Vector3 point)
        {
            EnsureLayout();
            for (int i = 0; i < houses.Count; i++)
            {
                var h = houses[i];
                Vector3 r = point - h.door;
                float depth = Vector3.Dot(r, h.forward), across = Vector3.Dot(r, h.side);
                if (depth >= h.depthMin && depth <= h.depthMax && across >= h.sideMin && across <= h.sideMax &&
                    point.y > h.floor - 0.4f && point.y < h.floor + 2.6f) return i;
            }
            return -1;
        }

        /// <summary>The room the local player stands in, or -1.</summary>
        public int LocalHouse { get { var p = LocalPlayer; return p != null ? HouseAt(p.transform.position) : -1; } }

        static readonly RaycastHit[] reachHits = new RaycastHit[12];

        /// <summary>Nothing solid (walls, doors, furniture sides) between a standing player's eyes and the object; people do not count.</summary>
        public static bool ClearReach(Vector3 feet, Vector3 item)
        {
            Vector3 a = feet + Vector3.up * 1.45f, b = item + Vector3.up * 0.09f, d = b - a;
            float length = d.magnitude;
            if (length < 0.05f) return true;
            int n = Physics.RaycastNonAlloc(a, d / length, reachHits, length, ~0, QueryTriggerInteraction.Ignore);
            if (n >= reachHits.Length) return false;
            for (int i = 0; i < n; i++)
                if (reachHits[i].collider != null && reachHits[i].collider.GetComponentInParent<BukchonWalker>() == null) return false;
            return true;
        }

        /// <summary>
        /// The one rule for taking an object, used by the prompt, by RequestPick and by the host: close enough, in the
        /// same room as the object (never from the street or the next house), and nothing solid in between.
        /// </summary>
        public bool CanReach(Vector3 feet, Vector3 item, float slack = 0f)
        {
            if (Flat(feet, item) > PickRange + slack || Mathf.Abs(feet.y - item.y) > 2.2f) return false;
            int room = HouseAt(item);                                   // 물건은 집 안에 놓인다. 맞아서 길에 떨어진 것은 길에서 줍는다
            if (HouseAt(feet) != room) return false;                    // 같은 방(또는 둘 다 바깥)에 있어야 한다
            return ClearReach(feet, item);
        }

        // ---- where the objects of this round lie (from the state every client has; held objects count where they were last laid)
        /// <summary>Index in Houses of the room object i lies in, or -1 (carried out, shown on a tray).</summary>
        public int ItemHouse(int item) => item >= 0 && item < Items.Length ? HouseAt(Items[item].position) : -1;
        /// <summary>Objects lying in the house with anchor number NN; kind -1 counts every kind.</summary>
        public int ItemsInHouse(int houseNumber, int kind = -1)
        {
            int n = 0;
            for (int i = 0; i < Items.Length; i++)
            {
                if (kind >= 0 && Items[i].kind != kind) continue;
                int h = HouseAt(Items[i].position);
                if (h >= 0 && houses[h].number == houseNumber) n++;
            }
            return n;
        }
        /// <summary>Objects of one kind in the whole round (3 when the shelves suffice).</summary>
        public int ItemsOfKind(int kind) { int n = 0; foreach (var it in Items) if (it.kind == kind) n++; return n; }
        /// <summary>Objects in this round that fit a directive (index into DuskLiarContent.Categories) by DirectiveKinds.</summary>
        public int DirectiveCandidates(int category)
        {
            if (category < 0 || category >= DuskLiarContent.DirectiveKinds.Length) return 0;
            int n = 0;
            foreach (var it in Items) if (Array.IndexOf(DuskLiarContent.DirectiveKinds[category], (int)it.kind) >= 0) n++;
            return n;
        }
        /// <summary>The fewest candidates any directive has this round (6 or more with two of each kind).</summary>
        public int FewestDirectiveCandidates
        {
            get
            {
                int least = int.MaxValue;
                for (int c = 0; c < DuskLiarContent.DirectiveKinds.Length; c++) least = Mathf.Min(least, DirectiveCandidates(c));
                return least == int.MaxValue ? 0 : least;
            }
        }
        /// <summary>One line for logs: the count per house and kind, and the candidates per directive.</summary>
        public string DescribeItems()
        {
            EnsureLayout();
            var sb = new StringBuilder();
            sb.Append("items=").Append(Items.Length).Append('/').Append(ItemsWanted).Append(" places=").Append(shelfSpots.Count);
            foreach (var h in houses)
            {
                int shop = DuskLiarContent.ShopOfHouse(h.number);
                sb.Append(" | ").Append(h.number.ToString("00")).Append(' ').Append(shop >= 0 ? DuskLiarContent.ShopNames[shop] : "방").Append(':');
                for (int k = 0; k < DuskLiarContent.ItemNames.Length; k++)
                {
                    int n = ItemsInHouse(h.number, k);
                    if (n > 0) sb.Append(' ').Append(DuskLiarContent.ItemNames[k]).Append('x').Append(n);
                }
            }
            sb.Append(" | candidates:");
            for (int c = 0; c < DuskLiarContent.DirectiveKinds.Length; c++) sb.Append(' ').Append(DirectiveCandidates(c));
            return sb.ToString();
        }

        /// <summary>One line for logs: each house with its door, standing place, room size and number of shelf places.</summary>
        public string DescribeHouses()
        {
            EnsureLayout();
            var sb = new StringBuilder();
            sb.Append("houses=").Append(houses.Count).Append(" shelves=").Append(shelfSpots.Count).Append(" indoor=").Append(IndoorReady);
            foreach (var h in houses)
                sb.Append(" | ").Append(h.number).Append(": door=").Append(h.door.ToString("0.00")).Append(" inside=").Append(h.inside.ToString("0.00"))
                  .Append(" room=").Append((h.sideMax - h.sideMin).ToString("0.0")).Append('x').Append((h.depthMax - h.depthMin).ToString("0.0"))
                  .Append(" floor=").Append(h.floor.ToString("0.00")).Append(" shelves=").Append(h.shelves);
            return sb.ToString();
        }

        /// <summary>Where the ring ended up (alley metres, degrees), whether that differs from the configured place, and
        /// whether a place with all five mats free was found at all.</summary>
        public Vector2 RingCentreUsed { get; private set; }
        public float RingTurnUsed { get; private set; }
        public bool RingMoved { get; private set; }
        public bool RingFree { get; private set; }
        /// <summary>Distance between neighbouring mats, and what it was in the first yard (1.25 m ring).</summary>
        public float NeighbourDistance => 2f * ringRadius * Mathf.Sin(36f * Mathf.Deg2Rad);
        public static float FirstNeighbourDistance => 2f * FirstRingRadius * Mathf.Sin(36f * Mathf.Deg2Rad);

        Vector3 RingPoint(Vector2 centre, float turn, int seat, float radius)
        {
            float a = (90f + 72f * seat + turn) * Mathf.Deg2Rad;
            return AlleyPoint(centre.x, centre.y) + (right * Mathf.Cos(a) + forward * Mathf.Sin(a)) * radius;
        }

        void PlaceRing(Vector2 centre, float turn)
        {
            YardCenter = Grounded(AlleyPoint(centre.x, centre.y), out _);
            for (int i = 0; i < SeatCount; i++)
            {
                seatPos[i] = Grounded(RingPoint(centre, turn, i, ringRadius), out _);
                Vector3 look = YardCenter - seatPos[i];
                look.y = 0;
                seatRot[i] = Quaternion.LookRotation(look.sqrMagnitude > 0.0001f ? look.normalized : forward);
            }
        }

        // every mat on open, level ground with room to stand and turn, and a clear walk from it to the middle
        bool RingIsFree(Vector2 centre, float turn)
        {
            Vector3 mid = Grounded(AlleyPoint(centre.x, centre.y), out bool midOpen);
            if (!midOpen) return false;
            for (int i = 0; i < SeatCount; i++)
            {
                Vector3 p = Grounded(RingPoint(centre, turn, i, ringRadius), out bool open);
                if (!open || Mathf.Abs(p.y - mid.y) > 0.35f) return false;
                if (Physics.CheckCapsule(p + Vector3.up * 0.75f, p + Vector3.up * 1.6f, 0.5f, ~0, QueryTriggerInteraction.Ignore)) return false;
                Vector3 a = p + Vector3.up * 1.0f, b = mid + Vector3.up * 1.0f;
                if (Physics.SphereCast(a, 0.3f, (b - a).normalized, out _, Vector3.Distance(a, b), ~0, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        /// <summary>One line for logs: the ring as laid out, with each mat and the distances between neighbours.</summary>
        public string DescribeRing()
        {
            EnsureLayout();
            var sb = new StringBuilder();
            sb.Append("ring centre=").Append(RingCentreUsed.ToString("0.00")).Append(" turn=").Append(RingTurnUsed.ToString("0.0"));
            sb.Append(" radius=").Append(ringRadius.ToString("0.00")).Append(" (first ").Append(FirstRingRadius.ToString("0.00")).Append(')');
            sb.Append(" neighbour=").Append(NeighbourDistance.ToString("0.000")).Append(" (first ").Append(FirstNeighbourDistance.ToString("0.000")).Append(')');
            sb.Append(" free=").Append(RingFree).Append(" moved=").Append(RingMoved).Append(" world=").Append(YardCenter.ToString("0.00"));
            for (int i = 0; i < SeatCount; i++)
                sb.Append(" | ").Append(i + 1).Append(':').Append(seatPos[i].ToString("0.00")).Append(" next=")
                  .Append(Vector3.Distance(seatPos[i], seatPos[(i + 1) % SeatCount]).ToString("0.00"));
            return sb.ToString();
        }

        Vector3 Grounded(Vector3 p, out bool open)
        {
            open = true;
            if (Physics.Raycast(new Vector3(p.x, origin.y + 3f, p.z), Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.point.y - origin.y > 0.45f) open = false;       // a wall, a pole or a person stands here
                else p.y = hit.point.y;
            }
            else p.y = origin.y;
            if (open && Physics.CheckSphere(p + Vector3.up * 0.6f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) open = false;
            return p;
        }

        // ------------------------------------------------------------------ what a client may ask for
        /// <summary>The scroll has been read, rolled and put away. When all five have, the collecting clock starts.</summary>
        public bool RequestStow()
        {
            if (Phase != DuskPhase.Briefing || LocalSeat < 0) return false;
            if (SeatTable[LocalSeat].Has(FlagStowed)) return true;
            return SendAct(DuskAct.Stow);
        }
        public bool LocalStowed => LocalSeat >= 0 && SeatTable[LocalSeat].Has(FlagStowed);
        public int StowedCount => CountFlag(FlagStowed);

        /// <summary>방장만, 대기 중에만: 지금 모인 사람들로 한 판을 시작한다(카운트다운 뒤 두루마리).</summary>
        public bool RequestStart() => LocalIsHost && CanStart && SendAct(DuskAct.Start);

        /// <summary>Called once the local player stands on its seat.</summary>
        public bool RequestReady() => SendAct(DuskAct.Ready);

        /// <summary>감정 표현. 규칙과는 무관하고, 호스트가 종류와 간격만 확인해 모두에게 알린다.</summary>
        public bool RequestEmote(int kind)
        {
            if (LocalSeat < 0 || kind < 0 || kind >= DuskVillager.EmoteCount) return false;
            return SendAct(DuskAct.Emote, kind);
        }

        /// <summary>E. Picks the free object the player is looking at (or the nearest one at their feet).</summary>
        public bool RequestPickNearest()
        {
            int id = FindPickTarget();
            return id >= 0 && RequestPick(id);
        }

        public bool RequestPick(int itemId)
        {
            if (Phase != DuskPhase.Collect || LocalSeat < 0 || LocalSubmitted || LocalHeldItem >= 0) return false;
            if (itemId < 0 || itemId >= Items.Length) return false;
            var picker = LocalPlayer;
            if (picker == null || !CanReach(picker.transform.position, Items[itemId].position, 0.6f)) return false;
            return SendAct(DuskAct.Pick, itemId);
        }

        /// <summary>With houses in the scene an object can only be put down again indoors (it could not be taken from the street).</summary>
        public bool CanDropHere => LocalHouse >= 0;

        /// <summary>G. Puts the carried object down in front of the player.</summary>
        public bool RequestDrop()
        {
            if ((Phase != DuskPhase.Collect && Phase != DuskPhase.Return) || LocalHeldItem < 0) return false;
            var player = LocalPlayer;
            if (player == null || !CanDropHere) return false;
            return SendAct(DuskAct.Drop, 0, player.transform.position + player.transform.forward * 0.7f);
        }

        /// <summary>F on one's own seat. Hands in whatever is carried; empty hands count too. Final for the round.</summary>
        public bool RequestSubmit()
        {
            if ((Phase != DuskPhase.Collect && Phase != DuskPhase.Return) || LocalSeat < 0 || LocalSubmitted || !LocalOnSeat) return false;
            return SendAct(DuskAct.Submit);
        }

        /// <summary>R in free talk only: agree (true) or withdraw (false) "finish early". Each speech (speechSeconds) always runs in full.</summary>
        public bool RequestSkip(bool agree = true)
        {
            if (LocalSeat < 0 || Phase != DuskPhase.FreeTalk) return false;
            return SendAct(DuskAct.Skip, agree ? 1 : 0);
        }

        /// <summary>One secret ballot per player; one's own seat is refused.</summary>
        public bool RequestVote(int seat)
        {
            if (Phase != DuskPhase.Vote || LocalSeat < 0 || seat == LocalSeat || seat < 0 || seat >= SeatCount) return false;
            if (!SeatTable[seat].Occupied || SeatTable[LocalSeat].Has(FlagVoted)) return false;
            return SendAct(DuskAct.Vote, seat);
        }

        /// <summary>지목된 라이어만, Guess 단계에서만: 시민이 받은 지령이 무엇이었는지 하나 고른다. 판정은 호스트가 한다.</summary>
        public bool LocalCanGuess => Phase == DuskPhase.Guess && LocalSeat >= 0 && LocalIsLiar;
        public bool RequestGuess(int category)
        {
            if (!LocalCanGuess || category < 0 || category >= DuskLiarContent.Categories.Length) return false;
            return SendAct(DuskAct.Guess, category);
        }

        /// <summary>At the result. The next round starts when all five have asked.</summary>
        public bool RequestRematch()
        {
            if (Phase != DuskPhase.Result || LocalSeat < 0) return false;
            return SendAct(DuskAct.Rematch);
        }

        // ------------------------------------------------------------------ local read helpers
        public NetworkObject LocalPlayer => manager != null && manager.IsListening && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;

        public Camera LocalCamera
        {
            get
            {
                var player = LocalPlayer;
                if (player == null) return null;
                if (localCamera == null || localCameraOwner != player)
                {
                    localCameraOwner = player;
                    localCamera = player.GetComponentInChildren<Camera>(true);
                }
                return localCamera;
            }
        }

        public NetworkObject PlayerOf(ulong client)
        {
            if (manager == null || !manager.IsListening || manager.SpawnManager == null || client == NoClient) return null;
            foreach (var o in manager.SpawnManager.SpawnedObjectsList)
                if (o != null && o.IsPlayerObject && o.OwnerClientId == client) return o;
            return null;
        }

        public int HeldItemOf(int seat)
        {
            for (int i = 0; i < Items.Length; i++) if (Items[i].holder == seat) return i;
            return -1;
        }

        public int ShownItemOf(int seat)
        {
            for (int i = 0; i < Items.Length; i++) if (Items[i].shownAt == seat) return i;
            return -1;
        }

        public int LocalHeldItem => LocalSeat < 0 ? -1 : HeldItemOf(LocalSeat);
        public bool LocalSubmitted => LocalSeat >= 0 && SeatTable[LocalSeat].Has(FlagSubmitted);
        public bool LocalCanTalk => LocalSeat >= 0 && TalkAllowed(Phase, SpeakerSeat, LocalSeat);

        public bool LocalOnSeat
        {
            get
            {
                var player = LocalPlayer;
                return player != null && LocalSeat >= 0 && Flat(player.transform.position, SeatPosition(LocalSeat)) <= SubmitRange;
            }
        }

        public int OccupiedSeats
        {
            get { int n = 0; for (int i = 0; i < SeatCount; i++) if (SeatTable[i].Occupied) n++; return n; }
        }

        public int CountFlag(byte flag)
        {
            int n = 0;
            for (int i = 0; i < SeatCount; i++) if (SeatTable[i].Occupied && SeatTable[i].Has(flag)) n++;
            return n;
        }

        /// <summary>Voice follows the table: lobby, own speech turn, free talk and the result. Silent otherwise.</summary>
        public static bool TalkAllowed(DuskPhase phase, byte speaker, int seat)
        {
            switch (phase)
            {
                case DuskPhase.Waiting:
                case DuskPhase.Starting:
                case DuskPhase.FreeTalk:
                case DuskPhase.Result: return true;
                case DuskPhase.Speech: return seat == speaker;
                default: return false;
            }
        }

        /// <summary>Free object in reach: the one nearest the view centre, else the nearest at the feet. -1 if none.</summary>
        public int FindPickTarget()
        {
            var player = LocalPlayer;
            var cam = LocalCamera;
            if (player == null || Phase != DuskPhase.Collect) return -1;
            int best = -1;
            float bestScore = float.MaxValue;
            Vector3 feet = player.transform.position;
            for (int i = 0; i < Items.Length; i++)
            {
                if (Items[i].holder != None || Items[i].shownAt != None) continue;
                float d = Flat(feet, Items[i].position);
                if (d > PickRange || !CanReach(feet, Items[i].position)) continue;
                float angle = cam != null ? Vector3.Angle(cam.transform.forward, Items[i].position - cam.transform.position) : 0f;
                if (angle > 38f && d > 1.1f) continue;
                float score = angle + d * 6f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>One line for logs and automated checks.</summary>
        public string DescribeLocalState()
        {
            var sb = new StringBuilder(160);
            sb.Append("phase=").Append(Phase).Append(" left=").Append(SecondsLeft.ToString("0.0")).Append(" round=").Append(Round);
            sb.Append(" skyStart=").Append(SkyStartServerTime.ToString("0.000")).Append(" skyElapsed=").Append(SkyElapsed.ToString("0.00")).Append(" skyProgress=").Append(SkyProgress.ToString("0.0000"));
            sb.Append(" players=").Append(OccupiedSeats).Append(" seat=").Append(LocalSeat);
            sb.Append(" role=").Append(LocalRole < 0 ? "none" : LocalIsLiar ? "liar" : "citizen");
            sb.Append(" category=").Append(LocalCategory).Append(" memory=").Append(LocalMemory);
            int held = LocalHeldItem;
            sb.Append(" held=").Append(held < 0 ? "-" : DuskLiarContent.ItemName(Items[held].kind));
            sb.Append(" submitted=").Append(LocalSubmitted ? 1 : 0).Append(" onSeat=").Append(LocalOnSeat ? 1 : 0);
            sb.Append(" speaker=").Append(SpeakerSeat == None ? -1 : SpeakerSeat);
            sb.Append(" ready=").Append(CountFlag(FlagReady)).Append(" handedIn=").Append(CountFlag(FlagSubmitted));
            sb.Append(" agreed=").Append(CountFlag(FlagSkip)).Append(" voted=").Append(CountFlag(FlagVoted)).Append(" rematch=").Append(CountFlag(FlagRematch));
            sb.Append(" items=").Append(Items.Length);
            if (Phase == DuskPhase.Result)
                sb.Append(" liarSeat=").Append(ResultLiarSeat).Append(" accused=").Append(ResultAccusedSeat == None ? -1 : ResultAccusedSeat)
                  .Append(" citizensWin=").Append(ResultCitizensWin ? 1 : 0).Append(" guess=").Append(ResultGuess);
            return sb.ToString();
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0; b.y = 0;
            return Vector3.Distance(a, b);
        }

        // ------------------------------------------------------------------ transport
        void Update()
        {
            var m = NetworkManager.Singleton;
            if (m == null || !m.IsListening || m.CustomMessagingManager == null)
            {
                if (online) GoOffline();
                return;
            }
            manager = m;
            online = true;
            HookSession();
            if (!ReferenceEquals(registered, m.CustomMessagingManager))
            {
                registered = m.CustomMessagingManager;
                registered.RegisterNamedMessageHandler(MsgState, (sender, reader) => Dispatch(MsgState, sender, reader));
                registered.RegisterNamedMessageHandler(MsgRole, (sender, reader) => Dispatch(MsgRole, sender, reader));
                registered.RegisterNamedMessageHandler(MsgAct, (sender, reader) => Dispatch(MsgAct, sender, reader));
                registered.RegisterNamedMessageHandler(MsgVoiceUp, (sender, reader) => Dispatch(MsgVoiceUp, sender, reader));
                registered.RegisterNamedMessageHandler(MsgVoiceDown, (sender, reader) => Dispatch(MsgVoiceDown, sender, reader));
                registered.RegisterNamedMessageHandler(MsgEmote, (sender, reader) => Dispatch(MsgEmote, sender, reader));
                registered.RegisterNamedMessageHandler(MsgChatUp, (sender, reader) => Dispatch(MsgChatUp, sender, reader));
                registered.RegisterNamedMessageHandler(MsgChat, (sender, reader) => Dispatch(MsgChat, sender, reader));
                registered.RegisterNamedMessageHandler(MsgToyUp, (sender, reader) => Dispatch(MsgToyUp, sender, reader));
                registered.RegisterNamedMessageHandler(MsgToy, (sender, reader) => Dispatch(MsgToy, sender, reader));
            registered.RegisterNamedMessageHandler(MsgBlastUp, (sender, reader) => Dispatch(MsgBlastUp, sender, reader));
            registered.RegisterNamedMessageHandler(MsgBlast, (sender, reader) => Dispatch(MsgBlast, sender, reader));
            }
            if (m.IsServer) ServerTick();
        }

        void GoOffline()
        {
            online = false;
            serverStarted = false;
            registered = null;
            firstSnapshot = true;
            Phase = DuskPhase.Waiting;
            Round = 0;
            SpeakerSeat = None;
            Notice = 0;
            ResultLiarSeat = ResultAccusedSeat = None;
            ResultCategory = ResultGuess = -1;
            SkyStartServerTime = -1;
            Items = Array.Empty<ItemInfo>();
            for (int i = 0; i < SeatCount; i++) SeatTable[i] = new SeatInfo { client = NoClient };
            LocalSeat = -1;
            LocalRole = LocalCategory = LocalMemory = -1;
            StateVersion++;
            StateChanged?.Invoke();
        }

        void Dispatch(string name, ulong sender, FastBufferReader reader)
        {
            bool fromServer = sender == NetworkManager.ServerClientId;
            switch (name)
            {
                case MsgState: if (fromServer) ApplyState(reader); break;
                case MsgRole: if (fromServer) ApplyRole(reader); break;
                case MsgAct: if (manager.IsServer) ServerAct(sender, reader); break;
                case MsgVoiceUp: if (manager.IsServer) GetComponent<DuskLiarVoice>().ServerReceive(sender, reader); break;
                case MsgVoiceDown: if (fromServer) GetComponent<DuskLiarVoice>().ClientReceive(reader); break;
                case MsgEmote: if (fromServer) ApplyEmote(reader); break;
                case MsgChatUp: if (manager.IsServer) ServerChat(sender, reader); break;
                case MsgChat: if (fromServer) ApplyChat(reader); break;
                case MsgToyUp: if (manager.IsServer) GetComponent<DuskToys>().ServerReceive(ServerSeatOf(sender), reader); break;
                case MsgToy: if (fromServer) GetComponent<DuskToys>().ClientReceive(reader); break;
                case MsgBlastUp: if (manager.IsServer) GetComponent<DuskBlasters>().ServerReceive(ServerSeatOf(sender), reader); break;
                case MsgBlast: if (fromServer) GetComponent<DuskBlasters>().ClientReceive(reader); break;
            }
        }

        void Local(string name, ulong sender, FastBufferWriter writer)
        {
            var reader = new FastBufferReader(writer, Allocator.Temp);
            try { Dispatch(name, sender, reader); }
            finally { reader.Dispose(); }
        }

        internal bool ToServer(string name, FastBufferWriter writer, NetworkDelivery delivery)
        {
            if (manager == null || !manager.IsListening) return false;
            if (manager.IsServer) Local(name, manager.LocalClientId, writer);
            else if (manager.IsConnectedClient) manager.CustomMessagingManager.SendNamedMessage(name, NetworkManager.ServerClientId, writer, delivery);
            else return false;
            return true;
        }

        internal void ToClient(ulong client, string name, FastBufferWriter writer, NetworkDelivery delivery)
        {
            if (client == manager.LocalClientId) Local(name, NetworkManager.ServerClientId, writer);
            else manager.CustomMessagingManager.SendNamedMessage(name, client, writer, delivery);
        }

        bool SendAct(DuskAct act, int arg = 0, Vector3 point = default)
        {
            if (manager == null || !manager.IsListening || LocalSeat < 0) return false;
            var writer = new FastBufferWriter(32, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)act);
                writer.WriteValueSafe(arg);
                writer.WriteValueSafe(point);
                return ToServer(MsgAct, writer, NetworkDelivery.ReliableSequenced);
            }
            finally { writer.Dispose(); }
        }

        // ------------------------------------------------------------------ client: apply what the host says
        void ApplyState(FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte phase);
            reader.ReadValueSafe(out float remaining);
            reader.ReadValueSafe(out int round);
            reader.ReadValueSafe(out byte speaker);
            reader.ReadValueSafe(out byte notice);
            reader.ReadValueSafe(out byte liar);
            reader.ReadValueSafe(out byte accused);
            reader.ReadValueSafe(out byte win);
            reader.ReadValueSafe(out int category);
            reader.ReadValueSafe(out int guess);
            reader.ReadValueSafe(out double skyStart);
            reader.ReadValueSafe(out float skyDuration);
            reader.ReadValueSafe(out byte roomSize);
            RoomSize = Mathf.Clamp(roomSize, MinPlayers, SeatCount);
            SkyStartServerTime = skyStart;
            SkyDurationSeconds = skyDuration;
            int arrivedMask = 0, localSeat = -1;
            for (int i = 0; i < SeatCount; i++)
            {
                reader.ReadValueSafe(out ulong client);
                reader.ReadValueSafe(out byte flags);
                reader.ReadValueSafe(out byte votes);
                bool mine = client == manager.LocalClientId;
                if (client != NoClient && client != SeatTable[i].client && (!firstSnapshot || mine)) arrivedMask |= 1 << i;
                if (mine) localSeat = i;
                SeatTable[i] = new SeatInfo { client = client, flags = flags, votesReceived = votes };
            }
            reader.ReadValueSafe(out ushort count);
            if (Items.Length != count) Items = new ItemInfo[count];
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out byte kind);
                reader.ReadValueSafe(out byte holder);
                reader.ReadValueSafe(out byte shownAt);
                reader.ReadValueSafe(out Vector3 position);
                Items[i] = new ItemInfo { kind = kind, holder = holder, shownAt = shownAt, position = position };
            }
            Phase = (DuskPhase)phase;
            phaseEndsAt = Time.realtimeSinceStartup + remaining;
            if (round != Round || Phase == DuskPhase.Waiting) LocalRole = LocalCategory = LocalMemory = -1;
            Round = round;
            SpeakerSeat = speaker;
            Notice = notice;
            ResultLiarSeat = liar;
            ResultAccusedSeat = accused;
            ResultCitizensWin = win != 0;
            ResultCategory = category;
            ResultGuess = guess;
            LocalSeat = localSeat;
            firstSnapshot = false;
            if (pendingRole.round == Round && Phase != DuskPhase.Waiting) TakeRole();
            StateVersion++;
            StateChanged?.Invoke();
            for (int i = 0; i < SeatCount; i++) if ((arrivedMask & (1 << i)) != 0) SeatArrived?.Invoke(i);
        }

        // ---- 글 채팅. 규칙과 무관: 호스트는 보낸 자리, 길이, 간격만 본다.
        public bool RequestChat(string text)
        {
            if (manager == null || !manager.IsListening || LocalSeat < 0 || string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();
            if (text.Length > DuskChat.MaxLength) text = text.Substring(0, DuskChat.MaxLength);
            var writer = new FastBufferWriter(64, Allocator.Temp, 1024);
            try
            {
                writer.WriteValueSafe(text);
                return ToServer(MsgChatUp, writer, NetworkDelivery.ReliableSequenced);
            }
            finally { writer.Dispose(); }
        }

        readonly float[] sChatAt = new float[SeatCount];

        void ServerChat(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string text);
            int seat = ServerSeatOf(sender);
            if (seat < 0 || string.IsNullOrWhiteSpace(text)) return;
            text = text.Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (text.Length > DuskChat.MaxLength) text = text.Substring(0, DuskChat.MaxLength);
            float now = Time.realtimeSinceStartup;
            if (now - sChatAt[seat] < DuskChat.Cooldown - 0.1f) return;
            sChatAt[seat] = now;
            var writer = new FastBufferWriter(64, Allocator.Temp, 1024);
            try
            {
                writer.WriteValueSafe((byte)seat);
                writer.WriteValueSafe(text);
                for (int i = 0; i < SeatCount; i++)
                    if (sSeats[i].Occupied) ToClient(sSeats[i].client, MsgChat, writer, NetworkDelivery.ReliableSequenced);
            }
            finally { writer.Dispose(); }
        }

        void ApplyChat(FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte seat);
            reader.ReadValueSafe(out string text);
            if (seat < SeatCount && SeatTable[seat].Occupied) SeatChatted?.Invoke(seat, text);
        }

        void ApplyEmote(FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte seat);
            reader.ReadValueSafe(out byte kind);
            if (seat < SeatCount && SeatTable[seat].Occupied) SeatEmoted?.Invoke(seat, kind);
        }

        (int round, int role, int category, int memory) pendingRole = (-1, -1, -1, -1);

        void ApplyRole(FastBufferReader reader)
        {
            reader.ReadValueSafe(out int round);
            reader.ReadValueSafe(out byte role);
            reader.ReadValueSafe(out int category);
            reader.ReadValueSafe(out int memory);
            pendingRole = (round, role, category, memory);      // the state of that round may arrive just after
            if (round == Round && Phase != DuskPhase.Waiting) TakeRole();
        }

        void TakeRole()
        {
            LocalRole = pendingRole.role;
            LocalCategory = pendingRole.category;
            LocalMemory = pendingRole.memory;
            StateVersion++;
            StateChanged?.Invoke();
        }

        // ================================================================== host only
        readonly SeatInfo[] sSeats = new SeatInfo[SeatCount];
        readonly byte[] sVotes = new byte[SeatCount];
        readonly float[] sEmoteAt = new float[SeatCount];
        ItemInfo[] sItems = Array.Empty<ItemInfo>();
        DuskPhase sPhase;
        float sPhaseEnd;
        int sRound, sCategory = -1, sMemory = -1, sGuess = -1;
        byte sSpeaker = None, sLiar = None, sAccused = None, sNotice;
        bool sWin, serverStarted, dirty, sStartAsked;
        /// <summary>-duskAutoStart: 방이 다 차면 방장이 누르지 않아도 시작한다(자동 검수용).</summary>
        static readonly bool AutoStart = Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, "-duskAutoStart", StringComparison.OrdinalIgnoreCase));
        int ServerRoomSize => BukchonSession.Current != null ? Mathf.Clamp(BukchonSession.Current.RoomSize, MinPlayers, SeatCount) : SeatCount;
        int ServerOccupied { get { int n = 0; for (int i = 0; i < SeatCount; i++) if (sSeats[i].Occupied) n++; return n; } }
        int ServerNextOccupied(int from) { for (int i = Mathf.Max(0, from); i < SeatCount; i++) if (sSeats[i].Occupied) return i; return -1; }
        readonly System.Random rng = new();

        internal int ServerSeatOf(ulong client)
        {
            for (int i = 0; i < SeatCount; i++) if (sSeats[i].client == client) return i;
            return -1;
        }

        internal bool ServerTalkAllowed(int seat) => TalkAllowed(sPhase, sSpeaker, seat);
        internal ulong ServerClientAt(int seat) => sSeats[seat].client;

        void ServerTick()
        {
            EnsureLayout();
            if (!serverStarted)
            {
                serverStarted = true;
                for (int i = 0; i < SeatCount; i++) sSeats[i] = new SeatInfo { client = NoClient };
                sRound = 0;
                ServerToWaiting(0);
            }
            var ids = manager.ConnectedClientsIds;
            bool left = false;
            for (int i = 0; i < SeatCount; i++)
            {
                if (!sSeats[i].Occupied) continue;
                bool here = false;
                for (int k = 0; k < ids.Count; k++) if (ids[k] == sSeats[i].client) { here = true; break; }
                if (!here) { sSeats[i] = new SeatInfo { client = NoClient }; left = true; dirty = true; }
            }
            for (int k = 0; k < ids.Count; k++)
            {
                if (ServerSeatOf(ids[k]) >= 0) continue;
                // the seat the room gave this client when approving it (that is where it was spawned); never a second table
                int given = BukchonSession.Current != null ? BukchonSession.Current.SeatOf(ids[k]) : -1;
                if (given >= 0 && given < SeatCount && !sSeats[given].Occupied)
                {
                    sSeats[given] = new SeatInfo { client = ids[k] };
                    dirty = true;
                    continue;
                }
                for (int i = 0; i < SeatCount; i++)
                {
                    if (sSeats[i].Occupied) continue;
                    sSeats[i] = new SeatInfo { client = ids[k] };
                    dirty = true;
                    break;
                }
            }
            if (left && sPhase != DuskPhase.Waiting) ServerToWaiting(1);

            float now = Time.realtimeSinceStartup;
            bool timeUp = now >= sPhaseEnd;
            switch (sPhase)
            {
                case DuskPhase.Waiting:
                    // 방장이 시작을 눌렀을 때(둘 이상, 모두 자리에 선 뒤). 방이 다 찼다고 저절로 시작하지 않는다: 그동안은 마을을 돌아다닌다.
                    if ((sStartAsked || (AutoStart && ServerOccupied >= ServerRoomSize)) && ServerOccupied >= MinPlayers && ServerAll(FlagReady)) ServerEnter(DuskPhase.Starting, startSeconds);
                    sStartAsked = false;
                    break;
                case DuskPhase.Starting:
                    if (timeUp) ServerBeginRound();
                    break;
                case DuskPhase.Briefing:        // no clock: collecting starts for everyone when the fifth scroll is put away
                    if (ServerAll(FlagStowed)) ServerEnter(DuskPhase.Collect, collectSeconds);
                    break;
                case DuskPhase.Collect:
                    if (ServerAll(FlagSubmitted)) ServerEnter(DuskPhase.Reveal, revealSeconds);
                    else if (timeUp) ServerEnter(DuskPhase.Return, returnSeconds);
                    break;
                case DuskPhase.Return:
                    if (timeUp)
                        for (int i = 0; i < SeatCount; i++) if (sSeats[i].Occupied && !sSeats[i].Has(FlagSubmitted)) ServerSubmit(i);
                    if (ServerAll(FlagSubmitted)) ServerEnter(DuskPhase.Reveal, revealSeconds);
                    break;
                case DuskPhase.Reveal:
                    if (timeUp) { sSpeaker = (byte)Mathf.Max(0, ServerNextOccupied(0)); ServerEnter(DuskPhase.Speech, speechSeconds); }
                    break;
                case DuskPhase.Speech:
                    if (timeUp) ServerNextSpeaker();
                    break;
                case DuskPhase.FreeTalk:
                    if (timeUp || ServerAll(FlagSkip)) ServerEnter(DuskPhase.Vote, voteSeconds);
                    break;
                case DuskPhase.Vote:
                    if (timeUp || ServerAll(FlagVoted)) ServerTally();
                    break;
                case DuskPhase.Guess:           // 지목된 라이어가 시간 안에 고르지 못하면 틀린 것으로 친다
                    if (timeUp) ServerGuessed(-1);
                    break;
                case DuskPhase.Result:
                    if (ServerAll(FlagRematch)) ServerEnter(DuskPhase.Starting, startSeconds);
                    break;
            }
            if (dirty) ServerBroadcast();
        }

        bool ServerAll(byte flag)
        {
            // 빈 자리는 세지 않는다: 앉은 사람 모두가 했는가
            int n = 0;
            for (int i = 0; i < SeatCount; i++)
            {
                if (!sSeats[i].Occupied) continue;
                if (!sSeats[i].Has(flag)) return false;
                n++;
            }
            return n > 0;
        }

        void ServerEnter(DuskPhase phase, float seconds)
        {
            sPhase = phase;
            sPhaseEnd = phase == DuskPhase.Waiting || phase == DuskPhase.Result || phase == DuskPhase.Briefing ? float.MaxValue : Time.realtimeSinceStartup + seconds;
            if (phase != DuskPhase.Speech) sSpeaker = None;
            if (phase == DuskPhase.Waiting || phase == DuskPhase.Starting) sSkyStart = -1;      // morning again: waiting, and before a rematch
            dirty = true;
        }

        double sSkyStart = -1;

        void ServerToWaiting(byte notice)
        {
            for (int i = 0; i < SeatCount; i++)
            {
                sSeats[i].flags &= FlagReady;
                sSeats[i].votesReceived = 0;
                sVotes[i] = None;
            }
            sItems = Array.Empty<ItemInfo>();
            sLiar = sAccused = None;
            sCategory = sMemory = sGuess = -1;
            sWin = false;
            sNotice = notice;
            ServerEnter(DuskPhase.Waiting, 0f);
        }

        void ServerBeginRound()
        {
            sRound++;
            sSkyStart = manager.ServerTime.Time;        // five players, directive going out: the sky starts now, once
            for (int i = 0; i < SeatCount; i++)
            {
                sSeats[i].flags &= FlagReady;
                sSeats[i].votesReceived = 0;
                sVotes[i] = None;
            }
            {      // 라이어는 앉은 사람 가운데 하나
                int pick = rng.Next(Mathf.Max(1, ServerOccupied));
                sLiar = 0;
                for (int i = 0; i < SeatCount; i++) if (sSeats[i].Occupied && pick-- == 0) sLiar = (byte)i;
            }
            sCategory = rng.Next(DuskLiarContent.Categories.Length);
            sMemory = sCategory * 2 + rng.Next(2);
            sGuess = -1;
            sAccused = None;
            sWin = false;
            sNotice = 0;

            // Objects exist only on the PickupShelf anchors inside the houses. Without anchors there are none:
            // nothing is ever laid in the street. ShelfDiagnosis says what is missing.
            if (shelfSpots.Count < ItemsWanted && !shelfWarned)
            {
                shelfWarned = true;
                Debug.LogWarning("[Dusk] " + ShelfDiagnosis);
            }
            sItems = ServerDeal();

            // The state of the new round goes out first, then each seat privately learns only its own part.
            ServerEnter(DuskPhase.Briefing, 0f);
            ServerBroadcast();
            for (int i = 0; i < SeatCount; i++)
            {
                if (!sSeats[i].Occupied) continue;
                bool liar = i == sLiar;
                var writer = new FastBufferWriter(16, Allocator.Temp);
                try
                {
                    writer.WriteValueSafe(sRound);
                    writer.WriteValueSafe((byte)(liar ? 1 : 0));
                    writer.WriteValueSafe(liar ? -1 : sCategory);
                    writer.WriteValueSafe(liar ? sMemory : -1);
                    ToClient(sSeats[i].client, MsgRole, writer, NetworkDelivery.ReliableSequenced);
                }
                finally { writer.Dispose(); }
            }
        }

        // Every kind copiesPerItem times (24 with two of each), never more, however many shelf places the scene has (45 with five houses).
        // Each shop gets its own three kinds, shuffled over its shelves; the remaining kinds go to the ordinary rooms.
        // What does not fit where it belongs (a shop missing or short of shelves) goes to whatever place is still free.
        ItemInfo[] ServerDeal()
        {
            var free = new List<int>[houses.Count];
            for (int h = 0; h < free.Length; h++) free[h] = new List<int>();
            for (int s = 0; s < shelfSpots.Count; s++) free[shelfHouse[s]].Add(s);
            foreach (var list in free) Shuffle(list);

            var dealt = new List<ItemInfo>();
            var rest = new List<byte>();
            void Lay(int house, byte kind)
            {
                var list = free[house];
                int slot = list[list.Count - 1];
                list.RemoveAt(list.Count - 1);
                dealt.Add(new ItemInfo { kind = kind, holder = None, shownAt = None, position = shelfSpots[slot] + Vector3.up * 0.012f });
            }

            for (int k = 0; k < DuskLiarContent.ItemNames.Length; k++)
            {
                int shop = DuskLiarContent.ShopOfKind(k), home = -1;
                if (shop >= 0)
                    for (int h = 0; h < houses.Count; h++)
                        if (houses[h].number == DuskLiarContent.ShopHouseNumbers[shop]) home = h;
                for (int c = 0; c < copiesPerItem; c++)
                {
                    if (home >= 0 && free[home].Count > 0) Lay(home, (byte)k);
                    else rest.Add((byte)k);
                }
            }
            Shuffle(rest);
            // ordinary rooms first, shops only when the rooms are full; within each, the emptier house next so no room is bare
            for (int pass = 0; pass < 2 && rest.Count > 0; pass++)
                while (rest.Count > 0)
                {
                    int best = -1;
                    for (int h = 0; h < houses.Count; h++)
                    {
                        if (free[h].Count == 0 || (DuskLiarContent.ShopOfHouse(houses[h].number) >= 0) != (pass == 1)) continue;
                        if (best < 0 || free[h].Count > free[best].Count) best = h;
                    }
                    if (best < 0) break;
                    Lay(best, rest[rest.Count - 1]);
                    rest.RemoveAt(rest.Count - 1);
                }
            Shuffle(dealt);         // the order of the list tells nothing about where a thing lies
            return dealt.ToArray();
        }

        void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>이 화면이 방장(판정하는 쪽)인가.</summary>
        public bool IsServerRunning => manager != null && manager.IsListening && manager.IsServer && serverStarted;
        /// <summary>손 닿는 곳에 주울 수 있는 물건이 있으면 그 번호(없으면 -1). 물건 찾기 때만.</summary>
        public int NearestPickable() => Phase == DuskPhase.Collect && LocalSeat >= 0 && LocalHeldItem < 0 && !LocalSubmitted ? FindPickTarget() : -1;

        /// <summary>호스트: 딱총·지팡이에 맞은 자리가 물건을 들고 있으면 그 자리에 떨어뜨린다(물건 찾기·복귀 때만). 누구나 주워 갈 수 있다.</summary>
        internal bool ServerKnockItem(int seat, Vector3 toward)
        {
            if (sPhase != DuskPhase.Collect && sPhase != DuskPhase.Return) return false;
            int held = ServerHeld(seat);
            if (held < 0 || seat < 0 || seat >= SeatCount || !sSeats[seat].Occupied) return false;
            var body = PlayerOf(sSeats[seat].client);
            if (body == null) return false;
            toward.y = 0f;
            Vector3 at = body.transform.position, point = at + (toward.sqrMagnitude > 0.001f ? toward.normalized : Vector3.forward) * 0.9f;
            if (!ClearReach(at, new Vector3(point.x, at.y, point.z))) point = at;      // 벽 너머로는 안 떨어진다
            point.y = at.y + 0.012f;
            sItems[held].holder = None;
            sItems[held].position = point;
            dirty = true;
            return true;
        }

        int ServerHeld(int seat)
        {
            for (int i = 0; i < sItems.Length; i++) if (sItems[i].holder == seat) return i;
            return -1;
        }

        void ServerSubmit(int seat)
        {
            int held = ServerHeld(seat);
            if (held >= 0)
            {
                sItems[held].holder = None;
                sItems[held].shownAt = (byte)seat;
                sItems[held].position = TrayPosition(seat);
            }
            sSeats[seat].flags |= FlagSubmitted;
            dirty = true;
        }

        void ServerNextSpeaker()
        {
            int next = ServerNextOccupied(sSpeaker == None ? 0 : sSpeaker + 1);      // 빈 자리는 건너뛴다
            if (next < 0)
            {
                for (int i = 0; i < SeatCount; i++) sSeats[i].flags &= unchecked((byte)~FlagSkip);
                ServerEnter(DuskPhase.FreeTalk, freeTalkSeconds);
                return;
            }
            sSpeaker = (byte)next;
            ServerEnter(DuskPhase.Speech, speechSeconds);
        }

        void ServerTally()
        {
            var count = new int[SeatCount];
            for (int i = 0; i < SeatCount; i++) if (sVotes[i] < SeatCount) count[sVotes[i]]++;
            int top = 0, best = -1;
            bool tie = false;
            for (int i = 0; i < SeatCount; i++)
            {
                sSeats[i].votesReceived = (byte)count[i];
                if (count[i] > top) { top = count[i]; best = i; tie = false; }
                else if (count[i] == top && top > 0) tie = true;
            }
            sAccused = top > 0 && !tie ? (byte)best : None;      // a tie or no ballots is a failed accusation
            sGuess = -1;
            sWin = false;
            // 지목이 빗나가면 그대로 라이어 승. 라이어를 맞게 지목했으면 결과 전에 라이어에게 마지막 기회를 준다.
            if (sAccused != None && sAccused == sLiar) ServerEnter(DuskPhase.Guess, guessSeconds);
            else ServerEnter(DuskPhase.Result, 0f);
        }

        // 지목된 라이어의 답(없으면 -1). 시민의 지령을 맞히면 라이어 승, 틀리거나 시간 초과면 시민 승.
        void ServerGuessed(int guess)
        {
            if (sPhase != DuskPhase.Guess) return;
            sGuess = guess;
            sWin = guess != sCategory;
            ServerEnter(DuskPhase.Result, 0f);
        }

        void ServerAct(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte actByte);
            reader.ReadValueSafe(out int arg);
            reader.ReadValueSafe(out Vector3 point);
            int seat = ServerSeatOf(sender);
            if (seat < 0) return;
            Vector3 at = Vector3.zero;
            bool located = manager.ConnectedClients.TryGetValue(sender, out var client) && client.PlayerObject != null;
            if (located) at = client.PlayerObject.transform.position;
            bool collecting = sPhase == DuskPhase.Collect || sPhase == DuskPhase.Return;
            switch ((DuskAct)actByte)
            {
                case DuskAct.Ready:
                    if (!sSeats[seat].Has(FlagReady)) { sSeats[seat].flags |= FlagReady; dirty = true; }
                    break;
                case DuskAct.Start:             // 방장만: 대기 중에 지금 모인 사람들로 시작
                    if (sPhase == DuskPhase.Waiting && sender == NetworkManager.ServerClientId) sStartAsked = true;
                    break;
                case DuskAct.Stow:
                    if (sPhase == DuskPhase.Briefing && !sSeats[seat].Has(FlagStowed)) { sSeats[seat].flags |= FlagStowed; dirty = true; }
                    break;
                case DuskAct.Pick:
                    if (sPhase != DuskPhase.Collect || !located || sSeats[seat].Has(FlagSubmitted) || ServerHeld(seat) >= 0) break;
                    if (arg < 0 || arg >= sItems.Length || sItems[arg].holder != None || sItems[arg].shownAt != None) break;
                    if (!CanReach(at, sItems[arg].position, 0.6f)) break;      // range, same room, nothing solid in between
                    sItems[arg].holder = (byte)seat;
                    dirty = true;
                    break;
                case DuskAct.Drop:
                {
                    int held = ServerHeld(seat);
                    if (!collecting || !located || held < 0) break;
                    if (HouseAt(at) < 0) break;                                 // not in the street
                    if (float.IsNaN(point.x) || float.IsNaN(point.z) || Flat(at, point) > 2.5f) point = at;
                    if ((HouseAt(new Vector3(point.x, at.y, point.z)) != HouseAt(at) || !ClearReach(at, new Vector3(point.x, at.y, point.z)))) point = at;
                    point.y = at.y + 0.012f;
                    sItems[held].holder = None;
                    sItems[held].position = point;
                    dirty = true;
                    break;
                }
                case DuskAct.Submit:
                    if (!collecting || !located || sSeats[seat].Has(FlagSubmitted)) break;
                    if (Flat(at, SeatPosition(seat)) > SubmitRange + 0.4f) break;
                    ServerSubmit(seat);
                    break;
                case DuskAct.Skip:
                    if (sPhase == DuskPhase.FreeTalk)       // speeches cannot be cut short by anyone
                    {
                        if (arg != 0) sSeats[seat].flags |= FlagSkip;
                        else sSeats[seat].flags &= unchecked((byte)~FlagSkip);
                        dirty = true;
                    }
                    break;
                case DuskAct.Vote:
                    if (sPhase != DuskPhase.Vote || sVotes[seat] != None || arg == seat || arg < 0 || arg >= SeatCount) break;
                    if (!sSeats[arg].Occupied) break;
                    sVotes[seat] = (byte)arg;
                    sSeats[seat].flags |= FlagVoted;
                    dirty = true;
                    break;
                case DuskAct.Guess:             // 라이어 자리에서 온 것만, 한 번만(받는 즉시 결과로 넘어간다)
                    if (sPhase != DuskPhase.Guess || seat != sLiar) break;
                    if (arg < 0 || arg >= DuskLiarContent.Categories.Length) break;
                    ServerGuessed(arg);
                    break;
                case DuskAct.Rematch:
                    if (sPhase != DuskPhase.Result || sSeats[seat].Has(FlagRematch)) break;
                    sSeats[seat].flags |= FlagRematch;
                    dirty = true;
                    break;
                case DuskAct.Emote:             // 상태는 건드리지 않는다: 종류와 간격만 보고 그대로 알린다
                {
                    if (arg < 0 || arg >= DuskVillager.EmoteCount) break;
                    float now = Time.realtimeSinceStartup;
                    if (now - sEmoteAt[seat] < DuskEmotes.Cooldown - 0.15f) break;
                    sEmoteAt[seat] = now;
                    var writer = new FastBufferWriter(8, Allocator.Temp);
                    try
                    {
                        writer.WriteValueSafe((byte)seat);
                        writer.WriteValueSafe((byte)arg);
                        for (int i = 0; i < SeatCount; i++)
                            if (sSeats[i].Occupied) ToClient(sSeats[i].client, MsgEmote, writer, NetworkDelivery.ReliableSequenced);
                    }
                    finally { writer.Dispose(); }
                    break;
                }
            }
        }

        void ServerBroadcast()
        {
            dirty = false;
            bool result = sPhase == DuskPhase.Result;
            var writer = new FastBufferWriter(1024, Allocator.Temp, 16384);
            try
            {
                writer.WriteValueSafe((byte)sPhase);
                writer.WriteValueSafe(sPhaseEnd == float.MaxValue ? 0f : Mathf.Max(0f, sPhaseEnd - Time.realtimeSinceStartup));
                writer.WriteValueSafe(sRound);
                writer.WriteValueSafe(sSpeaker);
                writer.WriteValueSafe(sNotice);
                writer.WriteValueSafe(result ? sLiar : None);                 // who the liar is stays with the host until the result
                writer.WriteValueSafe(result ? sAccused : None);
                writer.WriteValueSafe((byte)(result && sWin ? 1 : 0));
                writer.WriteValueSafe(result ? sCategory : -1);
                writer.WriteValueSafe(result ? sGuess : -1);                  // 라이어가 고른 지령도 결과에서만
                writer.WriteValueSafe(sSkyStart);
                writer.WriteValueSafe(skySeconds);
                writer.WriteValueSafe((byte)ServerRoomSize);
                for (int i = 0; i < SeatCount; i++)
                {
                    writer.WriteValueSafe(sSeats[i].client);
                    writer.WriteValueSafe(sSeats[i].flags);
                    writer.WriteValueSafe(result ? sSeats[i].votesReceived : (byte)0);
                }
                writer.WriteValueSafe((ushort)sItems.Length);
                for (int i = 0; i < sItems.Length; i++)
                {
                    writer.WriteValueSafe(sItems[i].kind);
                    writer.WriteValueSafe(sItems[i].holder);
                    writer.WriteValueSafe(sItems[i].shownAt);
                    writer.WriteValueSafe(sItems[i].position);
                }
                for (int i = 0; i < SeatCount; i++)
                    if (sSeats[i].Occupied) ToClient(sSeats[i].client, MsgState, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
            finally { writer.Dispose(); }
        }
    }
}

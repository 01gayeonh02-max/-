using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
    /// <summary>
    /// 감정 표현 휠과 승리 댄스.
    /// ` (Esc 아래 키)를 누르고 있으면 화면 가운데에 도넛 모양 휠이 뜬다. 열두 칸에 감정 표현이 하나씩 있고,
    /// 마우스를 칸 위에 올린 채 클릭하거나 키를 떼면 그 동작을 한다. 휠이 떠 있는 동안 칸에 적힌 키(1~9, 0, -, =)로도 고른다.
    /// 가운데에서 키를 떼면 아무것도 하지 않고 닫힌다. 걷기 시작하면 동작은 바로 끊긴다(DuskVillager).
    /// 누른 사람은 호스트에 묻기만 하고(DuskLiarGame.RequestEmote), 호스트가 모두에게 알리면 그 자리의 인물이 움직인다.
    /// 결과 화면에서는 이긴 쪽 인물이 저절로 춤춘다(각 클라이언트가 결과 상태를 보고 스스로 튼다. 따로 보내는 것 없음).
    /// 규칙 판정에는 아무 영향이 없다. 이 컴포넌트를 빼면 기능만 사라진다.
    /// </summary>
    public sealed class DuskEmotes : MonoBehaviour
    {
        /// <summary>휠의 칸 순서(1시 방향부터 시계 방향, 마지막이 12시). DuskVillager.Emote* 번호와 같다.</summary>
        public static readonly string[] Names = { "손 흔들기", "박수", "끄덕끄덕", "도리도리", "가리키기", "인사", "만세", "으쓱", "생각 중", "K-pop 춤", "이리 와", "춤" };
        public static readonly string[] KeyLabels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=" };
        /// <summary>같은 사람이 다시 할 수 있을 때까지(초). 호스트도 같은 값으로 막는다.</summary>
        public const float Cooldown = 0.6f;
        const int Slots = 12;
        const float InnerPart = 0.42f, KeyBandPart = 0.54f;      // 반지름에 대한 비율: 도넛 구멍, 번호 띠의 바깥

        static int keysFrame = -1;
        /// <summary>휠이 떠 있거나 이번 프레임에 닫혔다: 다른 화면(HUD)은 숫자 키와 Enter를 쓰지 않는다.</summary>
        public static bool TakesKeys => Time.frameCount == keysFrame;

        public bool WheelOpen { get; private set; }
        /// <summary>검수용: 키를 누르고 있지 않아도, 창이 뒤에 있어도 휠을 띄워 둔다.</summary>
        public bool Pinned { get; set; }
        /// <summary>마우스가 올라가 있는 칸, 없으면 -1.</summary>
        public int Hover { get; private set; } = -1;
        /// <summary>검수용: 이 클라이언트가 받은 감정 표현 수와 마지막 것.</summary>
        public int Received { get; private set; }
        public int LastSeat { get; private set; } = -1;
        public int LastKind { get; private set; } = -1;
        /// <summary>검수용: 결과 화면에서 이 클라이언트가 춤추게 한 자리(비트).</summary>
        public int DancedMask { get; private set; }

        DuskLiarGame game;
        DuskLiarStage stage;
        DuskScroll scroll;
        DuskPhase lastPhase;
        float nextAllowed, toastUntil;
        string toast = "";
        bool relock;
        Texture2D ring, wedge;
        GUIStyle nameStyle, keyStyle, hintStyle, centreStyle;

        void Awake()
        {
            game = GetComponent<DuskLiarGame>();
            lastPhase = game != null ? game.Phase : DuskPhase.Waiting;
        }

        void OnEnable()
        {
            if (game == null) return;
            game.SeatEmoted += OnEmote;
            game.StateChanged += OnState;
        }

        void OnDisable()
        {
            if (WheelOpen) CloseWheel(-1);
            if (game == null) return;
            game.SeatEmoted -= OnEmote;
            game.StateChanged -= OnState;
        }

        void OnDestroy()
        {
            if (ring != null) Destroy(ring);
            if (wedge != null) Destroy(wedge);
        }

        DuskVillager Figure(int seat)
        {
            if (seat < 0 || seat >= DuskLiarGame.SeatCount) return null;
            if (seat == game.LocalSeat) return DuskVillager.Own;
            if (stage == null) stage = GetComponent<DuskLiarStage>();
            return stage != null ? stage.VillagerAt(seat) : null;
        }

        void OnEmote(int seat, int kind)
        {
            if (kind < 0 || kind >= DuskVillager.EmoteCount) return;
            Received++;
            LastSeat = seat;
            LastKind = kind;
            var figure = Figure(seat);
            if (figure != null) figure.PlayEmote(kind);
            if (seat == game.LocalSeat)
            {
                toast = Names[kind];
                toastUntil = Time.realtimeSinceStartup + 1.6f;
            }
        }

        void OnState()
        {
            var phase = game.Phase;
            if (phase == lastPhase) return;
            lastPhase = phase;
            if (phase != DuskPhase.Result) { DancedMask = 0; return; }
            byte liar = game.ResultLiarSeat;
            if (liar == DuskLiarGame.None) return;
            int mask = 0;
            for (int seat = 0; seat < DuskLiarGame.SeatCount; seat++)
            {
                if (!game.SeatTable[seat].Occupied) continue;
                bool won = game.ResultCitizensWin ? seat != liar : seat == liar;
                if (!won) continue;
                mask |= 1 << seat;
                var figure = Figure(seat);
                if (figure != null) figure.PlayEmote(DuskVillager.EmoteDance);
            }
            DancedMask = mask;
        }

        /// <summary>감정 표현을 호스트에 청한다. 너무 빨리 다시 하면 false.</summary>
        public bool Request(int kind)
        {
            if (game == null || Time.realtimeSinceStartup < nextAllowed) return false;
            if (!game.RequestEmote(kind)) return false;
            nextAllowed = Time.realtimeSinceStartup + Cooldown;
            return true;
        }

        bool CanOpen => game != null && game.LocalSeat >= 0 && (scroll == null || !scroll.IsLocking) && Application.isFocused;

        /// <summary>휠을 띄운다(키 입력 없이 검수에서도 쓴다).</summary>
        public void OpenWheel()
        {
            if (WheelOpen || (!CanOpen && !Pinned)) return;
            WheelOpen = true;
            Hover = -1;
            relock = Cursor.lockState == CursorLockMode.Locked;
            Cursor.lockState = CursorLockMode.None;         // 풀린 동안은 시점이 돌지 않는다(BukchonWalker는 잠겼을 때만 돈다)
            Cursor.visible = true;
        }

        /// <summary>휠을 닫고, slot이 0 이상이면 그 칸의 감정 표현을 한다.</summary>
        public void CloseWheel(int slot)
        {
            if (!WheelOpen) return;
            WheelOpen = false;
            Hover = -1;
            keysFrame = Time.frameCount;
            if (relock && Application.isFocused)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (slot >= 0 && slot < Slots) Request(slot);
        }

        /// <summary>화면 좌표(왼쪽 아래가 0,0)가 가리키는 칸. 구멍 안이나 휠 밖 멀리는 -1.</summary>
        public int SlotAt(Vector2 screen)
        {
            float radius = WheelRadius;
            Vector2 d = screen - new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float r = d.magnitude;
            if (r < radius * InnerPart || r > radius * 1.25f) return -1;
            float clockwise = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;       // 12시가 0, 시계 방향이 +
            int sector = Mathf.RoundToInt(Mathf.Repeat(clockwise, 360f) / (360f / Slots)) % Slots;      // 0 = 12시
            return (sector + Slots - 1) % Slots;        // 1시 칸이 0번, 12시 칸이 마지막
        }

        static float WheelRadius => Mathf.Min(Screen.height * 0.36f, Screen.width * 0.30f);

        void Update()
        {
            var kb = Keyboard.current;
            if (scroll == null) scroll = GetComponent<DuskScroll>();
            if (kb == null) return;
            if (!WheelOpen)
            {
                if (kb.backquoteKey.wasPressedThisFrame && !DuskChat.Typing) OpenWheel();
                return;
            }
            keysFrame = Time.frameCount;
            if (Pinned) { var pointer = Mouse.current; if (pointer != null && Hover < 0) Hover = SlotAt(pointer.position.ReadValue()); return; }
            if (!CanOpen || kb.escapeKey.wasPressedThisFrame) { CloseWheel(-1); return; }
            var mouse = Mouse.current;
            if (mouse != null) Hover = SlotAt(mouse.position.ReadValue());
            int typed = TypedSlot(kb);
            if (typed >= 0) { CloseWheel(typed); return; }
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) { CloseWheel(Hover); return; }
            if (!kb.backquoteKey.isPressed) CloseWheel(Hover);
        }

        static int TypedSlot(Keyboard kb)
        {
            if (kb.digit1Key.wasPressedThisFrame) return 0;
            if (kb.digit2Key.wasPressedThisFrame) return 1;
            if (kb.digit3Key.wasPressedThisFrame) return 2;
            if (kb.digit4Key.wasPressedThisFrame) return 3;
            if (kb.digit5Key.wasPressedThisFrame) return 4;
            if (kb.digit6Key.wasPressedThisFrame) return 5;
            if (kb.digit7Key.wasPressedThisFrame) return 6;
            if (kb.digit8Key.wasPressedThisFrame) return 7;
            if (kb.digit9Key.wasPressedThisFrame) return 8;
            if (kb.digit0Key.wasPressedThisFrame) return 9;
            if (kb.minusKey.wasPressedThisFrame) return 10;
            if (kb.equalsKey.wasPressedThisFrame) return 11;
            return -1;
        }

        // ------------------------------------------------------------------ 그리기
        void BuildTextures()
        {
            const int size = 512;
            float half = size * 0.5f, step = 360f / Slots;
            ring = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            wedge = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var ringPixels = new Color32[size * size];
            var wedgePixels = new Color32[size * size];
            var ink = new Color(0.07f, 0.06f, 0.05f);
            var line = new Color(0.86f, 0.80f, 0.66f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float inside = Mathf.Clamp01((r - InnerPart) * half * 0.5f) * Mathf.Clamp01((1f - r) * half * 0.5f);     // 가장자리를 부드럽게
                    float clockwise = Mathf.Repeat(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg, 360f);
                    // 칸 경계는 15도, 45도 ... : 경계까지의 각을 길이로 바꿔 가는 선을 긋는다
                    float toEdge = Mathf.Abs(Mathf.Repeat(clockwise + step * 0.5f, step) - step * 0.5f);
                    toEdge = Mathf.Abs(toEdge - step * 0.5f) * Mathf.Deg2Rad * r * half;
                    float divider = r > KeyBandPart ? Mathf.Clamp01(1.4f - toEdge) * 0.42f : 0f;
                    float band = Mathf.Clamp01(1.3f - Mathf.Abs(r - KeyBandPart) * half) * 0.32f;       // 번호 띠와 이름 칸 사이의 원
                    float rim = Mathf.Clamp01(1.5f - Mathf.Abs(r - 0.992f) * half) * 0.45f;
                    float light = Mathf.Max(divider, Mathf.Max(band, rim));
                    Color c = Color.Lerp(ink, line, light);
                    c.a = inside * Mathf.Lerp(r < KeyBandPart ? 0.93f : 0.84f, 0.97f, light);
                    ringPixels[y * size + x] = c;
                    // 12시 칸 하나만 밝힌 조각: 돌려서 고른 칸 위에 덧그린다
                    float off = Mathf.Abs(Mathf.DeltaAngle(clockwise, 0f));
                    float wedgeIn = r > KeyBandPart ? Mathf.Clamp01((step * 0.5f - off) * Mathf.Deg2Rad * r * half) * inside : 0f;
                    wedgePixels[y * size + x] = new Color(0.96f, 0.72f, 0.30f, wedgeIn * 0.46f);
                }
            ring.SetPixels32(ringPixels);
            ring.Apply(false, true);
            wedge.SetPixels32(wedgePixels);
            wedge.Apply(false, true);
        }

        void BuildStyles(float radius)
        {
            var paper = new Color(0.95f, 0.92f, 0.84f);
            int nameSize = Mathf.Max(10, Mathf.RoundToInt(radius * 0.068f));
            nameStyle = new GUIStyle(GUI.skin.label) { fontSize = nameSize, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, normal = { textColor = paper } };
            keyStyle = new GUIStyle(nameStyle) { fontSize = Mathf.Max(9, Mathf.RoundToInt(radius * 0.055f)), fontStyle = FontStyle.Normal, normal = { textColor = new Color(0.86f, 0.80f, 0.66f) } };
            centreStyle = new GUIStyle(nameStyle) { fontSize = Mathf.Max(11, Mathf.RoundToInt(radius * 0.082f)) };
            hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow, normal = { textColor = paper } };
        }

        float styledFor = -1f;

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (game == null || game.LocalSeat < 0) return;
            if (scroll != null && scroll.IsLocking) return;
            GUI.depth = -20;        // HUD의 결과 창·투표 창보다 앞에 그린다
            float radius = WheelRadius;
            if (nameStyle == null || !Mathf.Approximately(styledFor, radius)) { BuildStyles(radius); styledFor = radius; }
            if (WheelOpen) DrawWheel(radius);
            DrawHint();
        }

        void DrawWheel(float radius)
        {
            if (ring == null) BuildTextures();
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var box = new Rect(centre.x - radius, centre.y - radius, radius * 2f, radius * 2f);
            GUI.DrawTexture(box, ring);
            float step = 360f / Slots;
            if (Hover >= 0)
            {
                var keep = GUI.matrix;
                GUIUtility.RotateAroundPivot((Hover + 1) * step, centre);
                GUI.DrawTexture(box, wedge);
                GUI.matrix = keep;
            }
            float nameAt = radius * (KeyBandPart + 1f) * 0.5f, keyAt = radius * (InnerPart + KeyBandPart) * 0.5f;
            for (int i = 0; i < Slots; i++)
            {
                float a = (i + 1) * step * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));         // GUI의 y는 아래로
                Vector2 at = centre + dir * nameAt, keyPos = centre + dir * keyAt;
                GUI.Label(new Rect(at.x - radius * 0.24f, at.y - radius * 0.07f, radius * 0.48f, radius * 0.14f), Names[i], nameStyle);
                GUI.Label(new Rect(keyPos.x - radius * 0.06f, keyPos.y - radius * 0.05f, radius * 0.12f, radius * 0.10f), KeyLabels[i], keyStyle);
            }
            string middle = Hover >= 0 ? Names[Hover] : "감정 표현";
            GUI.Label(new Rect(centre.x - radius * InnerPart, centre.y - radius * 0.08f, radius * InnerPart * 2f, radius * 0.16f), middle, centreStyle);
        }

        void DrawHint()
        {
            var oldMatrix = GUI.matrix;
            var oldColor = GUI.color;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float h = Screen.height / scale;
            // 평소에는 아무것도 띄우지 않는다(조작법은 Esc 창에 있다): 휠이 떠 있거나 방금 무언가 했을 때만
            if (!WheelOpen && Time.realtimeSinceStartup >= toastUntil) { GUI.matrix = oldMatrix; return; }
            string text = WheelOpen ? "칸 클릭 또는 ` 떼기 · 실행     숫자 키 · 바로 선택     Esc · 닫기" : "감정 표현: " + toast;
            var box = new Rect(18, h - 86, WheelOpen ? 430 : 262, 26);
            GUI.color = new Color(0.06f, 0.05f, 0.04f, 0.62f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = oldColor;
            GUI.Label(new Rect(box.x + 12, box.y, box.width - 20, box.height), text, hintStyle);
            GUI.matrix = oldMatrix;
        }
    }
}

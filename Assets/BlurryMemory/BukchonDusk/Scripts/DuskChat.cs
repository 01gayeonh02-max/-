using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
    /// <summary>
    /// 글 채팅(2026-12-15 가연 요청: 회의 때 지겹지 않게). Y 로 입력창을 열고 Enter 로 보낸다(Esc 취소).
    /// 호스트(DuskLiarGame.ServerChat)가 길이와 간격만 확인해 다섯 자리에 그대로 알린다. 규칙 판정과 무관하고 상태 스냅샷도 그대로다.
    /// 왼쪽 아래에 최근 글이 쌓였다가 흐려진다. 입력 중에는 걷기·시점·감정 표현·HUD 키가 먹지 않는다.
    /// </summary>
    public sealed class DuskChat : MonoBehaviour
    {
        public const int MaxLength = 60, Shown = 8;
        public const float Cooldown = 0.7f, StaySeconds = 16f, FadeSeconds = 2f;
        /// <summary>입력창이 열려 있는 동안 true: 다른 키 입력은 모두 쉰다.</summary>
        public static bool Typing { get; private set; }
        /// <summary>검수용: 지금까지 받은 글의 수와 마지막 글.</summary>
        public int Received { get; private set; }
        public string LastText { get; private set; } = "";
        public int LastSeat { get; private set; } = -1;

        struct Line { public int seat; public string text; public float at; public int times; }
        readonly List<Line> lines = new();
        DuskLiarGame game;
        DuskScroll scroll;
        string draft = "";
        bool focus, relock;
        GUIStyle nameStyle, textStyle, fieldStyle, hintStyle;
        Texture2D white;

        void Awake() { game = GetComponent<DuskLiarGame>(); }

        void OnEnable() { if (game != null) game.SeatChatted += OnChat; }

        void OnDisable()
        {
            if (game != null) game.SeatChatted -= OnChat;
            Typing = false;
        }

        void OnDestroy() { if (white != null) Destroy(white); }

        void OnChat(int seat, string text)
        {
            Received++;
            LastSeat = seat;
            LastText = text;
            // 같은 사람이 같은 글을 연달아 보내면 줄을 늘리지 않고 ×N 으로 접는다
            if (lines.Count > 0 && lines[lines.Count - 1].seat == seat && lines[lines.Count - 1].text == text)
            {
                var last = lines[lines.Count - 1];
                last.times++;
                last.at = Time.realtimeSinceStartup;
                lines[lines.Count - 1] = last;
                return;
            }
            lines.Add(new Line { seat = seat, text = text, at = Time.realtimeSinceStartup, times = 1 });
            if (lines.Count > 40) lines.RemoveAt(0);
        }

        /// <summary>글을 보낸다(호스트에 묻는다). 보냈으면 true.</summary>
        public bool Send(string text) => game != null && game.RequestChat(text);

        void Update()
        {
            if (game == null || game.LocalSeat < 0) { if (Typing) Close(false); return; }
            var kb = Keyboard.current;
            if (kb == null || !Application.isFocused) return;
            if (scroll == null) scroll = GetComponent<DuskScroll>();
            if (!Typing && kb.yKey.wasPressedThisFrame && (scroll == null || !scroll.IsLocking) && !DuskEmotes.TakesKeys)
            {
                Typing = true;
                focus = true;
                draft = "";
                relock = Cursor.lockState == CursorLockMode.Locked;
            }
            else if (Typing && kb.escapeKey.wasPressedThisFrame) Close(false);
        }

        void Close(bool send)
        {
            if (send && draft.Trim().Length > 0) Send(draft.Trim());
            draft = "";
            Typing = false;
            if (relock && Application.isFocused)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            relock = false;
        }

        void OnGUI()
        {
            if (Application.isBatchMode || game == null || game.LocalSeat < 0) return;
            if (nameStyle == null)
            {
                white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                white.SetPixel(0, 0, Color.white);
                white.Apply();
                nameStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, wordWrap = false };
                textStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperLeft, wordWrap = true, normal = { textColor = new Color(0.94f, 0.92f, 0.86f) } };
                hintStyle = new GUIStyle(textStyle) { wordWrap = false, normal = { textColor = new Color(0.78f, 0.77f, 0.73f) } };
                fieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 13, alignment = TextAnchor.MiddleLeft };
            }
            GUI.depth = -10;
            var old = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float h = Screen.height / scale;
            const float x = 20f, width = 378f, nameWidth = 46f;
            float bottom = h - 92f, now = Time.realtimeSinceStartup;

            if (Typing)
            {
                // Enter 는 글상자가 먹기 전에 잡는다
                var e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { e.Use(); Close(true); }
            }
            if (Typing)
            {
                Tint(new Rect(x, bottom - 26f, width, 26f), new Color(0.055f, 0.06f, 0.07f, 0.92f));
                GUI.SetNextControlName("DuskChatField");
                draft = GUI.TextField(new Rect(x + 4f, bottom - 23f, width - 8f, 20f), draft, MaxLength, fieldStyle);
                if (focus) { GUI.FocusControl("DuskChatField"); focus = false; }
                bottom -= 30f;
            }

            // 최근 글: 아래에서 위로 쌓는다
            int drawn = 0;
            float y = bottom;
            for (int i = lines.Count - 1; i >= 0 && drawn < Shown; i--)
            {
                var line = lines[i];
                float age = now - line.at;
                float alpha = Typing ? 1f : Mathf.Clamp01((StaySeconds - age) / FadeSeconds);
                if (alpha <= 0f) break;
                string shown = line.times > 1 ? line.text + "  ×" + line.times : line.text;
                float textHeight = Mathf.Max(20f, textStyle.CalcHeight(new GUIContent(shown), width - nameWidth - 14f));
                y -= textHeight + 2f;
                Tint(new Rect(x, y, width, textHeight + 2f), new Color(0.055f, 0.06f, 0.07f, 0.62f * alpha));
                var prior = GUI.color;
                Color who = Color.Lerp(DuskVillager.BodyColor(line.seat), Color.white, 0.35f);
                GUI.color = new Color(who.r, who.g, who.b, alpha);
                GUI.Label(new Rect(x + 6f, y + 1f, nameWidth, 20f), (line.seat + 1) + "번" + (line.seat == game.LocalSeat ? "*" : ""), nameStyle);
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(new Rect(x + 6f + nameWidth, y + 1f, width - nameWidth - 14f, textHeight), shown, textStyle);
                GUI.color = prior;
                drawn++;
            }
            if (!Typing && drawn > 0)
            {
                y -= 20f;
                GUI.Label(new Rect(x + 6f, y, width, 20f), "Y 채팅", hintStyle);
            }
            GUI.matrix = old;
        }

        void Tint(Rect r, Color colour)
        {
            var prior = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(r, white);
            GUI.color = prior;
        }
    }
}

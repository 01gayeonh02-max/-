using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
    /// <summary>
    /// 마을 놀이 수첩(N). 놀잇감이 "한 번 눌러 보면 끝"이어서 다시 만질 까닭이 없던 것을 두 단계 목표로 잇는다:
    /// 처음 해 보면 도장(○), 그 놀이를 끝까지 해내면 별(★: 물 긷기, 군고구마 익히기, 투호 세 개 넣기, 둘이 떡 세 개 치기 …).
    /// 혼자서는 못 따는 별이 있어 사람을 불러야 한다. 도장·별을 받으면 채팅 줄에 모두에게 알려진다.
    /// 규칙 판정과 무관하고 이 화면만의 기록이다(호스트가 따로 세지 않는다. 방을 나갔다 와도 프로그램을 끄기 전까지 남는다).
    /// </summary>
    public sealed class DuskStamps : MonoBehaviour
    {
        static readonly string[] Names =
        {
            "우물", "물레방아", "텃밭", "낙엽 쓸기", "맷돌", "징", "청사초롱", "화로", "고양이", "엿가위", "장독대", "북", "다듬이", "떡메", "아궁이",
            "투호", "널뛰기", "그네", "이불 털기", "줄다리기", "제기", "팽이", "사진", "굴렁쇠", "연", "손초롱", "고무줄"
        };
        // 별을 받는 조건(빈 칸은 해 보기만 하면 별까지)
        static readonly string[] Goals =
        {
            "둘이서 물 긷기", "둘이서 돌리기", "배추 다 키우기", "", "둘이서 돌리기", "", "", "군고구마 익히기", "", "", "", "", "둘이 천 다 펴기", "둘이 떡 3개 치기", "둘이 솥 끓이기",
            "3개 넣기", "둘이 뛰기", "", "둘이 3번 털기", "", "5개 차기", "", "", "", "연 높이 띄우기", "", "셋이 뛰기"
        };

        static readonly HashSet<int> tried = new HashSet<int>(), done = new HashSet<int>();      // 화면(프로세스)마다 하나
        public static int TriedCount => tried.Count;
        public static int DoneCount => done.Count;
        public static int Total => Names.Length;
        public bool Open { get; private set; }

        DuskLiarGame game;
        DuskToys toys;
        DuskScroll scroll;
        Font font;
        GUIStyle head, cell, cellDone, note;
        string toast = "";
        float toastUntil, heldSince = -1f;
        int heldKind = -1;

        void Awake()
        {
            game = GetComponent<DuskLiarGame>();
            if (!Application.isBatchMode)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 24);
        }

        void OnDestroy()
        {
            if (font != null) Destroy(font);
        }

        void Update()
        {
            if (game == null || game.LocalSeat < 0) { Open = false; heldKind = -1; return; }
            if (toys == null) toys = GetComponent<DuskToys>();
            if (scroll == null) scroll = GetComponent<DuskScroll>();
            var kb = Keyboard.current;
            if (kb != null && Application.isFocused && !DuskChat.Typing && kb.nKey.wasPressedThisFrame && (scroll == null || !scroll.IsLocking)) Open = !Open;
            if (Open && kb != null && kb.escapeKey.wasPressedThisFrame) Open = false;
            if (toys == null) return;
            int index = toys.Using;
            if (index < 0 || index >= toys.Toys.Count) { heldKind = -1; return; }
            var toy = toys.Toys[index];
            int kind = (int)toy.kind;
            if (kind < 0 || kind >= Names.Length) return;
            if (kind != heldKind) { heldKind = kind; heldSince = Time.realtimeSinceStartup; }
            if (Time.realtimeSinceStartup - heldSince < 0.8f) return;      // 스치듯 잡았다 놓은 것은 치지 않는다
            if (tried.Add(kind)) Tell("도장  ○  " + Names[kind] + "   (" + tried.Count + " / " + Names.Length + ")", "[수첩] " + Names[kind] + " 도장  ○ " + tried.Count + "/" + Names.Length);
            if (!done.Contains(kind) && Finished(toy, kind, index))
            {
                done.Add(kind);
                bool all = done.Count == Names.Length;
                Tell("별  ★  " + Names[kind] + (Goals[kind].Length > 0 ? " · " + Goals[kind] : "") + "   (" + done.Count + " / " + Names.Length + ")",
                     all ? "[수첩] 마을 놀이를 전부 해냈다!  ★ " + done.Count + "/" + Names.Length : "[수첩] " + Names[kind] + " 별  ★ " + done.Count + "/" + Names.Length);
            }
        }

        bool Finished(DuskToys.Toy toy, int kind, int index)
        {
            int together = 0;
            for (int s = 0; s < toys.User.Length; s++) if (toys.User[s] == index) together++;
            switch (toy.kind)
            {
                case DuskToys.Kind.Well:
                case DuskToys.Kind.Field:
                case DuskToys.Kind.Brazier:
                case DuskToys.Kind.Kite:
                case DuskToys.Kind.Dadeumi: return toy.value >= 1f;
                case DuskToys.Kind.Mill:
                case DuskToys.Kind.Quern:
                case DuskToys.Kind.Seesaw: return together >= 2;
                case DuskToys.Kind.Elastic: return together >= 3 && toy.value >= 1f;
                case DuskToys.Kind.Tteok: return toy.aux >= 3f;
                case DuskToys.Kind.Stove: return toy.value > 0.9f;
                case DuskToys.Kind.Tuho: return toy.value >= 3f;
                case DuskToys.Kind.Laundry: return toy.value >= 3f;
                case DuskToys.Kind.Jegi: return toy.value >= 5f || toy.aux >= 5f;
                default: return Goals[kind].Length == 0;
            }
        }

        void Tell(string mine, string everyone)
        {
            toast = mine;
            toastUntil = Time.realtimeSinceStartup + 3.2f;
            game.RequestChat(everyone);
        }

        static void Panel(Rect r, Color colour)
        {
            var prior = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prior;
        }

        GUIStyle Style(int size, Color colour, TextAnchor anchor, FontStyle weight = FontStyle.Normal)
        {
            var s = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, fontStyle = weight, alignment = anchor, wordWrap = false, clipping = TextClipping.Clip };
            s.normal.textColor = colour;
            return s;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Application.isBatchMode || game == null || game.LocalSeat < 0) return;
            if (scroll != null && scroll.IsLocking) return;
            GUI.depth = -50;      // 이름표·HUD 위에 그린다
            if (head == null)
            {
                head = Style(17, new Color(0.95f, 0.93f, 0.87f), TextAnchor.MiddleLeft, FontStyle.Bold);
                cell = Style(13, new Color(0.86f, 0.84f, 0.79f), TextAnchor.MiddleLeft);
                cellDone = Style(13, new Color(1f, 0.84f, 0.5f), TextAnchor.MiddleLeft);
                note = Style(15, new Color(0.98f, 0.95f, 0.86f), TextAnchor.MiddleCenter, FontStyle.Bold);
            }
            var oldMatrix = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            if (Time.realtimeSinceStartup < toastUntil)
            {
                float fade = Mathf.Clamp01((toastUntil - Time.realtimeSinceStartup) / 0.4f);
                Panel(new Rect(w * 0.5f - 200f, h * 0.2f, 400f, 34f), new Color(0.42f, 0.25f, 0.09f, 0.9f * fade));
                var prior = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.Label(new Rect(w * 0.5f - 200f, h * 0.2f, 400f, 34f), toast, note);
                GUI.color = prior;
            }
            if (Open)
            {
                const int columns = 3;
                int rows = (Names.Length + columns - 1) / columns;
                const float cw = 286f, rh = 24f;
                float pw = cw * columns + 32f, ph = 78f + rows * rh, x = w * 0.5f - pw * 0.5f, y = h * 0.5f - ph * 0.5f;
                Panel(new Rect(x, y, pw, ph), new Color(0.055f, 0.06f, 0.07f, 0.93f));
                Panel(new Rect(x + 18, y + 14, 34, 2), new Color(0.78f, 0.72f, 0.55f));
                GUI.Label(new Rect(x + 18, y + 20, pw - 36, 26), "마을 놀이 수첩      도장 ○ " + tried.Count + " / " + Names.Length + "      별 ★ " + done.Count + " / " + Names.Length, head);
                for (int i = 0; i < Names.Length; i++)
                {
                    float cx = x + 16f + (i / rows) * cw, cy = y + 52f + (i % rows) * rh;
                    bool star = done.Contains(i), seen = tried.Contains(i);
                    string mark = star ? "★" : seen ? "○" : "·";
                    string text = Names[i] + (Goals[i].Length > 0 ? "  —  " + Goals[i] : "");
                    GUI.Label(new Rect(cx, cy, 20f, rh), mark, star || seen ? cellDone : cell);
                    GUI.Label(new Rect(cx + 20f, cy, cw - 24f, rh), text, star ? cellDone : cell);
                }
                GUI.Label(new Rect(x + 18, y + ph - 26f, pw - 36, 22), "해 보면 도장 ○, 적힌 것을 해내면 별 ★.  대문 너머 놀이마당과 안마당·개울가에 있습니다.   N · 닫기", cell);
            }
            GUI.matrix = oldMatrix;
        }
    }
}

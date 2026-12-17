using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BlurryMemory
{
    /// <summary>
    /// Korean HUD and keys for the round. Everything is a single key press (E G F V R 1-5 Enter), so nothing needs
    /// the mouse pointer or a text field and WASD / mouse-look from BukchonWalker keep working throughout.
    /// </summary>
    public sealed class DuskLiarHud : MonoBehaviour
    {
        DuskLiarGame game;
        DuskLiarVoice voice;
        Font font;
        GUIStyle title, body, small, centre, nameTag;
        int voteChoice = -1;
        int guessChoice = -1;
        DuskPhase lastPhase;
        int target = -1;
        DuskLiarStage stage;
        DuskScroll scroll;

        void Awake()
        {
            game = GetComponent<DuskLiarGame>();
            voice = GetComponent<DuskLiarVoice>();
            if (!Application.isBatchMode)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 24);
        }

        void OnDestroy()
        {
            if (font != null) Destroy(font);
        }

        void Update()
        {
            if (game == null) return;
            if (game.Phase != lastPhase) { lastPhase = game.Phase; voteChoice = -1; guessChoice = -1; }
            var kb = Keyboard.current;
            bool active = kb != null && Application.isFocused && game.LocalSeat >= 0 && !DuskChat.Typing;     // 채팅을 치는 동안 키는 글자다
            voice.PushToTalk = active && kb.tKey.isPressed;      // 배그식: T 말하기, V 는 시점 전환
            target = game.FindPickTarget();
            WatchOwnHands();
            if (scroll == null) scroll = GetComponent<DuskScroll>();
            if (!active || (scroll != null && scroll.IsLocking)) return;     // the scroll has the keys while it is in the hands
            if (DuskEmotes.TakesKeys) return;                                // 감정 표현 휠이 떠 있는 동안 숫자 키는 휠의 것
            switch (game.Phase)
            {
                case DuskPhase.Collect:
                case DuskPhase.Return:
                    // at a tram stop with nothing to pick up in reach, and on the tram, E belongs to the tram
                    if (kb.eKey.wasPressedThisFrame && !DuskTramRide.TakesE(game, target)) PressPick();
                    if (kb.gKey.wasPressedThisFrame && !game.RequestDrop() && game.LocalHeldItem >= 0 && !game.CanDropHere)
                        Say("내려놓기는 집 안에서만 됩니다. 들고 자리로 가서 F로 내놓으세요.");
                    // 배그식: F 는 눈앞의 것과 상호작용. 멍석 위에서는 내놓기, 그 밖에서 주울 것이 있으면 줍기(E 도 그대로 된다)
                    if (kb.fKey.wasPressedThisFrame && DuskToys.TakesF) { }     // 놀잇감 앞에서는 F 가 놀잇감의 것
                    else if (kb.fKey.wasPressedThisFrame && !game.LocalOnSeat && game.LocalHeldItem < 0 && target >= 0) PressPick();
                    else if (kb.fKey.wasPressedThisFrame && !game.RequestSubmit() && !game.LocalSubmitted && !game.LocalOnSeat)
                        Say("내놓기는 자기 멍석 위에서만 됩니다.  " + SeatWay());
                    break;
                case DuskPhase.FreeTalk:
                    if (kb.rKey.wasPressedThisFrame) game.RequestSkip(!game.SeatTable[game.LocalSeat].Has(DuskLiarGame.FlagSkip));
                    break;
                case DuskPhase.Vote:
                    for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                        if (Digit(kb, i).wasPressedThisFrame) ChooseVote(i);
                    if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) ConfirmVote();
                    break;
                case DuskPhase.Guess:
                    // 지목된 라이어만: 숫자 키(1~9, 0, -, =)나 ↑↓로 지령을 고르고 Enter로 답한다. 투표와 같은 방식.
                    if (!game.LocalCanGuess) break;
                    for (int i = 0; i < GuessKeys && i < DuskLiarContent.Categories.Length; i++)
                        if (GuessKey(kb, i).wasPressedThisFrame) ChooseGuess(i);
                    if (kb.downArrowKey.wasPressedThisFrame) ChooseGuess(guessChoice < 0 ? 0 : (guessChoice + 1) % DuskLiarContent.Categories.Length);
                    if (kb.upArrowKey.wasPressedThisFrame) ChooseGuess(guessChoice <= 0 ? DuskLiarContent.Categories.Length - 1 : guessChoice - 1);
                    if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) ConfirmGuess();
                    break;
                case DuskPhase.Result:
                    if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) game.RequestRematch();
                    break;
            }
        }

        // ------------------------------------------------------------------ what just happened to the local player's hands
        // One short line under the phase panel, from the host's confirmed state only (never from the key press itself):
        // taken, put down, handed in, or why E / F / G did nothing. It says nothing about anyone else.
        string toast = "";
        float toastUntil, pickAskedAt = -1f;
        int knownHeld = -1, knownRound = -1;
        bool knownSubmitted;

        /// <summary>The line shown right now ("" when none). Read by checks.</summary>
        public string Toast => Time.realtimeSinceStartup < toastUntil ? toast : "";
        /// <summary>How many confirmations (taken / put down / handed in) this client has shown.</summary>
        public int Confirmations { get; private set; }

        void Say(string text, float seconds = 2.6f)
        {
            toast = text;
            toastUntil = Time.realtimeSinceStartup + seconds;
        }

        void PressPick()
        {
            if (game.LocalSubmitted) return;
            if (game.LocalHeldItem >= 0) { Say("이미 하나를 들고 있습니다. G로 내려놓아야 다른 것을 집을 수 있습니다."); return; }
            if (game.Phase != DuskPhase.Collect) return;
            if (game.RequestPickNearest()) pickAskedAt = Time.realtimeSinceStartup;
            else if (game.LocalHouse < 0) Say("물건은 집 안 선반·탁자에 있습니다. 열린 문으로 들어가세요.");
            else Say("손이 닿는 물건이 없습니다. 선반이나 탁자 앞으로 다가가세요.");
        }

        void WatchOwnHands()
        {
            if (game.LocalSeat < 0) { knownHeld = -1; knownSubmitted = false; knownRound = -1; return; }
            if (game.Round != knownRound || game.Phase == DuskPhase.Waiting || game.Phase == DuskPhase.Briefing)
            {
                knownRound = game.Round;
                knownHeld = game.LocalHeldItem;
                knownSubmitted = game.LocalSubmitted;
                pickAskedAt = -1f;
                return;
            }
            int held = game.LocalHeldItem;
            bool submitted = game.LocalSubmitted;
            if (submitted && !knownSubmitted)
            {
                int shown = game.ShownItemOf(game.LocalSeat);
                Say(shown >= 0 ? DuskLiarContent.ItemName(game.Items[shown].kind) + " · 내 자리에 내놓았습니다. 이번 판에서는 바꿀 수 없습니다."
                               : "빈손으로 내놓았습니다. 이번 판에서는 바꿀 수 없습니다.", 3.4f);
                Confirmations++;
            }
            else if (held != knownHeld && !submitted)
            {
                if (held >= 0) Say(DuskLiarContent.ItemName(game.Items[held].kind) + " · 집었습니다. 자기 멍석으로 가서 F로 내놓으세요.");
                else if (knownHeld >= 0) Say("내려놓았습니다.");
                Confirmations++;
                pickAskedAt = -1f;
            }
            else if (pickAskedAt >= 0f && Time.realtimeSinceStartup - pickAskedAt > 0.8f)
            {
                // asked, and the host did not give it: someone else's hand was first, or the host saw this player too far away
                pickAskedAt = -1f;
                if (held < 0) Say("집지 못했습니다. 다른 사람이 먼저 집었거나 조금 멉니다. 다시 E를 누르세요.");
            }
            knownHeld = held;
            knownSubmitted = submitted;
        }

        /// <summary>Metres from the local player to their own mat (0 when unknown).</summary>
        public float SeatDistance
        {
            get
            {
                var player = game != null ? game.LocalPlayer : null;
                if (player == null || game.LocalSeat < 0) return 0f;
                Vector3 d = game.SeatPosition(game.LocalSeat) - player.transform.position;
                d.y = 0;
                return d.magnitude;
            }
        }

        /// <summary>Where the own mat lies as seen from where the player looks: degrees, 0 ahead, positive to the right.</summary>
        public float SeatBearing
        {
            get
            {
                var player = game != null ? game.LocalPlayer : null;
                if (player == null || game.LocalSeat < 0) return 0f;
                Vector3 d = game.SeatPosition(game.LocalSeat) - player.transform.position;
                d.y = 0;
                return d.sqrMagnitude < 0.01f ? 0f : Vector3.SignedAngle(player.transform.forward, d, Vector3.up);
            }
        }

        string SeatWay()
        {
            float bearing = SeatBearing;
            string side = Mathf.Abs(bearing) < 30f ? "앞쪽" : Mathf.Abs(bearing) > 150f ? "뒤쪽" : bearing > 0f ? "오른쪽" : "왼쪽";
            return "내 자리는 " + side + " " + Mathf.RoundToInt(SeatDistance) + " m";
        }

        /// <summary>The seat picked for the vote but not yet cast, or -1. Keys 1-5 and the on-screen buttons both set it.</summary>
        public int VoteChoice => voteChoice;
        public bool CanVoteFor(int seat) =>
            game != null && game.Phase == DuskPhase.Vote && game.LocalSeat >= 0 && seat >= 0 && seat < DuskLiarGame.SeatCount &&
            seat != game.LocalSeat && game.SeatTable[seat].Occupied && !game.SeatTable[game.LocalSeat].Has(DuskLiarGame.FlagVoted);

        /// <summary>Picks a candidate (not oneself, not an empty seat, not after voting). Nothing is sent yet.</summary>
        public bool ChooseVote(int seat)
        {
            if (!CanVoteFor(seat)) return false;
            voteChoice = seat;
            return true;
        }

        /// <summary>Casts the one vote for the picked candidate. The host refuses a second one.</summary>
        public bool ConfirmVote()
        {
            if (!CanVoteFor(voteChoice)) return false;
            return game.RequestVote(voteChoice);
        }

        // ------------------------------------------------------------------ 라이어의 마지막 기회: 지령 맞히기
        const int GuessKeys = 12;
        static readonly string[] GuessKeyLabels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=" };

        /// <summary>고르기만 하고 아직 보내지 않은 지령 번호, 없으면 -1.</summary>
        public int GuessChoice => guessChoice;
        /// <summary>지령 목록은 지목된 라이어의 화면에만 그린다.</summary>
        public bool GuessListShown => game != null && game.LocalCanGuess;

        /// <summary>지령 하나를 고른다(라이어만, Guess 단계에서만). 아직 아무것도 보내지 않는다.</summary>
        public bool ChooseGuess(int category)
        {
            if (game == null || !game.LocalCanGuess || category < 0 || category >= DuskLiarContent.Categories.Length) return false;
            guessChoice = category;
            return true;
        }

        /// <summary>고른 지령으로 답한다. 맞았는지는 호스트가 정한다.</summary>
        public bool ConfirmGuess()
        {
            if (game == null || !game.LocalCanGuess || guessChoice < 0) return false;
            return game.RequestGuess(guessChoice);
        }

        static KeyControl GuessKey(Keyboard kb, int i)
        {
            switch (i)
            {
                case 0: return kb.digit1Key;
                case 1: return kb.digit2Key;
                case 2: return kb.digit3Key;
                case 3: return kb.digit4Key;
                case 4: return kb.digit5Key;
                case 5: return kb.digit6Key;
                case 6: return kb.digit7Key;
                case 7: return kb.digit8Key;
                case 8: return kb.digit9Key;
                case 9: return kb.digit0Key;
                case 10: return kb.minusKey;
                default: return kb.equalsKey;
            }
        }

        string GuessHead => game.LocalCanGuess ? "마지막 기회  ·  지령 맞히기" : "라이어가 기억을 더듬고 있다…";
        string GuessLine => game.LocalCanGuess ? "시민이 받은 지령을 고르세요. 맞히면 라이어의 승리입니다." : "";
        static string GuessRow(int i) => (i < GuessKeyLabels.Length ? GuessKeyLabels[i] : "·") + "     " + DuskLiarContent.Categories[i];

        /// <summary>Guess 단계에 이 화면에 쓰이는 글 전부(검수용). 라이어가 아니면 한 줄뿐이고 지령 목록은 없다.</summary>
        public string GuessScreenText
        {
            get
            {
                if (game == null || game.Phase != DuskPhase.Guess || game.LocalSeat < 0) return "";
                var sb = new System.Text.StringBuilder(GuessHead);
                if (GuessLine.Length > 0) sb.Append('\n').Append(GuessLine);
                if (GuessListShown)
                    for (int i = 0; i < DuskLiarContent.Categories.Length; i++) sb.Append('\n').Append(GuessRow(i));
                return sb.ToString();
            }
        }

        /// <summary>결과 화면의 한 줄: 라이어가 지목되었을 때 지령을 맞혔는지 틀렸는지. 지목이 빗나간 판에는 "".</summary>
        public string VerdictLine
        {
            get
            {
                if (game == null || game.Phase != DuskPhase.Result || !game.ResultLiarCaught) return "";
                if (game.ResultGuess < 0) return "라이어가 지령을 틀렸다  ·  시간 안에 고르지 못했습니다.";
                string said = Pick(DuskLiarContent.Categories, game.ResultGuess);
                return game.ResultGuessRight ? "라이어가 지령을 맞혔다  ·  “" + said + "”"
                                             : "라이어가 지령을 틀렸다  ·  “" + said + "”(이)라고 답했습니다.";
            }
        }

        static KeyControl Digit(Keyboard kb, int i)
        {
            switch (i)
            {
                case 0: return kb.digit1Key;
                case 1: return kb.digit2Key;
                case 2: return kb.digit3Key;
                case 3: return kb.digit4Key;
                default: return kb.digit5Key;
            }
        }

        // ------------------------------------------------------------------ drawing
        GUIStyle Style(int size, Color colour, TextAnchor anchor, FontStyle weight = FontStyle.Normal)
        {
            var s = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, fontStyle = weight, alignment = anchor, wordWrap = true };
            s.normal.textColor = colour;
            return s;
        }

        static void Panel(Rect r, Color colour)
        {
            var prior = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prior;
        }

        static readonly Color Ink = new(0.055f, 0.06f, 0.07f, 0.80f);
        static readonly Color Amber = new(0.93f, 0.66f, 0.34f);

        string SeatName(int seat) => (seat + 1) + "번 자리" + (seat == game.LocalSeat ? " (나)" : "");

        string ItemText(int seat)
        {
            int shown = game.ShownItemOf(seat);
            if (shown >= 0) return DuskLiarContent.ItemName(game.Items[shown].kind);
            int held = game.HeldItemOf(seat);
            if (game.SeatTable[seat].Has(DuskLiarGame.FlagSubmitted)) return "빈손";
            return held >= 0 ? DuskLiarContent.ItemName(game.Items[held].kind) + " (드는 중)" : "";
        }

        static string Clock(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        void OnGUI()
        {
            if (Application.isBatchMode || game == null || game.LocalSeat < 0) return;
            if (title == null)
            {
                title = Style(21, new Color(0.95f, 0.93f, 0.87f), TextAnchor.MiddleCenter, FontStyle.Bold);
                centre = Style(14, new Color(0.86f, 0.84f, 0.79f), TextAnchor.MiddleCenter);
                body = Style(15, new Color(0.92f, 0.90f, 0.85f), TextAnchor.UpperLeft);
                small = Style(13, new Color(0.78f, 0.77f, 0.73f), TextAnchor.MiddleLeft);
                nameTag = Style(13, new Color(0.96f, 0.93f, 0.86f), TextAnchor.MiddleCenter, FontStyle.Bold);
            }
            var oldMatrix = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            var phase = game.Phase;
            var me = game.SeatTable[game.LocalSeat];

            // name tags over the other players, so a seat number can be put to a face
            var cam = game.LocalCamera;
            // Never while objects are being collected, and never through a wall: who is where is found by looking.
            bool gathering = phase == DuskPhase.Collect || phase == DuskPhase.Return;
            if (stage == null) stage = GetComponent<DuskLiarStage>();
            if (!gathering && phase != DuskPhase.Briefing && (scroll == null || !scroll.IsLocking) &&
                stage != null && cam != null && cam.isActiveAndEnabled)
            {
                for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                {
                    if (i == game.LocalSeat || !game.SeatTable[i].Occupied) continue;
                    var player = game.PlayerOf(game.SeatTable[i].client);
                    if (player == null || !stage.HasLineOfSight(i)) continue;
                    Vector3 sp = cam.WorldToScreenPoint(player.transform.position + Vector3.up * 2.02f);
                    if (sp.z < 0.3f || sp.z > 28f) continue;
                    float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
                    bool speaking = voice.IsSeatSpeaking(i);
                    Panel(new Rect(x - 34, y - 11, 68, 22), speaking ? new Color(0.55f, 0.33f, 0.12f, 0.88f) : Ink);
                    GUI.Label(new Rect(x - 34, y - 11, 68, 22), (i + 1) + "번" + (speaking ? " ♪" : ""), nameTag);
                }
            }

            // ---- top: phase, clock, one line of guidance
            string head, line;
            bool timed = true;
            switch (phase)
            {
                case DuskPhase.Waiting:
                    head = "대기 중  ·  " + game.OccupiedSeats + " / 5명";
                    line = game.Notice == 1 ? "참가자가 나가 대기로 돌아왔습니다. 다섯 명이 모이면 다시 시작합니다."
                                            : "다섯 명이 자리에 서면 자동으로 시작합니다.";
                    timed = false;
                    break;
                case DuskPhase.Starting:
                    head = "곧 시작합니다";
                    line = "각자 받은 내용은 자기 화면에만 보입니다.";
                    break;
                case DuskPhase.Briefing:
                    head = "두루마리  ·  준비 " + game.StowedCount + " / 5";
                    line = me.Has(DuskLiarGame.FlagStowed) ? "갈무리했습니다. 다섯 명이 모두 넣으면 물건 찾기가 시작됩니다."
                                                           : "내려온 두루마리를 펴서 읽고, 말아 허리춤에 넣으세요.";
                    timed = false;
                    break;
                case DuskPhase.Collect:
                    head = "물건 찾기" + PlaceSuffix();
                    line = me.Has(DuskLiarGame.FlagSubmitted) ? "내놓았습니다. 다른 사람을 기다립니다." : "집 안에서 하나를 골라 들고 나와 자기 자리에 내놓으세요. 한 사람에 하나입니다.";
                    break;
                case DuskPhase.Return:
                    head = "자리로 돌아오세요";
                    line = "시간이 다 되면 들고 있는 것이 그대로 제출됩니다. 빈손도 그대로입니다.";
                    break;
                case DuskPhase.Reveal:
                    head = "모두의 물건";
                    line = "모두 자기 멍석으로 모였습니다. 고개를 돌려 사람과 물건을 살펴보세요.";
                    break;
                case DuskPhase.Speech:
                    head = game.SpeakerSeat == DuskLiarGame.None ? "발언" : SeatName(game.SpeakerSeat) + "의 차례";
                    line = game.SpeakerSeat == game.LocalSeat ? "왜 이 물건인지 말해 주세요. T를 누른 채 말합니다." : "듣는 차례입니다. 지금은 발언자만 말할 수 있습니다.";
                    break;
                case DuskPhase.FreeTalk:
                    head = "자유 토의";
                    line = "누구나 T를 누른 채 말할 수 있습니다.  빨리 끝내기 동의 " + game.CountFlag(DuskLiarGame.FlagSkip) + " / 5";
                    break;
                case DuskPhase.Vote:
                    head = "라이어 지목";
                    line = me.Has(DuskLiarGame.FlagVoted) ? "투표했습니다.  " + game.CountFlag(DuskLiarGame.FlagVoted) + " / 5"
                                                         : "비밀 투표입니다. 자기 자신은 지목할 수 없습니다.";
                    break;
                case DuskPhase.Guess:
                    head = GuessHead;
                    line = GuessLine;
                    break;
                default:
                    head = game.ResultCitizensWin ? "시민 승리" : "라이어 승리";
                    line = "다시 한 판 " + game.CountFlag(DuskLiarGame.FlagRematch) + " / 5";
                    timed = false;
                    break;
            }
            // ---- vote: real buttons, candidates then "cast". They take the top strip (where BukchonWalker does not turn
            // a click into mouse-look), so the phase panel moves down below them for this phase.
            bool voteBar = phase == DuskPhase.Vote && !me.Has(DuskLiarGame.FlagVoted);
            float barHeight = Mathf.Clamp(58f / scale - 6f, 18f, 30f), headTop = 14f, headHalf = 235f;
            if (voteBar)
            {
                if (skipButton == null) skipButton = new GUIStyle(GUI.skin.button) { font = font, fontSize = 13, alignment = TextAnchor.MiddleCenter };
                float bx = w * 0.5f - 233f;
                for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                {
                    var r = new Rect(bx + i * 72f, 6, 68, barHeight);
                    bool mine = i == game.LocalSeat;
                    if (voteChoice == i) Panel(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), Amber);
                    GUI.enabled = CanVoteFor(i);
                    if (GUI.Button(r, mine ? (i + 1) + "번 (나)" : (voteChoice == i ? "▶ " : "") + (i + 1) + "번", skipButton)) ChooseVote(i);
                }
                GUI.enabled = voteChoice >= 0;
                if (GUI.Button(new Rect(bx + 360f, 6, 106, barHeight), voteChoice >= 0 ? (voteChoice + 1) + "번에 투표" : "투표 확정", skipButton)) ConfirmVote();
                GUI.enabled = true;
                headTop = 6f + barHeight + 6f;
                headHalf = 200f;
                if (Cursor.lockState == CursorLockMode.Locked) line = "Esc로 커서를 풀고 위 버튼을 누르거나, 숫자 1~5 뒤 Enter. 자신은 지목할 수 없습니다.";
            }
            Panel(new Rect(w * 0.5f - headHalf, headTop, headHalf * 2f, 60), Ink);
            GUI.Label(new Rect(w * 0.5f - headHalf + 10, headTop + 2, headHalf * 2f - 20, 30), timed ? head + "   " + Clock(game.SecondsLeft) : head, title);
            GUI.Label(new Rect(w * 0.5f - headHalf + 10, headTop + 30, headHalf * 2f - 20, 26), line, centre);

            // ---- what the host has just confirmed for this player's own hands (or why a key did nothing)
            string said = Toast;
            if (said.Length > 0 && (scroll == null || !scroll.IsLocking))
            {
                float fade = Mathf.Clamp01((toastUntil - Time.realtimeSinceStartup) / 0.35f);
                Panel(new Rect(w * 0.5f - 235f, headTop + 64, 470f, 28), new Color(0.42f, 0.25f, 0.09f, 0.88f * fade));
                var prior = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.Label(new Rect(w * 0.5f - 227f, headTop + 65, 454f, 26), said, centre);
                GUI.color = prior;
            }

            // ---- the way back: only with something in the hands, or once the return has been called
            if ((phase == DuskPhase.Collect || phase == DuskPhase.Return) && !me.Has(DuskLiarGame.FlagSubmitted) && !game.LocalOnSeat &&
                (game.LocalHeldItem >= 0 || phase == DuskPhase.Return) && (scroll == null || !scroll.IsLocking))
            {
                float cx = w * 0.5f, cy = h - 92f;
                Panel(new Rect(cx - 86f, cy - 15f, 172f, 30f), Ink);
                var keep = GUI.matrix;
                GUIUtility.RotateAroundPivot(SeatBearing, new Vector2((cx - 66f) * scale, cy * scale));
                GUI.Label(new Rect(cx - 78f, cy - 13f, 24f, 26f), "▲", nameTag);
                GUI.matrix = keep;
                GUI.Label(new Rect(cx - 48f, cy - 13f, 130f, 26f), "내 자리  " + Mathf.RoundToInt(SeatDistance) + " m", small);
            }

            // ---- free talk: a real button for "finish early" (R does the same). It sits in the top strip, where
            // BukchonWalker does not take a click for mouse-look; Esc frees the pointer first.
            if (phase == DuskPhase.FreeTalk)
            {
                if (skipButton == null) skipButton = new GUIStyle(GUI.skin.button) { font = font, fontSize = 13, alignment = TextAnchor.MiddleCenter };
                bool agreed = me.Has(DuskLiarGame.FlagSkip);
                float bh = Mathf.Clamp(58f / scale - 6f, 18f, 30f);
                var rect = new Rect(w * 0.5f + 243, 6, 158, bh);
                string text = (agreed ? "동의 취소" : "빨리 끝내기") + "  " + game.CountFlag(DuskLiarGame.FlagSkip) + " / 5";
                if (GUI.Button(rect, text, skipButton)) game.RequestSkip(!agreed);
                if (Cursor.lockState == CursorLockMode.Locked) GUI.Label(new Rect(w * 0.5f + 243, 6 + bh, 158, 20), "Esc로 커서를 풀고 클릭 · R", small);
            }

            // ---- 라이어의 마지막 기회: 지령 목록은 지목된 라이어의 화면에만. 다른 자리는 위의 한 줄만 본다.
            if (phase == DuskPhase.Guess && GuessListShown && (scroll == null || !scroll.IsLocking))
            {
                var cats = DuskLiarContent.Categories;
                const float rowHeight = 24f, pw = 430f;
                float gh = 46f + cats.Length * rowHeight + 34f, gx = w * 0.5f - pw * 0.5f, gy = Mathf.Max(headTop + 70f, h * 0.5f - gh * 0.5f + 16f);
                Panel(new Rect(gx, gy, pw, gh), new Color(0.055f, 0.06f, 0.07f, 0.9f));
                GUI.Label(new Rect(gx + 14, gy + 8, pw - 28, 26), "시민이 받은 지령은 무엇이었을까", centre);
                for (int i = 0; i < cats.Length; i++)
                {
                    var r = new Rect(gx + 14, gy + 42 + i * rowHeight, pw - 28, rowHeight - 2f);
                    if (guessChoice == i) Panel(r, new Color(0.55f, 0.33f, 0.12f, 0.85f));
                    GUI.Label(new Rect(r.x + 12, r.y, r.width - 24, r.height), GuessRow(i), guessChoice == i ? LeftBold() : body);
                }
                GUI.Label(new Rect(gx + 14, gy + gh - 32, pw - 28, 26),
                    guessChoice >= 0 ? "Enter  ·  “" + cats[guessChoice] + "”(으)로 답하기" : "숫자 키나 ↑↓로 하나를 고르세요", centre);
            }

            // What only this player knows is written on the scroll and nowhere else: no role or directive on the HUD.

            // ---- right: the five seats
            float lx = w - 252, ly = 62;
            Panel(new Rect(lx, ly, 233, 28 + DuskLiarGame.SeatCount * 25), Ink);
            GUI.Label(new Rect(lx + 11, ly + 3, 215, 22), "자리", small);
            for (int i = 0; i < DuskLiarGame.SeatCount; i++)
            {
                var seat = game.SeatTable[i];
                float y = ly + 26 + i * 25;
                if (phase == DuskPhase.Vote && voteChoice == i) Panel(new Rect(lx + 4, y, 225, 23), new Color(0.55f, 0.33f, 0.12f, 0.7f));
                if (phase == DuskPhase.Speech && game.SpeakerSeat == i) Panel(new Rect(lx, y, 3, 23), Amber);
                string status;
                if (!seat.Occupied) status = "비어 있음";
                else if (phase == DuskPhase.Waiting || phase == DuskPhase.Starting) status = seat.Has(DuskLiarGame.FlagReady) ? "준비됨" : "오는 중";
                else if (phase == DuskPhase.Briefing) status = seat.Has(DuskLiarGame.FlagStowed) ? "갈무리함" : "읽는 중";
                else if (phase == DuskPhase.Collect || phase == DuskPhase.Return) status = seat.Has(DuskLiarGame.FlagSubmitted) ? "내놓음" : i == game.LocalSeat ? ItemText(i) : "찾는 중";
                else if (phase == DuskPhase.FreeTalk) status = ItemText(i) + (seat.Has(DuskLiarGame.FlagSkip) ? "  · 동의" : "");
                else if (phase == DuskPhase.Vote) status = ItemText(i) + (seat.Has(DuskLiarGame.FlagVoted) ? "  · 투표함" : "");
                else if (phase == DuskPhase.Result) status = ItemText(i) + "  · " + seat.votesReceived + "표" + (seat.Has(DuskLiarGame.FlagRematch) ? " · 다시" : "");
                else status = ItemText(i);
                if (seat.Occupied && voice.IsSeatSpeaking(i)) status += "  ♪";
                GUI.Label(new Rect(lx + 11, y, 92, 23), SeatName(i), small);
                GUI.Label(new Rect(lx + 100, y, 130, 23), status, small);
            }

            // ---- centre: everyone's object, then the verdict
            if (phase == DuskPhase.Reveal || phase == DuskPhase.Result)
            {
                bool result = phase == DuskPhase.Result;
                string verdict = result ? VerdictLine : "";
                float ph = (result ? 262 : 190) + (verdict.Length > 0 ? 24 : 0), px = w * 0.5f - 215, py = h * 0.5f - ph * 0.5f + 20;
                Panel(new Rect(px, py, 430, ph), new Color(0.055f, 0.06f, 0.07f, 0.9f));
                float y = py + 12;
                if (result)
                {
                    string liarName = game.ResultLiarSeat < DuskLiarGame.SeatCount ? SeatName(game.ResultLiarSeat) : "?";
                    string accused = game.ResultAccusedSeat < DuskLiarGame.SeatCount
                        ? "지목된 사람: " + SeatName(game.ResultAccusedSeat)
                        : "지목 실패 (동률이거나 표가 없음)";
                    GUI.Label(new Rect(px + 14, y, 402, 24), "라이어는 " + liarName + "였습니다.   " + accused, centre);
                    GUI.Label(new Rect(px + 14, y + 24, 402, 24), "시민의 지령: " + Pick(DuskLiarContent.Categories, game.ResultCategory), centre);
                    y += 54;
                    if (verdict.Length > 0)
                    {
                        GUI.Label(new Rect(px + 14, y - 4, 402, 24), verdict, centre);
                        y += 24;
                    }
                }
                for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                {
                    string item = game.SeatTable[i].Occupied ? ItemText(i) : "비어 있음";
                    if (item.Length == 0) item = "빈손";
                    string extra = result ? "     " + game.SeatTable[i].votesReceived + "표" + (i == game.ResultLiarSeat ? "  · 라이어" : "") : "";
                    GUI.Label(new Rect(px + 60, y + i * 27, 130, 26), SeatName(i), body);
                    GUI.Label(new Rect(px + 190, y + i * 27, 226, 26), item + extra, body);
                }
                if (result)
                    GUI.Label(new Rect(px + 14, py + ph - 34, 402, 26),
                        me.Has(DuskLiarGame.FlagRematch) ? "다시 한 판을 기다립니다…" : "Enter  ·  다시 한 판", centre);
            }

            // ---- bottom: what the keys do right now
            string keys = "";
            switch (phase)
            {
                case DuskPhase.Collect:
                case DuskPhase.Return:
                    if (me.Has(DuskLiarGame.FlagSubmitted)) keys = "제출을 마쳤습니다.";
                    else
                    {
                        int held = game.LocalHeldItem;
                        if (held >= 0) keys = "들고 있는 것: " + DuskLiarContent.ItemName(game.Items[held].kind) + (game.CanDropHere ? "     G 내려놓기" : "     (내려놓기는 집 안에서만)");
                        else if (phase == DuskPhase.Collect && target >= 0) keys = "F 줍기: " + DuskLiarContent.ItemName(game.Items[target].kind);
                        else keys = phase != DuskPhase.Collect ? "더 주울 수 없습니다" : game.LocalHouse < 0 ? "물건은 집 안 선반·탁자에 있습니다 · 열린 문으로 들어가세요" : "물건 가까이에서 F 줍기";
                        keys += game.LocalOnSeat ? (held >= 0 ? "     F 내 자리에 내놓기" : "     F 빈손으로 내놓기") : "     자기 자리에서 F 내놓기";
                    }
                    break;
                case DuskPhase.Speech:
                    keys = game.SpeakerSeat == game.LocalSeat ? "T 누르고 말하기     (" + Mathf.RoundToInt(game.speechSeconds) + "초가 모두 주어집니다)" : "";
                    break;
                case DuskPhase.FreeTalk:
                    keys = "T 누르고 말하기     R 빨리 끝내기 " + (me.Has(DuskLiarGame.FlagSkip) ? "동의 취소" : "동의");
                    break;
                case DuskPhase.Vote:
                    keys = me.Has(DuskLiarGame.FlagVoted) ? "" :
                        voteChoice >= 0 ? (voteChoice + 1) + "번 자리 선택됨     Enter 또는 위 투표 버튼으로 확정     숫자 키로 바꾸기" : "숫자 1~5 또는 위 버튼으로 지목할 자리 고르기";
                    break;
                case DuskPhase.Guess:
                    keys = !game.LocalCanGuess ? "" :
                        guessChoice >= 0 ? GuessKeyLabels[Mathf.Min(guessChoice, GuessKeyLabels.Length - 1)] + "번 지령 선택됨     Enter로 답하기     숫자 키·↑↓로 바꾸기"
                                         : "숫자 키(1~9, 0, -, =)나 ↑↓로 지령 고르기     Enter로 답하기";
                    break;
                case DuskPhase.Waiting:
                case DuskPhase.Result:
                    keys = "T 누르고 말하기";
                    break;
            }
            if (scroll != null && scroll.IsLocking) keys = "";
            else if (scroll != null && scroll.CanTakeOut && phase != DuskPhase.Result && phase != DuskPhase.Guess) keys += (keys.Length > 0 ? "     " : "") + "Tab 두루마리";
            if (game.LocalCanTalk)
            {
                if (voice.IsCapturing) keys += voice.IsSendingTone ? "     ● 시험음 보내는 중" : "     ● 말하는 중";
                else if (voice.useTestTone) keys += "     (시험음 모드 · 마이크를 열지 않습니다)"; else if (!voice.HasMicrophone) keys += "     (마이크 없음 · 듣기만 됩니다)";
            }
            if (keys.Length > 0)
            {
                Panel(new Rect(390, h - 55, w - 409, 36), Ink);
                GUI.Label(new Rect(402, h - 53, w - 430, 32), keys, small);
                if (voice.IsCapturing) Panel(new Rect(390, h - 21, (w - 409) * Mathf.Clamp01(voice.InputLevel * 2.5f), 2), Amber);
            }
            // ---- 배그식: 가운데 조준점(3인칭에서도 무엇을 보는지 알게)과, 오른쪽 아래의 시점·자세
            var own = DuskVillager.Own;
            var walker = own != null ? own.Walker : null;
            if (walker != null && (scroll == null || !scroll.IsLocking) && !DuskEmotes.TakesKeys)
            {
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Panel(new Rect(w * 0.5f - 2.5f, h * 0.5f - 2.5f, 5f, 5f), new Color(0f, 0f, 0f, 0.55f));
                    Panel(new Rect(w * 0.5f - 1.5f, h * 0.5f - 1.5f, 3f, 3f), new Color(0.96f, 0.93f, 0.86f, 0.9f));
                    // 손 닿는 물건을 보고 있으면 조준점 둘레에 네 귀가 선다(집을 수 있다는 표시)
                    var glow = GetComponent<DuskPickGlow>();
                    if (glow != null && glow.HighlightedInReach)
                    {
                        var warm = new Color(1f, 0.86f, 0.55f, 0.95f);
                        float cx = w * 0.5f, cy = h * 0.5f, r = 9f + Mathf.Sin(Time.realtimeSinceStartup * 5f) * 1f;
                        for (int k = 0; k < 4; k++)
                        {
                            float sx = (k & 1) == 0 ? -1f : 1f, sy = (k & 2) == 0 ? -1f : 1f;
                            Panel(new Rect(cx + sx * r - (sx > 0 ? 5f : 0f), cy + sy * r - 1f, 5f, 2f), warm);
                            Panel(new Rect(cx + sx * r - 1f, cy + sy * r - (sy > 0 ? 5f : 0f), 2f, 5f), warm);
                        }
                    }
                }
                string stance = (walker.ThirdPerson ? "3인칭" : "1인칭") + " · " + (walker.Crouched ? "앉음" : "서 있음");
                Panel(new Rect(w - 469, h - 86, 450, 26), Ink);
                GUI.Label(new Rect(w - 461, h - 86, 440, 26), stance + "     V 시점  C 앉기  Space 점프  Alt 둘러보기", small);
            }
            GUI.matrix = oldMatrix;
        }

        GUIStyle leftBold, skipButton;
        GUIStyle LeftBold() => leftBold ??= Style(15, new Color(0.96f, 0.93f, 0.86f), TextAnchor.MiddleLeft, FontStyle.Bold);

        // which building the local player stands in: the shop's name as on its signboard, or an ordinary house
        string PlaceSuffix()
        {
            int house = game.LocalHouse;
            if (house < 0) return "";
            int shop = DuskLiarContent.ShopOfHouse(game.Houses[house].number);
            return "  ·  " + (shop >= 0 ? DuskLiarContent.ShopNames[shop] : "살림집") + " 안";
        }

        static string Pick(string[] table, int index) => index >= 0 && index < table.Length ? table[index] : "…";
    }
}

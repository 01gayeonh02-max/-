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
            if (game.Phase != lastPhase) { lastPhase = game.Phase; voteChoice = -1; guessChoice = -1; if (game.LocalSeat >= 0) Announce(lastPhase); }
            Tick();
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
                case DuskPhase.Waiting:
                    // 방장만: Enter 로 지금 모인 사람들과 시작한다
                    if (game.LocalIsHost && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && !game.RequestStart())
                        Say(game.OccupiedSeats < DuskLiarGame.MinPlayers ? "혼자서는 시작할 수 없습니다. 한 명 더 들어와야 합니다." : "아직 자리에 서지 않은 사람이 있습니다.");
                    break;
                case DuskPhase.Collect:
                case DuskPhase.Return:
                    // at a tram stop with nothing to pick up in reach, and on the tram, E belongs to the tram
                    if (kb.eKey.wasPressedThisFrame && !DuskTramRide.TakesE(game, target)) PressPick();
                    if (kb.gKey.wasPressedThisFrame && !game.RequestDrop() && game.LocalHeldItem >= 0 && !game.CanDropHere)
                        Say("내려놓기는 집 안에서만 됩니다. 들고 자리로 가서 F로 내놓으세요.");
                    // 배그식: F 는 눈앞의 것과 상호작용. 멍석 위에서는 내놓기, 그 밖에서 주울 것이 있으면 줍기(E 도 그대로 된다)
                    if (kb.fKey.wasPressedThisFrame && (DuskToys.TakesF || DuskBlasters.TakesF)) { }     // 놀잇감 앞에서는 F 가 놀잇감의 것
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
                    // 참가 코드가 있는 방이면 사람 수 자리에 코드를 함께 적는다(짧게: 띠 너비를 넘으면 잘린다)
                    string code = BukchonSession.Current != null ? BukchonSession.Current.JoinCode : "";
                    head = code.Length > 0 ? "참가 코드  " + code + "  ·  " + game.OccupiedSeats + " / " + game.RoomSize + "명"
                                           : "자유 시간  ·  " + game.OccupiedSeats + " / " + game.RoomSize + "명";
                    line = game.Notice == 1 ? "참가자가 나가 이번 판이 멈췄습니다. 방장이 다시 시작할 수 있습니다."
                         : game.LocalIsHost ? (game.CanStart ? "Enter  ·  지금 모인 " + game.OccupiedSeats + "명으로 게임 시작" : "한 명 더 들어오면 시작할 수 있습니다.")
                         : "방장이 시작하면 카운트다운이 뜹니다. 그동안 마을을 둘러보세요.";
                    timed = false;
                    break;
                case DuskPhase.Starting:
                    head = "곧 시작합니다";
                    line = "카운트다운이 끝나면 자기 멍석에서 두루마리를 받습니다.";
                    break;
                case DuskPhase.Briefing:
                    head = "두루마리  ·  준비 " + game.StowedCount + " / " + game.OccupiedSeats;
                    line = me.Has(DuskLiarGame.FlagStowed) ? "갈무리했습니다. 모두 넣으면 물건 찾기가 시작됩니다."
                                                           : "내려온 두루마리를 펴서 읽고, 말아 허리춤에 넣으세요.";
                    timed = false;
                    break;
                case DuskPhase.Collect:
                    head = "물건 찾기" + PlaceSuffix();
                    line = me.Has(DuskLiarGame.FlagSubmitted) ? "내놓았습니다. 다른 사람을 기다립니다." : "지령에 어울리는 물건 하나를 골라 내 멍석에 내놓으세요.";
                    break;
                case DuskPhase.Return:
                    head = "자리로 돌아오세요";
                    line = "시간이 다 되면 들고 있는 것이 그대로 제출됩니다.";
                    break;
                case DuskPhase.Reveal:
                    head = "모두의 물건";
                    line = "고개를 돌려 사람과 물건을 살펴보세요.";
                    break;
                case DuskPhase.Speech:
                    head = game.SpeakerSeat == DuskLiarGame.None ? "발언" : SeatName(game.SpeakerSeat) + "의 차례";
                    line = game.SpeakerSeat == game.LocalSeat ? "왜 이 물건인지 말해 주세요. T를 누른 채 말합니다." : "듣는 차례입니다. 지금은 발언자만 말할 수 있습니다.";
                    break;
                case DuskPhase.FreeTalk:
                    head = "자유 토의";
                    line = "누구나 T를 누른 채 말할 수 있습니다.  빨리 끝내기 동의 " + game.CountFlag(DuskLiarGame.FlagSkip) + " / " + game.OccupiedSeats;
                    break;
                case DuskPhase.Vote:
                    head = "라이어 지목";
                    line = me.Has(DuskLiarGame.FlagVoted) ? "투표했습니다.  " + game.CountFlag(DuskLiarGame.FlagVoted) + " / " + game.OccupiedSeats
                                                         : "비밀 투표입니다. 자기 자신은 지목할 수 없습니다.";
                    break;
                case DuskPhase.Guess:
                    head = GuessHead;
                    line = GuessLine;
                    break;
                default:
                    head = game.ResultCitizensWin ? "시민 승리" : "라이어 승리";
                    line = "다시 한 판 " + game.CountFlag(DuskLiarGame.FlagRematch) + " / " + game.OccupiedSeats;
                    timed = false;
                    break;
            }
            // ---- vote: real buttons, candidates then "cast". They take the top strip (where BukchonWalker does not turn
            // a click into mouse-look), so the phase panel moves down below them for this phase.
            bool voteBar = phase == DuskPhase.Vote && !me.Has(DuskLiarGame.FlagVoted);
            float barHeight = Mathf.Clamp(58f / scale - 6f, 18f, 30f), headTop = 14f, headHalf = 195f;
            if (voteBar)
            {
                if (skipButton == null) skipButton = new GUIStyle(GUI.skin.button) { font = font, fontSize = 13, alignment = TextAnchor.MiddleCenter };
                float bx = w * 0.5f - 233f;
                for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                {
                    var r = new Rect(bx + i * 72f, 6, 68, barHeight);
                    bool mine = i == game.LocalSeat;
                    if (voteChoice == i) Panel(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), Amber);
                    if (!game.SeatTable[i].Occupied) continue;
                    GUI.enabled = CanVoteFor(i);
                    if (GUI.Button(r, mine ? (i + 1) + "번 (나)" : (voteChoice == i ? "▶ " : "") + (i + 1) + "번", skipButton)) ChooseVote(i);
                }
                GUI.enabled = voteChoice >= 0;
                if (GUI.Button(new Rect(bx + 360f, 6, 106, barHeight), voteChoice >= 0 ? (voteChoice + 1) + "번에 투표" : "투표 확정", skipButton)) ConfirmVote();
                GUI.enabled = true;
                headTop = 6f + barHeight + 6f;
                headHalf = 195f;
                if (Cursor.lockState == CursorLockMode.Locked) line = "숫자 키로 고르고 Enter  ·  자신은 지목할 수 없습니다.";
            }
            Panel(new Rect(w * 0.5f - headHalf, headTop, headHalf * 2f, 60), Ink);
            GUI.Label(new Rect(w * 0.5f - headHalf + 10, headTop + 2, headHalf * 2f - 20, 30), timed ? head + "   " + Clock(game.SecondsLeft) : head, title);
            GUI.Label(new Rect(w * 0.5f - headHalf + 10, headTop + 30, headHalf * 2f - 20, 26), line, centre);

            bool reading = scroll != null && scroll.IsLocking;
            if (!reading) Objectives(phase, me, headTop + 70f);
            Countdown(phase, w, h, headTop);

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
                string text = (agreed ? "동의 취소" : "빨리 끝내기") + "  " + game.CountFlag(DuskLiarGame.FlagSkip) + " / " + game.OccupiedSeats;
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
            // 물건을 찾는 동안과 두루마리를 읽는 동안, 가운데 창이 같은 것을 보여 주는 동안에는 띄우지 않는다
            bool listed = phase == DuskPhase.Waiting || phase == DuskPhase.Starting || phase == DuskPhase.Speech || phase == DuskPhase.FreeTalk || phase == DuskPhase.Vote || phase == DuskPhase.Guess;
            float lx = w - 226, ly = 14;
            int rows = game.OccupiedSeats, row = 0;
            if (listed && !reading && Cursor.lockState == CursorLockMode.Locked) Panel(new Rect(lx, ly, 210, 8 + rows * 23), Ink);
            for (int i = 0; i < DuskLiarGame.SeatCount && listed && !reading && Cursor.lockState == CursorLockMode.Locked; i++)
            {
                var seat = game.SeatTable[i];
                if (!seat.Occupied) continue;
                float y = ly + 4 + row++ * 23;
                if (phase == DuskPhase.Vote && voteChoice == i) Panel(new Rect(lx + 4, y, 202, 22), new Color(0.55f, 0.33f, 0.12f, 0.7f));
                if (phase == DuskPhase.Speech && game.SpeakerSeat == i) Panel(new Rect(lx, y, 3, 23), Amber);
                string status;
                if (!seat.Occupied) status = "비어 있음";
                else if (phase == DuskPhase.Waiting || phase == DuskPhase.Starting) status = i == game.HostSeat ? "방장" : seat.Has(DuskLiarGame.FlagReady) ? "" : "오는 중";
                else if (phase == DuskPhase.Briefing) status = seat.Has(DuskLiarGame.FlagStowed) ? "갈무리함" : "읽는 중";
                else if (phase == DuskPhase.Collect || phase == DuskPhase.Return) status = seat.Has(DuskLiarGame.FlagSubmitted) ? "내놓음" : i == game.LocalSeat ? ItemText(i) : "찾는 중";
                else if (phase == DuskPhase.FreeTalk) status = ItemText(i) + (seat.Has(DuskLiarGame.FlagSkip) ? "  · 동의" : "");
                else if (phase == DuskPhase.Vote) status = ItemText(i) + (seat.Has(DuskLiarGame.FlagVoted) ? "  · 투표함" : "");
                else if (phase == DuskPhase.Result) status = ItemText(i) + "  · " + seat.votesReceived + "표" + (seat.Has(DuskLiarGame.FlagRematch) ? " · 다시" : "");
                else status = ItemText(i);
                if (seat.Occupied && voice.IsSeatSpeaking(i)) status += "  ♪";
                GUI.Label(new Rect(lx + 11, y, 92, 22), SeatName(i), small);
                GUI.Label(new Rect(lx + 96, y, 112, 22), status, small);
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
            }
            if (scroll != null && scroll.IsLocking) keys = "";
            else if (scroll != null && scroll.CanTakeOut && phase != DuskPhase.Result && phase != DuskPhase.Guess) keys += (keys.Length > 0 ? "     " : "") + "Tab 두루마리";
            if (game.LocalCanTalk)
            {
                if (voice.IsCapturing) keys += voice.IsSendingTone ? "     ● 시험음 보내는 중" : "     ● 말하는 중";

            }
            if (keys.Length > 0)
            {
                keys = keys.Trim();
                float kw = Mathf.Min(w - 40f, centre.CalcSize(new GUIContent(keys)).x + 36f);
                Panel(new Rect(w * 0.5f - kw * 0.5f, h - 44, kw, 28), Ink);
                GUI.Label(new Rect(w * 0.5f - kw * 0.5f, h - 44, kw, 28), keys, centre);
                if (voice.IsCapturing) Panel(new Rect(w * 0.5f - kw * 0.5f, h - 16, kw * Mathf.Clamp01(voice.InputLevel * 2.5f), 2), Amber);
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
            }
            GUI.matrix = oldMatrix;
        }

        GUIStyle leftBold, skipButton, bigNumber, bannerStyle, stepStyle, stepDone;

        // ------------------------------------------------------------------ 지금 할 일 (왼쪽 위 카드)
        readonly System.Collections.Generic.List<(string text, bool done)> steps = new System.Collections.Generic.List<(string, bool)>();

        /// <summary>지금 단계에 이 사람이 해야 하는 일을 순서대로. 끝낸 줄에는 표시가 붙는다(검수용으로도 읽는다).</summary>
        public System.Collections.Generic.IReadOnlyList<(string text, bool done)> Steps => steps;

        void BuildSteps(DuskPhase phase, DuskLiarGame.SeatInfo me)
        {
            steps.Clear();
            int n = game.OccupiedSeats;
            switch (phase)
            {
                case DuskPhase.Waiting:
                    steps.Add(("마을 둘러보기 (N 놀이 수첩)", false));
                    steps.Add((game.LocalIsHost ? "모두 모이면 Enter 로 게임 시작" : "방장이 시작하기를 기다리기", false));
                    break;
                case DuskPhase.Starting:
                    steps.Add(("곧 시작 · 멍석으로 모입니다", false));
                    break;
                case DuskPhase.Briefing:
                    steps.Add(("두루마리를 펴서 내 지령 읽기", me.Has(DuskLiarGame.FlagStowed)));
                    steps.Add(("말아서 허리춤에 넣기", me.Has(DuskLiarGame.FlagStowed)));
                    steps.Add(("모두 넣을 때까지 기다리기  " + game.StowedCount + " / " + n, game.StowedCount >= n));
                    break;
                case DuskPhase.Collect:
                case DuskPhase.Return:
                {
                    bool submitted = me.Has(DuskLiarGame.FlagSubmitted), holding = game.LocalHeldItem >= 0;
                    steps.Add(("집·가게에서 어울리는 물건 줍기 (F)", holding || submitted));
                    steps.Add(("마당의 내 멍석으로 돌아가기" + (submitted || game.LocalOnSeat ? "" : "  · " + Mathf.RoundToInt(SeatDistance) + " m"), submitted || (holding && game.LocalOnSeat)));
                    steps.Add(("멍석 위에서 F 로 내놓기", submitted));
                    if (submitted) steps.Add(("다른 사람 기다리기  " + game.CountFlag(DuskLiarGame.FlagSubmitted) + " / " + n, false));
                    break;
                }
                case DuskPhase.Reveal:
                    steps.Add(("모두가 내놓은 물건 살펴보기", false));
                    break;
                case DuskPhase.Speech:
                    steps.Add((game.SpeakerSeat == game.LocalSeat ? "이 물건을 고른 까닭 말하기 (T)" : "발언 듣기 · 지령과 안 맞는 사람 찾기", false));
                    break;
                case DuskPhase.FreeTalk:
                    steps.Add(("라이어 찾기 · 따져 묻기 (T 말 · Y 글)", false));
                    steps.Add(("다 따졌으면 R 로 빨리 끝내기", me.Has(DuskLiarGame.FlagSkip)));
                    break;
                case DuskPhase.Vote:
                    steps.Add(("라이어 같은 사람 고르기 (숫자 키)", voteChoice >= 0 || me.Has(DuskLiarGame.FlagVoted)));
                    steps.Add(("Enter 로 투표하기", me.Has(DuskLiarGame.FlagVoted)));
                    break;
                case DuskPhase.Guess:
                    if (game.LocalCanGuess) { steps.Add(("시민의 지령 고르기 (숫자 · ↑↓)", guessChoice >= 0)); steps.Add(("Enter 로 답하기", false)); }
                    else steps.Add(("라이어의 답 기다리기", false));
                    break;
                default:
                    steps.Add(("Enter 로 다시 한 판  " + game.CountFlag(DuskLiarGame.FlagRematch) + " / " + n, me.Has(DuskLiarGame.FlagRematch)));
                    break;
            }
        }

        void Objectives(DuskPhase phase, DuskLiarGame.SeatInfo me, float top)
        {
            BuildSteps(phase, me);
            if (steps.Count == 0) return;
            stepStyle ??= new GUIStyle(Style(14, new Color(0.95f, 0.93f, 0.87f), TextAnchor.MiddleLeft)) { wordWrap = false };
            stepDone ??= new GUIStyle(Style(14, new Color(0.62f, 0.70f, 0.58f), TextAnchor.MiddleLeft)) { wordWrap = false };
            const float x = 16f, pw = 310f, rowHeight = 24f;
            float y = 14f, ph = 30f + steps.Count * rowHeight;
            Panel(new Rect(x, y, pw, ph), Ink);
            Panel(new Rect(x, y, 3, ph), Amber);
            GUI.Label(new Rect(x + 12, y + 3, pw - 20, 22), "지금 할 일", small);
            bool first = true;
            for (int i = 0; i < steps.Count; i++)
            {
                var (text, done) = steps[i];
                bool now = !done && first;      // 아직 안 한 것 가운데 첫 줄이 지금 할 일
                if (!done) first = false;
                var r = new Rect(x + 10, y + 26 + i * rowHeight, pw - 16, rowHeight);
                if (now) Panel(new Rect(x + 6, r.y + 1, pw - 12, rowHeight - 2), new Color(0.55f, 0.33f, 0.12f, 0.55f));
                GUI.Label(new Rect(r.x + 2, r.y, 20, r.height), done ? "✓" : now ? "▶" : "·", done ? stepDone : stepStyle);
                GUI.Label(new Rect(r.x + 22, r.y, r.width - 24, r.height), text, done ? stepDone : stepStyle);
            }
        }

        // ------------------------------------------------------------------ 단계 알림과 카운트다운
        string banner = "";
        float bannerUntil;
        int tickSecond = -1;
        AudioSource beeper;
        AudioClip tickClip, goClip;

        /// <summary>단계가 바뀌면 가운데에 크게 한 번 알린다(검수용: 지금 떠 있는 글, 없으면 "").</summary>
        public string Banner => Time.realtimeSinceStartup < bannerUntil ? banner : "";

        void Announce(DuskPhase phase)
        {
            string text;
            switch (phase)
            {
                case DuskPhase.Briefing: text = "두루마리를 읽으세요"; break;
                case DuskPhase.Collect: text = "물건 찾기 시작!"; break;
                case DuskPhase.Return: text = "시간 끝 · 자리로 돌아오세요"; break;
                case DuskPhase.Reveal: text = "모두의 물건 공개"; break;
                case DuskPhase.FreeTalk: text = "자유 토의"; break;
                case DuskPhase.Vote: text = "라이어를 지목하세요"; break;
                case DuskPhase.Guess: text = "라이어의 마지막 기회"; break;
                case DuskPhase.Result: text = game.ResultCitizensWin ? "시민 승리" : "라이어 승리"; break;
                default: return;
            }
            banner = text;
            bannerUntil = Time.realtimeSinceStartup + 2.4f;
            if (phase == DuskPhase.Collect) Beep(true);
        }

        /// <summary>크게 세는 구간: 시작 전 전부, 그리고 시간 제한이 있는 단계의 마지막 10초. 아니면 -1.</summary>
        public int BigCount
        {
            get
            {
                if (game == null || game.LocalSeat < 0) return -1;
                int left = Mathf.CeilToInt(game.SecondsLeft);
                if (left <= 0) return -1;
                switch (game.Phase)
                {
                    case DuskPhase.Starting: return left;
                    case DuskPhase.Collect:
                    case DuskPhase.Return:
                    case DuskPhase.Vote:
                    case DuskPhase.Guess: return left <= 10 ? left : -1;
                    default: return -1;
                }
            }
        }

        void Tick()
        {
            int count = BigCount;
            if (count == tickSecond) return;
            tickSecond = count;
            if (count > 0 && (game.Phase == DuskPhase.Starting || count <= 5)) Beep(false);
        }

        void Beep(bool go)
        {
            if (Application.isBatchMode) return;
            if (beeper == null)
            {
                beeper = gameObject.AddComponent<AudioSource>();
                beeper.playOnAwake = false;
                beeper.spatialBlend = 0f;
                tickClip = Tone("DuskTick", 660f, 0.09f);
                goClip = Tone("DuskGo", 990f, 0.32f);
            }
            beeper.PlayOneShot(go ? goClip : tickClip, 0.35f);
        }

        static AudioClip Tone(string name, float pitch, float seconds)
        {
            const int rate = 22050;
            var data = new float[Mathf.CeilToInt(rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate, fade = Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((seconds - t) / (seconds * 0.6f));
                data[i] = Mathf.Sin(t * pitch * Mathf.PI * 2f) * fade;
            }
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Countdown(DuskPhase phase, float w, float h, float headTop)
        {
            bigNumber ??= Style(96, new Color(0.98f, 0.95f, 0.86f), TextAnchor.MiddleCenter, FontStyle.Bold);
            bannerStyle ??= Style(38, new Color(0.98f, 0.95f, 0.86f), TextAnchor.MiddleCenter, FontStyle.Bold);
            int count = BigCount;
            if (count > 0)
            {
                bool starting = phase == DuskPhase.Starting;
                float beat = 1f - Mathf.Repeat(game.SecondsLeft, 1f), size = starting ? 150f : 84f;      // 숫자가 바뀔 때 커졌다 줄어든다
                float cy = starting ? h * 0.40f : headTop + 118f, k = 1f + 0.25f * Mathf.Clamp01(1f - beat * 4f);
                var keep = GUI.matrix;
                var prior = GUI.color;
                GUIUtility.ScaleAroundPivot(Vector2.one * k * (size / 150f), new Vector2(w * 0.5f, cy) * (Screen.width / w));
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.Label(new Rect(w * 0.5f - 147f, cy - 72f, 300f, 150f), count.ToString(), bigNumber);
                GUI.color = starting || count > 5 ? Color.white : new Color(1f, 0.62f, 0.42f);
                GUI.Label(new Rect(w * 0.5f - 150f, cy - 75f, 300f, 150f), count.ToString(), bigNumber);
                GUI.color = prior;
                GUI.matrix = keep;
                if (starting) GUI.Label(new Rect(w * 0.5f - 300f, cy + 78f, 600f, 50f), "게임이 시작됩니다", bannerStyle);
            }
            string said = Banner;
            if (said.Length > 0 && phase != DuskPhase.Starting && (scroll == null || !scroll.IsLocking || phase == DuskPhase.Briefing))
            {
                float left = bannerUntil - Time.realtimeSinceStartup, fade = Mathf.Clamp01(left / 0.5f) * Mathf.Clamp01((2.4f - left) / 0.2f);
                float by = h * 0.27f;
                var prior = GUI.color;
                Panel(new Rect(0, by - 6f, w, 62f), new Color(0.03f, 0.03f, 0.04f, 0.62f * fade));
                Panel(new Rect(w * 0.5f - 130f, by + 54f, 260f, 2f), new Color(Amber.r, Amber.g, Amber.b, fade));
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.Label(new Rect(0, by, w, 50f), said, bannerStyle);
                GUI.color = prior;
            }
        }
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

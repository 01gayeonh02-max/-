using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// 수집 단계에서 "주울 수 있는 물건"을 눈에 보이게 하는 장치.
    /// 시선 앞에 있는 자유로운 물건 하나를 골라 은은하게 빛나게 하고, 그 위에 이름을 띄운다.
    /// 손이 닿는 거리(DuskLiarGame.FindPickTarget)면 밝게 + "E 줍기", 멀리서 보이기만 하면 흐리게 + 이름만.
    /// 규칙은 전혀 건드리지 않는다: 무엇을 집을 수 있는지는 여전히 호스트(DuskLiarGame)가 정한다.
    /// 재질은 공유 재질을 바꾸지 않고 MaterialPropertyBlock으로 해당 렌더러에만 덧씌운다.
    /// DuskLiarGame.Awake에서 다른 보조 컴포넌트와 같이 AddComponent 된다.
    /// </summary>
    public sealed class DuskPickGlow : MonoBehaviour
    {
        [Tooltip("이 거리(m, 평면) 안의 물건은 멀리서도 이름이 보인다.")]
        public float lookRange = 7f;
        [Tooltip("시선 중심에서 이 각도(도) 안에 있어야 고른다.")]
        public float lookAngle = 22f;
        [Tooltip("손이 닿을 때 빛의 세기")]
        public float nearGlow = 0.9f;      // 1.6이면 물건이 노랗게 날아가 무엇인지 안 보인다(빌드 화면에서 확인)
        [Tooltip("멀리서 보일 때 빛의 세기")]
        public float farGlow = 0.55f;
        public Color glowColor = new Color(1.0f, 0.86f, 0.55f);     // 등잔불 색

        DuskLiarGame game;
        DuskLiarStage stage;
        DuskScroll scroll;
        Font font;
        GUIStyle label, hint;
        MaterialPropertyBlock block;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        int lit = -1;            // 지금 빛나는 물건
        bool litNear;            // 손이 닿는가
        Renderer litRenderer;

        /// <summary>지금 이름표가 붙은 물건, 없으면 -1. 검수용.</summary>
        public int Highlighted => lit;
        /// <summary>그 물건이 손 닿는 거리인가. 검수용.</summary>
        public bool HighlightedInReach => lit >= 0 && litNear;

        void Awake()
        {
            game = GetComponent<DuskLiarGame>();
            stage = GetComponent<DuskLiarStage>();
            block = new MaterialPropertyBlock();
            if (!Application.isBatchMode)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 20);
        }

        void OnDestroy()
        {
            Clear();
            if (font != null) Destroy(font);
        }

        void Update()
        {
            if (game == null) { Clear(); return; }
            if (stage == null) stage = GetComponent<DuskLiarStage>();
            if (scroll == null) scroll = GetComponent<DuskScroll>();
            // 두루마리를 펴 들고 있는 동안에는 E가 듣지 않으므로(DuskLiarHud와 같은 조건) 표시도 끈다.
            if (game.Phase != DuskPhase.Collect || game.LocalSeat < 0 || game.LocalSubmitted || game.LocalHeldItem >= 0 ||
                (scroll != null && scroll.IsLocking))
            {
                Clear();
                return;
            }

            int near = game.FindPickTarget();
            int pick = near >= 0 ? near : FindLookedAt();
            bool isNear = near >= 0;
            if (pick != lit || isNear != litNear) Apply(pick, isNear);
            Pulse();
        }

        /// <summary>시선 앞 lookRange 안, 같은 집 안이든 아니든, 벽에 가리지 않은 자유로운 물건. 없으면 -1.</summary>
        int FindLookedAt()
        {
            var player = game.LocalPlayer;
            var cam = game.LocalCamera;
            if (player == null || cam == null) return -1;
            var items = game.Items;
            Vector3 eye = cam.transform.position, fwd = cam.transform.forward;
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].holder != DuskLiarGame.None || items[i].shownAt != DuskLiarGame.None) continue;
                Vector3 to = items[i].position + Vector3.up * 0.1f - eye;
                float d = to.magnitude;
                if (d > lookRange || d < 0.05f) continue;
                float angle = Vector3.Angle(fwd, to);
                if (angle > lookAngle) continue;
                if (!DuskLiarGame.ClearReach(player.transform.position, items[i].position)) continue;
                float score = angle * 0.6f + d;
                if (i == lit) score *= 0.85f;        // 지금 빛나는 것을 조금 더 쳐 준다: 나란히 놓인 둘 사이에서 깜빡이지 않게
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        void Apply(int item, bool near)
        {
            Clear();
            if (item < 0 || stage == null) return;
            var r = stage.ItemRenderer(item);
            if (r == null) return;
            // URP Lit은 _EMISSION 키워드가 꺼져 있으면 발광색을 무시한다. 공유 재질의 색은 건드리지 않고 키워드만 켠다
            // (켜져도 기본 발광색은 검정이라 다른 물건은 그대로다).
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && !mats[i].IsKeywordEnabled("_EMISSION")) mats[i].EnableKeyword("_EMISSION");
            lit = item;
            litNear = near;
            litRenderer = r;
        }

        void Pulse()
        {
            if (lit < 0 || litRenderer == null) return;
            float wave = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * (litNear ? 5f : 2.5f));
            float strength = (litNear ? nearGlow : farGlow) * (0.7f + 0.3f * wave);
            litRenderer.GetPropertyBlock(block);
            block.SetColor(EmissionId, glowColor * strength);
            litRenderer.SetPropertyBlock(block);
        }

        void Clear()
        {
            if (litRenderer != null)
            {
                litRenderer.SetPropertyBlock(null);
                litRenderer = null;
            }
            lit = -1;
            litNear = false;
        }

        void OnGUI()
        {
            if (Application.isBatchMode || lit < 0 || game == null) return;
            var cam = game.LocalCamera;
            if (cam == null) return;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                label.normal.textColor = new Color(0.98f, 0.94f, 0.82f);
                hint = new GUIStyle(label) { fontSize = 13, fontStyle = FontStyle.Normal };
                hint.normal.textColor = new Color(0.85f, 0.82f, 0.74f);
                if (font != null) { label.font = font; hint.font = font; }
            }
            var items = game.Items;
            if (lit >= items.Length) return;
            Vector3 world = items[lit].position + Vector3.up * 0.32f;
            Vector3 s = cam.WorldToScreenPoint(world);
            if (s.z <= 0f) return;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float x = s.x / scale, y = (Screen.height - s.y) / scale;

            string name = DuskLiarContent.ItemName(items[lit].kind);
            string sub = litNear ? "F 줍기" : "가까이 가서 줍기";
            float w = 150f, h = litNear ? 44f : 40f;
            var box = new Rect(x - w / 2f, y - h - 4f, w, h);
            var back = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, litNear ? 0.62f : 0.42f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = back;
            GUI.Label(new Rect(box.x, box.y + 2f, w, 22f), name, label);
            GUI.Label(new Rect(box.x, box.y + 22f, w, 18f), sub, hint);
            GUI.matrix = old;
        }
    }
}

using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
    /// <summary>
    /// 딱총과 요술 지팡이(2026-12-22 가연 요청: "너무 심심하다. 주우면 남에게 날릴 수 있는 것").
    /// 골목과 마을에 놓여 있고 F 로 줍는다. 들고 있는 동안 마우스 왼쪽으로 조준한 곳에 쏜다. G 로 내려놓는다(물건을 들고 있으면 G 는 물건의 것).
    /// 맞아도 탈락은 없다: 딱총은 뒤로 밀려나고, 지팡이는 2초쯤 공중에 뜬다. 물건 찾기 때 맞으면 들고 있던 물건을 떨어뜨린다(누구나 주워 갈 수 있다).
    /// 자유 시간·물건 찾기·복귀·결과 화면에서만 쓴다. 회의가 시작되면 모두 제자리로 돌아간다.
    /// 판정은 호스트가 한다(Dusk.BlastUp → Dusk.Blast): 누가 들었는지, 쏜 선에 누가 걸렸는지, 벽에 막혔는지. 맞은 사람의 몸은 그 사람 화면이 움직인다(걷기가 자기 화면 소관이라).
    /// </summary>
    public sealed class DuskBlasters : MonoBehaviour
    {
        public enum Kind { Popgun, Wand }
        public const float Reach = 2.1f, Range = 28f, HitRadius = 0.6f;
        static readonly float[] Cooldown = { 0.5f, 1.2f }, Speed = { 70f, 24f };
        static readonly string[] Names = { "딱총", "요술 지팡이" };

        public sealed class Blaster
        {
            public Kind kind;
            public Transform root, tip;
            public Vector3 rest, home;
            public int holder = -1;
        }

        public static DuskBlasters Current { get; private set; }
        /// <summary>이번 프레임의 F 는 딱총·지팡이를 줍는 데 쓰였다(HUD 가 물건 줍기로 쓰지 않는다).</summary>
        public static bool TakesF => Current != null && Current.takesFrame == Time.frameCount;
        public readonly List<Blaster> All = new List<Blaster>();
        /// <summary>내가 들고 있는 것(없으면 -1).</summary>
        public int Mine { get { for (int i = 0; i < All.Count; i++) if (game != null && game.LocalSeat >= 0 && All[i].holder == game.LocalSeat) return i; return -1; } }
        /// <summary>검수용: 지금까지 본 발사 수, 마지막으로 맞은 자리.</summary>
        public int Shots { get; private set; }
        public int LastHit { get; private set; } = -1;

        DuskLiarGame game;
        DuskLiarStage stage;
        DuskScroll scroll;
        DuskToys toys;
        DuskEmotes emotes;
        int takesFrame = -1, near = -1;
        bool built, wasLocked;
        float nextFire, nextState, hitToastUntil;
        string hitToast = "";
        readonly float[] sFireAt = new float[DuskLiarGame.SeatCount];
        AudioClip pop, zap, thud;
        Font font;
        GUIStyle hint, toast;
        Texture2D white;

        // 날아가는 것과 맞은 자리의 번쩍임
        sealed class Flight { public Transform dot; public Vector3 from, to; public float at, time; public int kind, hit; public Vector3 dir; public bool landed; }
        readonly List<Flight> flights = new List<Flight>();
        sealed class Flash { public Transform orb; public float at; public Color colour; public Renderer drawn; }
        readonly List<Flash> flashes = new List<Flash>();
        Material popMaterial, wandMaterial, glowMaterial;

        void Awake()
        {
            Current = this;
            game = GetComponent<DuskLiarGame>();
            if (!Application.isBatchMode)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 24);
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (font != null) Destroy(font);
            if (white != null) Destroy(white);
        }

        public static bool Allowed(DuskPhase phase) => phase == DuskPhase.Waiting || phase == DuskPhase.Collect || phase == DuskPhase.Return || phase == DuskPhase.Result;

        // ------------------------------------------------------------------ 만들기
        void Build()
        {
            built = true;
            stage = GetComponent<DuskLiarStage>();
            var template = stage != null ? stage.litTemplate : null;
            popMaterial = Paint(template, "Dusk Popgun", new Color(0.55f, 0.34f, 0.16f), 0f);
            wandMaterial = Paint(template, "Dusk Wand", new Color(0.20f, 0.14f, 0.30f), 0f);
            glowMaterial = Paint(stage != null && stage.glowTemplate != null ? stage.glowTemplate : template, "Dusk Wand Glow", new Color(0.55f, 0.85f, 1f), 2.2f);
            game.EnsureLayout();
            Vector3 yard = game.YardCenter;
            // 자리(마당 가운데 기준): 대문 앞 골목과 안마당에 하나씩, 대문 너머 마을에 하나씩
            Add(Kind.Popgun, yard + new Vector3(0.6f, 0f, 12.6f));
            Add(Kind.Wand, yard + new Vector3(-1.6f, 0f, 6.4f));
            Add(Kind.Popgun, yard + new Vector3(18.0f, 0f, 24.6f));
            Add(Kind.Wand, yard + new Vector3(24.5f, 0f, 31.8f));
            pop = Tone("Dusk Pop", 0.09f, (t, i) => (Random.value * 2f - 1f) * Mathf.Exp(-t * 60f) * 0.8f + Mathf.Sin(t * 2f * Mathf.PI * 190f) * Mathf.Exp(-t * 40f) * 0.5f);
            zap = Tone("Dusk Zap", 0.42f, (t, i) => Mathf.Sin(2f * Mathf.PI * (520f + 900f * t) * t) * Mathf.Exp(-t * 6f) * 0.45f + Mathf.Sin(2f * Mathf.PI * 1560f * t) * Mathf.Exp(-t * 14f) * 0.2f);
            thud = Tone("Dusk Thud", 0.16f, (t, i) => Mathf.Sin(2f * Mathf.PI * (150f - 300f * t) * t) * Mathf.Exp(-t * 22f) * 0.8f);
        }

        void Add(Kind kind, Vector3 wanted)
        {
            Vector3 spot = Clear(wanted);
            var root = new GameObject("Blaster " + kind).transform;
            root.SetParent(transform, false);
            var b = new Blaster { kind = kind, root = root, rest = spot, home = spot };
            if (kind == Kind.Popgun)
            {
                Block(root, new Vector3(0f, 0f, 0.14f), new Vector3(0.05f, 0.05f, 0.42f), popMaterial);            // 총열
                Block(root, new Vector3(0f, -0.07f, -0.05f), new Vector3(0.045f, 0.13f, 0.06f), popMaterial);      // 손잡이
                Block(root, new Vector3(0f, 0.035f, 0.02f), new Vector3(0.03f, 0.03f, 0.12f), wandMaterial);        // 밀대
                b.tip = Block(root, new Vector3(0f, 0f, 0.36f), new Vector3(0.062f, 0.062f, 0.03f), wandMaterial);
            }
            else
            {
                Block(root, new Vector3(0f, 0f, 0.12f), new Vector3(0.024f, 0.024f, 0.5f), wandMaterial);
                Block(root, new Vector3(0f, 0f, -0.1f), new Vector3(0.034f, 0.034f, 0.1f), popMaterial);
                b.tip = Ball(root, new Vector3(0f, 0f, 0.4f), 0.075f, glowMaterial);
            }
            All.Add(b);
        }

        // 놓을 자리: 바라는 곳에서 가까운 맨땅(무언가의 속이 아닌 곳)
        static Vector3 Clear(Vector3 wanted)
        {
            for (int ring = 0; ring < 7; ring++)
                for (int k = 0; k < (ring == 0 ? 1 : 8); k++)
                {
                    float a = k * Mathf.PI / 4f;
                    Vector3 p = wanted + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (ring * 0.7f);
                    if (!Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out var hit, 9f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.point.y > 0.6f || hit.normal.y < 0.85f) continue;
                    if (Physics.CheckSphere(hit.point + Vector3.up * 0.9f, 0.45f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    return hit.point;
                }
            return wanted;
        }

        static Material Paint(Material template, string name, Color colour, float glow)
        {
            var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = name;
            foreach (var map in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
                if (m.HasProperty(map)) m.SetTexture(map, null);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            if (glow > 0f && m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", colour * glow); }
            return m;
        }

        static Transform Block(Transform parent, Vector3 at, Vector3 size, Material material) => Shape(PrimitiveType.Cube, parent, at, size, material);
        static Transform Ball(Transform parent, Vector3 at, float size, Material material) => Shape(PrimitiveType.Sphere, parent, at, Vector3.one * size, material);
        static Transform Shape(PrimitiveType type, Transform parent, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            var drawn = go.GetComponent<Renderer>();
            drawn.sharedMaterial = material;
            drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static AudioClip Tone(string name, float seconds, System.Func<float, int, float> wave)
        {
            const int rate = 22050;
            var data = new float[Mathf.CeilToInt(seconds * rate)];
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(wave(i / (float)rate, i), -1f, 1f);
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------ 자리 → 호스트
        bool Up(int action, int index, Vector3 origin = default, Vector3 dir = default)
        {
            if (game == null || game.LocalSeat < 0) return false;
            var writer = new FastBufferWriter(32, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)action);
                writer.WriteValueSafe((byte)Mathf.Max(0, index));
                writer.WriteValueSafe(origin);
                writer.WriteValueSafe(dir);
                return game.ToServer(DuskLiarGame.MsgBlastUp, writer, NetworkDelivery.ReliableSequenced);
            }
            finally { writer.Dispose(); }
        }

        public bool Take(int index) => Up(1, index);
        public bool Drop() => Mine >= 0 && Up(2, Mine);
        public bool Fire(Vector3 origin, Vector3 dir) => Mine >= 0 && Up(3, Mine, origin, dir);

        Transform Player(int seat)
        {
            if (seat < 0 || seat >= DuskLiarGame.SeatCount || !game.SeatTable[seat].Occupied) return null;
            var player = game.PlayerOf(game.SeatTable[seat].client);
            return player != null ? player.transform : null;
        }

        int HeldBy(int seat) { for (int i = 0; i < All.Count; i++) if (All[i].holder == seat) return i; return -1; }

        // ------------------------------------------------------------------ 호스트
        internal void ServerReceive(int seat, FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte action);
            reader.ReadValueSafe(out byte index);
            reader.ReadValueSafe(out Vector3 origin);
            reader.ReadValueSafe(out Vector3 dir);
            if (!built || seat < 0 || seat >= DuskLiarGame.SeatCount || !Allowed(game.Phase)) return;
            var body = Player(seat);
            if (body == null) return;
            if (action == 1)
            {
                if (index >= All.Count || All[index].holder >= 0 || HeldBy(seat) >= 0) return;
                if (Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(All[index].rest.x, All[index].rest.z)) > Reach + 0.9f) return;
                All[index].holder = seat;
                SendState();
            }
            else if (action == 2)
            {
                int held = HeldBy(seat);
                if (held < 0) return;
                All[held].holder = -1;
                All[held].rest = Clear(body.position + body.forward * 0.7f);
                SendState();
            }
            else if (action == 3)
            {
                int held = HeldBy(seat);
                float now = Time.realtimeSinceStartup;
                if (held < 0 || now - sFireAt[seat] < Cooldown[(int)All[held].kind] - 0.08f) return;
                if (float.IsNaN(dir.x) || dir.sqrMagnitude < 0.5f) return;
                sFireAt[seat] = now;
                dir.Normalize();
                Vector3 eye = body.position + Vector3.up * 1.5f;
                if (float.IsNaN(origin.x) || (origin - eye).sqrMagnitude > 3f * 3f) origin = eye;      // 눈 근처에서만 쏜다
                // 벽까지의 거리(사람은 빼고)
                float wall = Range;
                foreach (var hit in Physics.RaycastAll(origin, dir, Range, ~0, QueryTriggerInteraction.Ignore))
                    if (hit.distance < wall && hit.collider.GetComponentInParent<BukchonWalker>() == null) wall = hit.distance;
                int struck = -1;
                float best = wall;
                for (int s = 0; s < DuskLiarGame.SeatCount; s++)
                {
                    if (s == seat) continue;
                    var other = Player(s);
                    if (other == null) continue;
                    Vector3 chest = other.position + Vector3.up * 0.95f;
                    float along = Vector3.Dot(chest - origin, dir);
                    if (along < 0.4f || along > best) continue;
                    Vector3 off = chest - (origin + dir * along);
                    off.y *= 0.55f;      // 키가 커서 위아래로는 넉넉하게
                    if (off.magnitude > HitRadius) continue;
                    best = along;
                    struck = s;
                }
                // 물건 찾기 중이면 들고 있던 물건을 떨어뜨린다
                if (struck >= 0) game.ServerKnockItem(struck, dir);
                SendShot(held, seat, origin, origin + dir * best, struck);
            }
        }

        void SendState()
        {
            nextState = Time.realtimeSinceStartup + 2f;
            var writer = new FastBufferWriter(8 + All.Count * 16, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)0);
                writer.WriteValueSafe((byte)All.Count);
                foreach (var b in All) { writer.WriteValueSafe((sbyte)b.holder); writer.WriteValueSafe(b.rest); }
                ToAll(writer);
            }
            finally { writer.Dispose(); }
        }

        void SendShot(int index, int seat, Vector3 from, Vector3 to, int struck)
        {
            var writer = new FastBufferWriter(40, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)1);
                writer.WriteValueSafe((byte)index);
                writer.WriteValueSafe((byte)seat);
                writer.WriteValueSafe(from);
                writer.WriteValueSafe(to);
                writer.WriteValueSafe((sbyte)struck);
                ToAll(writer);
            }
            finally { writer.Dispose(); }
        }

        void ToAll(FastBufferWriter writer)
        {
            for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                if (game.SeatTable[i].Occupied) game.ToClient(game.SeatTable[i].client, DuskLiarGame.MsgBlast, writer, NetworkDelivery.ReliableSequenced);
        }

        // 호스트: 회의가 시작되면 모두 제자리로, 나간 사람이 들고 있던 것은 그 자리에
        void ServerTick()
        {
            bool changed = false;
            bool allowed = Allowed(game.Phase);
            foreach (var b in All)
            {
                if (!allowed && (b.holder >= 0 || b.rest != b.home)) { b.holder = -1; b.rest = b.home; changed = true; }
                else if (b.holder >= 0 && Player(b.holder) == null) { b.holder = -1; changed = true; }
            }
            if (changed || Time.realtimeSinceStartup > nextState) SendState();
        }

        // ------------------------------------------------------------------ 받는 쪽
        internal void ClientReceive(FastBufferReader reader)
        {
            if (!built) return;
            reader.ReadValueSafe(out byte what);
            if (what == 0)
            {
                reader.ReadValueSafe(out byte count);
                for (int i = 0; i < count; i++)
                {
                    reader.ReadValueSafe(out sbyte holder);
                    reader.ReadValueSafe(out Vector3 rest);
                    if (i >= All.Count) continue;
                    All[i].holder = holder;
                    All[i].rest = rest;
                }
                return;
            }
            reader.ReadValueSafe(out byte index);
            reader.ReadValueSafe(out byte seat);
            reader.ReadValueSafe(out Vector3 from);
            reader.ReadValueSafe(out Vector3 to);
            reader.ReadValueSafe(out sbyte struck);
            if (index >= All.Count) return;
            Shots++;
            if (struck >= 0) LastHit = struck;
            int kind = (int)All[index].kind;
            // 총구에서 나가는 것으로 보이게: 쏜 사람 화면이 아니면 들고 있는 물건 끝에서
            Vector3 start = All[index].tip != null && All[index].holder == seat ? All[index].tip.position : from;
            var dot = Ball(transform, start, kind == 0 ? 0.07f : 0.2f, kind == 0 ? popMaterial : glowMaterial);
            float distance = Vector3.Distance(start, to);
            flights.Add(new Flight { dot = dot, from = start, to = to, at = Time.time, time = Mathf.Max(0.03f, distance / Speed[kind]), kind = kind, hit = struck, dir = (to - from).normalized });
            if (!Application.isBatchMode) AudioSource.PlayClipAtPoint(kind == 0 ? pop : zap, start, 0.8f);
        }

        void Land(Flight f)
        {
            f.landed = true;
            var colour = f.kind == 0 ? new Color(1f, 0.85f, 0.5f) : new Color(0.55f, 0.85f, 1f);
            var orb = Ball(transform, f.to, 0.1f, glowMaterial);
            flashes.Add(new Flash { orb = orb, at = Time.time, colour = colour, drawn = orb.GetComponent<Renderer>() });
            if (!Application.isBatchMode) AudioSource.PlayClipAtPoint(thud, f.to, f.hit >= 0 ? 0.9f : 0.35f);
            if (f.hit < 0 || game.LocalSeat != f.hit) return;
            // 맞은 것이 나다: 내 몸은 내 화면이 움직인다
            var me = game.LocalPlayer != null ? game.LocalPlayer.GetComponent<BukchonWalker>() : null;
            if (me == null) return;
            Vector3 push = f.dir;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : Vector3.forward;
            if (f.kind == 0) me.Knock(push * 8.5f, 4.2f);
            else { me.Knock(push * 1.5f, 3.2f); me.Levitate(2.1f); }
            hitToast = f.kind == 0 ? "딱총에 맞았다!" : "요술에 걸렸다! 둥실…";
            hitToastUntil = Time.realtimeSinceStartup + 1.8f;
        }

        // ------------------------------------------------------------------ 매 프레임
        void Update()
        {
            if (game == null) return;
            if (!built) { if (game.LocalCamera == null && !game.IsServerRunning) return; Build(); }
            if (game.IsServerRunning) ServerTick();
            near = -1;
            if (game.LocalSeat < 0) { wasLocked = false; return; }
            if (scroll == null) scroll = GetComponent<DuskScroll>();
            if (toys == null) toys = GetComponent<DuskToys>();
            if (emotes == null) emotes = GetComponent<DuskEmotes>();
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var me = Player(game.LocalSeat);
            bool free = Allowed(game.Phase) && Application.isFocused && !DuskChat.Typing && (scroll == null || !scroll.IsLocking) && (emotes == null || !emotes.WheelOpen);
            int mine = Mine;
            if (me != null && free && mine < 0 && (toys == null || toys.Using < 0))
            {
                float best = Reach;
                for (int i = 0; i < All.Count; i++)
                {
                    if (All[i].holder >= 0) continue;
                    float d = Vector2.Distance(new Vector2(me.position.x, me.position.z), new Vector2(All[i].rest.x, All[i].rest.z));
                    if (d < best) { best = d; near = i; }
                }
                // 손 닿는 데 주울 물건이나 놀잇감이 있으면 F 는 그쪽 것이다
                if (near >= 0 && kb != null && kb.fKey.wasPressedThisFrame && !DuskToys.TakesF && game.NearestPickable() < 0)
                {
                    takesFrame = Time.frameCount;
                    Take(near);
                }
            }
            if (mine >= 0 && free && kb != null && mouse != null)
            {
                if (kb.gKey.wasPressedThisFrame && game.LocalHeldItem < 0) Drop();
                bool locked = Cursor.lockState == CursorLockMode.Locked;
                if (mouse.leftButton.wasPressedThisFrame && locked && wasLocked && (toys == null || toys.Using < 0) && Time.realtimeSinceStartup >= nextFire && game.LocalCamera != null)
                {
                    nextFire = Time.realtimeSinceStartup + Cooldown[(int)All[mine].kind];
                    var eyes = game.LocalCamera.transform;
                    // 3인칭이면 카메라가 뒤에 있다: 화면 가운데가 가리키는 곳을 향해, 내 눈높이에서 쏜다
                    Vector3 aim = eyes.position + eyes.forward * 40f;
                    if (Physics.Raycast(eyes.position + eyes.forward * 3f, eyes.forward, out var seen, 40f, ~0, QueryTriggerInteraction.Ignore)) aim = seen.point;
                    Vector3 origin = me != null ? me.position + Vector3.up * 1.45f : eyes.position;
                    Fire(origin, (aim - origin).normalized);
                }
            }
            wasLocked = Cursor.lockState == CursorLockMode.Locked;
        }

        void LateUpdate()
        {
            if (!built) return;
            float t = Time.time;
            for (int i = 0; i < All.Count; i++)
            {
                var b = All[i];
                var who = b.holder >= 0 ? Player(b.holder) : null;
                if (who == null)
                {
                    // 바닥 위에 떠서 천천히 돈다(멀리서도 눈에 띄게)
                    b.root.SetPositionAndRotation(b.rest + Vector3.up * (0.85f + 0.07f * Mathf.Sin(t * 2.2f + i)), Quaternion.Euler(-18f, t * 70f + i * 90f, 0f));
                    b.root.localScale = Vector3.one * 1.5f;
                    continue;
                }
                b.root.localScale = Vector3.one;
                bool own = b.holder == game.LocalSeat && game.LocalCamera != null;
                Vector3 grip;
                Quaternion face;
                if (own && DuskVillager.OwnThirdPerson < 0.5f)
                {
                    var eyes = game.LocalCamera.transform;
                    grip = eyes.position + eyes.right * 0.22f - eyes.up * 0.2f + eyes.forward * 0.42f;
                    face = eyes.rotation;
                }
                else
                {
                    grip = who.position + Vector3.up * 1.16f + who.forward * 0.42f + who.right * 0.2f;
                    face = own ? Quaternion.LookRotation(game.LocalCamera.transform.forward) : who.rotation;
                }
                b.root.SetPositionAndRotation(grip, face);
                var villager = b.holder == game.LocalSeat ? DuskVillager.Own : stage != null ? stage.VillagerAt(b.holder) : null;
                if (villager != null) villager.HoldHands(false, default, true, grip - face * Vector3.forward * 0.06f);
            }
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                var f = flights[i];
                float k = Mathf.Clamp01((t - f.at) / f.time);
                if (f.dot != null) f.dot.position = Vector3.Lerp(f.from, f.to, k);
                if (k < 1f) continue;
                if (!f.landed) Land(f);
                if (f.dot != null) Destroy(f.dot.gameObject);
                flights.RemoveAt(i);
            }
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                var f = flashes[i];
                float k = (t - f.at) / 0.35f;
                if (k >= 1f) { if (f.orb != null) Destroy(f.orb.gameObject); flashes.RemoveAt(i); continue; }
                f.orb.localScale = Vector3.one * Mathf.Lerp(0.1f, 1.1f, k);
            }
        }

        // ------------------------------------------------------------------ 화면 글
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Application.isBatchMode || game == null || game.LocalSeat < 0 || !built) return;
            if (hint == null)
            {
                white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                white.SetPixel(0, 0, Color.white);
                white.Apply();
                hint = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = false };
                hint.normal.textColor = new Color(0.96f, 0.94f, 0.88f);
                toast = new GUIStyle(hint) { fontSize = 22, fontStyle = FontStyle.Bold };
                toast.normal.textColor = new Color(1f, 0.86f, 0.5f);
            }
            var old = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            int mine = Mine;
            string line = mine >= 0 && Allowed(game.Phase) ? Names[(int)All[mine].kind] + "  ·  마우스 왼쪽  쏘기      G  내려놓기"
                        : near >= 0 ? "F  " + Names[(int)All[near].kind] + " 줍기" : null;
            if (line != null && Cursor.lockState == CursorLockMode.Locked)
            {
                var r = new Rect(w * 0.5f - 190f, h - 84f, 380f, 28f);
                var prior = GUI.color;
                GUI.color = new Color(0.055f, 0.06f, 0.07f, 0.82f);
                GUI.DrawTexture(r, white);
                GUI.color = prior;
                GUI.Label(r, line, hint);
            }
            if (Time.realtimeSinceStartup < hitToastUntil) GUI.Label(new Rect(w * 0.5f - 250f, h * 0.3f, 500f, 40f), hitToast, toast);
            GUI.matrix = old;
        }
    }
}

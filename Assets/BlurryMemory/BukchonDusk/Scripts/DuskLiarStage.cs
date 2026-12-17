using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlurryMemory
{
    /// <summary>
    /// What the round looks like: five straw mats with a brass rim, a low tray and a paper lamp each, the twelve
    /// period props (real meshes, shown on the ground, in the hand and on the tray) and the 0.3 s arrival glow.
    /// Purely local drawing of DuskLiarGame's state; nothing here is networked or collides.
    /// </summary>
    public sealed class DuskLiarStage : MonoBehaviour
    {
        [Tooltip("Plain URP Lit material used as the base for prop colours (the builder assigns Trim).")]
        public Material litTemplate;
        [Tooltip("URP Lit material with emission on (the builder assigns LanternPaperTemp).")]
        public Material glowTemplate;
        public const float ArrivalSeconds = 0.3f;

        // colour, smoothness, metallic, glow
        static readonly (Color c, float s, float m, float g)[] Palette =
        {
            (new Color(0.20f, 0.13f, 0.09f), 0.25f, 0f, 0f),   // 0 dark wood
            (new Color(0.62f, 0.47f, 0.28f), 0.30f, 0f, 0f),   // 1 bamboo
            (new Color(0.86f, 0.80f, 0.66f), 0.08f, 0f, 0f),   // 2 paper
            (new Color(0.05f, 0.05f, 0.06f), 0.60f, 0f, 0f),   // 3 ink
            (new Color(0.78f, 0.60f, 0.26f), 0.72f, 0.9f, 0f), // 4 brass
            (new Color(0.66f, 0.54f, 0.30f), 0.06f, 0f, 0f),   // 5 straw
            (new Color(0.16f, 0.22f, 0.36f), 0.10f, 0f, 0f),   // 6 indigo cloth
            (new Color(0.52f, 0.24f, 0.20f), 0.10f, 0f, 0f),   // 7 wrapping cloth
            (new Color(0.70f, 0.52f, 0.28f), 0.35f, 0f, 0f),   // 8 gourd
            (new Color(0.06f, 0.06f, 0.07f), 0.35f, 0f, 0f),   // 9 horsehair
            (new Color(0.22f, 0.22f, 0.24f), 0.30f, 0f, 0f),   // 10 stone
            (new Color(1.00f, 0.62f, 0.30f), 0.05f, 0f, 1.25f),// 11 lamp paper
            (new Color(0.82f, 0.80f, 0.74f), 0.05f, 0f, 0f),   // 12 cotton
            (new Color(0.55f, 0.36f, 0.20f), 0.50f, 0.8f, 0f)  // 13 copper
        };

        sealed class View
        {
            public GameObject go, cloth;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public int kind = -1, holder = -1, lastHolder = -1;
            public float sinceChange = 9f;
            public Vector3 ground;
            public Quaternion groundRotation = Quaternion.identity;
        }

        sealed class Arrival
        {
            public Transform ring;
            public Light light;
            public float t = -1f, waited;
            public Transform moved;
            public Vector3 movedBase;
        }

        DuskLiarGame game;
        Transform root;
        readonly Material[] materials = new Material[Palette.Length];
        readonly Mesh[] propMeshes = new Mesh[DuskLiarContent.ItemNames.Length];
        readonly Material[][] propMaterials = new Material[DuskLiarContent.ItemNames.Length][];
        Mesh clothMesh;
        readonly List<View> views = new();
        readonly Arrival[] arrivals = new Arrival[DuskLiarGame.SeatCount];
        readonly NetworkObject[] players = new NetworkObject[DuskLiarGame.SeatCount];
        readonly NetworkObject[] dressed = new NetworkObject[DuskLiarGame.SeatCount];
        readonly DuskVillager[] villagers = new DuskVillager[DuskLiarGame.SeatCount];
        readonly GameObject[] covers = new GameObject[DuskLiarGame.SeatCount];
        readonly List<Object> owned = new();

        void Start()
        {
            game = GetComponent<DuskLiarGame>();
            game.EnsureLayout();
            root = new GameObject("흐릿한 기억 · 마당").transform;
            var b = new PartBuilder();
            b.Box(new Vector3(0, 0.003f, 0), new Vector3(0.36f, 0.006f, 0.36f), 12);
            clothMesh = Keep(b.Build("Dusk Cloth", out _));
            for (int i = 0; i < DuskLiarGame.SeatCount; i++) BuildSeat(i);
            game.SeatArrived += OnSeatArrived;
        }

        void OnDestroy()
        {
            if (game != null) game.SeatArrived -= OnSeatArrived;
            foreach (var a in arrivals) Restore(a);
            foreach (var o in owned) if (o != null) Destroy(o);
            if (root != null) Destroy(root.gameObject);
        }

        T Keep<T>(T o) where T : Object { owned.Add(o); return o; }

        Material Mat(int i)
        {
            if (materials[i] != null) return materials[i];
            var p = Palette[i];
            var template = p.g > 0f ? glowTemplate : litTemplate;
            var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Dusk Prop " + i;
            m.SetColor("_BaseColor", p.c);
            m.SetFloat("_Smoothness", p.s);
            m.SetFloat("_Metallic", p.m);
            if (p.g > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", p.c * p.g);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return materials[i] = Keep(m);
        }

        Material[] Mats(int[] indices)
        {
            var result = new Material[indices.Length];
            for (int i = 0; i < indices.Length; i++) result[i] = Mat(indices[i]);
            return result;
        }

        GameObject Part(string name, Transform parent, Mesh mesh, int[] mats, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = Mats(mats);
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        // ------------------------------------------------------------------ seats
        void BuildSeat(int seat)
        {
            var b = new PartBuilder();
            // straw mat with three raised coils, brass rim
            b.Lathe(5, 28, 0, 0, 0.40f, 0, 0.40f, 0.012f, 0.31f, 0.012f, 0.305f, 0.017f, 0.30f, 0.012f, 0.21f, 0.012f, 0.205f, 0.017f,
                0.20f, 0.012f, 0.11f, 0.012f, 0.105f, 0.017f, 0.10f, 0.012f, 0, 0.012f);
            b.Lathe(4, 28, 0.405f, 0, 0.445f, 0, 0.445f, 0.016f, 0.425f, 0.022f, 0.405f, 0.016f);
            for (int k = 0; k <= seat; k++)     // brass studs count the seat number
            {
                b.At(new Vector3((k - seat * 0.5f) * 0.07f, 0, 0.33f));
                b.Lathe(4, 6, 0, 0.012f, 0.014f, 0.012f, 0.010f, 0.022f, 0, 0.026f);
            }
            // low tray toward the middle of the yard
            b.At(new Vector3(0, 0, 0.72f));
            b.Lathe(0, 12, 0, 0.16f, 0.17f, 0.16f, 0.18f, 0.186f, 0.168f, 0.192f, 0, 0.19f);
            for (int k = 0; k < 4; k++)
                b.Box(new Vector3(k % 2 == 0 ? -0.1f : 0.1f, 0.08f, k < 2 ? -0.1f : 0.1f), new Vector3(0.022f, 0.16f, 0.022f), 0);
            // knee-high paper lamp behind the left shoulder
            b.At(new Vector3(-0.5f, 0, -0.28f), new Vector3(0, 20, 0), Vector3.one);
            b.Box(new Vector3(0, 0.01f, 0), new Vector3(0.13f, 0.02f, 0.13f), 0);
            b.Box(new Vector3(0, 0.115f, 0), new Vector3(0.10f, 0.19f, 0.10f), 11);
            for (int k = 0; k < 4; k++)
                b.Box(new Vector3(k % 2 == 0 ? -0.055f : 0.055f, 0.115f, k < 2 ? -0.055f : 0.055f), new Vector3(0.012f, 0.19f, 0.012f), 0);
            b.Box(new Vector3(0, 0.22f, 0), new Vector3(0.14f, 0.02f, 0.14f), 0);
            var mesh = Keep(b.Build("Dusk Seat " + (seat + 1), out var mats));
            var go = Part((seat + 1) + "번 자리", root, mesh, mats);
            go.transform.SetPositionAndRotation(game.SeatPosition(seat), game.SeatRotation(seat));

            var cb = new PartBuilder();     // the cloth laid over whatever was handed in (or over nothing) until the reveal
            cb.Lathe(7, 14, 0.15f, 0, 0.142f, 0.045f, 0.10f, 0.095f, 0.04f, 0.118f, 0, 0.122f);
            cb.At(new Vector3(0, 0.115f, 0), new Vector3(0, 0, 35), Vector3.one);
            cb.Box(new Vector3(0, 0.02f, 0), new Vector3(0.03f, 0.05f, 0.04f), 7);
            var cover = Part("덮개", go.transform, Keep(cb.Build("Dusk Cover", out var coverMats)), coverMats);
            cover.transform.localPosition = new Vector3(0, 0.192f, 0.72f);
            cover.SetActive(false);
            covers[seat] = cover;

            var a = arrivals[seat] = new Arrival();
            var rb = new PartBuilder();
            rb.Lathe(11, 24, 0.34f, 0, 0.42f, 0, 0.42f, 0.02f, 0.34f, 0.02f);
            var ring = Part("등장 빛", go.transform, Keep(rb.Build("Dusk Arrival Ring", out var ringMats)), ringMats, false);
            ring.SetActive(false);
            a.ring = ring.transform;
            a.light = new GameObject("등장 조명").AddComponent<Light>();
            a.light.transform.SetParent(go.transform, false);
            a.light.transform.localPosition = new Vector3(0, 0.9f, 0);
            a.light.type = LightType.Point;
            a.light.color = new Color(1f, 0.66f, 0.36f);
            a.light.range = 3.2f;
            a.light.shadows = LightShadows.None;
            a.light.enabled = false;
        }

        void OnSeatArrived(int seat)
        {
            var a = arrivals[seat];
            if (a == null) return;
            Restore(a);
            a.t = 0f;
            a.waited = 0f;
        }

        static void Restore(Arrival a)
        {
            if (a == null) return;
            if (a.moved != null) a.moved.localPosition = a.movedBase;
            a.moved = null;
        }

        void AnimateArrivals()
        {
            for (int seat = 0; seat < arrivals.Length; seat++)
            {
                var a = arrivals[seat];
                if (a == null || a.t < 0f) continue;
                if (a.moved == null && a.t == 0f)
                {
                    // wait a moment for the player object so the rise is seen on the body itself
                    var player = players[seat];
                    var walker = player != null ? player.GetComponent<BukchonWalker>() : null;
                    if (walker == null && (a.waited += Time.deltaTime) < 1.5f) continue;
                    if (walker != null)
                    {
                        a.moved = player.IsOwner ? walker.eyes.transform : villagers[seat] != null ? villagers[seat].Model : walker.body.transform;
                        a.movedBase = a.moved.localPosition;
                    }
                }
                a.t += Time.deltaTime;
                float k = Mathf.Clamp01(a.t / ArrivalSeconds);
                float ease = 1f - (1f - k) * (1f - k);
                if (a.moved != null) a.moved.localPosition = a.movedBase + Vector3.down * (0.32f * (1f - ease));
                a.ring.gameObject.SetActive(k < 1f);
                a.ring.localPosition = new Vector3(0, 0.02f + 1.45f * ease, 0);
                a.ring.localScale = new Vector3(1f - 0.75f * k, 1f, 1f - 0.75f * k);
                a.light.enabled = k < 1f;
                a.light.intensity = Mathf.Sin(k * Mathf.PI) * 2.2f;         // the glow and the rise both end at 0.30 s
                if (k >= 1f)
                {
                    Restore(a);
                    a.t = -1f;
                }
            }
        }

        // ------------------------------------------------------------------ people, as the other players see them
        public DuskVillager VillagerAt(int seat) => seat >= 0 && seat < villagers.Length ? villagers[seat] : null;
        public Renderer ItemRenderer(int itemId) => itemId >= 0 && itemId < views.Count ? views[itemId].renderer : null;

        /// <summary>True when nothing solid stands between the local camera and that player's head or chest.</summary>
        public bool HasLineOfSight(int seat)
        {
            var cam = game.LocalCamera;
            if (cam == null || seat < 0 || seat >= players.Length || players[seat] == null) return false;
            var target = players[seat].transform;
            for (int k = 0; k < 2; k++)
            {
                Vector3 point = target.position + Vector3.up * (k == 0 ? 1.55f : 1.0f);
                if (!Physics.Linecast(cam.transform.position, point, out var hit, ~0, QueryTriggerInteraction.Ignore) || hit.transform.root == target) return true;
            }
            return false;
        }

        /// <summary>One line per seat for automated checks: gait, step, action, what the hand mesh shows, sight line.</summary>
        public string DescribeSeat(int seat)
        {
            if (seat < 0 || seat >= players.Length) return "seat=" + seat + " invalid";
            int held = game.HeldItemOf(seat);
            string s = "seat=" + seat + " present=" + (players[seat] != null ? 1 : 0) + " local=" + (seat == game.LocalSeat ? 1 : 0);
            var villager = villagers[seat];
            if (seat == game.LocalSeat && DuskHandRig.Local != null)
                s += " hand=1 gesture=" + DuskHandRig.Local.Gesture + " progress=" + DuskHandRig.Local.GestureProgress.ToString("0.00") + " grip=" + DuskHandRig.Local.Grip.ToString("0.00");
            else if (villager != null)
                s += " villager=1 gait=" + villager.CurrentGait + " speed=" + villager.Speed.ToString("0.00") + " step=" + villager.StepPhase.ToString("0.00") +
                     " act=" + villager.CurrentAct + " progress=" + villager.ActProgress.ToString("0.00") + " crouch=" + villager.Crouch.ToString("0.00");
            else s += " villager=0";
            s += " heldItem=" + held;
            if (held >= 0 && held < views.Count)
            {
                var v = views[held];
                s += " heldMesh=" + (v.filter.sharedMesh != null ? v.filter.sharedMesh.name : "none") + " meshActive=" + (v.go.activeInHierarchy ? 1 : 0) +
                     " meshAt=" + v.go.transform.position.ToString("0.00");
            }
            if (seat != game.LocalSeat) s += " lineOfSight=" + (HasLineOfSight(seat) ? 1 : 0);
            return s;
        }

        bool Hold(int seat, out Vector3 position, out Quaternion rotation, out float scale, out int act, out float progress)
        {
            position = default; rotation = Quaternion.identity; scale = 1f; act = 0; progress = 0f;
            if (seat < 0 || seat >= players.Length || players[seat] == null) return false;
            var player = players[seat];
            if (seat == game.LocalSeat && DuskVillager.OwnThirdPerson < 0.5f)     // 3인칭에서는 내 물건도 몸의 손에 있다
            {
                var rig = DuskHandRig.Local;
                var cam = game.LocalCamera;
                scale = 0.7f;
                if (rig != null && rig.HoldPoint != null)
                {
                    position = rig.HoldPoint.position; rotation = rig.HoldPoint.rotation;
                    act = rig.Gesture; progress = rig.GestureProgress;
                }
                else if (cam != null)
                {
                    position = cam.transform.TransformPoint(0.2f, -0.25f, 0.52f);
                    rotation = cam.transform.rotation * Quaternion.Euler(6, -25, 0);
                }
                else return false;
                return true;
            }
            var villager = seat == game.LocalSeat ? DuskVillager.Own : villagers[seat];
            if (villager != null && villager.HoldPoint != null)
            {
                position = villager.HoldPoint.position; rotation = villager.HoldPoint.rotation;
                act = (int)villager.CurrentAct; progress = villager.ActProgress;
            }
            else
            {
                position = player.transform.TransformPoint(0.33f, 0.76f, 0.26f);
                rotation = player.transform.rotation;
            }
            return true;
        }

        // ------------------------------------------------------------------ props
        void LateUpdate()
        {
            if (game == null) return;
            bool collecting = game.Phase == DuskPhase.Collect || game.Phase == DuskPhase.Return;
            for (int i = 0; i < players.Length; i++)
            {
                var player = players[i] = game.PlayerOf(game.SeatTable[i].client);
                if (player == null) { villagers[i] = null; dressed[i] = null; }
                else if (player.IsOwner && dressed[i] != player)
                {
                    dressed[i] = player;        // the local player's own body under their own eyes (not in villagers[]: that is the others)
                    DuskVillager.AttachOwn(player.GetComponent<BukchonWalker>(), litTemplate, i);
                }
                else if (!player.IsOwner && dressed[i] != player)
                {
                    dressed[i] = player;        // one attempt per spawned player; without the model the prefab body stays
                    villagers[i] = DuskVillager.Attach(player.GetComponent<BukchonWalker>(), litTemplate, i);
                }
                var seen = villagers[i] != null ? villagers[i] : player != null && player.IsOwner ? DuskVillager.Own : null;     // 내 몸도 든 것을 안다(3인칭에서 보인다)
                if (seen != null)
                {
                    int held = game.HeldItemOf(i);
                    // the object's resting place is where it was taken from: a shelf is reached for, the ground bent down to
                    seen.Observe(held >= 0 ? game.Items[held].kind : -1, held >= 0 ? game.Items[held].position.y - player.transform.position.y : 0f, held >= 0 ? game.Items[held].position : default);
                }
                // what was handed in stays under a cloth until everyone has gathered
                if (covers[i] != null)
                {
                    bool covered = collecting && game.SeatTable[i].Occupied && game.SeatTable[i].Has(DuskLiarGame.FlagSubmitted);
                    if (covers[i].activeSelf != covered) covers[i].SetActive(covered);
                }
            }
            AnimateArrivals();
            var items = game.Items;
            while (views.Count < items.Length) views.Add(NewView());
            for (int i = 0; i < views.Count; i++)
            {
                var v = views[i];
                if (i >= items.Length) { v.go.SetActive(false); v.lastHolder = -1; continue; }
                var it = items[i];
                if (it.kind >= propMeshes.Length) { v.go.SetActive(false); continue; }
                if (v.kind != it.kind)
                {
                    v.kind = it.kind;
                    if (propMeshes[it.kind] == null)
                    {
                        propMeshes[it.kind] = Keep(BuildProp(it.kind, out var mats));
                        propMaterials[it.kind] = Mats(mats);
                    }
                    v.filter.sharedMesh = propMeshes[it.kind];
                    v.renderer.sharedMaterials = propMaterials[it.kind];
                }
                int holder = it.holder == DuskLiarGame.None ? -1 : it.holder;
                if (holder != v.holder) { v.holder = holder; v.sinceChange = 0f; }
                v.sinceChange += Time.deltaTime;
                bool shown = it.shownAt != DuskLiarGame.None;
                Vector3 restPosition = it.position;
                Quaternion restRotation = shown ? game.SeatRotation(it.shownAt) * Quaternion.Euler(0, 25, 0) : Quaternion.Euler(0, (i * 47) % 360, 0);
                Vector3 position = restPosition;
                Quaternion rotation = restRotation;
                bool visible = true, onGround = false;
                float scale = 1f;
                if (holder >= 0)
                {
                    // taken: it stays where it lay until the hand has come down to it, then travels with that hand
                    v.lastHolder = holder;
                    if (!Hold(holder, out var hp, out var hr, out float hs, out int act, out float progress)) visible = false;
                    else
                    {
                        float k = act == 1 ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.48f, progress)) : v.sinceChange < 0.06f ? 0f : 1f;
                        position = Vector3.Lerp(v.ground, hp, k);
                        rotation = Quaternion.Slerp(v.groundRotation, hr, k);
                        scale = Mathf.Lerp(1f, hs, k);
                    }
                }
                else
                {
                    // put down or handed in: it leaves the hand once the hand is down
                    float k = 1f;
                    Vector3 hp = default; Quaternion hr = Quaternion.identity; float hs = 1f;
                    if (v.lastHolder >= 0 && Hold(v.lastHolder, out hp, out hr, out hs, out int act, out float progress) &&
                        (act == 2 || v.sinceChange < 0.06f) && progress < 0.5f)
                        k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.48f, progress));
                    if (k < 1f)
                    {
                        position = Vector3.Lerp(hp, restPosition, k);
                        rotation = Quaternion.Slerp(hr, restRotation, k);
                        scale = Mathf.Lerp(hs, 1f, k);
                    }
                    else
                    {
                        v.lastHolder = -1;
                        if (shown && collecting) visible = false;      // under the cloth until the reveal
                        onGround = !shown;
                        if (!shown) { v.ground = restPosition; v.groundRotation = restRotation; }
                    }
                }
                var t = v.go.transform;
                t.SetPositionAndRotation(position, rotation);
                t.localScale = Vector3.one * scale;
                if (v.go.activeSelf != visible) v.go.SetActive(visible);
                if (v.cloth.activeSelf != onGround) v.cloth.SetActive(onGround);
            }
        }

        View NewView()
        {
            var v = new View { go = new GameObject("소품") };
            v.go.transform.SetParent(root, false);
            v.filter = v.go.AddComponent<MeshFilter>();
            v.renderer = v.go.AddComponent<MeshRenderer>();
            v.cloth = Part("깔개", v.go.transform, clothMesh, new[] { 12 }, false);
            v.cloth.transform.localRotation = Quaternion.Euler(0, 45, 0);
            return v;
        }

        /// <summary>The twelve props at real size, base on the ground, as one mesh with a submesh per material.</summary>
        static Mesh BuildProp(int kind, out int[] mats)
        {
            var b = new PartBuilder();
            switch (kind)
            {
                case 0:     // 붓: bamboo brush leaning on a rest
                    b.Box(new Vector3(-0.03f, 0.02f, 0), new Vector3(0.05f, 0.04f, 0.035f), 0);
                    b.At(new Vector3(-0.13f, 0.03f, 0), new Vector3(0, 0, -82), Vector3.one);
                    b.Lathe(1, 8, 0, 0, 0.007f, 0, 0.007f, 0.20f, 0, 0.20f);
                    b.Lathe(3, 8, 0, 0.20f, 0.010f, 0.20f, 0.011f, 0.225f, 0.005f, 0.26f, 0, 0.275f);
                    break;
                case 1:     // 벼루: inkstone with its ink stick
                    b.Box(new Vector3(0, 0.016f, 0), new Vector3(0.17f, 0.032f, 0.115f), 10);
                    b.Box(new Vector3(-0.012f, 0.033f, 0), new Vector3(0.12f, 0.004f, 0.08f), 3);
                    b.At(new Vector3(0.05f, 0.04f, 0.0f), new Vector3(0, 18, 0), Vector3.one);
                    b.Box(Vector3.zero, new Vector3(0.022f, 0.014f, 0.085f), 3);
                    break;
                case 2:     // 서책: two stitched books
                    b.Box(new Vector3(0, 0.011f, 0), new Vector3(0.17f, 0.022f, 0.25f), 2);
                    b.At(new Vector3(0.01f, 0.022f, 0), new Vector3(0, 9, 0), Vector3.one);
                    b.Box(new Vector3(0, 0.011f, 0), new Vector3(0.17f, 0.022f, 0.25f), 6);
                    b.Box(new Vector3(-0.045f, 0.0225f, 0.03f), new Vector3(0.035f, 0.002f, 0.13f), 2);
                    for (int k = 0; k < 4; k++) b.Box(new Vector3(0.078f, 0.0225f, -0.09f + k * 0.06f), new Vector3(0.012f, 0.002f, 0.003f), 12);
                    break;
                case 3:     // 주판: abacus
                    b.Box(new Vector3(0, 0.012f, 0.06f), new Vector3(0.30f, 0.024f, 0.012f), 0);
                    b.Box(new Vector3(0, 0.012f, -0.06f), new Vector3(0.30f, 0.024f, 0.012f), 0);
                    b.Box(new Vector3(0.15f, 0.012f, 0), new Vector3(0.012f, 0.024f, 0.132f), 0);
                    b.Box(new Vector3(-0.15f, 0.012f, 0), new Vector3(0.012f, 0.024f, 0.132f), 0);
                    b.Box(new Vector3(0, 0.012f, 0.025f), new Vector3(0.29f, 0.02f, 0.008f), 0);
                    for (int r = -3; r <= 3; r++)
                    {
                        float x = r * 0.04f;
                        b.At(Vector3.zero);
                        b.Box(new Vector3(x, 0.014f, 0), new Vector3(0.004f, 0.004f, 0.12f), 1);
                        for (int k = 0; k < 5; k++)
                        {
                            float z = k == 4 ? 0.043f : -0.047f + k * 0.0125f + ((r + k) % 2 == 0 ? 0.008f : 0f);
                            b.At(new Vector3(x, 0.014f, z), new Vector3(90, 0, 0), Vector3.one);
                            b.Lathe(9, 6, 0, -0.006f, 0.011f, 0, 0, 0.006f);
                        }
                    }
                    break;
                case 4:     // 등잔: oil lamp on its stand
                    b.Lathe(0, 12, 0, 0, 0.065f, 0, 0.065f, 0.012f, 0.02f, 0.022f, 0.013f, 0.03f, 0.013f, 0.21f, 0.03f, 0.225f, 0, 0.225f);
                    b.Lathe(4, 12, 0, 0.225f, 0.05f, 0.235f, 0.058f, 0.25f, 0.05f, 0.25f, 0, 0.238f);
                    b.Lathe(11, 6, 0, 0.243f, 0.008f, 0.255f, 0.004f, 0.275f, 0, 0.285f);
                    break;
                case 5:     // 짚신: a pair of straw shoes
                    for (int k = 0; k < 2; k++)
                    {
                        float sx = k == 0 ? -0.062f : 0.062f, turn = k == 0 ? -8f : 10f;
                        b.At(new Vector3(sx, 0, 0), new Vector3(0, turn, 0), new Vector3(0.42f, 1f, 1f));
                        b.Lathe(5, 12, 0, 0, 0.12f, 0, 0.12f, 0.018f, 0, 0.018f);
                        b.At(new Vector3(sx, 0, 0), new Vector3(0, turn, 0), Vector3.one);
                        b.Box(new Vector3(0.042f, 0.035f, 0.035f), new Vector3(0.008f, 0.05f, 0.012f), 5);
                        b.Box(new Vector3(-0.042f, 0.035f, 0.035f), new Vector3(0.008f, 0.05f, 0.012f), 5);
                        b.Box(new Vector3(0, 0.058f, 0.035f), new Vector3(0.092f, 0.008f, 0.012f), 5);
                        b.Box(new Vector3(0, 0.03f, -0.112f), new Vector3(0.06f, 0.045f, 0.008f), 5);
                        b.Box(new Vector3(0, 0.02f, 0.085f), new Vector3(0.012f, 0.012f, 0.09f), 5);
                    }
                    break;
                case 6:     // 보따리: knotted cloth bundle
                    b.Lathe(7, 14, 0, 0, 0.09f, 0.005f, 0.15f, 0.05f, 0.16f, 0.10f, 0.12f, 0.155f, 0.05f, 0.185f, 0, 0.19f);
                    b.At(new Vector3(0, 0.18f, 0), new Vector3(0, 0, 38), Vector3.one);
                    b.Box(new Vector3(0, 0.035f, 0), new Vector3(0.035f, 0.08f, 0.05f), 7);
                    b.At(new Vector3(0, 0.18f, 0), new Vector3(0, 0, -38), Vector3.one);
                    b.Box(new Vector3(0, 0.035f, 0), new Vector3(0.035f, 0.08f, 0.05f), 7);
                    break;
                case 7:     // 표주박: gourd bottle with a cord round the waist
                    b.Lathe(8, 14, 0, 0, 0.05f, 0.005f, 0.078f, 0.05f, 0.072f, 0.10f, 0.036f, 0.135f, 0.046f, 0.165f, 0.04f, 0.20f,
                        0.015f, 0.225f, 0.013f, 0.245f, 0, 0.245f);
                    b.Lathe(0, 8, 0, 0.245f, 0.011f, 0.245f, 0.011f, 0.265f, 0, 0.265f);
                    b.Lathe(12, 10, 0.036f, 0.128f, 0.043f, 0.135f, 0.036f, 0.142f);
                    break;
                case 8:     // 갓: horsehair hat
                    b.Lathe(9, 22, 0, 0.002f, 0.21f, 0, 0.212f, 0.006f, 0.075f, 0.014f);
                    b.Lathe(9, 16, 0.075f, 0.014f, 0.07f, 0.12f, 0, 0.122f);
                    b.Lathe(3, 16, 0.0755f, 0.016f, 0.0745f, 0.032f);
                    break;
                case 9:     // 엽전 꾸러미: coins on a cord
                    b.Box(new Vector3(0, 0.018f, 0), new Vector3(0.19f, 0.004f, 0.004f), 12);
                    b.Box(new Vector3(0.1f, 0.012f, 0.012f), new Vector3(0.004f, 0.004f, 0.04f), 12);
                    b.At(new Vector3(-0.055f, 0.018f, 0), new Vector3(0, 0, -90), Vector3.one);
                    for (int k = 0; k < 12; k++)
                    {
                        float y = k * 0.009f;
                        b.Lathe(13, 10, 0.004f, y, 0.018f, y, 0.018f, y + 0.005f, 0.004f, y + 0.005f);
                    }
                    break;
                case 10:    // 놋그릇: lidded brass bowl
                    b.Lathe(4, 18, 0, 0, 0.036f, 0, 0.04f, 0.008f, 0.072f, 0.03f, 0.08f, 0.07f, 0.074f, 0.076f, 0.06f, 0.09f,
                        0.022f, 0.104f, 0.012f, 0.118f, 0.016f, 0.128f, 0, 0.13f);
                    break;
                default:    // 부채: half-open folding fan
                    for (int k = -5; k <= 5; k++)
                    {
                        float lift = (k + 5) * 0.0009f;
                        b.At(new Vector3(0, 0.004f + lift, -0.11f), new Vector3(0, k * 11f, 0), Vector3.one);
                        b.Box(new Vector3(0, 0, 0.135f), new Vector3(0.03f, 0.002f, 0.17f), 2);
                        b.Box(new Vector3(0, 0.0015f, 0.11f), new Vector3(0.004f, 0.002f, 0.22f), 0);
                    }
                    break;
            }
            return b.Build("Dusk Prop " + DuskLiarContent.ItemName(kind), out mats);
        }

        /// <summary>Small mesh assembler: boxes and lathed profiles, one submesh per palette index.</summary>
        sealed class PartBuilder
        {
            readonly List<Vector3> vertices = new();
            readonly List<int> keys = new();
            readonly List<List<int>> triangles = new();
            Matrix4x4 matrix = Matrix4x4.identity;

            public void At(Vector3 position) => matrix = Matrix4x4.Translate(position);
            public void At(Vector3 position, Vector3 euler, Vector3 scale) => matrix = Matrix4x4.TRS(position, Quaternion.Euler(euler), scale);

            List<int> Tris(int mat)
            {
                int i = keys.IndexOf(mat);
                if (i < 0) { keys.Add(mat); triangles.Add(new List<int>()); i = keys.Count - 1; }
                return triangles[i];
            }

            int Add(Vector3 p)
            {
                vertices.Add(matrix.MultiplyPoint3x4(p));
                return vertices.Count - 1;
            }

            public void Box(Vector3 centre, Vector3 size, int mat)
            {
                var tris = Tris(mat);
                Vector3 h = size * 0.5f;
                for (int axis = 0; axis < 3; axis++)
                {
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Vector3 n = Vector3.zero, u = Vector3.zero, w = Vector3.zero;
                        n[axis] = h[axis] * sign;
                        u[(axis + 1) % 3] = h[(axis + 1) % 3];
                        w[(axis + 2) % 3] = h[(axis + 2) % 3];
                        int a = Add(centre + n - u - w), b = Add(centre + n + u - w), c = Add(centre + n + u + w), d = Add(centre + n - u + w);
                        if (sign > 0) { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
                        else { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(a); tris.Add(d); tris.Add(c); }
                    }
                }
            }

            /// <summary>Profile as radius, height pairs running from the bottom outward and up; faces look outward.</summary>
            public void Lathe(int mat, int segments, params float[] profile)
            {
                var tris = Tris(mat);
                int rings = profile.Length / 2, first = vertices.Count;
                for (int k = 0; k < rings; k++)
                {
                    for (int j = 0; j <= segments; j++)
                    {
                        float a = j * Mathf.PI * 2f / segments;
                        Add(new Vector3(profile[k * 2] * Mathf.Cos(a), profile[k * 2 + 1], profile[k * 2] * Mathf.Sin(a)));
                    }
                }
                for (int k = 0; k < rings - 1; k++)
                {
                    for (int j = 0; j < segments; j++)
                    {
                        int a = first + k * (segments + 1) + j, b = a + segments + 1, c = b + 1, d = a + 1;
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(a); tris.Add(c); tris.Add(d);
                    }
                }
            }

            public Mesh Build(string name, out int[] mats)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.subMeshCount = keys.Count;
                for (int i = 0; i < keys.Count; i++) mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mats = keys.ToArray();
                return mesh;
            }
        }
    }
}

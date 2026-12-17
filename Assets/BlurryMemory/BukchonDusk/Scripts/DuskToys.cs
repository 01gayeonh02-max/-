using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
    /// <summary>
    /// 골목의 놀잇감(2026-12-15 가연 요청). 규칙 판정과 무관한 자유 놀이다.
    /// F 로 잡고 F 로 놓는다(걸어 나가면 놓인다). 잡은 채로 마우스 왼쪽을 누르면 "치기"(다듬이·떡메·제기 …).
    /// 호스트는 거리와 간격, 번갈아 쳤는지만 보고 누가 무엇을 잡았는지와 놀잇감 값을 다섯 자리에 알린다(Dusk.Toy).
    /// 움직임과 소리는 각자 화면에서 그린다. 모형은 ArtSource/BukchonDusk/build_toys.py 가 만든다.
    /// </summary>
    public sealed class DuskToys : MonoBehaviour
    {
        // 새 종류는 끝에 붙인다(번호가 알림에 실린다)
        public enum Kind
        {
            Well, Mill, Field, Leaves, Quern, Gong, Lamp,
            Brazier, Cat, Scissors, Jars, Drum, Dadeumi, Tteok, Stove, Tuho, Seesaw, Swing, Laundry, Tug, Jegi, Top, Photo, Hoop, Kite, HandLamp, Elastic
        }

        public sealed class Toy
        {
            public Kind kind;
            public Transform root, a, b, c, d;
            public Transform[] many;
            public float value, aux, reach = 2.6f, spin, tick, rang = -10f, seen, last, fx = -10f, beatAt = -10f, timer;
            public int beats, who = -1, beatSeat = -1, combo, opened;
            public bool tap, beat, exact, found;
            public Vector3 home, from, to;
            public float idle, restAt;
            public Quaternion turn;
            public Transform[] more;
            public AudioSource voice;
            public Light glow;
            public Material[] lit;
        }

        public const float Cooldown = 0.2f, BeatCooldown = 0.07f;
        public static DuskToys Current { get; private set; }
        /// <summary>F 가 지금 놀잇감의 것인가(주울 물건이 손 닿는 데 있으면 줍기가 먼저다).</summary>
        public static bool TakesF => Current != null && Current.takes;
        public readonly List<Toy> Toys = new List<Toy>();
        /// <summary>자리마다 잡고 있는 놀잇감 번호(-1 없음).</summary>
        public readonly int[] User = { -1, -1, -1, -1, -1 };
        public int Target { get; private set; } = -1;
        public int Using => game != null && game.LocalSeat >= 0 ? User[game.LocalSeat] : -1;
        /// <summary>투호 힘 막대(0..1, 가운데가 맞는 자리).</summary>
        public float Meter => 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);

        DuskLiarGame game;
        DuskLiarStage stage;
        DuskPickGlow pickGlow;
        GameObject model;
        Material template;
        readonly Dictionary<string, Material> made = new Dictionary<string, Material>();
        Dictionary<string, Material> alley;
        Material water;
        readonly Dictionary<string, Transform[]> tools = new Dictionary<string, Transform[]>();
        readonly float[] sAt = new float[5], sBeatAt = new float[5], hitAt = { -10f, -10f, -10f, -10f, -10f };
        readonly Vector3[] lift = new Vector3[5];
        readonly bool[] lifted = new bool[5];
        readonly List<int> scratch = new List<int>();
        AudioClip gongClip, splashClip, knockClip, swishClip, drumClip, clackClip, croakClip;
        bool built, takes;
        float sendAt, askedAt, toastUntil;
        string toast;
        GUIStyle label, caption;
        RenderTexture snapTex;
        Camera snapCam;
        float snapAt = -100f;
        int snapPeople;

        void Awake()
        {
            Current = this;
            game = GetComponent<DuskLiarGame>();
        }

        void OnDestroy() { if (Current == this) Current = null; }

        // ------------------------------------------------------------------ 짓기
        void Build()
        {
            built = true;
            model = Resources.Load<GameObject>("DuskToys/Toys");
            if (model == null) return;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m != null && m.HasProperty("_BaseColor") && m.HasProperty("_Smoothness") && m.shader.name.Contains("Lit")) { template = m; break; }
            }
            if (template == null) return;
            gongClip = Tone("gong", 3.2f, (t, k) => (Mathf.Sin(t * 6.283f * 196f) * 0.5f + Mathf.Sin(t * 6.283f * 293f) * 0.28f + Mathf.Sin(t * 6.283f * 471f) * 0.16f * Mathf.Exp(-t * 3f)
                                                 + Mathf.Sin(t * 6.283f * 98f) * 0.3f) * Mathf.Exp(-t * 1.5f) * Mathf.Min(1f, t * 200f));
            splashClip = Tone("splash", 0.9f, (t, k) => Noise(k) * Mathf.Exp(-t * 5f) * (0.6f + 0.4f * Mathf.Sin(t * 60f)) * 0.7f);
            knockClip = Tone("knock", 0.12f, (t, k) => (Mathf.Sin(t * 6.283f * 180f) * 0.7f + Noise(k) * 0.3f) * Mathf.Exp(-t * 45f));
            swishClip = Tone("swish", 0.4f, (t, k) => Noise(k) * Mathf.Sin(Mathf.Clamp01(t / 0.4f) * Mathf.PI) * 0.35f);
            drumClip = Tone("drum", 0.7f, (t, k) => (Mathf.Sin(t * 6.283f * (95f - 30f * t)) * 0.9f + Noise(k) * 0.25f * Mathf.Exp(-t * 40f)) * Mathf.Exp(-t * 7f));
            clackClip = Tone("clack", 0.09f, (t, k) => (Mathf.Sin(t * 6.283f * 2300f) * 0.5f + Mathf.Sin(t * 6.283f * 3400f) * 0.3f + Noise(k) * 0.2f) * Mathf.Exp(-t * 60f));
            croakClip = Tone("croak", 0.5f, (t, k) => Mathf.Sin(t * 6.283f * 310f) * (Mathf.Sin(t * 6.283f * 28f) > 0f ? 1f : 0.1f) * Mathf.Sin(Mathf.Clamp01(t / 0.5f) * Mathf.PI) * 0.5f);

            Vector3 c = game.YardCenter;
            // 자리는 마당 한가운데에서 잰 것(spots.py 로 빈 터를 확인했다): 북쪽 터에 우물과 물레방아, 마당 귀퉁이에 맷돌·징, 선로 옆에 밭
            var well = Add(Kind.Well, c + new Vector3(4.8f, 0f, 7.0f), 0f, 2.9f);
            Part(well.root, "Well_Base", Vector3.zero);
            well.a = Part(well.root, "Well_Pulley", new Vector3(0f, 1.66f, 0f));
            well.b = Part(well.root, "Well_Bucket", new Vector3(0f, 0.56f, 0f));
            well.c = Part(well.root, "Toy_Rope", new Vector3(0f, 1.46f, 0f));
            Part(well.root, "Well_Trough", new Vector3(0f, 0f, -1.5f));
            well.d = Part(well.root, "Toy_WaterFlat", new Vector3(0f, 0.1f, -1.5f));
            Solid(well.root, new Vector3(0f, 0.45f, 0f), new Vector3(1.5f, 0.9f, 1.5f));
            Solid(well.root, new Vector3(0f, 0.2f, -1.5f), new Vector3(1.9f, 0.4f, 0.7f));

            var mill = Add(Kind.Mill, c + new Vector3(37f, 0f, 36.3f), 0f, 2.6f);      // 개울에 걸친 방앗간
            Part(mill.root, "Mill_Base", Vector3.zero);
            mill.a = Part(mill.root, "Mill_Wheel", new Vector3(0f, 1.05f, 0f));
            Solid(mill.root, new Vector3(0f, 0.6f, 0f), new Vector3(2.3f, 1.2f, 0.9f));

            var field = Add(Kind.Field, c + new Vector3(40f, 0f, 28f), 0f, 3.0f);      // 초가 앞 텃밭
            Part(field.root, "Field_Bed", Vector3.zero);
            field.many = new Transform[40];
            for (int i = 0; i < 20; i++)
            {
                var at = new Vector3(-1.2f + 0.6f * (i % 5), 0.15f, -0.48f + 0.32f * (i / 5));
                field.many[i] = Part(field.root, "Field_Sprout", at);
                field.many[20 + i] = Part(field.root, "Field_Crop", at);
                field.many[20 + i].localRotation = Quaternion.Euler(0f, i * 47f, 0f);
            }

            foreach (var at in new[] { new Vector3(-4.6f, 0f, -4.6f), new Vector3(9.2f, 0f, 7.4f), new Vector3(4.6f, 0f, -5.0f) })
            {
                var pile = Add(Kind.Leaves, c + at, at.x * 40f, 2.2f);
                pile.a = Part(pile.root, "Leaf_Pile", Vector3.zero);
                pile.value = 1f;
                pile.exact = true;
            }

            var quern = Add(Kind.Quern, c + new Vector3(4.3f, 0f, 4.2f), 0f, 2.2f);
            Part(quern.root, "Quern_Base", Vector3.zero);
            quern.a = Part(quern.root, "Quern_Top", new Vector3(0f, 0.33f, 0f));
            Solid(quern.root, new Vector3(0f, 0.25f, 0f), new Vector3(0.9f, 0.5f, 0.9f));

            var gong = Add(Kind.Gong, c + new Vector3(20.5f, 0f, 27.8f), 200f, 2.4f);      // 당산나무 옆 풍물 자리
            gong.tap = gong.exact = true;
            gong.voice.maxDistance = 60f;
            Part(gong.root, "Gong_Frame", Vector3.zero);
            gong.a = Part(gong.root, "Gong_Disc", new Vector3(0f, 1.68f, 0f));
            Part(gong.root, "Gong_Mallet", new Vector3(0.62f, 1.2f, 0f));

            foreach (var at in new[] { new Vector3(-0.9f, 0f, 5.3f), new Vector3(2.9f, 0f, 5.3f) })
            {
                var lamp = Add(Kind.Lamp, c + at, at.x < 0f ? 180f : 0f, 2.4f);
                lamp.tap = lamp.exact = true;
                Part(lamp.root, "Lamp_Post", Vector3.zero);
                lamp.a = Part(lamp.root, "Lamp_Shade", new Vector3(0.5f, 2.2f, 0f));
                Glow(lamp, lamp.a, new Vector3(0f, -0.33f, 0f), new Color(1f, 0.72f, 0.42f), 7f, "ToyLamp");
            }

            // ---- 둘째 묶음: 마당과 북쪽 터의 작은 것들
            var jars = Add(Kind.Jars, c + new Vector3(-5.0f, 0f, -0.5f), 90f, 2.6f);
            jars.tap = jars.exact = true;
            jars.many = new Transform[5];
            for (int i = 0; i < 5; i++)
            {
                Part(jars.root, "Jar", new Vector3(-1.2f + 0.6f * i, 0f, 0f)).localScale = Vector3.one * (0.8f + 0.1f * (i * 3 % 4));
                jars.many[i] = Part(jars.root, "Jar_Lid", new Vector3(-1.2f + 0.6f * i, 0.74f * (0.8f + 0.1f * (i * 3 % 4)), 0f));
            }
            jars.c = Part(jars.root, "Frog", Vector3.zero);
            jars.c.gameObject.SetActive(false);
            jars.opened = -1;
            jars.combo = Random.Range(0, 5);        // 개구리가 든 독(호스트만 안다)
            Solid(jars.root, new Vector3(0f, 0.35f, 0f), new Vector3(3.0f, 0.7f, 0.6f));

            var drum = Add(Kind.Drum, c + new Vector3(21.8f, 0f, 29.2f), 200f, 2.2f);
            drum.tap = drum.exact = true;
            drum.voice.maxDistance = 45f;
            drum.a = Part(drum.root, "Drum_Body", Vector3.zero);
            Solid(drum.root, new Vector3(0f, 0.6f, 0f), new Vector3(0.7f, 1.2f, 0.7f));

            var cat = Add(Kind.Cat, c + new Vector3(-4.9f, 0f, -3.1f), 100f, 1.9f);
            cat.home = cat.root.position;
            cat.a = Part(cat.root, "Cat", Vector3.zero);
            var perch = Part(transform, "Cat_Perch", Vector3.zero);
            perch.position = cat.home;

            var cart = Add(Kind.Scissors, c + new Vector3(5.8f, 0f, 24.2f), 200f, 2.2f);      // 마을 어귀의 엿장수
            cart.tap = cart.exact = true;
            Part(cart.root, "Yeot_Cart", Vector3.zero);
            cart.a = Part(cart.root, "Yeot_Scissors", new Vector3(0.3f, 0.98f, 0f));
            Solid(cart.root, new Vector3(0f, 0.45f, 0f), new Vector3(1.0f, 0.9f, 0.64f));

            var handLamp = Add(Kind.HandLamp, c + new Vector3(1.0f, 0f, 5.7f), 0f, 1.9f);
            handLamp.a = Part(handLamp.root, "Hand_Lamp", Vector3.zero);
            Glow(handLamp, handLamp.a, new Vector3(0.22f, 0.92f, 0f), new Color(1f, 0.72f, 0.42f), 6f, "ToyLamp");
            handLamp.value = 1f;

            var hoop = Add(Kind.Hoop, c + new Vector3(11.5f, 0f, 26.4f), 0f, 1.9f);
            hoop.a = Part(hoop.root, "Hoop", new Vector3(0f, 0.4f, 0f));
            hoop.seen = 1f;

            var top = Add(Kind.Top, c + new Vector3(12.6f, 0f, 25.0f), 0f, 1.9f);
            top.beat = true;
            top.a = Part(top.root, "Top", Vector3.zero);

            var jegi = Add(Kind.Jegi, c + new Vector3(13.9f, 0f, 25.4f), 0f, 1.9f);
            jegi.beat = jegi.exact = true;
            jegi.a = Part(jegi.root, "Jegi", Vector3.zero);

            // ---- 정류장 뒤 공터의 놀이마당(큰 것들)
            var seesaw = Add(Kind.Seesaw, c + new Vector3(10f, 0f, 23f), 0f, 2.8f);
            seesaw.beat = true;
            Part(seesaw.root, "Seesaw_Base", Vector3.zero);
            seesaw.a = Part(seesaw.root, "Seesaw_Board", new Vector3(0f, 0.42f, 0f));
            Solid(seesaw.root, new Vector3(0f, 0.25f, 0f), new Vector3(3.3f, 0.5f, 0.5f));      // 널을 뚫고 걸어 지나가지 못한다

            var swing = Add(Kind.Swing, c + new Vector3(12.4f, 0f, 30f), 0f, 2.6f);      // 당산나무 가지에 맨 그네
            swing.beat = true;
            Part(swing.root, "Swing_Frame", Vector3.zero);
            swing.a = Part(swing.root, "Swing_Seat", new Vector3(0f, 3.2f, 0f));

            var tuho = Add(Kind.Tuho, c + new Vector3(16.5f, 0f, 22.6f), 0f, 3.6f);
            tuho.beat = tuho.exact = true;
            Part(tuho.root, "Tuho_Pot", Vector3.zero);
            tuho.many = new Transform[8];
            for (int i = 0; i < 8; i++)
            {
                tuho.many[i] = Part(tuho.root, "Arrow", new Vector3(0f, 0.72f, 0f));
                tuho.many[i].localRotation = Quaternion.Euler(8f + i * 2f, i * 45f, 0f);
            }
            tuho.c = Part(transform, "Arrow", Vector3.zero);
            tuho.c.gameObject.SetActive(false);
            tuho.more = new Transform[6];      // 빗나가 바닥에 떨어진 화살
            for (int i = 0; i < 6; i++) { tuho.more[i] = Part(transform, "Arrow", Vector3.zero); tuho.more[i].gameObject.SetActive(false); }

            var laundry = Add(Kind.Laundry, c + new Vector3(17f, 0f, 34.4f), 0f, 3.4f);      // 개울가 빨래터
            laundry.beat = laundry.exact = true;
            Part(laundry.root, "Line_Posts", Vector3.zero);
            Part(laundry.root, "Basket", new Vector3(0f, 0f, 0.9f));
            laundry.a = Part(transform, "Sheet", Vector3.zero);

            var tug = Add(Kind.Tug, c + new Vector3(22.5f, 0f, 23.4f), 0f, 3.8f);
            tug.beat = tug.exact = true;
            tug.a = Part(tug.root, "Tug_Rope", new Vector3(0f, 0.05f, 0f));
            Part(tug.root, "Tug_Mark", Vector3.zero);
            Part(tug.root, "Tug_Mark", new Vector3(-1.2f, 0f, 0f));
            Part(tug.root, "Tug_Mark", new Vector3(1.2f, 0f, 0f));

            var elastic = Add(Kind.Elastic, c + new Vector3(9.5f, 0f, 27.4f), 0f, 3.0f);
            elastic.beat = elastic.exact = true;
            elastic.a = Part(transform, "Toy_Rope", Vector3.zero);

            var tteok = Add(Kind.Tteok, c + new Vector3(26f, 0f, 27.4f), 0f, 2.4f);      // 초가 마당
            tteok.beat = tteok.exact = true;
            Part(tteok.root, "Tteok_Stump", Vector3.zero);
            tteok.a = Part(tteok.root, "Dough", new Vector3(0f, 0.41f, 0f));
            Part(tteok.root, "Photo_Bench", new Vector3(0f, 0f, 1.3f)).localScale = new Vector3(0.6f, 0.7f, 1f);
            tteok.many = new Transform[6];
            for (int i = 0; i < 6; i++) tteok.many[i] = Part(tteok.root, "Cake", new Vector3(-0.5f + 0.2f * i, 0.33f, 1.3f));
            Solid(tteok.root, new Vector3(0f, 0.2f, 0f), new Vector3(0.8f, 0.4f, 0.8f));

            var dadeumi = Add(Kind.Dadeumi, c + new Vector3(21.2f, 0f, 34.8f), 0f, 2.2f);
            dadeumi.beat = dadeumi.exact = true;
            Part(dadeumi.root, "Dadeumi_Stone", Vector3.zero);
            dadeumi.b = Part(dadeumi.root, "Cloth", new Vector3(0f, 0.16f, 0f));

            var stove = Add(Kind.Stove, c + new Vector3(29f, 0f, 28.5f), 0f, 2.6f);      // 초가 부엌 앞(굴뚝이 처마 밑)
            Part(stove.root, "Stove", Vector3.zero);
            stove.a = Part(stove.root, "Pot_Lid", new Vector3(0f, 0.72f, 0f));
            stove.many = new Transform[6];
            for (int i = 0; i < 6; i++) stove.many[i] = Part(stove.root, "Puff", new Vector3(0f, 2.5f, 0.59f));
            Glow(stove, stove.root, new Vector3(0f, 0.25f, -0.7f), new Color(1f, 0.5f, 0.2f), 5f, "ToyEmber");
            Solid(stove.root, new Vector3(0f, 0.4f, 0.1f), new Vector3(1.2f, 0.8f, 1.3f));

            var brazier = Add(Kind.Brazier, c + new Vector3(18.6f, 0f, 30.6f), 0f, 2.4f);      // 나무 그늘의 평상
            brazier.a = Part(brazier.root, "Brazier", Vector3.zero);
            brazier.b = Part(brazier.root, "Potato", new Vector3(0.05f, 0.27f, 0.03f));
            Part(brazier.root, "Bench", new Vector3(0f, 0f, 1.7f));
            Glow(brazier, brazier.root, new Vector3(0f, 0.5f, 0f), new Color(1f, 0.45f, 0.18f), 6f, "ToyEmber");
            Solid(brazier.root, new Vector3(0f, 0.2f, 1.7f), new Vector3(2.0f, 0.4f, 1.4f));

            var photo = Add(Kind.Photo, c + new Vector3(8f, 0f, 31.5f), 90f, 2.2f);      // 떠돌이 사진사: 배경막을 세웠다
            photo.tap = photo.exact = true;
            Part(photo.root, "Camera_Tripod", Vector3.zero);
            Part(photo.root, "Photo_Bench", new Vector3(0f, 0f, -3.6f));
            Solid(Part(photo.root, "Place_Backdrop", new Vector3(0f, 0f, -4.9f)), new Vector3(0f, 1.2f, 0f), new Vector3(3.3f, 2.4f, 0.1f));
            photo.glow = Lamp(photo.root, new Vector3(0f, 1.7f, -0.4f), Color.white, 14f);

            var kite = Add(Kind.Kite, c + new Vector3(39.5f, 0f, 22.5f), 0f, 2.2f);      // 밭둑
            Part(kite.root, "Kite_Spool", Vector3.zero);
            kite.a = Part(transform, "Kite", Vector3.zero);
            kite.c = Part(transform, "Toy_Rope", Vector3.zero);
            Places(c);
            Neighbours();
            foreach (var toy in Toys) toy.last = toy.value;
        }

        /// <summary>놀잇감이 놓인 장소를 꾸민다(정류장 건너편 마을 어귀): 당산나무 공터, 초가 부엌, 개울가 빨래터와 방앗간, 텃밭.</summary>
        void Places(Vector3 c)
        {
            Solid(Deco("Town_Tree_Big", 16f, 29f, 20f), new Vector3(0f, 2f, 0f), new Vector3(0.9f, 4f, 0.9f));
            Deco("Place_Cairn", 17.9f, 26.8f);
            Solid(Deco("Place_Jangseung", 2.6f, 21.6f, 40f), new Vector3(0f, 1f, 0f), new Vector3(0.4f, 2f, 0.4f));
            Solid(Deco("Place_Jangseung", 5.0f, 22.9f, 55f, 0.92f), new Vector3(0f, 1f, 0f), new Vector3(0.4f, 2f, 0.4f));
            Deco("Place_Sotdae", 6.4f, 23.7f, 30f);
            Deco("Place_Banner", 19.3f, 25.7f, 20f);
            Deco("Place_Scarecrow", 42.3f, 29.6f, 200f);
            Deco("Place_Mat", 13.2f, 25.2f, 8f);
            Deco("Place_Mat", 26f, 27.9f, 0f);
            Solid(Deco("Town_Kitchen", 30f, 31.2f), new Vector3(0f, 1.3f, 0f), new Vector3(6.8f, 2.6f, 4.2f));
            Solid(Deco("Town_Shed", 40.6f, 33.6f), new Vector3(0f, 1.2f, 0f), new Vector3(4.4f, 2.4f, 3.2f));      // 방앗간
            Deco("Place_Steps", 24.5f, 37f);
            Deco("Place_WashStones", 18.6f, 35.8f, 10f);
            Deco("Place_WashStones", 15.2f, 35.9f, 170f);
            Deco("Place_Haystack", 34.2f, 32.2f);
            for (int i = -1; i < 9; i++) Deco("Place_Stream", 5f + 6f * i, 37f);      // 담 밖에서 흘러와 담 밖으로 나간다(양 끝은 수구)
            {      // 물은 끝에서 끝까지 한 장(이음매 없음), 무늬는 1.6m 마다 되풀이
                var sheet = new GameObject("Stream water");
                sheet.transform.SetParent(transform, false);
                sheet.transform.position = c + new Vector3(0f, 0.03f, 37f);
                const float x0 = -4f, x1 = 56f, half = 1.22f, tile = 1.6f;
                var mesh = new Mesh { name = "Stream water" };
                mesh.vertices = new[] { new Vector3(x0, 0f, -half), new Vector3(x0, 0f, half), new Vector3(x1, 0f, half), new Vector3(x1, 0f, -half) };
                mesh.uv = new[] { new Vector2(x0 / tile, 0f), new Vector2(x0 / tile, 2f * half / tile), new Vector2(x1 / tile, 2f * half / tile), new Vector2(x1 / tile, 0f) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
                var drawn = sheet.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = Paint("ToyWater");
                drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var babble = Tone("stream", 2.5f, (t, k) => (Noise(k) + Noise(k / 2) + Noise(k / 5) + Noise(k / 11)) * 0.11f * (0.8f + 0.2f * Mathf.Sin(t * 5.03f)));
            foreach (float x in new[] { 12f, 32f })
            {
                var sound = Deco("Stream sound", x, 37f).gameObject.AddComponent<AudioSource>();
                sound.clip = babble; sound.loop = true; sound.spatialBlend = 1f; sound.rolloffMode = AudioRolloffMode.Linear; sound.minDistance = 2f; sound.maxDistance = 14f; sound.volume = 0.55f;
                sound.time = x * 0.05f;
                sound.Play();
            }
            foreach (var f in new[] { new Vector3(25.5f, 0f, 24.8f), new Vector3(28.5f, 0f, 24.8f), new Vector3(34.5f, 0f, 24.8f), new Vector3(36f, 90f, 26.3f), new Vector3(36f, 90f, 29.3f), new Vector3(36f, 90f, 32.3f),
                                      new Vector3(34.5f, 0f, 33.8f), new Vector3(31.5f, 0f, 33.8f), new Vector3(28.5f, 0f, 33.8f) })
                Solid(Deco("Place_Fence", f.x, f.z, f.y), new Vector3(0f, 0.55f, 0f), new Vector3(3f, 1.1f, 0.15f));
            // 흙길: 정류장 → 당산나무 → 초가, 나무 → 빨래터
            foreach (var p in new[] { new Vector4(4.4f, 21.6f, 55f, 3.0f), new Vector4(8.6f, 24.4f, 58f, 3.0f), new Vector4(12.6f, 26.6f, 60f, 2.6f), new Vector4(22.2f, 28f, 95f, 3.6f), new Vector4(17f, 32.6f, 0f, 2.2f), new Vector4(30.5f, 34.8f, 90f, 5f), new Vector4(38.5f, 31.5f, 20f, 3f), new Vector4(31.5f, 22.6f, 0f, 2.6f) })
                Deco("Place_Path", p.x, p.y, p.z, 1f).localScale = new Vector3(0.9f, 1f, p.w);
            Deco("Place_Path", 16f, 28.6f).localScale = new Vector3(4.6f, 1f, 4.2f);
            var trees = new[] { 3f, 34.2f, 12.6f, 33.4f, 27f, 35.2f, 43.3f, 31.6f, 42.5f, 25f, 26f, 18.6f, 4f, 40.6f, 14f, 41f, 22f, 42f, 31f, 41f, 38f, 40.4f, 41.5f, 17f };
            for (int i = 0; i < trees.Length; i += 2)
                Solid(Deco(i % 3 == 0 ? "Town_Tree_Wide" : "Town_Tree", trees[i], trees[i + 1], i * 53f, 0.8f + 0.4f * (i * 3 % 5) / 4f), new Vector3(0f, 1.5f, 0f), new Vector3(0.5f, 3f, 0.5f));
        }

        /// <summary>개울 건너와 동쪽 끝의 이웃집과 돌담: 빈 들판이 아니라 동네 안이 되게 둘러싼다.</summary>
        void Neighbours()
        {
            WaterWall(45f, 33f);
            WaterWall(1.5f, 28.4f);
            // 놀이마당 남쪽을 낮은 돌담으로 막아 선로 쪽 빈 땅과 가른다
            foreach (float x in new[] { 9f, 15f, 21f }) Solid(Deco("Town_Wall_Low_6", x, 20.6f), new Vector3(3f, 0.6f, 0f), new Vector3(6f, 1.2f, 0.66f));
            Solid(Deco("Town_Hanok_A", 10f, 44f), new Vector3(0f, 1.8f, 0f), new Vector3(9f, 3.6f, 6.7f));
            Solid(Deco("Town_Hanok_B", 22f, 44.5f), new Vector3(0f, 1.8f, 0f), new Vector3(9.5f, 3.6f, 6.7f));
            Solid(Deco("Town_Hanok_C", 33f, 44f), new Vector3(0f, 1.8f, 0f), new Vector3(7.5f, 3.6f, 5.9f));
            foreach (var w in new[] { new Vector4(-3.5f, 42.5f, 0f, 9f), new Vector4(14.1f, 42.5f, 0f, 4f), new Vector4(26.3f, 42.5f, 0f, 4f), new Vector4(36.4f, 42.5f, 0f, 9f),
                                      new Vector4(45f, 15f, -90f, 9f), new Vector4(45f, 24f, -90f, 9f) })
                Solid(Deco("Town_Wall_" + (int)w.w, w.x, w.y, w.z), new Vector3(w.w * 0.5f, 1.1f, 0f), new Vector3(w.w, 2.2f, 0.66f));
        }

        /// <summary>개울이 담을 지나는 곳: 담 한 토막(길이 to-from) + 수구 + 담 한 토막. 담은 z 로 뻗는다.</summary>
        void WaterWall(float x, float from)
        {
            var south = Deco("Town_Wall_9", x, from, -90f);
            south.localScale = new Vector3((35.6f - from) / 9f, 1f, 1f);
            Solid(south, new Vector3(4.5f, 1.1f, 0f), new Vector3(9f, 2.2f, 0.66f));
            Solid(Deco("Town_WaterGate", x, 35.6f, -90f), new Vector3(1.4f, 1.1f, 0f), new Vector3(2.8f, 2.2f, 0.66f));
            Solid(Deco("Town_Wall_4", x, 38.4f, -90f), new Vector3(2f, 1.1f, 0f), new Vector3(4.1f, 2.2f, 0.66f));
        }

        /// <summary>꾸밈 하나를 마당 가운데에서 잰 (x, z)에 둔다.</summary>
        Transform Deco(string name, float x, float z, float yaw = 0f, float scale = 1f)
        {
            Vector3 at = game.YardCenter + new Vector3(x, 0f, z);
            if (Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y < at.y + 0.3f) at.y = hit.point.y;
            var part = Part(transform, name, Vector3.zero);
            part.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            part.localScale = Vector3.one * scale;
            return part;
        }

        Light Lamp(Transform parent, Vector3 at, Color colour, float range)
        {
            var glow = new GameObject("Toy light").AddComponent<Light>();
            glow.transform.SetParent(parent, false);
            glow.transform.localPosition = at;
            glow.type = LightType.Point;
            glow.color = colour;
            glow.range = range;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
            return glow;
        }

        /// <summary>빛 하나와, parts 아래에서 이름이 prefix 로 시작하는 재질(이 놀잇감만의 사본)을 켜고 끌 수 있게 묶는다.</summary>
        void Glow(Toy toy, Transform parent, Vector3 at, Color colour, float range, string prefix)
        {
            var shades = new List<Material>();
            foreach (var r in toy.root.GetComponentsInChildren<Renderer>())
            {
                bool any = false;
                foreach (var shared in r.sharedMaterials) any |= shared != null && shared.name.StartsWith(prefix);
                if (!any) continue;
                var mats = r.materials;
                foreach (var m in mats) if (m.name.StartsWith(prefix)) shades.Add(m);
                r.materials = mats;
            }
            toy.lit = shades.ToArray();
            toy.glow = Lamp(parent, at, colour, range);
        }

        void Shine(Toy toy, float amount, float light)
        {
            if (toy.glow != null) toy.glow.intensity = light;
            if (toy.lit == null) return;
            foreach (var m in toy.lit)
            {
                if (amount > 0.01f) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
                Color own = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", own * amount);
            }
        }

        Toy Add(Kind kind, Vector3 at, float yaw, float reach)
        {
            if (Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore)) at.y = hit.point.y;
            var root = new GameObject("Toy " + kind).transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            var toy = new Toy { kind = kind, root = root, reach = reach, home = at, turn = Quaternion.Euler(0f, yaw, 0f) };
            toy.voice = root.gameObject.AddComponent<AudioSource>();
            toy.voice.playOnAwake = false;
            toy.voice.spatialBlend = 1f;
            toy.voice.rolloffMode = AudioRolloffMode.Linear;
            toy.voice.minDistance = 2f;
            toy.voice.maxDistance = 22f;
            Toys.Add(toy);
            return toy;
        }

        /// <summary>모형의 한 부품을 parent 아래 at 에 둔다. 돌려주는 것은 내가 움직이는 축. 부품은 그 아래에서 (블렌더 x, z, y) = (x, y, z) 로 선다.</summary>
        Transform Part(Transform parent, string name, Vector3 at)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = at;
            var source = model.transform.Find(name);
            if (source == null) return pivot;
            var mesh = Instantiate(source.gameObject, pivot, false);
            mesh.transform.localPosition = Vector3.zero;
            mesh.transform.localRotation = Quaternion.identity;     // 들여온 180도(앞뒤가 뒤집힘)를 지운다
            foreach (var col in mesh.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var r in mesh.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = Paint(mats[i] != null ? mats[i].name : "Toy");
                r.sharedMaterials = mats;
            }
            return pivot;
        }

        void Solid(Transform root, Vector3 centre, Vector3 size)
        {
            var box = root.gameObject.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
        }

        Material Paint(string name)
        {
            if (made.TryGetValue(name, out var m)) return m;
            m = Skin(name);
            if (m != null) return made[name] = m;
            m = new Material(template) { name = name };
            foreach (var map in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
                if (m.HasProperty(map)) m.SetTexture(map, null);
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            Color colour = new Color(0.5f, 0.5f, 0.5f);
            float metal = 0f, smooth = 0.06f;      // 번들거리지 않게
            if (name.StartsWith("ToyStone")) colour = new Color(0.42f, 0.41f, 0.38f);
            else if (name.StartsWith("ToyWood")) { colour = new Color(0.33f, 0.20f, 0.11f); smooth = 0.3f; }
            else if (name.StartsWith("ToySeat")) { colour = new Color(0.45f, 0.29f, 0.15f); smooth = 0.3f; }
            else if (name.StartsWith("ToyThatch")) colour = new Color(0.62f, 0.50f, 0.26f);
            else if (name.StartsWith("ToyWater")) { colour = Color.white; smooth = 0.3f; }
            else if (name.StartsWith("ToyDark")) colour = new Color(0.03f, 0.04f, 0.05f);
            else if (name.StartsWith("ToyMetal")) { colour = new Color(0.12f, 0.12f, 0.13f); metal = 0.5f; smooth = 0.22f; }
            else if (name.StartsWith("ToyBrass")) { colour = new Color(0.55f, 0.42f, 0.20f); metal = 0.6f; smooth = 0.3f; }
            else if (name.StartsWith("ToyBronze")) { colour = new Color(0.36f, 0.29f, 0.17f); metal = 0.45f; smooth = 0.18f; }
            else if (name.StartsWith("ToyRope")) colour = new Color(0.58f, 0.47f, 0.30f);
            else if (name.StartsWith("ToySoil")) colour = new Color(0.20f, 0.13f, 0.08f);
            else if (name.StartsWith("ToyLeafDry")) colour = new Color(0.62f, 0.40f, 0.12f);
            else if (name.StartsWith("ToyLeafRed")) colour = new Color(0.55f, 0.18f, 0.08f);
            else if (name.StartsWith("ToyLeaf")) colour = new Color(0.22f, 0.46f, 0.16f);
            else if (name.StartsWith("ToyCabbage")) colour = new Color(0.66f, 0.80f, 0.45f);
            else if (name.StartsWith("ToyLampRed")) colour = new Color(0.70f, 0.12f, 0.10f);
            else if (name.StartsWith("ToyLampBlue")) colour = new Color(0.10f, 0.20f, 0.62f);
            else if (name.StartsWith("ToyEmber")) colour = new Color(0.85f, 0.30f, 0.08f);
            else if (name.StartsWith("ToyCat")) colour = new Color(0.78f, 0.52f, 0.22f);
            else if (name.StartsWith("ToyOnggi")) { colour = new Color(0.20f, 0.10f, 0.07f); smooth = 0.6f; }
            else if (name.StartsWith("ToySkin")) colour = new Color(0.86f, 0.80f, 0.66f);
            else if (name.StartsWith("ToyWhite")) colour = new Color(0.90f, 0.88f, 0.82f);
            else if (name.StartsWith("ToyClay")) colour = new Color(0.55f, 0.42f, 0.28f);
            else if (name.StartsWith("ToySmoke")) colour = new Color(0.62f, 0.62f, 0.64f);
            else if (name.StartsWith("ToyRed")) colour = new Color(0.66f, 0.13f, 0.10f);
            else if (name.StartsWith("ToyBlue")) colour = new Color(0.12f, 0.22f, 0.58f);
            else if (name.StartsWith("ToyFrog")) colour = new Color(0.25f, 0.55f, 0.18f);
            else if (name.StartsWith("ToyPotato")) colour = new Color(0.42f, 0.20f, 0.16f);
            else if (name.StartsWith("ToySand")) colour = new Color(0.50f, 0.41f, 0.28f);
            else if (name.StartsWith("ToyGrass")) colour = new Color(0.17f, 0.19f, 0.10f);
            else if (name.StartsWith("ToyCanopy")) colour = new Color(0.13f, 0.21f, 0.10f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (name.StartsWith("ToyWater") && m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", WaterTexture()); water = m; }
            return made[name] = m;
        }

        /// <summary>흐르는 물: 물길 방향으로 긴 밝은 줄무늬(이어 붙여도 틈이 안 보이게 만든다). Update 가 옆으로 민다.</summary>
        static Texture2D WaterTexture()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "Toy water" };
            var px = new Color[n * n];
            System.Func<float, float, float> f = (x, y) => Mathf.PerlinNoise(x * 0.035f + 3f, y * 0.22f + 7f) * 0.7f + Mathf.PerlinNoise(x * 0.11f + 31f, y * 0.5f + 5f) * 0.3f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float value = Mathf.Lerp(Mathf.Lerp(f(x, y), f(x - n, y), u), Mathf.Lerp(f(x, y - n), f(x - n, y - n), u), v);
                    float streak = Mathf.Pow(Mathf.Clamp01((value - 0.42f) * 3.2f), 2f);
                    px[y * n + x] = Color.Lerp(new Color(0.06f, 0.10f, 0.11f), new Color(0.40f, 0.48f, 0.47f), streak);
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>골목이 쓰는 재질(나무·돌·흙·회벽·기와 …)을 그대로, 또는 색만 바꿔 쓴다. 놀잇감이 골목과 같은 질감이 되게.</summary>
        Material Skin(string name)
        {
            if (alley == null)
            {
                alley = new Dictionary<string, Material>();
                foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    if (!r.transform.IsChildOf(transform))      // 내가 방금 놓은 부품의 임시 재질은 골목 것이 아니다
                    foreach (var shared in r.sharedMaterials)
                        if (shared != null && !alley.ContainsKey(shared.name)) alley[shared.name] = shared;
            }
            if (alley.TryGetValue(name, out var same)) return same;
            string from = null;
            Color tint = Color.clear;
            float smooth = -1f;
            if (name.StartsWith("ToyWood")) from = "TimberDark";
            else if (name.StartsWith("ToySeat")) from = "Timber";
            else if (name.StartsWith("ToyStone")) from = "Granite";
            else if (name.StartsWith("ToyThatch")) { from = "Plaster"; tint = new Color(0.72f, 0.58f, 0.32f); }
            else if (name.StartsWith("ToyRope")) { from = "Timber"; tint = new Color(0.75f, 0.62f, 0.42f); }
            else if (name.StartsWith("ToySoil")) { from = "Earth"; tint = new Color(0.45f, 0.36f, 0.30f); }
            else if (name.StartsWith("ToySand")) { from = "Earth"; tint = new Color(1f, 0.95f, 0.86f); }
            else if (name.StartsWith("ToyClay")) { from = "Plaster"; tint = new Color(0.80f, 0.68f, 0.52f); }
            else if (name.StartsWith("ToyWhite")) { from = "Plaster"; tint = new Color(0.95f, 0.93f, 0.88f); }
            else if (name.StartsWith("ToyOnggi")) { from = "Plaster"; tint = new Color(0.24f, 0.12f, 0.08f); smooth = 0.4f; }      // 옹기는 검붉은 갈색(돌 질감을 쓰면 푸르게 나온다)
            else if (name.StartsWith("ToyDark")) from = "Iron";
            else if (name.StartsWith("ToyLampRed")) { from = "Plaster"; tint = new Color(0.70f, 0.12f, 0.10f); }
            else if (name.StartsWith("ToyLampBlue")) { from = "Plaster"; tint = new Color(0.10f, 0.20f, 0.62f); }
            else if (name.StartsWith("ToyRed")) { from = "Plaster"; tint = new Color(0.60f, 0.14f, 0.11f); }
            else if (name.StartsWith("ToyBlue")) { from = "Plaster"; tint = new Color(0.13f, 0.21f, 0.50f); }
            else if (name.StartsWith("ToySkin")) { from = "Plaster"; tint = new Color(0.86f, 0.80f, 0.66f); }
            else if (name.StartsWith("ToyCat")) { from = "Plaster"; tint = new Color(0.78f, 0.52f, 0.22f); }
            else if (name.StartsWith("ToyLeafDry")) { from = "Plaster"; tint = new Color(0.62f, 0.40f, 0.12f); }
            else if (name.StartsWith("ToyLeafRed")) { from = "Plaster"; tint = new Color(0.55f, 0.18f, 0.08f); }
            else if (name.StartsWith("ToyLeaf")) { from = "Plaster"; tint = new Color(0.22f, 0.46f, 0.16f); }
            else if (name.StartsWith("ToyCabbage")) { from = "Plaster"; tint = new Color(0.66f, 0.80f, 0.45f); }
            else if (name.StartsWith("ToyFrog")) { from = "Plaster"; tint = new Color(0.25f, 0.55f, 0.18f); }
            else if (name.StartsWith("ToyPotato")) { from = "Plaster"; tint = new Color(0.42f, 0.20f, 0.16f); }
            if (from == null || !alley.TryGetValue(from, out var source)) return null;
            if (tint.a == 0f && smooth < 0f) return source;
            var copy = new Material(source) { name = name };
            if (tint.a > 0f && copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", tint);
            if (smooth >= 0f && copy.HasProperty("_Smoothness")) copy.SetFloat("_Smoothness", smooth);
            return copy;
        }

        static float Noise(int k) { unchecked { uint x = (uint)k * 747796405u + 2891336453u; x ^= x >> 16; x *= 2246822519u; x ^= x >> 13; return (x & 0xFFFF) / 32767.5f - 1f; } }

        static AudioClip Tone(string name, float seconds, System.Func<float, int, float> wave)
        {
            const int rate = 22050;
            var data = new float[(int)(seconds * rate)];
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(wave(i / (float)rate, i), -1f, 1f);
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------ 호스트
        internal void ServerReceive(int seat, FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte index);
            reader.ReadValueSafe(out byte action);
            reader.ReadValueSafe(out byte arg);
            if (seat < 0 || seat >= User.Length || !built) return;
            float now = Time.realtimeSinceStartup;
            if (action == 2)
            {
                if (now - sBeatAt[seat] < BeatCooldown - 0.02f || User[seat] < 0) return;
                sBeatAt[seat] = now;
                if (Beat(Toys[User[seat]], User[seat], seat, arg, now)) Broadcast();
                return;
            }
            if (now - sAt[seat] < Cooldown - 0.05f) return;
            sAt[seat] = now;
            if (action == 0) { if (User[seat] < 0) return; User[seat] = -1; Broadcast(); return; }
            if (index >= Toys.Count) return;
            var toy = Toys[index];
            if (!Body(seat, out Vector3 at) || Flat(at, toy.root.position) > toy.reach + 0.8f) return;
            if (toy.tap)
            {
                switch (toy.kind)
                {
                    case Kind.Lamp: toy.value = toy.value > 0.5f ? 0f : 1f; break;
                    case Kind.Jars:
                    {
                        int jar = Mathf.Clamp(Mathf.RoundToInt((toy.root.InverseTransformPoint(at).x + 1.2f) / 0.6f), 0, 4);
                        bool found = jar == toy.combo;
                        if (found) toy.combo = (toy.combo + Random.Range(1, 5)) % 5;      // 개구리는 다른 독으로 숨는다
                        toy.value += 1f;
                        toy.aux = jar + (found ? 10f : 0f);
                        break;
                    }
                    case Kind.Photo:
                    {
                        int n = 0;
                        for (int s = 0; s < User.Length; s++)
                            if (Body(s, out Vector3 p)) { Vector3 l = toy.root.InverseTransformPoint(p); if (l.z < -0.8f && l.z > -7f && Mathf.Abs(l.x) < 2.6f) n++; }
                        toy.value += 1f;
                        toy.aux = n;
                        break;
                    }
                    default: toy.value += 1f; break;
                }
            }
            else
            {
                if (toy.kind == Kind.Leaves && toy.value <= 0f) return;
                if (toy.kind == Kind.Laundry && toy.aux > 0.5f) return;
                if (toy.kind == Kind.Cat && toy.aux > 0.5f) return;
                if ((toy.kind == Kind.Hoop || toy.kind == Kind.HandLamp) && Count(index) > 0) return;      // 하나뿐인 것은 한 사람만
                if (toy.kind == Kind.Field && toy.value >= 1f) toy.value = 0f;      // 다 자란 밭을 다시 잡으면 거두고 새로 심는다
                User[seat] = index;
            }
            Broadcast();
        }

        /// <summary>잡은 채로 친 한 번(호스트). 받아들였으면 true.</summary>
        bool Beat(Toy toy, int index, int seat, int arg, float now)
        {
            if (!toy.beat) return false;
            float since = now - toy.beatAt;
            bool alternate = toy.beatSeat >= 0 && toy.beatSeat != seat && since < 1.3f;
            switch (toy.kind)
            {
                case Kind.Dadeumi: if (alternate) toy.value = Mathf.Min(1f, toy.value + 0.04f); break;
                case Kind.Tteok:
                    if (alternate) { toy.value += 0.07f; if (toy.value >= 1f) { toy.value = 0f; toy.aux = Mathf.Min(6f, toy.aux + 1f); } }
                    break;
                case Kind.Seesaw: if (alternate) toy.value = Mathf.Min(1f, toy.value + 0.15f); break;
                case Kind.Swing: if (since < 0.7f) return false; toy.value = Mathf.Min(1f, toy.value + 0.14f); break;
                case Kind.Top: if (since < 0.35f) return false; toy.value = Mathf.Min(1f, toy.value + 0.22f); break;
                case Kind.Laundry:
                    if (toy.aux > 0.5f || Count(index) < 2) return false;
                    if (toy.beatSeat >= 0 && toy.beatSeat != seat && since < 0.8f)
                    {
                        toy.value += 1f;
                        seat = -1;      // 다음 털기는 새로 둘이 맞춰야 한다
                        if (toy.value >= 3f)
                        {
                            toy.value = 0f; toy.aux = 1f; toy.timer = now + 60f;
                            for (int s = 0; s < User.Length; s++) if (User[s] == index) User[s] = -1;
                        }
                    }
                    break;
                case Kind.Tug:
                {
                    bool left = false, right = false;
                    for (int s = 0; s < User.Length; s++)
                        if (User[s] == index && Body(s, out Vector3 p)) { if (toy.root.InverseTransformPoint(p).x >= 0f) right = true; else left = true; }
                    if (!left || !right || !Body(seat, out Vector3 mine)) return false;
                    float side = toy.root.InverseTransformPoint(mine).x >= 0f ? 1f : -1f;
                    toy.value += side * 0.035f;
                    if (Mathf.Abs(toy.value) >= 1f) { toy.aux = Mathf.Floor(toy.aux / 2f) * 2f + 2f + (toy.value > 0f ? 1f : 0f); toy.value = 0f; }
                    break;
                }
                case Kind.Jegi:
                    if (toy.value < 1f || since > 1.6f) toy.value = 1f;
                    else if (since >= 0.55f) toy.value += 1f;
                    else return false;
                    toy.aux = Mathf.Max(toy.aux, toy.value);
                    break;
                case Kind.Tuho:
                {
                    if (since < 0.9f) return false;
                    bool hit = Mathf.Abs(arg / 255f - 0.5f) < 0.13f;
                    toy.aux = hit ? 1f : 0f;
                    if (hit) toy.value = toy.value >= 8f ? 1f : toy.value + 1f;
                    break;
                }
                case Kind.Elastic:
                {
                    Sorted(index, toy);
                    if (scratch.Count < 3 || seat == scratch[0] || seat == scratch[scratch.Count - 1] || since < 0.4f) return false;
                    toy.combo = since <= 1.5f ? toy.combo + 1 : 1;
                    toy.value = Mathf.Min(5f, toy.combo / 4);
                    break;
                }
            }
            toy.beatAt = now;
            toy.beatSeat = seat;
            toy.beats = (toy.beats + 1) & 0x7FFF;
            toy.who = seat < 0 ? toy.who : seat;
            OnBeat(toy, toy.who);
            return true;
        }

        void Broadcast()
        {
            sendAt = Time.realtimeSinceStartup;
            var writer = new FastBufferWriter(16 + Toys.Count * 11, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)Toys.Count);
                foreach (var toy in Toys)
                {
                    writer.WriteValueSafe(toy.value);
                    writer.WriteValueSafe(toy.aux);
                    writer.WriteValueSafe((ushort)toy.beats);
                    writer.WriteValueSafe((sbyte)toy.who);
                }
                for (int i = 0; i < User.Length; i++) writer.WriteValueSafe((sbyte)User[i]);
                for (int i = 0; i < DuskLiarGame.SeatCount; i++)
                    if (game.SeatTable[i].Occupied) game.ToClient(game.SeatTable[i].client, DuskLiarGame.MsgToy, writer, NetworkDelivery.ReliableSequenced);
            }
            finally { writer.Dispose(); }
        }

        internal void ClientReceive(FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte count);
            bool host = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out float value);
                reader.ReadValueSafe(out float aux);
                reader.ReadValueSafe(out ushort beats);
                reader.ReadValueSafe(out sbyte who);
                if (host || i >= Toys.Count) continue;
                var toy = Toys[i];
                if (toy.exact || Mathf.Abs(toy.value - value) > 0.06f) toy.value = value;
                if (toy.exact || toy.kind == Kind.Cat || toy.kind == Kind.Tteok || Mathf.Abs(toy.aux - aux) > 0.06f) { if (toy.kind != Kind.Gong) toy.aux = aux; }
                if (beats != toy.beats) { toy.beats = beats; toy.who = who; OnBeat(toy, who); }
            }
            for (int i = 0; i < User.Length; i++)
            {
                reader.ReadValueSafe(out sbyte user);
                if (!host) User[i] = user;
            }
        }

        /// <summary>놀잇감을 잡거나(on) 놓는다. 징·초롱 같은 것은 한 번 치기/켜기.</summary>
        public bool Request(int index, bool on) => Act(index, on ? 1 : 0, 0);

        /// <summary>잡고 있는 놀잇감을 한 번 친다(마우스 왼쪽).</summary>
        public bool Strike(int arg = 128) => Using >= 0 && Act(Using, 2, arg);

        bool Act(int index, int action, int arg)
        {
            if (game == null || game.LocalSeat < 0) return false;
            if (action != 2) askedAt = Time.realtimeSinceStartup;
            var writer = new FastBufferWriter(4, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)Mathf.Max(0, index));
                writer.WriteValueSafe((byte)action);
                writer.WriteValueSafe((byte)Mathf.Clamp(arg, 0, 255));
                return game.ToServer(DuskLiarGame.MsgToyUp, writer, NetworkDelivery.ReliableSequenced);
            }
            finally { writer.Dispose(); }
        }

        public int Find(Kind kind, int nth = 0)
        {
            for (int i = 0; i < Toys.Count; i++) if (Toys[i].kind == kind && nth-- == 0) return i;
            return -1;
        }

        Transform Player(int seat)
        {
            if (seat < 0 || seat >= DuskLiarGame.SeatCount || !game.SeatTable[seat].Occupied) return null;
            var player = game.PlayerOf(game.SeatTable[seat].client);
            return player != null ? player.transform : null;
        }

        bool Body(int seat, out Vector3 at)
        {
            var player = Player(seat);
            at = player != null ? player.position : default;
            return player != null;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        int Count(int index) { int n = 0; for (int i = 0; i < User.Length; i++) if (User[i] == index) n++; return n; }

        int First(int index) { for (int i = 0; i < User.Length; i++) if (User[i] == index) return i; return -1; }

        /// <summary>이 놀잇감을 잡은 자리들을 놀잇감의 x(왼쪽 → 오른쪽) 순으로 scratch 에 담는다.</summary>
        void Sorted(int index, Toy toy)
        {
            scratch.Clear();
            for (int i = 0; i < User.Length; i++) if (User[i] == index && Player(i) != null) scratch.Add(i);
            scratch.Sort((x, y) => toy.root.InverseTransformPoint(Player(x).position).x.CompareTo(toy.root.InverseTransformPoint(Player(y).position).x));
        }

        void Say(Toy toy, string text)
        {
            if (game.LocalSeat < 0 || !Body(game.LocalSeat, out Vector3 at) || Flat(at, toy.root.position) > 12f) return;
            toast = text;
            toastUntil = Time.realtimeSinceStartup + 2.6f;
        }

        /// <summary>누가 한 번 쳤다(모든 화면): 소리와 손짓.</summary>
        void OnBeat(Toy toy, int who)
        {
            float t = Time.time;
            toy.fx = t;
            if (who >= 0 && who < hitAt.Length) hitAt[who] = t;
            switch (toy.kind)
            {
                case Kind.Dadeumi: toy.voice.pitch = (toy.beats & 1) == 0 ? 1.5f : 1.25f; toy.voice.PlayOneShot(knockClip, 0.9f); break;
                case Kind.Tteok: toy.voice.pitch = 1f; toy.voice.PlayOneShot(who == First(Toys.IndexOf(toy)) ? drumClip : swishClip, 0.8f); break;
                case Kind.Seesaw: toy.voice.PlayOneShot(knockClip, 0.5f); break;
                case Kind.Swing: toy.voice.PlayOneShot(swishClip, 0.5f); break;
                case Kind.Top: toy.voice.PlayOneShot(clackClip, 0.7f); break;
                case Kind.Laundry: toy.voice.PlayOneShot(swishClip, 1f); break;
                case Kind.Tug: toy.voice.PlayOneShot(knockClip, 0.25f); break;
                case Kind.Jegi: toy.voice.PlayOneShot(clackClip, 0.5f); break;
                case Kind.Elastic: toy.voice.PlayOneShot(knockClip, 0.4f); break;
                case Kind.Tuho:
                    if (!toy.found && toy.c.gameObject.activeSelf) Settle(toy);      // 앞서 빗나간 화살이 아직 구르는 중이면 바로 눕힌다
                    toy.found = toy.aux > 0.5f;
                    toy.from = Body(who, out Vector3 p) ? p + Vector3.up * 1.4f : toy.root.position + Vector3.up * 1.4f;
                    {
                        Vector3 dir = toy.root.position - toy.from; dir.y = 0f;
                        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward;
                        int k = toy.beats;
                        float far = (k * 7 % 5) / 5f, wide = (k * 3 % 7) / 7f - 0.5f;
                        toy.to = toy.root.position + dir * (k % 3 == 0 ? -(0.4f + 0.4f * far) : 0.45f + 0.6f * far) + Vector3.Cross(Vector3.up, dir) * (wide * 0.9f) + Vector3.up * 0.012f;
                    }
                    toy.voice.PlayOneShot(swishClip, 0.5f);
                    break;
            }
        }

        // ------------------------------------------------------------------ 매 프레임
        void Update()
        {
            var net = NetworkManager.Singleton;
            if (game == null || net == null || !net.IsListening) return;
            if (!built) { if (game.LocalSeat < 0) return; Build(); }
            if (Toys.Count == 0) return;
            float dt = Time.deltaTime, now = Time.realtimeSinceStartup;
            if (water != null) water.SetTextureOffset("_BaseMap", new Vector2(-Time.time * 0.2f, 0f));      // 동쪽(방앗간 쪽)으로 흐른다

            if (net.IsServer)
            {
                bool changed = false, busy = false;
                for (int s = 0; s < User.Length; s++)
                {
                    if (User[s] < 0) continue;
                    busy = true;
                    var toy = Toys[User[s]];
                    bool follows = toy.kind == Kind.Hoop || toy.kind == Kind.HandLamp;      // 따라다니는 것은 멀어져도 놓지 않는다
                    if (!Body(s, out Vector3 at) || (!follows && Flat(at, toy.root.position) > toy.reach + 1.4f) || (toy.kind == Kind.Leaves && toy.value <= 0f)) { User[s] = -1; changed = true; }
                }
                for (int i = 0; i < Toys.Count; i++)
                {
                    var toy = Toys[i];
                    int n = Count(i);
                    switch (toy.kind)
                    {
                        case Kind.Jegi: if (toy.value > 0f && (n == 0 || now - toy.beatAt > 1.8f)) { toy.value = 0f; changed = true; } break;
                        case Kind.Laundry: if (toy.aux > 0.5f && now > toy.timer) { toy.aux = 0f; changed = true; } break;
                        case Kind.Elastic: if (toy.value > 0f && now - toy.beatAt > 2.2f) { toy.value = 0f; toy.combo = 0; changed = true; } break;
                        case Kind.Cat:
                            if (n > 0 && toy.value >= 1f)       // 충분히 쓰다듬었다: 한동안 따라다닌다
                            {
                                toy.aux = First(i) + 1; toy.timer = now + 12f; toy.value = 0f; changed = true;
                                for (int s = 0; s < User.Length; s++) if (User[s] == i) User[s] = -1;
                            }
                            else if (toy.aux > 0.5f && (now > toy.timer || Player((int)toy.aux - 1) == null)) { toy.aux = 0f; changed = true; }
                            break;
                    }
                }
                if (changed || (busy && now - sendAt > 0.5f)) Broadcast();
            }

            for (int s = 0; s < lift.Length; s++) lifted[s] = false;
            for (int i = 0; i < Toys.Count; i++) Simulate(Toys[i], i, Count(i), dt);
            Input(now);
            for (int s = 0; s < User.Length; s++) Hands(s);
        }

        /// <summary>빗나간 투호 화살이 누울 방향(던질 때마다 조금씩 다르다).</summary>
        static Quaternion Lying(Toy toy)
        {
            float yaw = toy.beats * 97f;
            return Quaternion.FromToRotation(Vector3.down, new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), -0.02f, Mathf.Cos(yaw * Mathf.Deg2Rad)).normalized);
        }

        /// <summary>날던 화살을 바닥에 눕혀 둔다(여섯 개까지, 넘치면 가장 오래된 것부터 치운다).</summary>
        void Settle(Toy toy)
        {
            Vector3 slide = toy.to - toy.from; slide.y = 0f; slide.Normalize();
            var arrow = toy.more[toy.combo++ % toy.more.Length];
            arrow.gameObject.SetActive(true);
            arrow.localScale = Vector3.one;
            arrow.SetPositionAndRotation(toy.to + slide * 0.3f, Lying(toy));
        }

        /// <summary>아무도 안 잡은 지 조금 지난 놀잇감을 천천히 처음 모습으로 돌린다. 모든 창이 같은 규칙으로 돌려서 따로 알릴 것이 없다.</summary>
        void Rest(Toy toy, float dt, float t)
        {
            switch (toy.kind)
            {
                case Kind.Tuho:      // 꽂힌 화살을 하나씩 거두고, 바닥의 화살을 치운다
                    if (toy.value > 0f && t - toy.restAt > 0.45f) { toy.restAt = t; toy.value = Mathf.Max(0f, Mathf.Round(toy.value) - 1f); }
                    foreach (var arrow in toy.more)
                        if (arrow.gameObject.activeSelf)
                        {
                            arrow.localScale = Vector3.MoveTowards(arrow.localScale, Vector3.zero, dt * 1.5f);
                            if (arrow.localScale.x <= 0.01f) arrow.gameObject.SetActive(false);
                        }
                    break;
                case Kind.Tteok:      // 떡판을 비운다
                    toy.value = Mathf.MoveTowards(toy.value, 0f, dt / 3f);
                    if (toy.aux > 0f && t - toy.restAt > 0.8f) { toy.restAt = t; toy.aux = Mathf.Max(0f, toy.aux - 1f); }
                    break;
                case Kind.Dadeumi: toy.value = Mathf.MoveTowards(toy.value, 0f, dt / 4f); break;      // 천이 다시 구겨진다
                case Kind.Laundry: if (toy.aux < 0.5f) toy.value = 0f; break;
                case Kind.Field: if (toy.idle > 40f) toy.value = Mathf.MoveTowards(toy.value, 0f, dt / 10f); break;
                case Kind.Hoop:
                case Kind.HandLamp:      // 들고 가서 버려 둔 것은 작아졌다가 제자리에 다시 나타난다
                    if (Flat(toy.root.position, toy.home) > 0.3f)
                    {
                        toy.root.localScale = Vector3.MoveTowards(toy.root.localScale, Vector3.zero, dt * 2.5f);
                        if (toy.root.localScale.x <= 0.01f) { toy.root.SetPositionAndRotation(toy.home, toy.turn); if (toy.kind == Kind.HandLamp) toy.value = 0f; }
                    }
                    else toy.root.localScale = Vector3.MoveTowards(toy.root.localScale, Vector3.one, dt * 2.5f);
                    break;
            }
        }

        void Simulate(Toy toy, int index, int n, float dt)
        {
            float t = Time.time;
            toy.idle = n > 0 ? 0f : toy.idle + dt;
            if (toy.idle > (toy.kind == Kind.Hoop || toy.kind == Kind.HandLamp ? 12f : 6f)) Rest(toy, dt, t);
            else if (toy.root.localScale.x < 1f) toy.root.localScale = Vector3.MoveTowards(toy.root.localScale, Vector3.one, dt * 3f);
            switch (toy.kind)
            {
                case Kind.Well:
                {
                    float before = toy.value;
                    if (n >= 2) toy.value += dt / 3.2f;
                    else if (n == 1) toy.value = toy.value > 0.34f ? toy.value - dt / 2f : Mathf.MoveTowards(toy.value, 0.28f + 0.04f * Mathf.Sin(t * 6f), dt / 3f);
                    else toy.value = Mathf.MoveTowards(toy.value, 0f, dt / 1.2f);
                    if (before < 1f && toy.value >= 1f) { toy.aux = 1f; toy.voice.PlayOneShot(splashClip, 0.9f); }      // 다 올라왔다: 구유에 붓는다
                    if (toy.value >= 1.3f) toy.value = 0f;
                    toy.aux = Mathf.MoveTowards(toy.aux, 0f, dt / 50f);
                    toy.seen = Mathf.MoveTowards(toy.seen, Mathf.Min(toy.value, 1f), dt * 1.4f);
                    if (n > 0 && toy.value < 1f && t - toy.tick > 0.42f) { toy.tick = t; toy.voice.PlayOneShot(knockClip, 0.25f); }
                    toy.a.localRotation = Quaternion.Euler(0f, 0f, toy.seen * 900f);
                    toy.b.localPosition = new Vector3(0f, Mathf.Lerp(0.56f, 1.40f, toy.seen), 0f);
                    toy.b.localRotation = Quaternion.Euler(toy.value >= 1f ? -65f * Mathf.Sin(Mathf.Clamp01((toy.value - 1f) / 0.3f) * Mathf.PI) : 0f, 0f, 0f);
                    toy.c.localScale = new Vector3(1f, Mathf.Max(0.02f, 1.46f - toy.b.localPosition.y), 1f);
                    toy.d.gameObject.SetActive(toy.aux > 0.02f);
                    toy.d.localPosition = new Vector3(0f, 0.10f + 0.22f * toy.aux, -1.5f);
                    break;
                }
                case Kind.Mill:
                case Kind.Quern:
                {
                    bool mill = toy.kind == Kind.Mill;
                    float want = n == 0 ? 0f : n == 1 ? (mill ? 80f : 70f) : (mill ? 190f : 170f);
                    toy.value = Mathf.MoveTowards(toy.value, want, dt * 160f);
                    float before = toy.spin;
                    toy.spin += toy.value * dt;
                    float step = mill ? 45f : 120f;
                    if (Mathf.Floor(before / step) != Mathf.Floor(toy.spin / step)) toy.voice.PlayOneShot(knockClip, mill ? 0.5f : 0.3f);
                    toy.a.localRotation = mill ? Quaternion.Euler(0f, 0f, toy.spin) : Quaternion.Euler(0f, toy.spin, 0f);
                    break;
                }
                case Kind.Field:
                {
                    if (n > 0) toy.value = Mathf.Min(1f, toy.value + dt * n / 26f);
                    if (n > 0 && t - toy.tick > 0.98f) { toy.tick = t; toy.voice.PlayOneShot(knockClip, 0.4f); }
                    for (int i = 0; i < 20; i++)
                    {
                        float at = (i * 7 % 20 + 1) / 21f * 0.5f;
                        float sprout = Mathf.Clamp01((toy.value - at) * 8f), crop = Mathf.Clamp01((toy.value - 0.5f - at) * 8f);
                        toy.many[i].localScale = Vector3.one * (crop > 0f ? 0f : sprout);
                        toy.many[20 + i].localScale = Vector3.one * crop;
                    }
                    break;
                }
                case Kind.Leaves:
                {
                    if (toy.value > 0f && n > 0)
                    {
                        toy.value -= dt * n / 5f;
                        if (toy.value <= 0f) toy.value = -0.001f;
                        if (t - toy.tick > 0.78f) { toy.tick = t; toy.voice.PlayOneShot(swishClip, 0.6f); }
                    }
                    else if (toy.value <= 0f) { toy.value -= dt / 45f; if (toy.value < -1f) toy.value = 1f; }      // 바람이 다시 쌓아 놓는다
                    toy.seen = Mathf.MoveTowards(toy.seen, toy.value > 0f ? 0.35f + 0.65f * toy.value : 0f, dt * 1.5f);
                    toy.a.localScale = new Vector3(toy.seen, Mathf.Max(0.001f, toy.seen), toy.seen);
                    break;
                }
                case Kind.Gong:
                {
                    if (toy.value != toy.aux) { toy.aux = toy.value; toy.rang = t; toy.voice.PlayOneShot(gongClip, 1f); }
                    float since = t - toy.rang;
                    toy.a.localRotation = Quaternion.Euler(since < 6f ? 16f * Mathf.Exp(-since * 1.1f) * Mathf.Sin(since * 7f) : 0f, 0f, 0f);
                    break;
                }
                case Kind.Lamp:
                case Kind.HandLamp:
                {
                    toy.seen = Mathf.MoveTowards(toy.seen, toy.value > 0.5f ? 1f : 0f, dt * 3f);
                    float flicker = 0.92f + 0.08f * Mathf.Sin(t * 9f + toy.home.x);
                    Shine(toy, 1.2f * toy.seen * flicker, 2.4f * toy.seen * flicker);
                    if (toy.kind == Kind.Lamp) { toy.a.localRotation = Quaternion.Euler(2.5f * Mathf.Sin(t * 1.3f + toy.home.x), 0f, 2f * Mathf.Sin(t * 1.7f)); break; }
                    var holder = Player(First(index));      // 손초롱: 든 사람 옆에서 따라다닌다
                    Vector3 want = toy.root.position;
                    if (holder != null) { want = holder.position + holder.forward * 0.5f + holder.right * 0.3f; want.y = holder.position.y + 0.22f; }
                    else if (Physics.Raycast(want + Vector3.up, Vector3.down, out var ground, 3f, ~0, QueryTriggerInteraction.Ignore)) want.y = Mathf.MoveTowards(want.y, ground.point.y, dt * 2f);
                    toy.root.position = Vector3.MoveTowards(toy.root.position, want, dt * 10f);
                    if (holder != null) toy.root.rotation = Quaternion.Slerp(toy.root.rotation, Quaternion.Euler(0f, holder.eulerAngles.y - 90f, 0f), dt * 6f);
                    break;
                }
                case Kind.Brazier:
                {
                    toy.value = n > 0 ? Mathf.Min(1f, toy.value + dt * n / 30f) : Mathf.Max(0f, toy.value - dt / 25f);
                    toy.seen = Mathf.MoveTowards(toy.seen, n > 0 ? Mathf.Clamp01(0.4f + 0.2f * n) : 0.15f, dt * 0.6f);
                    float flicker = 0.85f + 0.15f * Mathf.Sin(t * 11f) * Mathf.Sin(t * 3.7f);
                    Shine(toy, 0.6f + 2.4f * toy.seen * flicker, 2.2f * toy.seen * flicker);
                    if (toy.b.gameObject.activeSelf != toy.value >= 1f) { toy.b.gameObject.SetActive(toy.value >= 1f); if (toy.value >= 1f) Say(toy, "군고구마가 다 익었다!"); }
                    break;
                }
                case Kind.Cat:
                {
                    var friend = toy.aux > 0.5f ? Player((int)toy.aux - 1) : null;
                    Vector3 here = toy.root.position, want = friend != null ? friend.position : toy.home;
                    float far = Flat(here, want), stop = friend != null ? 1.0f : 0.03f;
                    bool walking = n == 0 && far > stop;
                    if (walking)
                    {
                        Vector3 step = want - here; step.y = 0f;
                        here += step.normalized * Mathf.Min(far - stop, (friend != null ? 2.6f : 1.3f) * dt);
                        toy.root.rotation = Quaternion.Slerp(toy.root.rotation, Quaternion.LookRotation(step.normalized), dt * 8f);
                    }
                    float ground = friend != null ? friend.position.y : toy.home.y;
                    here.y = Mathf.MoveTowards(here.y, ground + 0.55f * Mathf.Clamp01(1f - Flat(here, toy.home) / 0.5f), dt * 2.5f);
                    toy.root.position = here;
                    if (n > 0) toy.value = Mathf.Min(1.01f, toy.value + dt / 3f); else toy.value = Mathf.Max(0f, toy.value - dt / 4f);
                    if (n > 0 && t - toy.tick > 0.8f) { toy.tick = t; toy.voice.pitch = 0.6f; toy.voice.PlayOneShot(swishClip, 0.35f); }
                    toy.a.localRotation = n > 0 ? Quaternion.Euler(0f, 0f, 55f * Mathf.Sin(t * 2.6f) * toy.value) : Quaternion.identity;
                    toy.a.localPosition = new Vector3(0f, walking ? Mathf.Abs(Mathf.Sin(t * 11f)) * 0.035f : 0f, 0f);
                    break;
                }
                case Kind.Scissors:
                {
                    if (toy.value != toy.last) { toy.last = toy.value; toy.fx = t; toy.voice.PlayOneShot(clackClip, 1f); toy.voice.PlayOneShot(clackClip, 0.8f); }
                    float since = t - toy.fx;
                    toy.a.localRotation = Quaternion.Euler(-50f, 0f, 0f) * Quaternion.Euler(0f, 0f, 30f * Mathf.Sin(since * 38f) * Mathf.Exp(-since * 7f));
                    toy.a.localPosition = new Vector3(0.3f, 0.98f + 0.18f * Mathf.Exp(-since * 5f) * Mathf.Abs(Mathf.Sin(since * 12f)), 0f);
                    break;
                }
                case Kind.Jars:
                {
                    if (toy.value != toy.last)
                    {
                        toy.last = toy.value; toy.fx = t;
                        toy.opened = (int)toy.aux % 10; toy.found = toy.aux >= 10f;
                        toy.voice.PlayOneShot(knockClip, 0.6f);
                        if (toy.found) { toy.voice.PlayOneShot(croakClip, 1f); Say(toy, "개구리가 튀어나왔다!"); }
                    }
                    float since = t - toy.fx;
                    for (int i = 0; i < 5; i++)
                    {
                        float scale = 0.8f + 0.1f * (i * 3 % 4), up = i == toy.opened ? 0.3f * Mathf.Sin(Mathf.Clamp01(since / 1.8f) * Mathf.PI) : 0f;
                        toy.many[i].localPosition = new Vector3(-1.2f + 0.6f * i, 0.74f * scale + up, i == toy.opened ? -0.15f * Mathf.Sin(Mathf.Clamp01(since / 1.8f) * Mathf.PI) : 0f);
                    }
                    bool frog = toy.found && since < 4.5f && toy.opened >= 0;
                    if (toy.c.gameObject.activeSelf != frog) toy.c.gameObject.SetActive(frog);
                    if (frog)
                    {
                        float hop = Mathf.Clamp01((since - 0.3f) / 0.6f), again = Mathf.Clamp01((since - 2.2f) / 0.5f);
                        toy.c.localPosition = new Vector3(-1.2f + 0.6f * toy.opened, 0.7f * (1f - hop) + 0.5f * Mathf.Sin(hop * Mathf.PI) + 0.3f * Mathf.Sin(again * Mathf.PI), 0.9f * hop + 0.6f * again);
                    }
                    break;
                }
                case Kind.Drum:
                {
                    if (toy.value != toy.last) { toy.last = toy.value; toy.fx = t; toy.voice.PlayOneShot(drumClip, 1f); }
                    toy.a.localScale = Vector3.one * (1f + 0.04f * Mathf.Exp(-(t - toy.fx) * 9f));
                    break;
                }
                case Kind.Dadeumi:
                {
                    if (n == 0) toy.value = Mathf.Max(0f, toy.value - dt / 90f);
                    toy.b.localScale = new Vector3(1f + 0.25f * toy.value, 1f - 0.65f * toy.value, 1f + 0.15f * toy.value);
                    break;
                }
                case Kind.Tteok:
                {
                    float squish = Mathf.Exp(-(t - toy.fx) * 6f);
                    toy.a.localScale = new Vector3(1f + 0.25f * squish + 0.3f * toy.value, 1f - 0.45f * squish, 1f + 0.25f * squish + 0.3f * toy.value);
                    for (int i = 0; i < 6; i++) toy.many[i].gameObject.SetActive(i < Mathf.RoundToInt(toy.aux));
                    break;
                }
                case Kind.Stove:
                {
                    toy.value = n >= 2 ? Mathf.MoveTowards(toy.value, 1f, dt / 6f) : n == 1 ? Mathf.MoveTowards(toy.value, 0.4f, dt / 6f) : Mathf.Max(0f, toy.value - dt / 30f);
                    float flicker = 0.8f + 0.2f * Mathf.Sin(t * 13f) * Mathf.Sin(t * 4.1f);
                    Shine(toy, 3f * toy.value * flicker, 2.6f * toy.value * flicker);
                    toy.a.localPosition = new Vector3(0f, 0.72f + (toy.value > 0.9f ? 0.02f * Mathf.Abs(Mathf.Sin(t * 17f)) : 0f), 0f);
                    toy.a.localRotation = Quaternion.Euler(toy.value > 0.9f ? 3f * Mathf.Sin(t * 23f) : 0f, 0f, 0f);
                    if (toy.value > 0.9f && t - toy.tick > 0.35f) { toy.tick = t; toy.voice.PlayOneShot(clackClip, 0.15f); }
                    for (int i = 0; i < 6; i++)
                    {
                        float phase = Mathf.Repeat(t * 0.22f + i / 6f, 1f);
                        toy.many[i].localPosition = new Vector3(0.5f * phase * Mathf.Sin(i * 2.4f + t * 0.3f) + 0.6f * phase * phase, 2.45f + 3.8f * phase, 0.59f);
                        toy.many[i].localScale = Vector3.one * (toy.value < 0.05f ? 0f : toy.value * (0.8f + 2.2f * phase) * (1f - phase * 0.6f));
                    }
                    break;
                }
                case Kind.Tuho:
                {
                    for (int i = 0; i < 8; i++) toy.many[i].gameObject.SetActive(i < Mathf.RoundToInt(toy.value) - (t - toy.fx < 0.7f && toy.found ? 1 : 0));
                    float fly = (t - toy.fx) / 0.7f;
                    bool flying = fly >= 0f && fly < (toy.found ? 1f : 1.7f);
                    if (!flying && !toy.found && toy.c.gameObject.activeSelf) Settle(toy);      // 빗나간 화살은 바닥에 남는다
                    if (toy.c.gameObject.activeSelf != flying) toy.c.gameObject.SetActive(flying);
                    if (flying)
                    {
                        Vector3 to = toy.found ? toy.root.position + Vector3.up * 0.75f : toy.to;
                        float k = Mathf.Clamp01(fly);
                        Vector3 at = Vector3.Lerp(toy.from, to, k) + Vector3.up * (1.3f * Mathf.Sin(k * Mathf.PI));
                        Vector3 ahead = Vector3.Lerp(toy.from, to, k + 0.05f) + Vector3.up * (1.3f * Mathf.Sin((k + 0.05f) * Mathf.PI)) - at;
                        Quaternion turn = Quaternion.FromToRotation(Vector3.down, ahead.normalized);
                        if (fly > 1f)      // 땅에 닿아 한 번 튀고 구른다
                        {
                            float roll = (fly - 1f) / 0.7f;
                            Vector3 slide = to - toy.from; slide.y = 0f; slide.Normalize();
                            at = to + slide * (0.3f * roll) + Vector3.up * (0.16f * Mathf.Sin(roll * Mathf.PI));
                            turn = Quaternion.Slerp(turn, Lying(toy), Mathf.SmoothStep(0f, 1f, roll));
                        }
                        toy.c.SetPositionAndRotation(at, turn);
                        if (fly >= 1f && fly - dt / 0.7f < 1f) toy.voice.PlayOneShot(toy.found ? clackClip : knockClip, 0.9f);
                    }
                    break;
                }
                case Kind.Seesaw:
                {
                    toy.value = Mathf.Max(0f, toy.value - dt / (n >= 2 ? 16f : 2f));
                    float tilt;
                    if (n >= 2)
                    {
                        float before = toy.spin;
                        toy.spin += dt * 6.283f / 1.7f;
                        if (Mathf.Floor(before / Mathf.PI) != Mathf.Floor(toy.spin / Mathf.PI)) toy.voice.PlayOneShot(drumClip, 0.35f);
                        tilt = 13f * Mathf.Sin(toy.spin);
                    }
                    else if (n == 1 && Body(First(index), out Vector3 one)) tilt = toy.root.InverseTransformPoint(one).x >= 0f ? -13f : 13f;
                    else tilt = 0f;
                    toy.seen = Mathf.MoveTowards(toy.seen, tilt, dt * (n >= 2 ? 200f : 40f));
                    toy.a.localRotation = Quaternion.Euler(0f, 0f, toy.seen);
                    for (int s = 0; s < User.Length; s++)
                    {
                        if (User[s] != index || !Body(s, out Vector3 p)) continue;
                        float side = toy.root.InverseTransformPoint(p).x >= 0f ? 1f : -1f;
                        float end = 0.47f + 1.5f * Mathf.Sin(toy.seen * Mathf.Deg2Rad) * side;      // 널 윗면
                        float jump = n >= 2 ? (0.25f + 1.3f * toy.value) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(toy.spin) * side), 0.8f) : 0f;
                        lift[s] = toy.root.TransformPoint(side * 1.5f * Mathf.Cos(toy.seen * Mathf.Deg2Rad), end + jump, 0f) - p;
                        lifted[s] = true;
                    }
                    break;
                }
                case Kind.Swing:
                {
                    toy.value = Mathf.Max(0f, toy.value - dt / (n > 0 ? 25f : 4f));
                    toy.spin += dt * 6.283f / 2.6f;
                    toy.a.localRotation = Quaternion.Euler(38f * toy.value * Mathf.Sin(toy.spin), 0f, 0f);
                    int rider = First(index);
                    if (rider >= 0 && Body(rider, out Vector3 p)) { lift[rider] = toy.a.TransformPoint(0f, -2.58f, 0f) - p; lifted[rider] = true; }
                    break;
                }
                case Kind.Laundry:
                {
                    Sorted(index, toy);
                    bool hung = toy.aux > 0.5f, held = !hung && scratch.Count >= 2;
                    if (toy.a.gameObject.activeSelf != (hung || held)) toy.a.gameObject.SetActive(hung || held);
                    if (hung)
                    {
                        toy.a.SetPositionAndRotation(toy.root.TransformPoint(0f, 1.94f, 0f), toy.root.rotation * Quaternion.Euler(7f * Mathf.Sin(t * 1.4f), 0f, 0f));
                        toy.a.localScale = Vector3.one;
                    }
                    else if (held)
                    {
                        Vector3 h0 = Player(scratch[0]).position + Vector3.up * 1.1f, h1 = Player(scratch[scratch.Count - 1]).position + Vector3.up * 1.1f;
                        Vector3 across = (h1 - h0).normalized, flat = Vector3.Cross(Vector3.up, across).normalized;
                        float snap = 0.3f * Mathf.Sin((t - toy.fx) * 22f) * Mathf.Exp(-(t - toy.fx) * 5f);
                        toy.a.rotation = Quaternion.LookRotation(Vector3.Cross(across, -flat), -flat);
                        toy.a.position = (h0 + h1) * 0.5f - flat * 0.6f + Vector3.up * snap;
                        toy.a.localScale = new Vector3(Mathf.Max(0.3f, (Vector3.Distance(h0, h1) - 0.5f) / 1.8f), 1f, 1f);
                    }
                    break;
                }
                case Kind.Tug:
                {
                    toy.seen = Mathf.MoveTowards(toy.seen, n > 0 ? 1f : 0.05f, dt * 3f);
                    if (n == 0) toy.value = Mathf.MoveTowards(toy.value, 0f, dt);
                    toy.a.localPosition = new Vector3(toy.value * 1.2f + 0.03f * Mathf.Sin((t - toy.fx) * 40f) * Mathf.Exp(-(t - toy.fx) * 8f), toy.seen, 0f);
                    if (toy.aux != toy.last) { toy.last = toy.aux; if (toy.aux >= 2f) Say(toy, ((int)toy.aux & 1) == 1 ? "줄다리기: 동쪽 편이 이겼다!" : "줄다리기: 서쪽 편이 이겼다!"); }
                    break;
                }
                case Kind.Jegi:
                {
                    float since = t - toy.fx, height = 0.2f + 5f * since - 4f * since * since;
                    var kicker = toy.value >= 1f ? Player(toy.who) : null;
                    if (kicker != null && height > 0.03f)
                    {
                        toy.a.position = kicker.position + kicker.forward * 0.45f + Vector3.up * height;
                        toy.a.rotation = Quaternion.Euler(since * 500f, since * 300f, 0f);
                    }
                    else { toy.a.localPosition = Vector3.MoveTowards(toy.a.localPosition, new Vector3(0f, 0.02f, 0f), dt * 6f); toy.a.localRotation = Quaternion.identity; }
                    break;
                }
                case Kind.Top:
                {
                    toy.value = Mathf.Max(0f, toy.value - dt / 7f);
                    toy.spin += 1900f * toy.value * dt;
                    float tilt = toy.value > 0.03f ? (1f - toy.value) * 26f : 80f;
                    toy.seen = Mathf.MoveTowards(toy.seen, tilt, dt * 120f);
                    toy.a.localRotation = Quaternion.Euler(0f, t * 140f, 0f) * Quaternion.Euler(toy.seen, 0f, 0f) * Quaternion.Euler(0f, toy.spin, 0f);
                    break;
                }
                case Kind.Photo:
                {
                    if (toy.value != toy.last)
                    {
                        toy.last = toy.value; toy.fx = t;
                        toy.voice.PlayOneShot(clackClip, 1f);
                        Snap(toy, Mathf.RoundToInt(toy.aux));
                        Say(toy, Mathf.RoundToInt(toy.aux) > 0 ? "찰칵! " + Mathf.RoundToInt(toy.aux) + "명이 찍혔다" : "찰칵! 아무도 안 찍혔다 (의자 쪽에 서 보세요)");
                    }
                    toy.glow.intensity = 60f * Mathf.Exp(-(t - toy.fx) * 9f);
                    break;
                }
                case Kind.Hoop:
                {
                    var holder = Player(First(index));
                    Vector3 here = toy.root.position;
                    if (holder != null)
                    {
                        Vector3 want = holder.position + holder.forward * 0.95f;
                        Vector3 next = Vector3.MoveTowards(here, want, dt * 9f), moved = next - here;
                        moved.y = 0f;
                        if (moved.magnitude > 0.002f)
                        {
                            toy.spin += moved.magnitude / 0.4f * Mathf.Rad2Deg;
                            toy.root.rotation = Quaternion.Slerp(toy.root.rotation, Quaternion.LookRotation(moved.normalized), dt * 10f);
                            if (t - toy.tick > 0.3f) { toy.tick = t; toy.voice.PlayOneShot(clackClip, 0.12f); }
                        }
                        toy.root.position = next;
                    }
                    toy.seen = Mathf.MoveTowards(toy.seen, holder != null ? 0f : 1f, dt * 1.5f);      // 놓으면 쓰러진다
                    toy.a.localPosition = new Vector3(0.35f * toy.seen, 0.4f * (1f - toy.seen) + 0.02f, 0f);
                    toy.a.localRotation = Quaternion.Euler(0f, 0f, -88f * toy.seen) * Quaternion.Euler(toy.spin, 0f, 0f);
                    break;
                }
                case Kind.Kite:
                {
                    toy.value = n > 0 ? Mathf.Min(1f, toy.value + dt / 7f) : Mathf.Max(0f, toy.value - dt / 5f);
                    bool up = toy.value > 0.01f;
                    Vector3 at = up
                        ? toy.root.position + new Vector3(0.9f, 0f, 0.45f) * (toy.value * 11f) + Vector3.up * (1.2f + toy.value * 15f) + new Vector3(Mathf.Sin(t * 0.9f), Mathf.Sin(t * 1.3f) * 0.5f, Mathf.Cos(t * 0.7f)) * (0.6f * toy.value)
                        : toy.root.TransformPoint(0f, 0.95f, 0.3f);
                    toy.a.position = at;
                    toy.a.rotation = Quaternion.Euler(up ? -30f : -75f, 62f + 8f * Mathf.Sin(t * 0.8f), 6f * Mathf.Sin(t * 1.7f));
                    var holder = Player(First(index));
                    Vector3 hand = holder != null ? holder.position + Vector3.up * 1.25f + holder.forward * 0.35f : toy.root.TransformPoint(0f, 0.62f, 0f);
                    if (toy.c.gameObject.activeSelf != up) toy.c.gameObject.SetActive(up);
                    if (up)
                    {
                        toy.c.SetPositionAndRotation(at, Quaternion.FromToRotation(Vector3.down, hand - at));
                        toy.c.localScale = new Vector3(0.5f, Vector3.Distance(at, hand), 0.5f);
                    }
                    break;
                }
                case Kind.Elastic:
                {
                    Sorted(index, toy);
                    float height = 0.15f + 0.12f * Mathf.Floor(toy.value);
                    Vector3 e0 = toy.root.TransformPoint(-1.5f, 0.03f, 0f), e1 = toy.root.TransformPoint(1.5f, 0.03f, 0f);
                    if (scratch.Count >= 2)
                    {
                        e0 = Player(scratch[0]).position + Vector3.up * height;
                        e1 = Player(scratch[scratch.Count - 1]).position + Vector3.up * height;
                    }
                    toy.a.SetPositionAndRotation(e0, Quaternion.FromToRotation(Vector3.down, e1 - e0));
                    toy.a.localScale = new Vector3(1.4f, Vector3.Distance(e0, e1), 1.4f);
                    for (int k = 1; k < scratch.Count - 1; k++)
                    {
                        int s = scratch[k];
                        float hop = Mathf.Sin(Mathf.Clamp01((t - hitAt[s]) / 0.42f) * Mathf.PI);
                        if (hop > 0.001f) { lift[s] = Vector3.up * (0.35f + height) * hop; lifted[s] = true; }
                    }
                    break;
                }
            }
        }

        void Input(float now)
        {
            Target = -1;
            takes = false;
            int seat = game.LocalSeat;
            var kb = Keyboard.current;
            if (seat < 0 || !Body(seat, out Vector3 at)) return;
            int mine = User[seat];
            if (mine >= 0)
            {
                takes = true;
                bool follows = Toys[mine].kind == Kind.Hoop || Toys[mine].kind == Kind.HandLamp;
                if (!follows && Flat(at, Toys[mine].root.position) > Toys[mine].reach + 0.7f && now - askedAt > 0.5f) Request(mine, false);      // 걸어 나가면 놓는다
            }
            else
            {
                var cam = Camera.main;
                Vector3 look = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
                float best = float.MaxValue;
                for (int i = 0; i < Toys.Count; i++)
                {
                    var toy = Toys[i];
                    if (toy.kind == Kind.Leaves && toy.value <= 0f) continue;
                    if (toy.kind == Kind.Laundry && toy.aux > 0.5f) continue;
                    if (toy.kind == Kind.Cat && toy.aux > 0.5f) continue;
                    if ((toy.kind == Kind.Hoop || toy.kind == Kind.HandLamp) && Count(i) > 0) continue;
                    Vector3 to = toy.root.position - at;
                    to.y = 0f;
                    float d = to.magnitude;
                    if (d > toy.reach || (d > 1.2f && Vector3.Dot(to / d, look) < 0.35f) || d >= best) continue;
                    best = d;
                    Target = i;
                }
                if (pickGlow == null) pickGlow = GetComponent<DuskPickGlow>();
                bool meeting = game.Phase != DuskPhase.Waiting && game.Phase != DuskPhase.Collect && game.Phase != DuskPhase.Return && game.Phase != DuskPhase.Result;
                if (meeting || (pickGlow != null && pickGlow.HighlightedInReach) || game.LocalOnSeat) Target = -1;
                takes = Target >= 0;
            }
            if (!Application.isFocused || DuskChat.Typing || DuskEmotes.TakesKeys) return;
            var mouse = Mouse.current;
            if (mine >= 0 && Toys[mine].beat && mouse != null && mouse.leftButton.wasPressedThisFrame) Strike(Mathf.RoundToInt(Meter * 255f));
            if (kb == null || !kb.fKey.wasPressedThisFrame || now - askedAt < Cooldown) return;
            if (mine >= 0) Request(mine, false);
            else if (Target >= 0) Request(Target, true);
        }

        /// <summary>사진기 자리에서 한 장 찍어 둔다(가까이 있는 사람 화면에만). 즉석 사진처럼 화면에 떨어진다.</summary>
        void Snap(Toy toy, int people)
        {
            if (game.LocalSeat < 0 || !Body(game.LocalSeat, out Vector3 at) || Flat(at, toy.root.position) > 12f) return;
            if (snapTex == null) snapTex = new RenderTexture(512, 512, 24) { name = "Toy photo" };
            if (snapCam == null)
            {
                var go = new GameObject("Toy photo camera");
                go.transform.SetParent(transform, false);
                snapCam = go.AddComponent<Camera>();
            }
            var main = Camera.main;
            if (main != null) snapCam.CopyFrom(main);
            snapCam.enabled = false;
            snapCam.transform.SetPositionAndRotation(toy.root.TransformPoint(0f, 1.45f, -0.5f), Quaternion.LookRotation(-toy.root.forward + Vector3.down * 0.06f));
            snapCam.fieldOfView = 52f;
            snapCam.aspect = 1f;
            snapCam.nearClipPlane = 0.2f;
            snapCam.targetTexture = snapTex;
            snapCam.Render();
            snapCam.targetTexture = null;
            snapAt = Time.realtimeSinceStartup;
            snapPeople = people;
        }

        /// <summary>찍은 사진: 흰 테두리 종이가 위에서 떨어지고, 까만 면에서 그림이 서서히 올라온다. 9초 뒤 사라진다.</summary>
        void Polaroid()
        {
            float age = Time.realtimeSinceStartup - snapAt;
            if (snapTex == null || age > 9f) return;
            float k = Screen.height / 720f, fade = Mathf.Clamp01(9f - age), drop = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.45f), 3f);
            float w = 250f * k, pad = 14f * k, h = w + 56f * k;
            var frame = new Rect(60f * k, Mathf.Lerp(-h, Screen.height * 0.17f, drop), w, h);      // 왼쪽 위(오른쪽은 자리 목록, 아래는 채팅)
            var pic = new Rect(frame.x + pad, frame.y + pad, w - 2f * pad, w - 2f * pad);
            var matrix = GUI.matrix;
            var old = GUI.color;
            GUIUtility.RotateAroundPivot(4f, frame.center);
            GUI.color = new Color(0f, 0f, 0f, 0.35f * fade);
            GUI.DrawTexture(new Rect(frame.x + 5f * k, frame.y + 7f * k, w, h), Texture2D.whiteTexture);
            GUI.color = new Color(0.96f, 0.94f, 0.88f, fade);
            GUI.DrawTexture(frame, Texture2D.whiteTexture);
            GUI.color = new Color(0.10f, 0.09f, 0.08f, fade);
            GUI.DrawTexture(pic, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.97f, 0.9f, fade * Mathf.Clamp01((age - 0.6f) / 2.4f));
            GUI.DrawTexture(pic, snapTex, ScaleMode.StretchToFill, false);
            if (caption == null) caption = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            caption.fontSize = Mathf.RoundToInt(15f * k);
            caption.normal.textColor = new Color(0.2f, 0.17f, 0.14f, fade);
            GUI.color = Color.white;
            GUI.Label(new Rect(frame.x, pic.yMax, w, frame.yMax - pic.yMax), snapPeople > 0 ? "북촌 골목 · " + snapPeople + "명" : "북촌 골목", caption);
            GUI.matrix = matrix;
            GUI.color = old;
        }

        DuskVillager Villager(int seat)
        {
            if (seat == game.LocalSeat) return DuskVillager.Own;
            if (stage == null) stage = FindFirstObjectByType<DuskLiarStage>();
            return stage != null ? stage.VillagerAt(seat) : null;
        }

        Transform Tool(string name, int seat)
        {
            if (!tools.TryGetValue(name, out var pool)) tools[name] = pool = new Transform[5];
            if (pool[seat] == null) pool[seat] = Part(transform, name, Vector3.zero);
            return pool[seat];
        }

        /// <summary>자리 seat 의 손을 잡은 놀잇감에 붙이고, 연장(호미·빗자루·방망이·떡메)과 당기는 줄을 그리고, 몸을 띄운다(널뛰기·그네).</summary>
        void Hands(int seat)
        {
            int index = User[seat];
            var toy = index >= 0 && index < Toys.Count ? Toys[index] : null;
            var v = toy != null ? Villager(seat) : null;
            string held = null;
            if (v != null && v.Model != null)
            {
                Transform body = v.Model;
                Vector3 local = toy.root.InverseTransformPoint(body.position), toward = toy.root.position - body.position;
                toward.y = 0f;
                toward = toward.sqrMagnitude > 0.0001f ? toward.normalized : body.forward;
                float t = Time.time, hit = Mathf.Exp(-(t - hitAt[seat]) * 8f);
                if (lifted[seat]) v.ToyLift(lift[seat]);
                switch (toy.kind)
                {
                    case Kind.Well:
                    {
                        float side = local.x >= 0f ? 1f : -1f;
                        Vector3 top = toy.root.TransformPoint(0f, 1.86f, 0f);
                        Vector3 grip = body.position + Vector3.up * 1.18f + toward * 0.42f;
                        Vector3 along = (top - grip).normalized;
                        if (Count(index) >= 2 && toy.value < 1f) grip += along * (0.14f * Mathf.Sin(t * 4.2f + side));
                        v.HoldHands(true, grip + along * 0.16f, true, grip);
                        held = "Toy_Rope";
                        var line = Tool(held, seat);
                        line.SetPositionAndRotation(top, Quaternion.FromToRotation(Vector3.down, grip - top));
                        line.localScale = new Vector3(1f, Vector3.Distance(top, grip) + 0.25f, 1f);
                        break;
                    }
                    case Kind.Mill: v.HoldHands(false, default, true, toy.a.TransformPoint(0.28f, 0f, local.z >= 0f ? 0.84f : -0.84f)); break;
                    case Kind.Quern: v.HoldHands(false, default, true, toy.a.TransformPoint(0.40f, 0.27f, 0f)); break;
                    case Kind.Field:
                    case Kind.Leaves:
                    {
                        bool hoe = toy.kind == Kind.Field;
                        held = hoe ? "Tool_Hoe" : "Tool_Broom";
                        float swing = Mathf.Sin(t * (hoe ? 3.2f : 4f) + seat);
                        Vector3 grip = body.position + Vector3.up * (1.08f + (hoe ? 0.14f * swing : 0f)) + body.forward * 0.34f + body.right * (hoe ? 0.1f : 0.1f + 0.12f * swing);
                        Quaternion turn = body.rotation * (hoe ? Quaternion.Euler(-(38f + 26f * swing), 0f, 0f) : Quaternion.Euler(-28f, 0f, 16f * swing));
                        Tool(held, seat).SetPositionAndRotation(grip, turn);
                        v.HoldHands(true, grip + turn * new Vector3(0f, -0.40f, 0f), true, grip);
                        break;
                    }
                    case Kind.Brazier:      // 쪼그려 앉아 두 손바닥을 불 쪽으로 내민다
                    {
                        v.ToySquat();
                        Vector3 warm = body.position + Vector3.up * (0.62f + 0.015f * Mathf.Sin(t * 2.1f + seat)) + toward * 0.42f;
                        v.HoldHands(true, warm - body.right * 0.13f, true, warm + body.right * 0.13f + Vector3.up * (0.02f * Mathf.Sin(t * 1.7f)));
                        break;
                    }
                    case Kind.Stove:      // 아궁이 앞에 쪼그려 앉아 한 손은 무릎에, 한 손으로 부채질한다
                        v.ToySquat();
                        v.HoldHands(true, body.position + Vector3.up * 0.46f + toward * 0.22f - body.right * 0.17f, true, body.position + Vector3.up * (0.5f + 0.1f * Mathf.Sin(t * 9f)) + toward * 0.46f + body.right * 0.1f);
                        break;
                    case Kind.Cat: v.HoldHands(false, default, true, toy.root.position + Vector3.up * (0.3f + 0.04f * Mathf.Sin(t * 5f))); break;
                    case Kind.Dadeumi:
                    case Kind.Top:
                    {
                        held = "Stick";
                        Vector3 aim = toy.root.position + Vector3.up * (toy.kind == Kind.Dadeumi ? 0.28f : 0.2f);
                        Vector3 grip = body.position + Vector3.up * (1.05f - 0.3f * hit) + toward * 0.32f + body.right * 0.12f;
                        Tool(held, seat).SetPositionAndRotation(grip, Quaternion.FromToRotation(Vector3.down, Vector3.Slerp((toward + Vector3.up * 0.4f).normalized, (aim - grip).normalized, 0.3f + 0.7f * hit)));
                        v.HoldHands(false, default, true, grip);
                        break;
                    }
                    case Kind.Tteok:
                    {
                        Vector3 dough = toy.root.position + Vector3.up * 0.5f;
                        if (seat == First(index))       // 먼저 잡은 사람이 떡메
                        {
                            held = "Mallet";
                            Vector3 grip = body.position + Vector3.up * (1.4f - 0.45f * hit) + toward * 0.3f;
                            Tool(held, seat).SetPositionAndRotation(grip, Quaternion.FromToRotation(Vector3.down, Vector3.Slerp((Vector3.up - toward * 0.3f).normalized, (dough - grip).normalized, hit)));
                            v.HoldHands(true, grip + Vector3.up * 0.1f, true, grip);
                        }
                        else v.HoldHands(true, dough - body.right * 0.15f + Vector3.up * 0.1f * hit, true, dough + body.right * 0.15f + Vector3.up * 0.1f * hit);
                        break;
                    }
                    case Kind.Tuho: v.HoldHands(false, default, true, body.position + Vector3.up * (1.5f + 0.25f * hit) + toward * (0.25f + 0.3f * hit)); break;
                    case Kind.Swing:
                        if (seat == First(index)) v.HoldHands(true, toy.a.TransformPoint(-0.32f, -1.45f, 0f), true, toy.a.TransformPoint(0.32f, -1.45f, 0f));
                        else v.HoldHands(true, body.position + Vector3.up * 1.2f + toward * (0.3f + 0.25f * hit) - body.right * 0.15f, true, body.position + Vector3.up * 1.2f + toward * (0.3f + 0.25f * hit) + body.right * 0.15f);
                        break;
                    case Kind.Laundry:
                        if (toy.a.gameObject.activeSelf && toy.aux < 0.5f)
                            v.HoldHands(true, body.position + Vector3.up * 1.1f + toward * 0.3f - body.right * 0.2f, true, body.position + Vector3.up * 1.1f + toward * 0.3f + body.right * 0.2f);
                        break;
                    case Kind.Tug:
                    {
                        Vector3 on = toy.root.TransformPoint(local.x - Mathf.Sign(local.x) * 0.35f, 1.0f, 0f);
                        v.HoldHands(true, on - toy.root.right * 0.12f, true, on + toy.root.right * 0.12f);
                        break;
                    }
                    case Kind.Hoop: v.HoldHands(false, default, true, toy.root.position + Vector3.up * 0.85f); break;
                    case Kind.HandLamp: v.HoldHands(false, default, true, toy.root.position + Vector3.up * 0.95f); break;
                    case Kind.Kite: v.HoldHands(true, body.position + Vector3.up * 1.2f + body.forward * 0.35f - body.right * 0.12f, true, body.position + Vector3.up * 1.3f + body.forward * 0.35f + body.right * 0.12f); break;
                }
            }
            foreach (var pool in tools)
                if (pool.Value[seat] != null && pool.Value[seat].gameObject.activeSelf != (pool.Key == held)) pool.Value[seat].gameObject.SetActive(pool.Key == held);
        }

        // ------------------------------------------------------------------ 안내
        static readonly string[] Prompt =
        {
            "두레박 줄 당기기 (둘이 당겨야 올라와요)", "물레방아 돌리기", "호미로 밭 매기", "낙엽 쓸기", "맷돌 돌리기", "징 치기", "초롱 켜기",
            "화로에 불 쬐기", "고양이 쓰다듬기", "엿가위 치기", "장독 뚜껑 열어 보기", "북 치기", "다듬이질 (둘이 번갈아)", "떡메치기 (둘이 번갈아)", "아궁이 불 지피기 (둘이면 활활)",
            "투호 던지기", "널뛰기 (둘이서)", "그네 타기", "이불 털기 (둘이서)", "줄다리기 (양쪽에 한 명씩)", "제기차기", "팽이 치기", "사진 찍기", "굴렁쇠 굴리기", "연 날리기", "초롱 들기", "고무줄놀이 (셋이서)"
        };

        string Doing(Toy toy, int index)
        {
            int n = Count(index);
            switch (toy.kind)
            {
                case Kind.Well: return n < 2 ? "혼자서는 무거워요 · 한 명 더 줄을 잡아야 올라와요" : toy.value >= 1f ? "물을 길었다!" : "영차! 두레박이 올라온다";
                case Kind.Mill: return n < 2 ? "물레방아 돌리는 중 · 둘이 돌리면 빨라요" : "둘이 돌리니 잘 돈다!";
                case Kind.Quern: return n < 2 ? "맷돌 돌리는 중 · 둘이 돌리면 빨라요" : "둘이 돌리니 잘 갈린다!";
                case Kind.Field: return toy.value >= 1f ? "배추가 다 자랐다!" : toy.value > 0.5f ? "배추가 자란다" : "밭 매는 중 · 싹이 튼다";
                case Kind.Leaves: return "낙엽 쓰는 중";
                case Kind.Brazier: return toy.value >= 1f ? "군고구마가 익었다!" : "불 쬐는 중 · 여럿이 모이면 고구마가 빨리 익어요 (" + Mathf.RoundToInt(toy.value * 100f) + "%)";
                case Kind.Cat: return "쓰다듬는 중 · 조금만 더 하면 따라와요";
                case Kind.Dadeumi: return n < 2 ? "클릭  두드리기 · 둘이 번갈아 쳐야 천이 펴져요" : "클릭  번갈아 두드리기 · 천이 " + Mathf.RoundToInt(toy.value * 100f) + "% 펴졌다";
                case Kind.Tteok: return n < 2 ? "클릭  떡메 치기 · 한 명이 더 와서 뒤집어 줘야 해요" : "클릭  번갈아 치고 뒤집기 · 떡 " + Mathf.RoundToInt(toy.aux) + "개 (" + Mathf.RoundToInt(toy.value * 100f) + "%)";
                case Kind.Stove: return n < 2 ? "불 지피는 중 · 혼자서는 약해요, 둘이면 활활" : toy.value > 0.9f ? "솥이 끓는다! 굴뚝 연기가 굵어졌다" : "둘이 지피니 불이 오른다";
                case Kind.Tuho: return "클릭  던지기 · 막대가 가운데일 때 누르면 들어가요 (" + Mathf.RoundToInt(toy.value) + "개)";
                case Kind.Seesaw: return n < 2 ? "맞은편에 한 명 더 올라와야 해요" : "클릭  내려올 때 구르기 · 번갈아 맞추면 더 높이 뛰어요";
                case Kind.Swing: return First(index) == game.LocalSeat ? "클릭  구르기 · 박자 맞춰 누르면 높이 올라가요" : "클릭  그네 밀어 주기";
                case Kind.Laundry: return n < 2 ? "한 명 더 이불 끝을 잡아야 해요" : "클릭  둘이 동시에 털기 (" + Mathf.RoundToInt(toy.value) + "/3)";
                case Kind.Tug: return "클릭 연타  당기기 · 맞은편에도 사람이 있어야 해요";
                case Kind.Jegi: return "클릭  제기가 내려올 때 차기 · " + Mathf.RoundToInt(toy.value) + "개 (최고 " + Mathf.RoundToInt(toy.aux) + ")";
                case Kind.Top: return "클릭  채로 치기 · 쓰러지기 전에 계속";
                case Kind.Hoop: return "굴렁쇠 굴리는 중 · 걸으면 굴러가요";
                case Kind.Kite: return toy.value >= 1f ? "연이 높이 떴다!" : "연줄 푸는 중 · 잡고 있으면 올라가요";
                case Kind.HandLamp: return "초롱 드는 중";
                case Kind.Elastic:
                    Sorted(index, toy);
                    if (scratch.Count < 3) return "셋이 있어야 해요 · 둘이 줄을 잡고 한 명이 가운데서 뛰기";
                    return game.LocalSeat == scratch[0] || game.LocalSeat == scratch[scratch.Count - 1] ? "줄 잡는 중 · " + Mathf.RoundToInt(toy.value + 1f) + "단" : "클릭  박자 맞춰 뛰기 · " + Mathf.RoundToInt(toy.value + 1f) + "단";
            }
            return null;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || game == null || !built || game.LocalSeat < 0) return;
            int mine = Using;
            Polaroid();
            string text = null;
            if (Time.realtimeSinceStartup < toastUntil) text = toast;
            else if (mine >= 0)
            {
                text = Doing(Toys[mine], mine);
                if (text != null) text += "     F  놓기";
            }
            else if (Target >= 0 && takes)
            {
                var toy = Toys[Target];
                text = toy.kind == Kind.Lamp && toy.value > 0.5f ? "초롱 끄기" : toy.kind == Kind.Field && toy.value >= 1f ? "배추 거두고 다시 심기" : Prompt[(int)toy.kind];
                text = "F  " + text;
            }
            if (text == null) return;
            float k = Screen.height / 720f;
            if (label == null) label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            label.fontSize = Mathf.RoundToInt(17f * k);
            label.normal.textColor = new Color(0.96f, 0.93f, 0.86f);
            float width = Mathf.Max(260f * k, label.CalcSize(new GUIContent(text)).x + 36f * k), height = 34f * k;
            var box = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.64f, width, height);
            var old = GUI.color;
            GUI.color = new Color(0.055f, 0.06f, 0.07f, 0.80f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            if (mine >= 0 && Toys[mine].kind == Kind.Tuho)      // 투호 힘 막대: 가운데 금 안에서 누르면 들어간다
            {
                var bar = new Rect(box.x, box.yMax + 4f * k, box.width, 10f * k);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = new Color(0.35f, 0.75f, 0.35f, 0.9f);
                GUI.DrawTexture(new Rect(bar.x + bar.width * 0.37f, bar.y, bar.width * 0.26f, bar.height), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.9f, 0.6f, 1f);
                GUI.DrawTexture(new Rect(bar.x + bar.width * Meter - 2f * k, bar.y - 2f * k, 4f * k, bar.height + 4f * k), Texture2D.whiteTexture);
            }
            GUI.color = old;
            GUI.Label(box, text, label);
        }
    }
}

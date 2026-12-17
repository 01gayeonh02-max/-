using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BlurryMemory
{
    /// <summary>
    /// 플레이어의 몸: Mixamo 캐릭터(Resources/DuskFigure/Figure.fbx, 사람형)와 Mixamo 동작들
    /// (같은 폴더의 Idle, Walk, Run, 감정 표현 12종)을 그대로 쓴다. 2026-12-15 가연 결정: 캐릭터는 곧 바뀔 것이라
    /// 지금은 같은 모양 다섯이 자리 색만 달리해 돌아다닌다. 예전의 조각 인형(DuskVillager.fbx)은 쓰지 않는다.
    /// 걷기·달리기·서 있기는 네트워크로 온 실제 이동 속도로 섞고, 줍기·내려놓기는 그 위에 허리와 팔을 숙인다.
    /// 내 몸은 눈 아래에 서 있다가(머리 없음), 감정 표현을 하는 동안 카메라가 뒤로 빠져 3인칭으로 보인다.
    /// </summary>
    public sealed class DuskVillager : MonoBehaviour
    {
        public enum Gait { Idle, Walk, Run }
        /// <summary>0 걷기 .. 1 달리기. 네트워크 위치가 실제로 움직인 속도에서 나온다.</summary>
        public float RunBlend { get; private set; }
        public const float RunFromSpeed = 4.9f, RunStrideMetres = 2.3f;
        float run;
        public enum Act { None, PickUp, PutDown }

        public Gait CurrentGait { get; private set; }
        /// <summary>좌우 한 쌍의 걸음을 0..1 로.</summary>
        public float StepPhase { get; private set; }
        public float Speed { get; private set; }
        /// <summary>전차를 타고 있는 동안: 아무리 빨리 실려 가도 서 있는다.</summary>
        public bool Carried { get; set; }
        public Act CurrentAct { get; private set; }
        public float ActProgress => CurrentAct == Act.None ? 0f : Mathf.Clamp01(actTime / ActSeconds);
        /// <summary>오른손에 든 물건 종류, 없으면 -1.</summary>
        public int CarriedKind { get; private set; } = -1;
        /// <summary>지금 얼마나 숙였는가(0 서 있음, 1 손이 바닥).</summary>
        public float Crouch { get; private set; }
        public Transform HoldPoint { get; private set; }
        public Transform Model { get; private set; }
        /// <summary>집거나 놓는 것의 발 위 높이(0 = 바닥).</summary>
        public float ReachHeight { get; private set; }

        public const float PickSeconds = 0.9f, PutSeconds = 0.75f, StrideMetres = 1.45f;

        // ---- 감정 표현(DuskEmotes가 시킨다). 걷거나 물건을 집으면 바로 그만둔다. 번호는 휠의 칸 순서.
        public const int EmoteWave = 0, EmoteClap = 1, EmoteNod = 2, EmoteShake = 3, EmotePoint = 4, EmoteBow = 5,
            EmoteCheer = 6, EmoteShrug = 7, EmoteThink = 8, EmoteKpop = 9, EmoteBeckon = 10, EmoteDance = 11, EmoteCount = 12;
        /// <summary>되풀이되는 동작을 얼마나 오래 하는가. 한 번 하고 끝나는 동작은 클립 길이만큼 한다.</summary>
        public static readonly float[] EmoteSeconds = { 2.6f, 2.6f, 2.6f, 2.2f, 2.8f, 2.4f, 3f, 2.2f, 3.4f, 8f, 2.6f, 6f };
        static readonly string[] EmoteClips = { "Wave", "Clap", "Nod", "Shake", "Point", "Bow", "Cheer", "Shrug", "Think", "Dance2", "Beckon", "Dance" };
        /// <summary>그 동작 파일이 아직 없을 때 대신 쓰는 것.</summary>
        static readonly Dictionary<string, string> Stand = new() { { "Dance2", "Cheer" }, { "Beckon", "Wave" }, { "Dance", "Cheer" } };
        /// <summary>지금 하고 있는 감정 표현, 없으면 -1.</summary>
        public int CurrentEmote { get; private set; } = -1;
        /// <summary>0 평소 자세 .. 1 감정 표현 자세.</summary>
        public float EmoteWeight { get; private set; }
        /// <summary>그 감정 표현의 동작 클립이 실제로 재생되고 있는가(파일이 없으면 false).</summary>
        public bool EmoteClipPlaying => emotePlayable.IsValid();
        float emoteTime, emoteLength;

        float ActSeconds => CurrentAct == Act.PickUp ? PickSeconds : PutSeconds;

        static readonly Color[] Coats =
        {
            new(0.50f, 0.39f, 0.31f), new(0.36f, 0.40f, 0.32f), new(0.48f, 0.38f, 0.32f),
            new(0.33f, 0.42f, 0.49f), new(0.40f, 0.39f, 0.36f)
        };
        /// <summary>자리마다 다른 몸 색(멀리서도 누가 누군지 보이게 또렷하게).</summary>
        static readonly Color[] Bodies =
        {
            new(0.78f, 0.30f, 0.26f), new(0.25f, 0.55f, 0.36f), new(0.85f, 0.66f, 0.22f),
            new(0.26f, 0.47f, 0.76f), new(0.60f, 0.40f, 0.72f)
        };

        public static Color JacketColor(int seat) => Coats[Mathf.Max(0, seat) % Coats.Length];
        public static Color BodyColor(int seat) => Bodies[Mathf.Max(0, seat) % Bodies.Length];

        /// <summary>내 몸(차려입기 전에는 null).</summary>
        public static DuskVillager Own { get; private set; }
        /// <summary>내 몸이면 true: 평소에는 머리가 눈앞에 없고 눈이 가슴을 내려다보도록 조금 뒤에 선다.</summary>
        public bool FirstPerson { get; private set; }
        /// <summary>내 몸이 눈보다 얼마나 뒤에 서는가.</summary>
        public const float OwnBack = 0.18f;
        /// <summary>내 화면이 지금 3인칭으로 빠져 있는 정도(0 내 눈 .. 1 뒤에서 본다).</summary>
        public static float OwnThirdPerson { get; private set; }
        /// <summary>3인칭 카메라: 눈 자리에서 오른쪽·위·뒤로(배그식 어깨 너머).</summary>
        public const float ThirdPersonBack = 2.4f, ThirdPersonUp = 0.25f, ThirdPersonSide = 0.35f, FigureScale = 0.92f;
        public BukchonWalker Walker => walkerRef;
        /// <summary>0 서 있음 .. 1 앉음, 0 땅 .. 1 공중(누구에게나 보이는 자세).</summary>
        public float Squat { get; private set; }
        public float Air { get; private set; }
        bool rightArmShown = true;
        float legLength, baseY;
        readonly Transform[] legs = new Transform[6];

        readonly List<Material> owned = new();
        Transform follow;
        BukchonWalker walkerRef;
        Vector3 lastPosition;
        float amp, carry, actTime, skin, ownDrop;
        double distance;

        Animator animator;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable idlePlayable, walkPlayable, runPlayable, emotePlayable, crouchIdlePlayable, crouchWalkPlayable, jumpPlayable;
        bool wasAir;
        // 2026-12-15 깃허브의 이름난 코드에서 가져온 방식과 수치(코드는 베끼지 않았다):
        // 줍는 팔은 물건을 향해 뻗고(세 마디 IK), 남의 몸은 0.1초에 걸쳐 돌고, 3인칭 카메라는 조금 늦게 따라온다(좌우 0.1 / 상하 0.5 / 앞뒤 0.3초).
        // 카메라가 벽에 막히면 바로 당기고, 풀리면 0.5초에 걸쳐 물러난다.
        public const float TurnSmooth = 0.1f, CamDampX = 0.1f, CamDampY = 0.5f, CamDampZ = 0.3f, CamLagMax = 0.45f, CamRecover = 0.5f;
        Vector3 reachTarget, camLag, camPivotWas;
        bool hasReach, walkingNow, yawReady, camReady;
        float smoothYaw, yawSpeed, freeSmooth = -1f;
        /// <summary>검수용: 줍는 팔이 물건으로 뻗은 정도(0~1), 카메라가 몸보다 늦은 거리(m).</summary>
        public float ReachWeight { get; private set; }
        public float CameraLag => camLag.magnitude;
        static float Damp(float t, float dt) => t <= 0f ? 1f : 1f - Mathf.Exp(-4.605f * dt / t);
        // 2026-12-15 추가 조사분(수치만): 가속 쪽으로 기울기(반감기 0.2초, 앞뒤 5도·좌우 4도), 숨쉬기(4초에 한 번, 0.8도),
        // 착지하면 무릎이 22도까지 굽었다 0.3초에 펴진다, 3인칭에서 고개가 시선 높이의 절반을 따라간다.
        public const float LeanHalfLife = 0.2f, LeanForward = 5f, LeanSide = 4f, LandKnee = 22f;
        static float HalfLife(float halfLife, float dt) => 1f - Mathf.Exp(-0.6931f * dt / Mathf.Max(0.001f, halfLife));
        Vector3 velSmooth, leanNow;
        float landBend, landBendSpeed, breath;
        /// <summary>검수용: 지금 기운 정도(0~1), 착지로 굽힌 정도(0~1).</summary>
        public float Lean => leanNow.magnitude;
        public float LandBend => landBend;
        Transform head, spine, rightUpper, rightLower, rightHand, rightMiddle, leftUpper, leftLower, leftHand, leftMiddle;

        static readonly Dictionary<string, AnimationClip> clips = new();

        static AnimationClip Clip(string name)
        {
            if (clips.TryGetValue(name, out var cached)) return cached;
            AnimationClip found = null;
            foreach (var c in Resources.LoadAll<AnimationClip>("DuskFigure/" + name))
                if (c != null && !c.name.StartsWith("__preview__")) { found = c; break; }
            clips[name] = found;
            return found;
        }

        AnimationClipPlayable Play(string name, int input)
        {
            var clip = Clip(name);
            if (clip == null) return default;
            var p = AnimationClipPlayable.Create(graph, clip);
            p.SetApplyFootIK(false);
            graph.Connect(p, 0, mixer, input);
            return p;
        }

        /// <summary>플레이어에게 몸을 입힌다. 모델이 없으면 null(프리팹의 몸을 그대로 둔다).</summary>
        public static DuskVillager Attach(BukchonWalker walker, Material template, int seat)
        {
            if (walker == null) return null;
            var existing = walker.GetComponentInChildren<DuskVillager>(true);
            if (existing != null) return existing;
            var model = Resources.Load<GameObject>("DuskFigure/Figure");
            if (model == null) return null;
            var instance = Instantiate(model, walker.transform, false);
            instance.name = "DuskVillager";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * FigureScale;     // Mixamo 캐릭터는 1.9m: 문과 눈높이에 맞게 줄인다
            var v = instance.AddComponent<DuskVillager>();
            v.Model = instance.transform;
            v.follow = walker.transform;
            v.walkerRef = walker;
            v.lastPosition = walker.transform.position;
            foreach (var c in instance.GetComponentsInChildren<Collider>(true)) Destroy(c);

            // 몸은 자리 색, 관절은 어두운 색
            int n = 0;
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                bool joint = r.name.ToLowerInvariant().Contains("joint");
                var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.name = "Dusk Figure " + (joint ? "Joints" : "Body");
                m.SetColor("_BaseColor", joint ? new Color(0.13f, 0.13f, 0.14f) : BodyColor(seat));
                m.SetFloat("_Smoothness", joint ? 0.35f : 0.22f);
                m.SetFloat("_Metallic", 0f);
                r.sharedMaterial = m;
                v.owned.Add(m);
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
                n++;
            }

            v.animator = instance.GetComponent<Animator>();
            if (v.animator == null) v.animator = instance.AddComponent<Animator>();
            v.animator.applyRootMotion = false;
            v.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (v.animator.isHuman)
            {
                v.head = v.animator.GetBoneTransform(HumanBodyBones.Head);
                v.spine = v.animator.GetBoneTransform(HumanBodyBones.Spine);
                v.rightUpper = v.animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                v.rightLower = v.animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                v.rightHand = v.animator.GetBoneTransform(HumanBodyBones.RightHand);
                v.rightMiddle = v.animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                v.leftUpper = v.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                v.leftLower = v.animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                v.leftHand = v.animator.GetBoneTransform(HumanBodyBones.LeftHand);
                v.leftMiddle = v.animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                v.legs[0] = v.animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                v.legs[1] = v.animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                v.legs[2] = v.animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                v.legs[3] = v.animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                v.legs[4] = v.animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                v.legs[5] = v.animator.GetBoneTransform(HumanBodyBones.RightFoot);
                if (v.legs[0] != null && v.legs[1] != null && v.legs[2] != null)
                    v.legLength = Vector3.Distance(v.legs[0].position, v.legs[1].position) + Vector3.Distance(v.legs[1].position, v.legs[2].position);
            }
            v.graph = PlayableGraph.Create("DuskVillager");
            v.graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            v.mixer = AnimationMixerPlayable.Create(v.graph, 7);
            AnimationPlayableOutput.Create(v.graph, "pose", v.animator).SetSourcePlayable(v.mixer);
            v.idlePlayable = v.Play("Idle", 0);
            v.walkPlayable = v.Play("Walk", 1);
            v.runPlayable = v.Play("Run", 2);
            // 앉기·점프 동작(Mixamo). 파일이 없으면 무릎을 굽히는 것으로 대신한다.
            v.crouchIdlePlayable = v.Play("CrouchIdle", 4);
            v.crouchWalkPlayable = v.Play("CrouchWalk", 5);
            v.jumpPlayable = v.Play("Jump", 6);
            v.graph.Play();

            var hold = new GameObject("Hold Point").transform;
            hold.SetParent(instance.transform, false);
            v.HoldPoint = hold;

            if (walker.body != null) walker.body.SetActive(false);         // 이 인스턴스의 것만
            return v;
        }

        /// <summary>내 몸: 남들이 보는 것과 같은 몸이 내 눈 아래에 선다. 평소에는 머리를 줄여 눈앞에 아무것도 없다.</summary>
        public static DuskVillager AttachOwn(BukchonWalker walker, Material template, int seat)
        {
            var v = Attach(walker, template, seat);
            if (v == null) return null;
            v.FirstPerson = true;
            Own = v;
            OwnThirdPerson = 0f;
            var capsule = walker.GetComponent<CharacterController>();
            v.skin = capsule != null ? capsule.skinWidth : 0f;
            v.baseY = -v.skin;
            v.Model.localPosition = new Vector3(0f, v.baseY, -OwnBack);
            return v;
        }

        /// <summary>매 프레임 호스트가 말한 "이 사람이 든 것"을 듣는다. 바뀌면 그에 맞는 동작을 시작한다.</summary>
        public void Observe(int carriedKind, float heightAboveFeet = 0f, Vector3 from = default)
        {
            if (carriedKind == CarriedKind) return;
            reachTarget = from;
            hasReach = carriedKind >= 0 && from != default;
            ReachHeight = Mathf.Clamp(heightAboveFeet, 0f, 1.4f);
            CurrentAct = carriedKind >= 0 ? Act.PickUp : Act.PutDown;
            actTime = 0f;
            CarriedKind = carriedKind;
        }

        public void PlayEmote(int kind)
        {
            if (kind < 0 || kind >= EmoteCount) return;
            CurrentEmote = kind;
            emoteTime = 0f;
            emoteLength = EmoteSeconds[kind];
            if (!graph.IsValid()) return;
            if (emotePlayable.IsValid())
            {
                graph.Disconnect(mixer, 3);
                emotePlayable.Destroy();
                emotePlayable = default;
            }
            string name = EmoteClips[kind];
            var clip = Clip(name);
            if (clip == null && Stand.TryGetValue(name, out var other)) { name = other; clip = Clip(name); }
            if (clip == null) return;
            emotePlayable = Play(name, 3);
            emotePlayable.SetTime(0);
            if (!clip.isLooping) emoteLength = Mathf.Min(clip.length, 8f);
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            foreach (var m in owned) if (m != null) Destroy(m);
            if (Own == this)
            {
                Own = null;
                OwnThirdPerson = 0f;
                if (walkerRef != null && walkerRef.eyes != null) walkerRef.eyes.transform.localPosition = walkerRef.EyeRest;
            }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (follow == null || dt <= 0f) return;
            Vector3 step = follow.position - lastPosition;
            lastPosition = follow.position;
            step.y = 0;
            if (Carried) step = Vector3.zero;        // 실려 간다: 차가 움직이고 다리는 서 있다
            if (!FirstPerson)
            {
                // 남의 몸: 네트워크로 오는 방향은 틱마다 뚝뚝 바뀐다. 0.1초에 걸쳐 돌린다
                float yaw = follow.eulerAngles.y;
                if (!yawReady) { smoothYaw = yaw; yawReady = true; }
                smoothYaw = Mathf.SmoothDampAngle(smoothYaw, yaw, ref yawSpeed, TurnSmooth, 1440f, dt);
                Model.rotation = Quaternion.Euler(0f, smoothYaw, 0f);
            }
            float raw = step.magnitude / dt;
            // 기울기: 고르게 한 속도가 바뀌는 쪽(가속·감속)으로 몸이 조금 쏠린다
            Vector3 velWas = velSmooth;
            velSmooth = Vector3.Lerp(velSmooth, step / dt, 1f - Mathf.Exp(-10f * dt));
            Vector3 push = Vector3.ClampMagnitude((velSmooth - velWas) / dt / 16f, 1f);
            if (Carried || step.sqrMagnitude > 1f) push = Vector3.zero;          // 실려 가거나 옮겨 놓였다
            leanNow = Vector3.Lerp(leanNow, push, HalfLife(LeanHalfLife, dt));
            Speed = Mathf.Lerp(Speed, raw, 1f - Mathf.Exp(-10f * dt));       // 네트워크 위치는 틱마다 온다
            walkingNow = Speed > (walkingNow ? 0.15f : 0.3f);       // 멈출락 말락 할 때 서기와 걷기가 번갈아 나오지 않게
            bool walking = walkingNow;
            run = Mathf.MoveTowards(run, walking ? Mathf.InverseLerp(RunFromSpeed - 0.5f, RunFromSpeed + 0.7f, Speed) : 0f, dt * 5f);
            RunBlend = run;
            CurrentGait = !walking ? Gait.Idle : run > 0.5f ? Gait.Run : Gait.Walk;
            amp = Mathf.MoveTowards(amp, walking ? 1f : 0f, dt * 5f);
            if (walking) distance += Speed * dt / Mathf.Lerp(StrideMetres, RunStrideMetres, run);
            StepPhase = (float)(distance % 1.0);

            // 숙였다 일어나기: 40 %까지 내려가고, 55 %까지 손이 닿아 있고, 끝에서 다시 선다
            float crouch = 0f, reach = 0f;
            if (CurrentAct != Act.None)
            {
                actTime += dt;
                float t = Mathf.Clamp01(actTime / ActSeconds);
                crouch = t < 0.4f ? Mathf.SmoothStep(0f, 1f, t / 0.4f) : t < 0.55f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.45f);
                if (CurrentAct == Act.PutDown) crouch *= 0.85f;
                reach = crouch * Mathf.Clamp01(ReachHeight / 0.95f);
                crouch *= Mathf.Max(0.1f, 1f - ReachHeight / 0.95f);
                if (t >= 1f) CurrentAct = Act.None;
            }
            Crouch = crouch;
            carry = Mathf.MoveTowards(carry, CarriedKind >= 0 ? 1f : 0f, dt * 3.5f);

            // 감정 표현: 걷거나 물건을 집으면 끊긴다
            if (CurrentEmote >= 0)
            {
                emoteTime += dt;
                if (walking || CurrentAct != Act.None || emoteTime >= emoteLength || (walkerRef != null && walkerRef.ShowsAir)) CurrentEmote = -1;
            }
            Squat = Mathf.MoveTowards(Squat, (walkerRef != null && walkerRef.ShowsCrouch) || toySquatOn ? 1f : 0f, dt * 5f);
            toySquatOn = false;
            Air = Mathf.MoveTowards(Air, walkerRef != null && walkerRef.ShowsAir ? 1f : 0f, dt * 7f);
            EmoteWeight = Mathf.MoveTowards(EmoteWeight, CurrentEmote >= 0 ? 1f : 0f, dt * 5f);
            if (EmoteWeight <= 0f && CurrentEmote < 0 && emotePlayable.IsValid())
            {
                graph.Disconnect(mixer, 3);
                emotePlayable.Destroy();
                emotePlayable = default;
            }

            // 동작 섞기: 서 있기 / 걷기 / 달리기, 그 위에 감정 표현
            if (graph.IsValid())
            {
                float e = emotePlayable.IsValid() ? Mathf.SmoothStep(0f, 1f, EmoteWeight) : 0f, body = 1f - e;
                float moving = amp * (1f - Air);                                   // 공중에서는 다리를 젓지 않는다
                float walkW = moving * (1f - run), runW = moving * run, idleW = 1f - moving;
                if (!walkPlayable.IsValid()) { idleW += walkW; walkW = 0f; }
                if (!runPlayable.IsValid()) { if (walkPlayable.IsValid()) walkW += runW; else idleW += runW; runW = 0f; }
                bool air = walkerRef != null && walkerRef.ShowsAir;
                if (air && !wasAir && jumpPlayable.IsValid()) jumpPlayable.SetTime(0.3);     // 웅크리는 앞부분은 건너뛴다
                if (!air && wasAir) { landBend = 1f; landBendSpeed = 0f; }                   // 땅에 닿았다
                wasAir = air;
                float squatW = crouchIdlePlayable.IsValid() ? Mathf.SmoothStep(0f, 1f, Squat) : 0f;
                float jumpW = jumpPlayable.IsValid() ? Air : 0f;
                float stand = body * (1f - squatW) * (1f - jumpW), low = body * squatW * (1f - jumpW);
                float lowWalk = crouchWalkPlayable.IsValid() ? amp : 0f;
                mixer.SetInputWeight(0, idlePlayable.IsValid() ? idleW * stand : 0f);
                mixer.SetInputWeight(1, walkW * stand);
                mixer.SetInputWeight(2, runW * stand);
                mixer.SetInputWeight(3, e);
                mixer.SetInputWeight(4, low * (1f - lowWalk));
                mixer.SetInputWeight(5, low * lowWalk);
                mixer.SetInputWeight(6, body * jumpW);
                if (crouchWalkPlayable.IsValid()) crouchWalkPlayable.SetSpeed(Mathf.Clamp(Speed / 1.3f, 0.6f, 1.8f));
                if (walkPlayable.IsValid()) walkPlayable.SetSpeed(Mathf.Clamp(Speed / 1.5f, 0.6f, 1.7f));
                if (runPlayable.IsValid()) runPlayable.SetSpeed(Mathf.Clamp(Speed / 5.2f, 0.7f, 1.4f));
            }

            // 동작 위에 얹는 것: 줍느라 허리를 숙이고 팔을 뻗는다. 물건을 들면 팔꿈치를 굽혀 허리께에 든다.
            Vector3 side = Model.right;
            // 앉기(C)와 점프: 무릎을 굽힌다. 앉으면 굽힌 만큼 몸이 내려가 발이 땅에 남고, 공중에서는 다리만 접힌다.
            float bySquat = crouchIdlePlayable.IsValid() ? 0f : Mathf.SmoothStep(0f, 1f, Squat);      // 동작 파일이 있으면 그것이 앉는다
            float knee = Mathf.Max(58f * bySquat, jumpPlayable.IsValid() ? 0f : 30f * Air);
            float drop = legLength * (1f - Mathf.Cos(58f * bySquat * Mathf.Deg2Rad));
            landBend = Mathf.SmoothDamp(landBend, 0f, ref landBendSpeed, 0.14f, 20f, dt);
            if (landBend > 0.01f && Squat < 0.05f)
            {
                float landKnee = LandKnee * landBend;
                knee = Mathf.Max(knee, landKnee);
                drop = Mathf.Max(drop, legLength * (1f - Mathf.Cos(landKnee * Mathf.Deg2Rad)));
            }
            if (knee > 0.01f)
                for (int i = 0; i < 6; i += 3)
                {
                    if (legs[i] == null || legs[i + 1] == null || legs[i + 2] == null) continue;
                    legs[i].rotation = Quaternion.AngleAxis(-knee, side) * legs[i].rotation;
                    legs[i + 1].rotation = Quaternion.AngleAxis(2f * knee, side) * legs[i + 1].rotation;
                    legs[i + 2].rotation = Quaternion.AngleAxis(-knee, side) * legs[i + 2].rotation;
                }
            if (!FirstPerson) Model.localPosition = new Vector3(0f, baseY - drop, 0f);
            // 놀잇감이 몸을 띄운다(널뛰기·그네·고무줄). 알려 주지 않으면 스르르 내려온다
            toyLiftNow = Vector3.Lerp(toyLiftNow, toyLiftOn ? toyLift : Vector3.zero, 1f - Mathf.Exp(-dt * (toyLiftOn ? 32f : 10f)));      // 널·그네를 바짝 따라간다(늦으면 발이 널에 박힌다)
            toyLiftOn = false;
            if (!FirstPerson && toyLiftNow.sqrMagnitude > 0.000001f) Model.position += toyLiftNow;
            ownDrop = drop;
            float bend = 52f * crouch + 14f * reach + 16f * bySquat;
            if (FirstPerson) bend *= Mathf.Lerp(0.3f, 1f, OwnThirdPerson);       // 눈은 제자리: 가슴이 눈 아래로 올라오면 안 된다
            if (spine != null && bend > 0.01f) spine.rotation = Quaternion.AngleAxis(bend, side) * spine.rotation;
            if (spine != null)
            {
                float seen = FirstPerson ? OwnThirdPerson : 1f;          // 1인칭에서는 눈앞의 가슴이 흔들리면 어지럽다
                float forwardLean = Vector3.Dot(leanNow, Model.forward) * LeanForward, sideLean = Vector3.Dot(leanNow, side) * LeanSide;
                breath += dt * (0.25f + 0.2f * run);
                float breathe = Mathf.Sin(breath * 2f * Mathf.PI) * 0.8f * (1f - amp) * (1f - EmoteWeight);
                if (seen > 0.01f)
                    spine.rotation = Quaternion.AngleAxis((forwardLean + breathe) * seen, side) * Quaternion.AngleAxis(-sideLean * seen, Model.forward) * spine.rotation;
            }
            float still = 1f - EmoteWeight;
            if (rightUpper != null)
            {
                float lift = 62f * reach + 30f * crouch + 12f * carry * still;
                if (lift > 0.01f) rightUpper.rotation = Quaternion.AngleAxis(-lift, side) * rightUpper.rotation;
            }
            if (rightLower != null && carry * still > 0.01f)
                rightLower.rotation = Quaternion.AngleAxis(-58f * carry * still * (1f - crouch), side) * rightLower.rotation;

            // 줍는 팔: 허리를 숙이는 동안 손목이 물건 놓인 자리로 간다(닿을 거리이고 몸 앞에 있을 때만)
            ReachWeight = 0f;
            if (CurrentAct == Act.PickUp && hasReach && rightUpper != null && rightLower != null && rightHand != null)
            {
                float at = Mathf.Clamp01(actTime / ActSeconds);
                float w = at < 0.36f ? Mathf.SmoothStep(0f, 1f, at / 0.36f) : at < 0.5f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (at - 0.5f) / 0.3f);
                Vector3 goal = reachTarget + Vector3.up * 0.07f, to = goal - rightUpper.position;
                float arm = Vector3.Distance(rightUpper.position, rightLower.position) + Vector3.Distance(rightLower.position, rightHand.position);
                if (to.magnitude < arm + 2.2f && Vector3.Dot(to.normalized, follow.forward) > -0.25f)
                {
                    ReachWeight = w * 0.92f;
                    Reach(rightUpper, rightLower, rightHand, null, goal, Vector3.down + side * 0.5f, default, ReachWeight);
                }
            }

            // 놀잇감을 잡은 손(DuskToys 가 프레임마다 알려 준다. 알려 주지 않으면 스르르 풀린다)
            holdLeftW = Mathf.MoveTowards(holdLeftW, holdLeftOn ? 1f : 0f, dt * 5f);
            holdRightW = Mathf.MoveTowards(holdRightW, holdRightOn ? 1f : 0f, dt * 5f);
            if (holdRightW > 0f) Reach(rightUpper, rightLower, rightHand, null, holdRight, Vector3.down + side * 0.5f, default, holdRightW * 0.95f);
            if (holdLeftW > 0f) Reach(leftUpper, leftLower, leftHand, null, holdLeft, Vector3.down - side * 0.5f, default, holdLeftW * 0.95f);
            holdLeftOn = holdRightOn = false;

            if (HoldPoint != null && rightHand != null)
            {
                Vector3 palm = rightMiddle != null ? rightMiddle.position : rightHand.position;
                HoldPoint.SetPositionAndRotation(palm + Vector3.down * 0.04f, follow.rotation);     // 물건은 손에서 똑바로 서 있다
            }

            if (FirstPerson) OwnView(dt);
            if (FirstPerson && toyLiftNow.sqrMagnitude > 0.000001f) Model.position += toyLiftNow;
        }

        bool toySquatOn;
        /// <summary>이번 프레임은 쪼그려 앉는다(화로·아궁이 앞). 놀잇감이 매 프레임 부른다.</summary>
        public void ToySquat() { toySquatOn = true; }
        Vector3 toyLift, toyLiftNow;
        bool toyLiftOn;
        /// <summary>이번 프레임에 몸(모형)을 이만큼 옮겨 그린다. 걷는 자리는 그대로다.</summary>
        public void ToyLift(Vector3 by) { toyLift = by; toyLiftOn = true; }
        Vector3 holdLeft, holdRight;
        float holdLeftW, holdRightW;
        bool holdLeftOn, holdRightOn;
        public float HoldWeight => Mathf.Max(holdLeftW, holdRightW);
        /// <summary>이번 프레임에 두 손(또는 한 손)을 이 자리에 둔다. 놀잇감의 손잡이·줄·연장.</summary>
        public void HoldHands(bool left, Vector3 leftAt, bool right, Vector3 rightAt)
        {
            if (left) { holdLeft = leftAt; holdLeftOn = true; }
            if (right) { holdRight = rightAt; holdRightOn = true; }
        }

        public const float ScrollForward = 0.34f;
        float ownLean, tight;
        public const float TightBack = 1.2f, TightRise = 0.2f, CabinBack = 0.55f;
        Vector3 scrollRight, scrollLeft;
        float scrollReach;

        /// <summary>어깨·팔꿈치·손목 세 마디로 손목을 target 에 가져간다(팔꿈치는 hint 쪽으로 굽고, 손가락은 fingers 쪽을 향한다).</summary>
        static void Reach(Transform upper, Transform lower, Transform hand, Transform knuckle, Vector3 target, Vector3 hint, Vector3 fingers, float weight)
        {
            if (upper == null || lower == null || hand == null || weight <= 0f) return;
            Vector3 a = upper.position;
            float ab = Vector3.Distance(a, lower.position), bc = Vector3.Distance(lower.position, hand.position);
            Vector3 to = Vector3.Lerp(hand.position, target, weight) - a;
            float d = Mathf.Clamp(to.magnitude, 0.05f, ab + bc - 0.005f);
            Vector3 dir = to.normalized;
            float along = (ab * ab + d * d - bc * bc) / (2f * d);
            float off = Mathf.Sqrt(Mathf.Max(0f, ab * ab - along * along));
            Vector3 bendTo = Vector3.ProjectOnPlane(hint, dir).normalized;
            Vector3 elbow = a + dir * along + bendTo * off;
            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, a + dir * d - lower.position) * lower.rotation;
            if (knuckle != null)
                hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(knuckle.position - hand.position, fingers), weight) * hand.rotation;
        }

        /// <summary>내 화면: 감정 표현을 하는 동안 카메라가 뒤로 부드럽게 빠졌다가, 끝나면 눈으로 돌아온다.</summary>
        void OwnView(float dt)
        {
            // V 로 고른 3인칭이거나, 1인칭이라도 감정 표현을 하는 동안에는 뒤로 빠진다(배그와 같다)
            bool third = CurrentEmote >= 0 || (walkerRef != null && walkerRef.ThirdPerson) || toyLiftNow.sqrMagnitude > 0.01f;      // 널뛰기·그네는 밖에서 본다(1인칭이면 널이 몸을 뚫고 지나가 보인다)
            // 두루마리를 손에 든 동안(걷기가 꺼져 있다)에는 눈앞에 펼쳐지므로 1인칭으로 돌아온다. 넣으면 다시 3인칭.
            if (walkerRef != null && !walkerRef.enabled) third = false;
            OwnThirdPerson = Mathf.MoveTowards(OwnThirdPerson, third ? 1f : 0f, dt * (third ? 2.6f : 3.2f));
            float t = Mathf.SmoothStep(0f, 1f, OwnThirdPerson);
            // 두루마리를 쥘 때는 어깨가 눈 바로 아래로 나와야 팔이 양 끝에 닿는다
            // 걷고 달리는 동작은 몸이 앞으로 기운다: 1인칭에서는 그만큼 더 뒤에 세워 가슴과 어깨가 눈앞에 나오지 않게 한다
            ownLean = Mathf.MoveTowards(ownLean, 0.24f * amp + 0.30f * amp * run + 0.20f * Squat, dt * 1.6f);
            Model.localPosition = new Vector3(0f, baseY - ownDrop, -(OwnBack + ownLean) * (1f - t) + ScrollForward * Mathf.SmoothStep(0f, 1f, scrollReach));
            // Alt 로 둘러보면 3인칭에서는 고개가 따라 돈다
            if (head != null && t > 0.3f && walkerRef != null && Mathf.Abs(walkerRef.LookYaw) > 0.5f)
                head.rotation = Quaternion.AngleAxis(Mathf.Clamp(walkerRef.LookYaw, -75f, 75f) * t, Vector3.up) * head.rotation;
            // 위아래를 보면 고개도 그 절반만큼 끄덕인다(감정 표현 중에는 동작이 고개를 쓴다)
            if (head != null && t > 0.3f && walkerRef != null && EmoteWeight < 0.5f)
                head.rotation = Quaternion.AngleAxis(Mathf.Clamp(walkerRef.Pitch * 0.5f, -30f, 30f) * t * (1f - EmoteWeight * 2f), Model.right) * head.rotation;
            // 눈앞의 머리: 1인칭에서는 줄여 없애고, 빠져나가면서 되돌린다
            if (head != null) head.localScale = Vector3.one * Mathf.Lerp(0.001f, 1f, Mathf.InverseLerp(0.15f, 0.5f, t));
            // 1인칭 손(DuskHandRig)이 떠 있는 동안에는 몸의 오른팔을 감춰 오른손이 둘이 되지 않게 한다
            var rig = DuskHandRig.Local;
            // 2026-12-15: 옛 1인칭 손 모형은 더 그리지 않는다(몸이 Mixamo 캐릭터라 어울리지 않고 튀어나왔다). 몸의 팔이 늘 보인다.
            bool showArm = true || rig == null;
            if (showArm != rightArmShown || rightUpper != null && (rightUpper.localScale.x < 0.5f) == showArm)
            {
                rightArmShown = showArm;
                if (rightUpper != null) rightUpper.localScale = showArm ? Vector3.one : Vector3.one * 0.001f;
            }

            var eyes = walkerRef != null ? walkerRef.eyes : null;
            if (eyes == null) return;

            // 두루마리를 쥐는 것은 이 몸의 두 팔이다(옛 손 모형은 없다): 양 끝의 쥘 자리로 팔을 뻗는다
            bool grips = DuskScroll.Grips(out var gripRight, out var gripLeft);
            if (grips) { scrollRight = gripRight; scrollLeft = gripLeft; }
            scrollReach = Mathf.MoveTowards(scrollReach, grips ? 1f : 0f, dt * 6f);
            if (scrollReach > 0f)
            {
                float k = Mathf.SmoothStep(0f, 1f, scrollReach);
                Vector3 middle = (scrollRight + scrollLeft) * 0.5f, up = eyes.transform.up;
                Reach(rightUpper, rightLower, rightHand, rightMiddle, scrollRight, Vector3.down + Model.right * 0.6f, (middle - scrollRight).normalized * 0.72f + up * 0.69f, k);
                Reach(leftUpper, leftLower, leftHand, leftMiddle, scrollLeft, Vector3.down - Model.right * 0.6f, (middle - scrollLeft).normalized * 0.72f + up * 0.69f, k);
            }
            if (t <= 0f) { eyes.transform.localPosition = walkerRef.EyeRest; camReady = false; camLag = Vector3.zero; freeSmooth = -1f; return; }
            Vector3 pivot = follow.TransformPoint(walkerRef.EyeRest);
            // 카메라가 몸보다 조금 늦게 온다: 몸이 간 만큼 뒤처졌다가 카메라 기준 좌우·상하·앞뒤로 따로 따라잡는다
            if (!camReady) { camPivotWas = pivot; camLag = Vector3.zero; camReady = true; }
            Vector3 moved = pivot - camPivotWas;
            camPivotWas = pivot;
            if (moved.sqrMagnitude > 4f || Carried) { moved = Vector3.zero; camLag = Vector3.zero; }       // 옮겨 놓였다(자리로, 전차로): 따라잡을 것이 없다
            Vector3 lagLocal = Quaternion.Inverse(eyes.transform.rotation) * (camLag - moved);
            lagLocal.x *= 1f - Damp(CamDampX, dt);
            lagLocal.y *= 1f - Damp(CamDampY, dt);
            lagLocal.z *= 1f - Damp(CamDampZ, dt);
            camLag = Vector3.ClampMagnitude(eyes.transform.rotation * lagLocal, CamLagMax);
            // 집 안이나 전차 안처럼 갇힌 곳에서는 카메라를 바짝 붙이고 낮춘다. 지붕과 전차 지붕에는 충돌체가 없어서
            // 충돌 검사만으로는 뚫고 나가기 때문에, 눈높이 위로 올라갈 수 있는 높이를 따로 막는다.
            var game = DuskLiarGame.Current;
            bool inside = Carried || (game != null && game.HouseAt(follow.position) >= 0);
            tight = Mathf.MoveTowards(tight, inside ? 1f : 0f, dt * 3f);
            float back = Mathf.Lerp(ThirdPersonBack, Carried ? CabinBack : TightBack, tight), sideways = Mathf.Lerp(ThirdPersonSide, 0.2f, tight);       // 전차 칸은 좁고 충돌체가 없다: 어깨 바로 뒤까지만
            Vector3 offset = eyes.transform.rotation * new Vector3(sideways, 0f, -back) + Vector3.up * Mathf.Lerp(ThirdPersonUp, 0.06f, tight);
            offset.y = Mathf.Clamp(offset.y, follow.position.y + 0.35f - pivot.y, Mathf.Lerp(1.3f, TightRise, tight));
            float length = Mathf.Max(0.05f, offset.magnitude);
            Vector3 dir = offset / length;
            // 벽이나 지붕 안으로 들어가지 않게, 가로막는 데까지만 물러난다
            float free = length;
            foreach (var hit in Physics.SphereCastAll(pivot, 0.2f, dir, length, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(follow) || hit.distance <= 0f) continue;
                free = Mathf.Min(free, hit.distance);
            }
            // 벽에 붙어 서 있으면 공 모양 검사는 처음부터 겹쳐 아무것도 못 잡는다: 가는 선으로 한 번 더 본다
            foreach (var hit in Physics.RaycastAll(pivot, dir, length + 0.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(follow)) continue;
                free = Mathf.Min(free, hit.distance - 0.2f);
            }
            // 막히면 바로 당기고, 풀리면 천천히 물러난다(문설주를 스칠 때 카메라가 튀지 않는다)
            if (freeSmooth < 0f || free < freeSmooth) freeSmooth = free;
            else freeSmooth += (free - freeSmooth) * Damp(CamRecover, dt);
            Vector3 spot = pivot + dir * (Mathf.Max(0.05f, freeSmooth - 0.05f) * t);
            // 늦게 따라오는 몫은 트인 곳에서만(집 안·전차 안에서는 없다), 그 사이에 가로막는 것이 없을 때만
            Vector3 lag = camLag * (t * (1f - tight));
            if (lag.sqrMagnitude > 0.0001f && !Physics.SphereCast(spot, 0.18f, lag.normalized, out _, lag.magnitude, ~0, QueryTriggerInteraction.Ignore)) spot += lag;
            eyes.transform.position = spot;
        }
    }
}

using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
    /// <summary>
    /// 플레이어의 이동과 시선. 2026-12-15부터 배틀그라운드 기본 조작을 따른다:
    /// WASD 이동, Shift 달리기, Ctrl 천천히 걷기, Space 점프, C 앉기(다시 누르면 일어남), V 1인칭/3인칭 전환,
    /// Alt 를 누른 채 마우스를 움직이면 몸은 그대로 두고 둘러본다(떼면 앞으로 돌아온다).
    /// 3인칭 카메라 자리는 DuskVillager 가 잡는다(여기서는 눈의 자리와 방향만 준다).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class BukchonWalker : NetworkBehaviour
    {
        public Camera eyes;
        public GameObject body;
        public Transform hands;
        [SerializeField] float moveSpeed = 3.9f;
        [Tooltip("Speed with Shift held while moving forward.")]
        [SerializeField] float runSpeed = 6.2f;
        [Tooltip("Metres per second squared: picking up speed, and coming to a stop.")]
        [SerializeField] float acceleration = 16f;
        [SerializeField] float braking = 22f;
        [Tooltip("Extra field of view at full run, degrees. Kept small.")]
        [SerializeField] float runFovKick = 2.5f;
        [SerializeField] float sensitivity = .115f;
        CharacterController capsule;
        float pitch, fallSpeed, stride, fovKick, standHeight, crouchBlend, airTime;
        Vector3 handRest, planar, standCenter, eyeBase;

        public const float SlowSpeed = 1.8f, CrouchSpeed = 1.9f, JumpHeight = 0.8f, Gravity = 18f, CrouchHeightPart = 0.62f, CrouchEyeDrop = 0.55f;
        // 2026-12-15 깃허브의 이름난 조작 코드에서 가져온 값(코드는 베끼지 않고 수치와 방식만):
        // 발이 떨어진 직후에도 잠깐 뛸 수 있고(코요테 0.12초), 닿기 직전에 누른 Space 는 닿자마자 먹는다(버퍼 0.15초). 연달아 뛰기는 0.25초 뒤.
        // 공중에서는 방향을 조금만 바꿀 수 있다(땅의 가속 16 에 견주어 7, 손을 떼면 2.5 로 천천히 줄어든다).
        public const float CoyoteTime = 0.12f, JumpBuffer = 0.15f, JumpCooldown = 0.25f, AirAcceleration = 7f, AirBraking = 2.5f, LandDipMax = 0.12f;
        float sinceGround = 9f, sinceJumpKey = 9f, sinceJump = 9f, landDip, landDipSpeed;
        bool wasGrounded, runLatched;
        const byte PoseCrouch = 1, PoseAir = 2;
        /// <summary>남들에게 보이는 자세(앉음, 공중). 주인만 쓴다.</summary>
        readonly NetworkVariable<byte> pose = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>Set by the scene while the player has to stay where they are (on the mat). Movement keys do nothing and no speed is kept.</summary>
        public bool Held { get; set; }
        /// <summary>Set while something else carries the player (riding the tram): looking round still works, walking and falling do not.</summary>
        public bool Carried { get; set; }
        /// <summary>Takes away whatever speed the owner has (after being moved aside or set down somewhere).</summary>
        public void StopDead() { planar = Vector3.zero; fallSpeed = 0f; IsRunning = false; }
        float floatUntil;
        /// <summary>맞아서 밀려난다(딱총): 옆으로 push, 위로 up(m/s). 공중에서는 속도가 천천히 줄어 멀리 간다.</summary>
        public void Knock(Vector3 push, float up)
        {
            push.y = 0f;
            planar += push;
            fallSpeed = Mathf.Max(fallSpeed, up);
            sinceGround = 9f;
            if (Crouched) SetCrouch(false);
        }
        /// <summary>잠깐 공중에 둥실 뜬다(요술 지팡이). 그동안 떨어지지 않고 천천히 떠오른다.</summary>
        public void Levitate(float seconds) { floatUntil = Time.time + seconds; }
        public bool Floating => Time.time < floatUntil;
        /// <summary>Horizontal speed the owner is moving at, metres per second.</summary>
        public float PlanarSpeed => planar.magnitude;
        /// <summary>True while Shift is turning this owner's walk into a run.</summary>
        public bool IsRunning { get; private set; }
        public float WalkSpeed => moveSpeed;
        public float RunSpeed => runSpeed;
        /// <summary>검수 스크립트용: 0 이 아니면 키 대신 이 값으로 걷는다(x 옆, y 앞, z 가 0.5 넘으면 달리기).</summary>
        public Vector3 Drive { get; set; }
        /// <summary>V 로 바꾸는 시점: true 면 어깨 뒤에서 본다.</summary>
        public bool ThirdPerson { get; set; }
        /// <summary>주인이 지금 앉아 있는가.</summary>
        public bool Crouched { get; private set; }
        /// <summary>Alt 로 둘러보는 중의 좌우 각도(몸 기준, 도).</summary>
        public float LookYaw { get; private set; }
        public float Pitch => pitch;
        /// <summary>지금 눈이 있어야 할 자리(몸 기준). 앉으면 내려간다.</summary>
        public Vector3 EyeRest => eyeBase + Vector3.down * (CrouchEyeDrop * Mathf.SmoothStep(0f, 1f, crouchBlend) + landDip);
        /// <summary>검수용: 지금 땅을 딛고 있는가, 마지막으로 땅을 뗀 뒤 지난 시간.</summary>
        public bool Grounded => capsule != null && capsule.isGrounded;
        public float SinceGround => sinceGround;
        /// <summary>검수 스크립트용: Space 를 누른 것처럼 한다.</summary>
        public void PressJump() { sinceJumpKey = 0f; }
        /// <summary>누구에게나 보이는 자세: 앉았는가, 공중에 떠 있는가.</summary>
        public bool ShowsCrouch => (pose.Value & PoseCrouch) != 0;
        public bool ShowsAir => (pose.Value & PoseAir) != 0;

        void Awake()
        {
            capsule = GetComponent<CharacterController>();
            standHeight = capsule.height;
            standCenter = capsule.center;
            capsule.enabled = false;
            eyeBase = eyes.transform.localPosition;
            eyes.gameObject.SetActive(false);
            handRest = hands.localPosition;
        }

        public override void OnNetworkSpawn()
        {
            body.SetActive(!IsOwner);
            if (!IsOwner) return;
            BukchonSession.Current.EnterWorld();
            capsule.enabled = true;
            eyes.gameObject.SetActive(true);
        }

        void Update()
        {
            if (!IsSpawned || !IsOwner || (!capsule.enabled && !Carried)) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) ReleaseCursor();
            if (Application.isFocused && mouse != null && mouse.leftButton.wasPressedThisFrame &&
                mouse.position.ReadValue().y < Screen.height - 65 && !BukchonSession.PointerOnMenu(mouse.position.ReadValue()))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            bool free = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
                Look(mouse.delta.ReadValue(), free);
            if (!free && LookYaw != 0f)
            {
                LookYaw = Mathf.MoveTowards(LookYaw, 0f, 540f * Time.deltaTime);      // 떼면 앞으로 돌아온다
                eyes.transform.localRotation = Quaternion.Euler(pitch, LookYaw, 0);
            }
            if (DuskChat.Typing) kb = null;                 // 채팅을 치는 동안 키는 글자다(마우스로 둘러보기는 된다)
            if (kb != null && kb.vKey.wasPressedThisFrame) ThirdPerson = !ThirdPerson;
            if (Carried)
            {
                // on the tram: the head turns, the feet are the car's
                planar = Vector3.zero;
                fallSpeed = 0f;
                IsRunning = false;
                SetCrouch(false);
                Settle(Time.deltaTime, false);
                return;
            }
            Vector2 move = Vector2.zero;
            bool shift = false, slow = false, jump = false;
            if (kb != null && !Held)
            {
                move.x = (kb.dKey.isPressed?1:0) - (kb.aKey.isPressed?1:0);
                move.y = (kb.wKey.isPressed?1:0) - (kb.sKey.isPressed?1:0);
                shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                slow = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
                jump = kb.spaceKey.wasPressedThisFrame;
                if (kb.cKey.wasPressedThisFrame) SetCrouch(!Crouched);
            }
            if (Held) SetCrouch(false);
            if (Drive != Vector3.zero && !Held) { move = new Vector2(Drive.x, Drive.y); shift = Drive.z > 0.5f; }
            Walk(move, shift, slow, jump, Time.deltaTime);
            Settle(Time.deltaTime, !capsule.isGrounded);
        }

        /// <summary>앉거나 일어난다. 머리 위가 막혀 있으면 일어나지 못한다.</summary>
        void SetCrouch(bool down)
        {
            if (down == Crouched) return;
            float low = standHeight * CrouchHeightPart;
            if (!down)
            {
                float r = capsule.radius * 0.9f;
                Vector3 from = transform.position + Vector3.up * (standCenter.y - standHeight * 0.5f + low - r);
                foreach (var hit in Physics.SphereCastAll(from, r, Vector3.up, standHeight - low, ~0, QueryTriggerInteraction.Ignore))
                    if (!hit.transform.IsChildOf(transform)) return;
            }
            Crouched = down;
            capsule.height = down ? low : standHeight;
            capsule.center = down ? standCenter + Vector3.down * ((standHeight - low) * 0.5f) : standCenter;
        }

        /// <summary>눈높이와 남들에게 보일 자세를 맞춘다.</summary>
        void Settle(float dt, bool inAir)
        {
            crouchBlend = Mathf.MoveTowards(crouchBlend, Crouched ? 1f : 0f, dt * 5f);
            eyes.transform.localPosition = EyeRest;
            airTime = inAir ? airTime + dt : 0f;
            // 착지하면 눈이 살짝 내려앉았다 돌아온다
            landDip = Mathf.SmoothDamp(landDip, 0f, ref landDipSpeed, 0.11f, 10f, dt);
            byte now = (byte)((Crouched ? PoseCrouch : 0) | (airTime > 0.15f ? PoseAir : 0));     // 계단·문턱에서는 뜬 걸로 치지 않는다
            if (pose.Value != now) pose.Value = now;
        }

        void Look(Vector2 delta, bool free)
        {
            if (free) LookYaw = Mathf.Clamp(LookYaw + delta.x*sensitivity, ThirdPerson ? -170f : -100f, ThirdPerson ? 170f : 100f);
            else transform.Rotate(0,delta.x*sensitivity,0);
            pitch = Mathf.Clamp(pitch - delta.y*sensitivity,-77,77);
            eyes.transform.localRotation = Quaternion.Euler(pitch,LookYaw,0);
        }

        void Walk(Vector2 input, bool shift, bool slow, bool jump, float dt)
        {
            Vector2 move = Vector2.ClampMagnitude(input,1);
            // running is forward only: backing away and side-stepping stay at walking pace
            bool grounded = capsule.isGrounded;
            bool wantsRun = shift && move.y > 0.5f && !Held;
            if (grounded) runLatched = wantsRun; else wantsRun = runLatched && move.y > 0.5f;     // 공중에서는 달리기를 새로 켜지 못한다
            if (wantsRun && Crouched) SetCrouch(false);         // 달리려면 일어난다
            IsRunning = wantsRun && !Crouched;
            float top = Crouched ? CrouchSpeed : IsRunning ? runSpeed : slow ? SlowSpeed : moveSpeed;
            Vector3 wanted = (transform.forward*move.y + transform.right*move.x) * top;
            if (Held) planar = Vector3.zero;
            else
            {
                // speed comes up and goes down over a few frames instead of switching; turning stays immediate
                float rate = wanted.sqrMagnitude > planar.sqrMagnitude ? acceleration : braking;
                if (!grounded) rate = move.sqrMagnitude > 0.01f ? AirAcceleration : AirBraking;
                planar = Vector3.MoveTowards(planar, wanted, rate*dt);
            }
            sinceGround = grounded ? 0f : sinceGround + dt;
            sinceJumpKey = jump ? 0f : sinceJumpKey + dt;
            sinceJump += dt;
            if (grounded && !wasGrounded && fallSpeed < -3f)
                landDip = Mathf.Min(LandDipMax, landDip + (-fallSpeed - 3f) * 0.02f);
            if (grounded && fallSpeed<0) fallSpeed=-2f;
            else if (!grounded && wasGrounded && fallSpeed < 0f) fallSpeed = 0f;      // 턱에서 걸어 나갔다: 바닥에 붙이던 속도를 버린다
            wasGrounded = grounded;
            if (sinceJumpKey < JumpBuffer && sinceGround < CoyoteTime && sinceJump > JumpCooldown && !Held)
            {
                sinceJumpKey = 9f;
                if (Crouched) SetCrouch(false);                  // 앉은 채 Space: 일어난다
                else
                {
                    fallSpeed = Mathf.Sqrt(2f * Gravity * JumpHeight);
                    sinceJump = 0f;
                    sinceGround = 9f;
                }
            }
            if (Time.time < floatUntil) fallSpeed = Mathf.MoveTowards(fallSpeed, floatUntil - Time.time > 0.5f ? 0.9f : 0f, 14f * dt);      // 둥실: 떨어지지 않는다
            else fallSpeed = Mathf.Max(-28f, fallSpeed-Gravity*dt);
            Vector3 before = transform.position;
            capsule.Move((planar+Vector3.up*fallSpeed)*dt);
            if (dt > 0f && !Held)
            {
                // a wall, a door post or a counter takes the speed away, so nobody slides along it at a run or lurches off it
                Vector3 done = (transform.position - before) / dt;
                done.y = 0;
                // (steps and thresholds cost a little every frame and are left alone)
                if (done.sqrMagnitude < planar.sqrMagnitude * 0.3f) planar = Vector3.MoveTowards(planar, done, braking*dt);
            }
            float pace = Mathf.Clamp01(planar.magnitude / Mathf.Max(0.1f, moveSpeed));
            float run = Mathf.Clamp01((planar.magnitude - moveSpeed) / Mathf.Max(0.1f, runSpeed - moveSpeed));
            stride += dt*pace*(8f + 2.5f*run);
            hands.localPosition = handRest + new Vector3(Mathf.Sin(stride*.5f)*.009f, Mathf.Abs(Mathf.Sin(stride))*.009f, 0)*pace;
            // the only thing the eyes do at a run: the view opens by a couple of degrees and closes again
            float kick = Mathf.MoveTowards(fovKick, run*runFovKick, dt*9f);
            if (!Mathf.Approximately(kick, fovKick))
            {
                eyes.fieldOfView += kick - fovKick;
                fovKick = kick;
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && IsSpawned && IsOwner)
            {
                ReleaseCursor();
                planar = Vector3.zero;              // nothing carries on while the window is in the background
                IsRunning = false;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner) ReleaseCursor();
        }

        static void ReleaseCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}

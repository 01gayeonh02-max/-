using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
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
        float pitch, fallSpeed, stride, fovKick;
        Vector3 handRest, planar;

        /// <summary>Set by the scene while the player has to stay where they are (on the mat). Movement keys do nothing and no speed is kept.</summary>
        public bool Held { get; set; }
        /// <summary>Set while something else carries the player (riding the tram): looking round still works, walking and falling do not.</summary>
        public bool Carried { get; set; }
        /// <summary>Takes away whatever speed the owner has (after being moved aside or set down somewhere).</summary>
        public void StopDead() { planar = Vector3.zero; fallSpeed = 0f; IsRunning = false; }
        /// <summary>Horizontal speed the owner is moving at, metres per second.</summary>
        public float PlanarSpeed => planar.magnitude;
        /// <summary>True while Shift is turning this owner's walk into a run.</summary>
        public bool IsRunning { get; private set; }
        public float WalkSpeed => moveSpeed;
        public float RunSpeed => runSpeed;

        void Awake()
        {
            capsule = GetComponent<CharacterController>();
            capsule.enabled = false;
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
                mouse.position.ReadValue().y < Screen.height - 65)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
                Look(mouse.delta.ReadValue());
            if (Carried)
            {
                // on the tram: the head turns, the feet are the car's
                planar = Vector3.zero;
                fallSpeed = 0f;
                IsRunning = false;
                return;
            }
            Vector2 move = Vector2.zero;
            bool shift = false;
            if (kb != null && !Held)
            {
                move.x = (kb.dKey.isPressed?1:0) - (kb.aKey.isPressed?1:0);
                move.y = (kb.wKey.isPressed?1:0) - (kb.sKey.isPressed?1:0);
                shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }
            Walk(move, shift, Time.deltaTime);
        }

        void Look(Vector2 delta)
        {
            transform.Rotate(0,delta.x*sensitivity,0);
            pitch = Mathf.Clamp(pitch - delta.y*sensitivity,-77,77);
            eyes.transform.localRotation = Quaternion.Euler(pitch,0,0);
        }

        void Walk(Vector2 input, bool shift, float dt)
        {
            Vector2 move = Vector2.ClampMagnitude(input,1);
            // running is forward only: backing away and side-stepping stay at walking pace
            IsRunning = shift && move.y > 0.5f && !Held;
            float top = IsRunning ? runSpeed : moveSpeed;
            Vector3 wanted = (transform.forward*move.y + transform.right*move.x) * top;
            if (Held) planar = Vector3.zero;
            else
            {
                // speed comes up and goes down over a few frames instead of switching; turning stays immediate
                float rate = wanted.sqrMagnitude > planar.sqrMagnitude ? acceleration : braking;
                planar = Vector3.MoveTowards(planar, wanted, rate*dt);
            }
            if (capsule.isGrounded && fallSpeed<0) fallSpeed=-2f;
            fallSpeed = Mathf.Max(-28f, fallSpeed-18f*dt);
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

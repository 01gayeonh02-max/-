using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BlurryMemory
{
    /// <summary>
    /// Dusk alley only. Reuses BukchonSession / BukchonWalker / BukchonPlayer unchanged: once the local player
    /// object exists and DuskLiarGame has given it a seat, its owner moves it from the old plaza seat onto that mat
    /// in the yard and switches its camera to the sky and the scene's colour grade.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class BukchonDuskArrival : MonoBehaviour
    {
        public Transform walkStart;
        public Transform walkTurn;
        [Tooltip("Editor Play only: open the room straight away so the alley can be walked without the menu.")]
        public bool autoHostInEditor = true;
        [Tooltip("Height of WalkStart above the ground (the eye height it marks).")]
        public float anchorEyeHeight = 1.6f;
        [Range(57f, 60f)] public float fieldOfView = 58f;
        [Tooltip("Size of the first-person hands relative to the prefab.")]
        [Range(0.3f, 1f)] public float handScale = 0.62f;
        [Tooltip("Extra offset of the hands in eye space (metres).")]
        public Vector3 handDrop = new(0f, -0.06f, 0.04f);

        const string HandRig = "Dusk Hand Rig";
        static readonly Vector3 HandPivot = new(0f, -0.22f, 0.45f);   // middle of the prefab's hands, in eye space

        NetworkObject placed;
        DuskLiarGame game;

        void Awake()
        {
            // The round lives beside this component; older builds of the scene get it added here.
            game = GetComponent<DuskLiarGame>();
            if (game == null) game = gameObject.AddComponent<DuskLiarGame>();
            if (game.walkStart == null) game.walkStart = walkStart;
            if (game.walkTurn == null) game.walkTurn = walkTurn;
            game.anchorEyeHeight = anchorEyeHeight;
        }

        IEnumerator Start()
        {
            yield return null;
            if (!autoHostInEditor || !Application.isEditor || Application.isBatchMode) yield break;
            var manager = NetworkManager.Singleton;
            if (BukchonSession.Current != null && manager != null && !manager.IsListening)
                BukchonSession.Current.Host();
        }

        void Update()
        {
            var manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening || manager.LocalClient == null)
            {
                placed = null;
                return;
            }
            var player = manager.LocalClient.PlayerObject;
            if (player == null || player == placed || !player.IsSpawned) return;
            if (game.LocalSeat < 0) return;         // the host has not handed this player a seat yet
            Place(player);
            placed = player;
            game.RequestReady();
        }

        // ------------------------------------------------------------------ gathering on the mats (reveal .. vote)
        /// <summary>True while the local player is being brought back to the mat; false once standing there.</summary>
        public bool IsGathering { get; private set; }
        /// <summary>True from the reveal to the end of the vote: the local player stays on the mat and may only look round.</summary>
        public bool IsSeated { get; private set; }

        static readonly System.Reflection.FieldInfo PitchField =
            typeof(BukchonWalker).GetField("pitch", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        /// <summary>0..1 darkness over the local view while a far-off player is brought to the mat.</summary>
        public float Blackout { get; private set; }
        /// <summary>How the last gathering went: false = turned / stepped in place, true = dark, then put on the mat.</summary>
        public bool GatherSummoned { get; private set; }
        /// <summary>Further than this from the mat, or with anything solid in between, the player is not slid across the alley.</summary>
        public const float GlideRange = 3.2f, FadeOutSeconds = 0.22f, DarkSeconds = 0.08f, FadeInSeconds = 0.35f;

        int gatheredRound = -1, gatherMode;      // 0 glide, 1 going dark, 2 coming back
        float gatherTime, gatherSeconds, gatherPitch;
        static readonly RaycastHit[] hits = new RaycastHit[16];

        // nothing but people between here and the mat (chest height)
        static bool ClearWay(Vector3 from, Vector3 to)
        {
            Vector3 a = from + Vector3.up * 1.1f, b = to + Vector3.up * 1.1f, d = b - a;
            float length = d.magnitude;
            if (length < 0.05f) return true;
            int n = Physics.SphereCastNonAlloc(a, 0.18f, d / length, hits, length, ~0, QueryTriggerInteraction.Ignore);
            if (n >= hits.Length) return false;
            for (int i = 0; i < n; i++)
                if (hits[i].collider != null && hits[i].collider.GetComponentInParent<BukchonWalker>() == null) return false;
            return true;
        }

        static void MoveTo(NetworkObject player, Vector3 feet, Quaternion facing)
        {
            var capsule = player.GetComponent<CharacterController>();
            bool wasEnabled = capsule != null && capsule.enabled;
            if (capsule != null) capsule.enabled = false;
            var sync = player.GetComponent<NetworkTransform>();
            bool moved = false;
            if (sync != null)
            {
                // a teleport, so the other screens do not interpolate the player through the walls either
                try { sync.Teleport(feet, facing, player.transform.localScale); moved = true; }
                catch (System.Exception) { moved = false; }
            }
            if (!moved) player.transform.SetPositionAndRotation(feet, facing);
            if (capsule != null) capsule.enabled = wasEnabled;
        }

        static void SetPitch(BukchonWalker walker, float pitch)
        {
            if (walker == null || walker.eyes == null) return;
            walker.eyes.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            if (PitchField != null) PitchField.SetValue(walker, pitch);     // so the walker's own look carries on from here
        }

        void OnGUI()
        {
            if (Blackout <= 0.001f || Event.current.type != EventType.Repaint) return;
            GUI.depth = 50;                                                  // behind the round's HUD
            var prior = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, Blackout);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = prior;
        }
        Vector3 gatherFrom;
        Quaternion gatherFacing;

        // Runs after BukchonWalker has moved the player this frame. The walker itself is untouched: its mouse-look keeps
        // working, and whatever step it took is undone here before anything is drawn or sent.
        void LateUpdate()
        {
            var player = game != null ? game.LocalPlayer : null;
            var phase = game != null ? game.Phase : DuskPhase.Waiting;
            bool seated = player != null && player.IsSpawned && player == placed && game.LocalSeat >= 0 &&
                          (phase == DuskPhase.Briefing || phase == DuskPhase.Reveal || phase == DuskPhase.Speech || phase == DuskPhase.FreeTalk || phase == DuskPhase.Vote || phase == DuskPhase.Guess);
            IsSeated = seated;
            // on the mat the movement keys do nothing, and no speed is carried into the moment the mat lets go
            var localWalker = player != null ? player.GetComponent<BukchonWalker>() : null;
            if (localWalker != null) localWalker.Held = seated;
            if (!seated)
            {
                IsGathering = false;
                Blackout = Mathf.MoveTowards(Blackout, 0f, Time.deltaTime / FadeInSeconds);
                if (phase == DuskPhase.Waiting || phase == DuskPhase.Starting || phase == DuskPhase.Collect) gatheredRound = -1;
                return;
            }
            Vector3 mat = game.SpawnPosition(game.LocalSeat);
            var body = player.transform;
            var walker = player.GetComponent<BukchonWalker>();
            // two gatherings a round: for the scroll (nobody sets off before all five are ready), and for the reveal
            int gathering = game.Round * 2 + (phase == DuskPhase.Briefing ? 0 : 1);
            if (gatheredRound != gathering)
            {
                // the reveal has begun: come back from wherever this player is, by the shortest turn, to face the middle
                gatheredRound = gathering;
                gatherFrom = body.position;
                gatherFacing = body.rotation;
                gatherTime = 0f;
                Vector3 flat = mat - gatherFrom;
                flat.y = 0;
                // Only someone already at the yard, with nothing in the way, turns and steps onto the mat. From further off,
                // or from behind a wall, the view goes dark for a moment and the player is on the mat when it returns.
                bool near = flat.magnitude <= GlideRange && Mathf.Abs(mat.y - gatherFrom.y) < 0.6f && ClearWay(gatherFrom, mat);
                GatherSummoned = !near;
                gatherMode = near ? 0 : 1;
                gatherSeconds = flat.magnitude < 0.15f ? 0.45f : Mathf.Clamp(flat.magnitude / 3.2f, 0.5f, 1.0f);
                gatherPitch = walker != null && walker.eyes != null ? Mathf.DeltaAngle(0f, walker.eyes.transform.localEulerAngles.x) : 0f;
                IsGathering = true;
            }
            Vector3 position = mat;
            if (IsGathering && gatherMode == 0)
            {
                gatherTime += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(gatherTime / gatherSeconds));
                position = Vector3.Lerp(gatherFrom, mat, k);
                body.rotation = Quaternion.Slerp(gatherFacing, game.SeatRotation(game.LocalSeat), k);
                SetPitch(walker, Mathf.Lerp(gatherPitch, 0f, k));
                if (gatherTime >= gatherSeconds) IsGathering = false;               // from now on the head is free to turn
            }
            else if (IsGathering && gatherMode == 1)
            {
                gatherTime += Time.unscaledDeltaTime;
                Blackout = Mathf.Clamp01(gatherTime / FadeOutSeconds);
                position = gatherFrom;                                              // stands still while the view closes
                if (gatherTime >= FadeOutSeconds + DarkSeconds)
                {
                    MoveTo(player, mat, game.SeatRotation(game.LocalSeat));
                    SetPitch(walker, 0f);
                    gatherMode = 2;
                    gatherTime = 0f;
                    return;
                }
            }
            else if (IsGathering)
            {
                gatherTime += Time.unscaledDeltaTime;
                Blackout = 1f - Mathf.Clamp01(gatherTime / FadeInSeconds);
                if (gatherTime >= FadeInSeconds) { Blackout = 0f; IsGathering = false; }
            }
            else Blackout = 0f;
            var capsule = player.GetComponent<CharacterController>();
            bool wasEnabled = capsule != null && capsule.enabled;
            if (capsule != null) capsule.enabled = false;
            body.position = position;
            if (capsule != null) capsule.enabled = wasEnabled;
        }

        void Place(NetworkObject player)
        {
            if (walkStart == null || walkTurn == null) return;
            // Each player appears on their own mat in the yard, facing the middle.
            // The room's approval already spawned the player here (DuskLiarGame.SpawnOnMat); this only corrects a player
            // that is somewhere else, e.g. a scene built before that, so nothing jumps on the first frame.
            Vector3 feet = game.SpawnPosition(game.LocalSeat);
            Quaternion facing = game.SeatRotation(game.LocalSeat);
            if ((player.transform.position - feet).sqrMagnitude > 0.01f || Quaternion.Angle(player.transform.rotation, facing) > 2f)
                MoveTo(player, feet, facing);

            var eyes = player.GetComponentInChildren<Camera>(true);
            if (eyes != null)
            {
                eyes.clearFlags = CameraClearFlags.Skybox;
                eyes.farClipPlane = Mathf.Max(eyes.farClipPlane, 320f);
                eyes.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                eyes.fieldOfView = fieldOfView;
            }

            // Smaller, lower first-person hands for this scene only. BukchonWalker rewrites hands.localPosition every
            // frame, so the change lives on a parent rig added to this spawned instance; the prefab is untouched.
            var walker = player.GetComponent<BukchonWalker>();
            // Preferred: the modelled hand, wrist and cotton sleeve. The scaled-down block hands below remain only
            // as the fallback when Resources/DuskHand.fbx is not there.
            var stage = GetComponent<DuskLiarStage>();
            if (walker != null && walker.hands != null && eyes != null &&
                DuskHandRig.Attach(walker, eyes, game, stage != null ? stage.litTemplate : null) != null) return;
            if (walker != null && walker.hands != null && walker.hands.parent != null && walker.hands.parent.name != HandRig)
            {
                var rig = new GameObject(HandRig).transform;
                rig.SetParent(walker.hands.parent, false);
                rig.localPosition = HandPivot * (1f - handScale) + handDrop;
                rig.localScale = Vector3.one * handScale;
                walker.hands.SetParent(rig, false);
            }
        }
    }
}

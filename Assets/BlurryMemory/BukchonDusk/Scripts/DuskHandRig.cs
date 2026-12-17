using UnityEngine;
using UnityEngine.Rendering;

namespace BlurryMemory
{
    /// <summary>
    /// First-person right hand for the dusk alley only: the MakeHuman (CC0) hand skinned to finger bones plus the
    /// cotton sleeve (ArtSource/BukchonDusk/build_people.py -> Resources/DuskHand.fbx), posed here on the local
    /// player's spawned instance. The player prefab is not touched; its block hands are switched off on this instance.
    /// Empty-handed the hand rests at the lower right edge of the view; it comes up only while carrying something,
    /// and dips once, fingers opening and closing, when the host confirms that an object was taken or put down.
    /// </summary>
    public sealed class DuskHandRig : MonoBehaviour
    {
        public static DuskHandRig Local { get; private set; }
        /// <summary>Where the carried object sits, against the palm.</summary>
        public Transform HoldPoint { get; private set; }
        /// <summary>0 none, 1 taking, 2 putting down; and how far through that gesture (0..1).</summary>
        public int Gesture => gesture < 0f ? 0 : gestureTakes ? 1 : 2;
        public float GestureProgress => gesture < 0f ? 0f : Mathf.Clamp01(gesture / pickSeconds);
        public float Grip => shownGrip;
        /// <summary>0 in view .. 1 put away below the view. With the player's own body under the eyes, the empty hand
        /// goes down out of sight as the head tips down, and the body's own right arm is what is seen there instead.</summary>
        public float Retired { get; private set; }
        Renderer[] drawn = System.Array.Empty<Renderer>();
        bool drawnOn = true;

        [Header("Poses in eye space (metres, degrees)")]
        public Vector3 restPosition = new(0.235f, -0.305f, 0.40f);
        public Vector3 restAngles = new(-8f, -10f, -28f);
        public Vector3 holdPosition = new(0.215f, -0.235f, 0.47f);
        public Vector3 holdAngles = new(-14f, -12f, -72f);
        public Vector3 reachPosition = new(0.13f, -0.33f, 0.66f);
        public Vector3 reachAngles = new(38f, -6f, -20f);
        public float pickSeconds = 0.45f;

        const float ExpectedReach = 0.0983f;        // wrist to middle knuckle in build_people.py

        DuskLiarGame game;
        Transform root, walkerRoot;
        readonly Transform[,] bones = new Transform[5, 3];      // [finger 0 = thumb .. 4 = little, joint]
        readonly Quaternion[,] rest = new Quaternion[5, 3];     // rotation relative to the hand root at rest
        readonly Vector3[] curlAxis = new Vector3[5];
        Vector3 lastFeet, shownPosition;
        Quaternion shownRotation;
        float stride, moving, gesture = -1f, grip, shownGrip;
        bool gestureTakes, wasHolding;
        Material skinMaterial, cottonMaterial;

        /// <summary>Builds the rig under the local player's camera. Returns null (and changes nothing) if the model is missing.</summary>
        public static DuskHandRig Attach(BukchonWalker walker, Camera eyes, DuskLiarGame game, Material template)
        {
            if (walker == null || eyes == null) return null;
            var existing = eyes.GetComponentInChildren<DuskHandRig>(true);
            if (existing != null) return existing;
            var model = Resources.Load<GameObject>("DuskHand");
            if (model == null) return null;

            var rootObject = new GameObject("Dusk Hand");
            rootObject.transform.SetParent(eyes.transform, false);
            var instance = Instantiate(model, rootObject.transform, false);
            instance.name = "DuskHand";
            var all = instance.GetComponentsInChildren<Transform>(true);
            Transform Find(string n) { foreach (var t in all) if (t.name == n) return t; return null; }
            Transform wrist = Find("Wrist"), index = Find("F2_1"), middle = Find("F3_1"), little = Find("F5_1");
            if (wrist == null || index == null || middle == null || little == null)
            {
                Destroy(rootObject);
                return null;
            }
            var rig = rootObject.AddComponent<DuskHandRig>();
            rig.game = game;
            rig.root = rootObject.transform;
            rig.walkerRoot = walker.transform;

            // Bring the model into the hand frame whatever the importer did with axes and units:
            // wrist on the root, fingers along +z, back of the hand up, index on the left (-x).
            Vector3 P(Transform t) => rig.root.InverseTransformPoint(t.position);
            Vector3 forward = (P(middle) - P(wrist)).normalized;
            Vector3 side = (P(little) - P(index)).normalized;
            Vector3 up = Vector3.Cross(forward, side).normalized;
            instance.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up)) * instance.transform.localRotation;
            float reach = (P(middle) - P(wrist)).magnitude;
            if (reach > 0.0001f && Mathf.Abs(reach / ExpectedReach - 1f) > 0.05f) instance.transform.localScale *= ExpectedReach / reach;
            instance.transform.localPosition -= P(wrist);

            var skin = rig.skinMaterial = Make(template, "Dusk Skin", new Color(0.78f, 0.58f, 0.46f), 0.30f);
            var cotton = rig.cottonMaterial = DuskCloth.Make(template, "Dusk Cotton", DuskVillager.JacketColor(game != null ? game.LocalSeat : 0));
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = r.name.StartsWith("Sleeve") ? cotton : skin;
                r.shadowCastingMode = ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
            }
            foreach (var animator in instance.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            rig.drawn = instance.GetComponentsInChildren<Renderer>(true);

            Quaternion inverseRoot = Quaternion.Inverse(rig.root.rotation);
            for (int f = 0; f < 5; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    var bone = rig.bones[f, j] = Find("F" + (f + 1) + "_" + (j + 1));
                    if (bone != null) rig.rest[f, j] = inverseRoot * bone.rotation;
                }
                if (rig.bones[f, 0] == null || rig.bones[f, 1] == null) continue;
                Vector3 along = (P(rig.bones[f, 1]) - P(rig.bones[f, 0])).normalized;
                // fingers close toward the palm (down); the thumb closes across it, toward the little finger and down
                Vector3 toward = f == 0 ? (Vector3.right * 0.8f + Vector3.down * 0.6f).normalized : Vector3.down;
                rig.curlAxis[f] = Vector3.Cross(along, toward).normalized;
            }

            var hold = new GameObject("Hold Point").transform;
            hold.SetParent(rig.root, false);
            hold.localPosition = new Vector3(-0.004f, -0.05f, 0.075f);
            hold.localRotation = Quaternion.Euler(0, 0, 72f);       // undoes the carrying roll, so objects stay upright
            rig.HoldPoint = hold;

            walker.hands.gameObject.SetActive(false);               // this instance only
            eyes.nearClipPlane = Mathf.Min(eyes.nearClipPlane, 0.04f);
            rig.shownPosition = rig.restPosition + Vector3.down * 0.2f;
            rig.shownRotation = Quaternion.Euler(rig.restAngles);
            rig.lastFeet = walker.transform.position;
            Local = rig;
            return rig;
        }

        static Material Make(Material template, string name, Color colour, float smoothness)
        {
            var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = name;
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            return m;
        }

        void OnDestroy()
        {
            if (Local == this) Local = null;
            if (skinMaterial != null) Destroy(skinMaterial);
            if (cottonMaterial != null) Destroy(cottonMaterial);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            bool holding = game != null && game.LocalHeldItem >= 0;
            if (holding != wasHolding)
            {
                wasHolding = holding;
                gesture = 0f;
                gestureTakes = holding;
            }

            // walking: a small sway, and the hand sinks a little so it never crosses the view
            Vector3 feet = walkerRoot != null ? walkerRoot.position : lastFeet;
            Vector3 step = feet - lastFeet;
            step.y = 0;
            lastFeet = feet;
            float speed = dt > 0f ? step.magnitude / dt : 0f;
            moving = Mathf.Lerp(moving, Mathf.Clamp01(speed / 3.5f), 1f - Mathf.Exp(-8f * dt));
            stride += speed * dt * 2.1f;

            Vector3 position = holding ? holdPosition : restPosition;
            Quaternion rotation = Quaternion.Euler(holding ? holdAngles : restAngles);
            grip = holding ? 0.8f : 0f;
            position += new Vector3(Mathf.Sin(stride * 0.5f) * 0.004f, Mathf.Abs(Mathf.Sin(stride)) * 0.006f - (holding ? 0.03f : 0.022f), 0f) * moving;

            if (gesture >= 0f)
            {
                gesture += dt;
                float t = Mathf.Clamp01(gesture / pickSeconds);
                float reach = Mathf.Sin(t * Mathf.PI);                       // out and back, no overshoot
                reach = reach * reach * (gestureTakes ? 0.85f : 0.55f);
                position = Vector3.Lerp(position, reachPosition, reach);
                rotation = Quaternion.Slerp(rotation, Quaternion.Euler(reachAngles), reach);
                // taking: open on the way down, close at the bottom; putting down: closed, then open
                grip = gestureTakes ? Mathf.Lerp(-0.45f, 0.8f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.7f, t)))
                                    : Mathf.Lerp(0.8f, -0.3f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.55f, t))) *
                                      (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, t)));
                if (t >= 1f) gesture = -1f;
            }

            float follow = 1f - Mathf.Exp(-14f * dt);
            shownPosition = Vector3.Lerp(shownPosition, position, follow);
            shownRotation = Quaternion.Slerp(shownRotation, rotation, follow);
            shownGrip = Mathf.Lerp(shownGrip, grip, 1f - Mathf.Exp(-18f * dt));
            float pitch = root.parent != null ? Mathf.DeltaAngle(0f, root.parent.localEulerAngles.x) : 0f;
            bool free = !holding && gesture < 0f && DuskVillager.Own != null;
            Retired = Mathf.MoveTowards(Retired, free ? Mathf.InverseLerp(62f, 70f, pitch) : 0f, dt * 6f);
            bool on = false;     // 2026-12-15: 옛 손 모형은 그리지 않는다. 몸(Mixamo 캐릭터)의 팔이 보인다. 물건 자리 계산만 남긴다
            if (on != drawnOn)
            {
                drawnOn = on;
                foreach (var r in drawn) if (r != null) r.enabled = on;
            }
            root.localPosition = shownPosition + Vector3.down * (0.12f * Retired);
            root.localRotation = shownRotation;
            Pose(shownGrip);
        }

        /// <summary>-0.5 open, 0 relaxed (the modelled pose), 1 closed round an object.</summary>
        void Pose(float g)
        {
            for (int f = 0; f < 5; f++)
            {
                Quaternion turned = Quaternion.identity;
                for (int j = 0; j < 3; j++)
                {
                    var bone = bones[f, j];
                    if (bone == null) break;
                    float angle = f == 0
                        ? Bend(g, j == 0 ? -6f : -3f, 0f, j == 0 ? 14f : j == 1 ? 22f : 30f)
                        : Bend(g, j == 0 ? -8f : -6f, j == 0 ? 3f : 5f, j == 0 ? 48f + 2f * f : j == 1 ? 62f : 40f);
                    turned *= Quaternion.AngleAxis(angle, curlAxis[f]);
                    bone.rotation = root.rotation * turned * rest[f, j];
                }
            }
        }

        static float Bend(float g, float open, float relaxed, float closed) =>
            g < 0f ? Mathf.Lerp(relaxed, open, Mathf.Clamp01(-g * 2f)) : Mathf.Lerp(relaxed, closed, Mathf.Clamp01(g));
    }
}

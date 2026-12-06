using System.Collections.Generic;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// What the other players look like in the dusk alley: a jointed figure in period dress
    /// (ArtSource/BukchonDusk/build_people.py -> Resources/DuskVillager.fbx; MakeHuman CC0 head and hands) put on a
    /// remote player's spawned instance in place of the prefab's block body. It walks from the real movement of the
    /// networked transform (left/right steps, arm swing, standing still) and bends down to take or put down an
    /// object when the host's state says so. It is ordinary opaque geometry: walls hide it like anything else.
    /// </summary>
    public sealed class DuskVillager : MonoBehaviour
    {
        public enum Gait { Idle, Walk, Run }
        /// <summary>0 walking .. 1 running, from the speed the networked transform really has.</summary>
        public float RunBlend { get; private set; }
        public const float RunFromSpeed = 4.9f, RunStrideMetres = 2.3f;
        float run;
        public enum Act { None, PickUp, PutDown }

        public Gait CurrentGait { get; private set; }
        /// <summary>0..1 through one left-right pair of steps; below 0.5 the right foot is forward.</summary>
        public float StepPhase { get; private set; }
        public float Speed { get; private set; }
        /// <summary>Set while the player rides the tram: the figure stands still however fast it is carried.</summary>
        public bool Carried { get; set; }
        public Act CurrentAct { get; private set; }
        public float ActProgress => CurrentAct == Act.None ? 0f : Mathf.Clamp01(actTime / ActSeconds);
        /// <summary>Kind of the object in the right hand, -1 for none.</summary>
        public int CarriedKind { get; private set; } = -1;
        /// <summary>How far the figure is bent down right now (0 upright, 1 hand at the ground).</summary>
        public float Crouch { get; private set; }
        public Transform HoldPoint { get; private set; }
        public Transform Model { get; private set; }
        /// <summary>Height above the feet of what is being taken or put down (0 = the ground).</summary>
        public float ReachHeight { get; private set; }

        public const float PickSeconds = 0.9f, PutSeconds = 0.75f, StrideMetres = 1.45f;
        float ActSeconds => CurrentAct == Act.PickUp ? PickSeconds : PutSeconds;

        static readonly Color[] Coats =
        {
            new(0.50f, 0.39f, 0.31f), new(0.36f, 0.40f, 0.32f), new(0.48f, 0.38f, 0.32f),
            new(0.33f, 0.42f, 0.49f), new(0.40f, 0.39f, 0.36f)
        };

        public static Color JacketColor(int seat) => Coats[Mathf.Max(0, seat) % Coats.Length];

        static readonly Dictionary<string, (Color c, float s)> Cloth = new()
        {
            { "Skin", (new Color(0.78f, 0.58f, 0.46f), 0.30f) }, { "Hair", (new Color(0.03f, 0.03f, 0.035f), 0.35f) },
            { "Eyes", (new Color(0.05f, 0.035f, 0.03f), 0.6f) }, { "Collar", (new Color(0.93f, 0.92f, 0.88f), 0.05f) },
            { "Button", (new Color(0.37f, 0.29f, 0.19f), 0.29f) }, { "Tie", (new Color(0.36f, 0.14f, 0.13f), 0.1f) }, { "Trousers", (new Color(0.43f, 0.41f, 0.39f), 0.04f) },
            { "Shoe", (new Color(0.42f, 0.33f, 0.18f), 0.06f) }, { "Sock", (new Color(0.90f, 0.89f, 0.85f), 0.05f) }
        };

        /// <summary>The local player's own figure, seen from its own eyes (null until dressed).</summary>
        public static DuskVillager Own { get; private set; }
        /// <summary>True on the local player's own figure: no head in front of the eyes, set back so the eyes look down the
        /// chest, the bending and most of the lean left out (the camera does not bend with it).</summary>
        public bool FirstPerson { get; private set; }
        /// <summary>How far behind the eyes the own figure stands, and how far it is let down onto the ground.</summary>
        public const float OwnBack = 0.18f;
        readonly List<Renderer> rightArm = new();
        bool rightArmShown = true;

        readonly Dictionary<string, Transform> joints = new();
        readonly Dictionary<string, Vector3> home = new();
        readonly List<Material> owned = new();
        Transform follow;
        Vector3 lastPosition;
        float amp, carry, actTime;
        double distance;

        /// <summary>Dresses a remote player. Returns null (leaving the prefab body as it is) if the model is missing.</summary>
        public static DuskVillager Attach(BukchonWalker walker, Material template, int seat)
        {
            if (walker == null) return null;
            var existing = walker.GetComponentInChildren<DuskVillager>(true);
            if (existing != null) return existing;
            var model = Resources.Load<GameObject>("DuskVillager");
            if (model == null) return null;
            var instance = Instantiate(model, walker.transform, false);
            instance.name = "DuskVillager";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            var v = instance.AddComponent<DuskVillager>();
            v.Model = instance.transform;
            v.follow = walker.transform;
            v.lastPosition = walker.transform.position;
            foreach (var c in instance.GetComponentsInChildren<Collider>(true)) Destroy(c);

            // one joint per body part, at the part's own origin and squared to the figure; pieces hang under it as imported
            var materials = new Dictionary<string, Material>();
            var pieces = new List<Transform>();
            foreach (Transform t in instance.transform) pieces.Add(t);
            foreach (var piece in pieces)
            {
                int cut = piece.name.IndexOf("__");
                if (cut < 0) continue;
                string part = piece.name.Substring(0, cut), kind = piece.name.Substring(cut + 2);
                int dot = kind.IndexOf('.');
                if (dot >= 0) kind = kind.Substring(0, dot);
                if (!v.joints.TryGetValue(part, out var joint))
                {
                    joint = new GameObject("J_" + part).transform;
                    joint.SetParent(instance.transform, false);
                    joint.SetPositionAndRotation(piece.position, instance.transform.rotation);
                    v.joints[part] = joint;
                }
                piece.SetParent(joint, true);
                var renderer = piece.GetComponent<Renderer>();
                if (renderer == null) continue;
                if (!materials.TryGetValue(kind, out var m))
                {
                    bool coat = kind == "Coat";
                    var look = coat || !Cloth.ContainsKey(kind) ? (JacketColor(seat), 0.04f) : Cloth[kind];
                    if (DuskCloth.IsCloth(kind)) m = DuskCloth.Make(template, "Dusk Villager " + kind, look.Item1);     // woven; never on skin
                    else
                    {
                        m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                        m.name = "Dusk Villager " + kind;
                        m.SetColor("_BaseColor", look.Item1);
                        m.SetFloat("_Smoothness", look.Item2);
                        m.SetFloat("_Metallic", 0f);
                    }
                    materials[kind] = m;
                    v.owned.Add(m);
                }
                renderer.sharedMaterial = m;
            }
            var pelvis = new GameObject("J_Pelvis").transform;
            pelvis.SetParent(instance.transform, false);
            pelvis.localPosition = new Vector3(0, 0.91f, 0);
            v.joints["Pelvis"] = pelvis;
            void Under(string child, string parent)
            {
                if (v.joints.TryGetValue(child, out var c) && v.joints.TryGetValue(parent, out var p)) c.SetParent(p, true);
            }
            Under("Skirt", "Pelvis"); Under("Torso", "Pelvis"); Under("Head", "Torso");
            foreach (string s in new[] { "_R", "_L" })
            {
                Under("UpperArm" + s, "Torso"); Under("ForeArm" + s, "UpperArm" + s); Under("Hand" + s, "ForeArm" + s);
                Under("Thigh" + s, "Pelvis"); Under("Shin" + s, "Thigh" + s); Under("Foot" + s, "Shin" + s);
            }
            foreach (var pair in v.joints) v.home[pair.Key] = pair.Value.localPosition;

            var hold = new GameObject("Hold Point").transform;
            hold.SetParent(v.joints.TryGetValue("Hand_R", out var hand) ? hand : instance.transform, false);
            hold.localPosition = new Vector3(-0.035f, -0.085f, 0.02f);      // in the palm, which faces the body
            v.HoldPoint = hold;

            if (walker.body != null) walker.body.SetActive(false);         // this spawned instance only
            return v;
        }

        /// <summary>
        /// The local player's own body under their own eyes: the same figure and dress the others see. The head is
        /// left to its shadow, so nothing of it is ever in front of the camera; the right arm shows only while the
        /// first-person hand (DuskHandRig) is put away, so there are never two right hands.
        /// </summary>
        public static DuskVillager AttachOwn(BukchonWalker walker, Material template, int seat)
        {
            var v = Attach(walker, template, seat);
            if (v == null) return null;
            v.FirstPerson = true;
            Own = v;
            if (v.joints.TryGetValue("Head", out var head))
                foreach (var r in head.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            if (v.joints.TryGetValue("UpperArm_R", out var arm)) v.rightArm.AddRange(arm.GetComponentsInChildren<Renderer>(true));
            v.ShowRightArm(false);
            // the soles on the ground the capsule stands on (the capsule rides its skin width above it)
            var capsule = walker.GetComponent<CharacterController>();
            v.Model.localPosition = new Vector3(0f, capsule != null ? -capsule.skinWidth : 0f, -OwnBack);
            return v;
        }

        void ShowRightArm(bool show)
        {
            if (show == rightArmShown) return;
            rightArmShown = show;
            foreach (var r in rightArm)
                if (r != null) r.shadowCastingMode = show ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        /// <summary>Told every frame what the host says this player carries; a change starts the matching action.</summary>
        public void Observe(int carriedKind, float heightAboveFeet = 0f)
        {
            if (carriedKind == CarriedKind) return;
            // from a shelf or table the figure hardly bends: it reaches forward instead
            ReachHeight = Mathf.Clamp(heightAboveFeet, 0f, 1.4f);
            CurrentAct = carriedKind >= 0 ? Act.PickUp : Act.PutDown;
            actTime = 0f;
            CarriedKind = carriedKind;
        }

        void OnDestroy()
        {
            foreach (var m in owned) if (m != null) Destroy(m);
            if (Own == this) Own = null;
        }

        void Turn(string joint, float x, float y = 0f, float z = 0f)
        {
            if (joints.TryGetValue(joint, out var t)) t.localRotation = Quaternion.Euler(x, y, z);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (follow == null || dt <= 0f) return;
            Vector3 step = follow.position - lastPosition;
            lastPosition = follow.position;
            step.y = 0;
            if (Carried) step = Vector3.zero;        // riding: the car moves, the legs do not
            float raw = step.magnitude / dt;
            Speed = Mathf.Lerp(Speed, raw, 1f - Mathf.Exp(-10f * dt));       // the networked transform arrives in ticks
            bool walking = Speed > 0.25f;
            // above walking pace the same figure runs: longer strides, knees up, elbows bent, leaning into it
            run = Mathf.MoveTowards(run, walking ? Mathf.InverseLerp(RunFromSpeed - 0.5f, RunFromSpeed + 0.7f, Speed) : 0f, dt * 5f);
            RunBlend = run;
            CurrentGait = !walking ? Gait.Idle : run > 0.5f ? Gait.Run : Gait.Walk;
            amp = Mathf.MoveTowards(amp, walking ? Mathf.Clamp01(Speed / 3.2f) : 0f, dt * 4f);
            if (walking) distance += Speed * dt / Mathf.Lerp(StrideMetres, RunStrideMetres, run);      // counted in strides
            StepPhase = (float)(distance % 1.0);
            float a = StepPhase * Mathf.PI * 2f, s = Mathf.Sin(a);

            // bending down and coming back up: down by 40 %, hand at the ground until 55 %, upright at the end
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
            float stand = 1f - crouch;

            // legs: swing from the hip, the trailing knee folds as it comes through; negative x swings a limb forward
            float swing = Mathf.Lerp(30f, 44f, run) * amp * stand, knee = Mathf.Lerp(50f, 88f, run);
            float thighR = -s * swing - 72f * crouch, thighL = s * swing - 64f * crouch;
            float kneeR = Mathf.Max(0f, Mathf.Sin(a + 0.9f + Mathf.PI)) * knee * amp * stand + 108f * crouch;
            float kneeL = Mathf.Max(0f, Mathf.Sin(a + 0.9f)) * knee * amp * stand + 100f * crouch;
            Turn("Thigh_R", thighR); Turn("Shin_R", kneeR); Turn("Foot_R", -(thighR + kneeR) * 0.85f);
            Turn("Thigh_L", thighL); Turn("Shin_L", kneeL); Turn("Foot_L", -(thighL + kneeL) * 0.85f);

            if (joints.TryGetValue("Pelvis", out var pelvis))
            {
                float bob = -Mathf.Lerp(0.022f, 0.045f, run) * amp * stand * Mathf.Abs(Mathf.Cos(a));
                pelvis.localPosition = home["Pelvis"] + new Vector3(0, bob - 0.36f * crouch, -0.06f * crouch);
                pelvis.localRotation = Quaternion.Euler(0, s * Mathf.Lerp(5f, 8f, run) * amp * stand, 0);
            }
            float lean = Mathf.Lerp(4f, 13f, run) * amp * stand + 50f * crouch;
            if (FirstPerson) lean *= 0.3f;          // the eyes stay where they are; the chest must not come up under them
            Turn("Torso", lean, -s * 6f * amp * stand);
            Turn("Skirt", (thighR + thighL) * 0.25f);
            Turn("Head", -lean * 0.45f + 18f * crouch);

            // arms swing against the legs; the right arm carries at the waist, or reaches straight down when bending
            float armSwing = Mathf.Lerp(24f, 40f, run) * amp * stand;
            float elbow = Mathf.Lerp(8f + 12f * amp, 78f, run);                 // a runner's arms are bent
            float rightUpper = Mathf.Lerp(s * armSwing, -24f, carry) * stand - (lean + 14f) * crouch;
            float rightFore = Mathf.Lerp(-elbow, -82f, carry) * stand - 8f * crouch;
            rightUpper -= 62f * reach;          // arm out to the shelf
            rightFore = Mathf.Lerp(rightFore, -18f, reach);
            Turn("UpperArm_R", rightUpper, 0, Mathf.Lerp(0f, 6f, carry) * stand);
            Turn("ForeArm_R", rightFore, Mathf.Lerp(0f, -18f, carry) * stand);
            Turn("Hand_R", 0, 0, 0);
            Turn("UpperArm_L", -s * armSwing * stand - lean * 0.6f * crouch);
            Turn("ForeArm_L", -elbow * stand - 20f * crouch);
            if (HoldPoint != null) HoldPoint.rotation = follow.rotation;     // the object stays upright in the hand
            if (FirstPerson)
            {
                // seen from above, hanging arms are behind the view: the elbows sit a little forward, as they do
                float still = 1f - amp;
                if (joints.TryGetValue("UpperArm_L", out var ul)) ul.localRotation *= Quaternion.Euler(-4f * still, 0f, 0f);
                if (joints.TryGetValue("ForeArm_L", out var fl)) fl.localRotation *= Quaternion.Euler(-9f * still, 0f, 0f);
                if (joints.TryGetValue("UpperArm_R", out var ur)) ur.localRotation *= Quaternion.Euler(-4f * still, 0f, 0f);
                if (joints.TryGetValue("ForeArm_R", out var fr)) fr.localRotation *= Quaternion.Euler(-9f * still, 0f, 0f);
                var rig = DuskHandRig.Local;
                ShowRightArm(rig != null && rig.gameObject.activeInHierarchy && rig.Retired > 0.98f && CarriedKind < 0);
            }
        }
    }
}

using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// 여닫이문 한 짝(양복점 유리문, 마을 대문). 닫혀 있다가 누가 문간에 다가오면 경첩을 축으로 열리고, 멀어지면 닫힌다.
    /// 화면마다 걷는 사람들의 자리를 보고 스스로 정하므로 주고받는 것 없이 모두 같은 문을 본다.
    /// 닫혀 있는 동안에는 문간이 막혀 있다(예전에는 문짝에 충돌체가 없어 닫힌 문을 그대로 뚫고 지나갔다):
    /// 다가오면 먼저 열리고, 반쯤 열린 뒤에야 지나갈 수 있다. 문짝 자체는 사람을 밀지 않는다.
    /// The object's pivot is the hinge; the leaf reaches along its own +x.
    /// </summary>
    public sealed class DuskSwingDoor : MonoBehaviour
    {
        [Tooltip("Degrees about the hinge when open; positive swings the leaf toward its own -z.")]
        public float openAngle = 96f;
        [Tooltip("Metres from the middle of the doorway within which a walker opens it.")]
        public float reach = 2.1f;
        [Tooltip("Width of the leaf in metres, from the hinge.")]
        public float width = 1.625f;
        public float seconds = 0.75f;
        [Tooltip("문간 한가운데. 비우면 이 문짝의 가운데(두 짝 문은 두 짝이 같은 곳을 보게 한다).")]
        public Transform watch;
        [Tooltip("닫혀 있는 동안 문간을 막는다.")]
        public bool solid = true;
        [Tooltip("막는 높이(경첩 바닥에서, 미터).")]
        public float height = 2.1f;

        /// <summary>이만큼 열리면 지나갈 수 있다.</summary>
        public const float PassAt = 0.4f;
        const float MinReach = 2.9f, MaxSeconds = 0.5f;      // 달려와도 닿기 전에 열려 있게

        Quaternion shut;
        Vector3 doorway;
        float open, nextLook;
        bool wanted;
        BoxCollider blocker;

        public float Open => open;
        /// <summary>지금 문간이 막혀 있는가(검수용).</summary>
        public bool Blocking => blocker != null && blocker.enabled;

        void Awake()
        {
            shut = transform.localRotation;
            float half = width * 0.5f / Mathf.Max(1e-4f, transform.lossyScale.x);
            doorway = watch != null ? watch.position : transform.TransformPoint(Vector3.right * half);
            if (!solid) return;
            // 닫힌 문짝 자리에 서 있는 얇은 벽. 문짝을 따라 돌지 않는다(열리는 문에 사람이 밀리지 않게).
            var wall = new GameObject(name + " (닫힘)");
            wall.transform.SetParent(transform.parent, false);
            wall.transform.SetPositionAndRotation(transform.position, transform.rotation);
            wall.layer = gameObject.layer;
            blocker = wall.AddComponent<BoxCollider>();
            blocker.center = new Vector3(width * 0.5f, height * 0.5f, 0f);
            blocker.size = new Vector3(width, height, 0.1f);
        }

        void Update()
        {
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 0.1f;
                wanted = SomeoneNear();
            }
            float to = wanted ? 1f : 0f;
            if (open != to)
            {
                open = Mathf.MoveTowards(open, to, Time.deltaTime / Mathf.Clamp(seconds, 0.05f, MaxSeconds));
                transform.localRotation = shut * Quaternion.AngleAxis(openAngle * Mathf.SmoothStep(0f, 1f, open), Vector3.up);
            }
            if (blocker != null && blocker.enabled != (open < PassAt)) blocker.enabled = open < PassAt;
        }

        bool SomeoneNear()
        {
            float r = Mathf.Max(reach, MinReach);
            foreach (var walker in FindObjectsByType<BukchonWalker>(FindObjectsSortMode.None))
            {
                Vector3 to = walker.transform.position - doorway;
                if (Mathf.Abs(to.y) < 2.5f && to.x * to.x + to.z * to.z < r * r) return true;
            }
            return false;
        }
    }
}

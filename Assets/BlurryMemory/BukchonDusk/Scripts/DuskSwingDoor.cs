using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// The tailor's glass door. It stands shut, and swings into the shop on its hinge while anyone is near the doorway,
    /// from either side. Every player works this out from where the walkers are, so all of them see the same door with
    /// nothing sent between them. The leaf has no collider: the doorway is exactly as wide to walk through as it was.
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

        Quaternion shut;
        Vector3 doorway;
        float open, nextLook;
        bool wanted;

        public float Open => open;

        void Awake()
        {
            shut = transform.localRotation;
            doorway = transform.TransformPoint(Vector3.right * (width * 0.5f / Mathf.Max(1e-4f, transform.lossyScale.x)));
        }

        void Update()
        {
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 0.2f;
                wanted = SomeoneNear();
            }
            float to = wanted ? 1f : 0f;
            if (open == to) return;
            open = Mathf.MoveTowards(open, to, Time.deltaTime / Mathf.Max(0.05f, seconds));
            transform.localRotation = shut * Quaternion.AngleAxis(openAngle * Mathf.SmoothStep(0f, 1f, open), Vector3.up);
        }

        bool SomeoneNear()
        {
            foreach (var walker in FindObjectsByType<BukchonWalker>(FindObjectsSortMode.None))
            {
                Vector3 to = walker.transform.position - doorway;
                if (Mathf.Abs(to.y) < 2.5f && to.x * to.x + to.z * to.z < reach * reach) return true;
            }
            return false;
        }
    }
}

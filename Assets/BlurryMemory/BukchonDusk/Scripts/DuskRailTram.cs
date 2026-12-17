using System;
using Unity.Netcode;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// Scenery tram of the dusk alley. It runs back and forth along `points`: samples of the real track centre, given
    /// in the space of this object's parent. The samples are joined by a smooth curve, travelled by distance (not by
    /// sample index) and the car follows the curve's tangent. The car has a cab at both ends: at the end of the line
    /// it stops for a moment and runs back without turning round.
    ///
    /// Where the car is depends only on a clock: the network's server time while a session is connected (the same on
    /// every machine, nothing is sent), the local time otherwise. Only this object's local position and rotation are
    /// written. It stands for a second at each end and at the stops between (`stops`). The solid body, boarding and
    /// alighting are DuskTramRide, which this adds to itself.
    /// </summary>
    public sealed class DuskRailTram : MonoBehaviour
    {
        [Tooltip("Track centre samples in the parent's space, in order from one end of the line to the other.")]
        public Vector3[] points = Array.Empty<Vector3>();
        [Tooltip("Running speed in metres per second.")]
        [Min(0.05f)] public float speed = 2.6f;
        [Tooltip("Pulling away and braking, metres per second squared.")]
        [Min(0.05f)] public float acceleration = 0.7f;
        [Tooltip("Seconds standing at each stop: both ends of the line and the stops between.")]
        [Min(0f)] public float stopSeconds = 1f;
        [Tooltip("Stops between the two ends, as parts of the way along the line (0.5 = half way). The ends are always stops.")]
        public float[] stops = { 0.5f };
        [Tooltip("Seconds added to the clock, to choose where the car is when a session starts.")]
        public float clockOffset;
        [Tooltip("Degrees between the model's nose and the direction from the first sample toward the last.")]
        public float yawOffset;
        [Tooltip("Keep the car upright and level (flat track). Off: it also follows the slope of the samples.")]
        public bool level = true;
        [Tooltip("Curve samples per segment between two points.")]
        [Range(2, 32)] public int smoothness = 12;

        const float TangentSpan = 0.35f;        // metres either side the heading is measured over

        Vector3[] table = Array.Empty<Vector3>();
        float[] lengths = Array.Empty<float>();
        float[] stopAt = Array.Empty<float>();
        int builtFrom = -1;
        int builtHash;

        // ------------------------------------------------------------------ read by QA
        /// <summary>Length of the smoothed track in metres (0 with fewer than two samples).</summary>
        public float PathLength { get { Build(); return lengths.Length > 0 ? lengths[lengths.Length - 1] : 0f; } }
        /// <summary>Metres from the first sample where the car is now.</summary>
        public float Distance => DistanceAt(Now);
        /// <summary>+1 running toward the last sample, -1 running back, 0 standing at an end.</summary>
        public int Direction => DirectionAt(Now);
        public bool IsStopped => Direction == 0;
        /// <summary>Metres per second the car has now (signed like Direction).</summary>
        public float Speed => SpeedAt(Now);
        /// <summary>True while the clock is the network's server time.</summary>
        public bool UsingServerTime
        {
            get { var m = NetworkManager.Singleton; return m != null && m.IsListening && (m.IsServer || m.IsConnectedClient); }
        }
        /// <summary>The clock the car is placed by, in seconds, with clockOffset added.</summary>
        public double Now
        {
            get
            {
                var m = NetworkManager.Singleton;
                bool net = m != null && m.IsListening && (m.IsServer || m.IsConnectedClient);
                return (net ? m.ServerTime.Time : Time.timeAsDouble) + clockOffset;
            }
        }
        /// <summary>Seconds of one run from end to end, without the stops.</summary>
        public float RunSeconds
        {
            get
            {
                Build();
                float sum = 0f;
                for (int i = 1; i < stopAt.Length; i++) sum += RunTime(stopAt[i] - stopAt[i - 1]);
                return sum;
            }
        }
        /// <summary>Seconds until the car is where it is now again: out and back, standing at every stop on the way.</summary>
        public float CycleSeconds { get { Build(); return 2f * RunSeconds + 2f * Mathf.Max(0, stopAt.Length - 1) * stopSeconds; } }

        // ------------------------------------------------------------------ stops
        /// <summary>How many places the car stands at (both ends and those between).</summary>
        public int StopCount { get { Build(); return stopAt.Length; } }
        /// <summary>Metres from the first sample of a stop.</summary>
        public float StopDistance(int stop) { Build(); return stopAt.Length == 0 ? 0f : stopAt[Mathf.Clamp(stop, 0, stopAt.Length - 1)]; }
        /// <summary>The stop the car is standing at now, or -1 while it moves.</summary>
        public int StopIndex { get { Leg(Now, out _, out _, out _, out int stop, out _, out _); return stop; } }
        /// <summary>The stop the car is standing at or running to.</summary>
        public int NextStop { get { Leg(Now, out _, out _, out _, out _, out int next, out _); return next; } }
        /// <summary>Seconds the car still stands (0 while it moves).</summary>
        public float DwellLeft { get { Leg(Now, out _, out _, out _, out _, out _, out float left); return left; } }
        /// <summary>Everything about a moment on the clock at once.</summary>
        public void StateAt(double time, out float along, out int direction, out float velocity, out int standingAt, out int nextStop, out float dwellLeft) =>
            Leg(time, out along, out direction, out velocity, out standingAt, out nextStop, out dwellLeft);

        /// <summary>Metres from the first sample at a time on the clock (see Now).</summary>
        public float DistanceAt(double time)
        {
            Leg(time, out float along, out _, out _);
            return along;
        }

        public int DirectionAt(double time)
        {
            Leg(time, out _, out int direction, out _);
            return direction;
        }

        public float SpeedAt(double time)
        {
            Leg(time, out _, out _, out float v);
            return v;
        }

        /// <summary>Where the car is at a time on the clock, in the parent's space.</summary>
        public Pose PoseAt(double time) => PoseAtDistance(DistanceAt(time));

        /// <summary>The same in world space.</summary>
        public Pose WorldPoseAt(double time)
        {
            Pose local = PoseAt(time);
            Transform parent = transform.parent;
            return parent == null ? local : new Pose(parent.TransformPoint(local.position), parent.rotation * local.rotation);
        }

        /// <summary>Point and heading of the track at a distance from the first sample (parent's space). The heading never flips.</summary>
        public Pose PoseAtDistance(float distance)
        {
            Build();
            if (table.Length == 0) return new Pose(transform.localPosition, transform.localRotation);
            float length = lengths[lengths.Length - 1];
            distance = Mathf.Clamp(distance, 0f, length);
            Vector3 at = PointAt(distance);
            Vector3 ahead = PointAt(Mathf.Min(length, distance + TangentSpan)) - PointAt(Mathf.Max(0f, distance - TangentSpan));
            if (level) ahead.y = 0f;
            Quaternion heading = ahead.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(ahead.normalized, Vector3.up) : transform.localRotation;
            return new Pose(at, heading * Quaternion.Euler(0f, yawOffset, 0f));
        }

        /// <summary>Call after changing `points` at run time (edits in the Inspector are noticed by themselves).</summary>
        public void Rebuild() { builtFrom = -1; Build(); }

        /// <summary>One line for logs.</summary>
        public string Describe() =>
            "tram length=" + PathLength.ToString("0.00") + " m distance=" + Distance.ToString("0.00") + " direction=" + Direction +
            " speed=" + Speed.ToString("0.00") + " run=" + RunSeconds.ToString("0.0") + " s cycle=" + CycleSeconds.ToString("0.0") +
            " s clock=" + Now.ToString("0.000") + (UsingServerTime ? " (server)" : " (local)");

        // ------------------------------------------------------------------ motion
        void LateUpdate()
        {
            Build();
            if (table.Length < 2) return;
            Pose pose = PoseAt(Now);
            transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            if (ride != null) ride.AfterTramMoved();
        }

        DuskTramRide ride;

        /// <summary>
        /// 2026-12-15 가연: 전차를 뺀다(나중에 다시 넣자고 하면 true 로 바꾼다. 씬과 모형은 그대로 두었다).
        /// false 면 차와 선로·침목을 그리지 않고, 타기(DuskTramRide)도 붙지 않는다.
        /// </summary>
        public static bool InService = false;

        void Awake()
        {
            // boarding, the solid body and the stops belong to the car and come with it
            if (!Application.isPlaying) return;
            if (!InService)
            {
                foreach (string part in new[] { "TramRails", "TramSleepers" })
                {
                    var found = GameObject.Find(part);
                    if (found != null) found.SetActive(false);
                }
                gameObject.SetActive(false);
                return;
            }
            ride = GetComponent<DuskTramRide>();
            if (ride == null) ride = gameObject.AddComponent<DuskTramRide>();
        }

        void Leg(double time, out float along, out int direction, out float velocity) =>
            Leg(time, out along, out direction, out velocity, out _, out _, out _);

        // stand at the first end, run to the next stop, stand, ... to the far end, and the same way back
        void Leg(double time, out float along, out int direction, out float velocity, out int standingAt, out int nextStop, out float dwellLeft)
        {
            along = 0f; direction = 0; velocity = 0f; standingAt = -1; nextStop = 0; dwellLeft = 0f;
            Build();
            int n = stopAt.Length;
            if (n < 2) return;
            float stop = stopSeconds;
            double cycle = CycleSeconds;
            if (cycle <= 0.0) return;
            double phase = time % cycle;
            if (phase < 0) phase += cycle;
            // out: stop 0, run, stop 1, run ... ; back: stop n-1, run, stop n-2, run ...
            for (int pass = 0; pass < 2; pass++)
            {
                for (int k = 0; k < n - 1; k++)
                {
                    int from = pass == 0 ? k : n - 1 - k, to = pass == 0 ? k + 1 : n - 2 - k;
                    if (phase < stop) { along = stopAt[from]; standingAt = from; nextStop = from; dwellLeft = (float)(stop - phase); return; }
                    phase -= stop;
                    float span = Mathf.Abs(stopAt[to] - stopAt[from]), run = RunTime(span);
                    if (phase < run)
                    {
                        float covered = Run((float)phase, span, run, out velocity);
                        along = pass == 0 ? stopAt[from] + covered : stopAt[from] - covered;
                        direction = velocity > 0f ? (pass == 0 ? 1 : -1) : 0;
                        if (pass == 1) velocity = -velocity;
                        nextStop = to;
                        return;
                    }
                    phase -= run;
                }
            }
            along = stopAt[0]; standingAt = 0;
        }

        // seconds one run of this length takes: pull away, cruise, brake
        float RunTime(float length)
        {
            float a = Mathf.Max(0.05f, acceleration), v = Mathf.Max(0.05f, speed);
            if (length <= 0f) return 0f;
            float ramp = v * v / (2f * a);
            return 2f * ramp >= length ? 2f * Mathf.Sqrt(length / a) : 2f * v / a + (length - 2f * ramp) / v;
        }

        // metres covered t seconds into a run: pull away, cruise, brake
        float Run(float t, float length, float run, out float velocity)
        {
            float a = Mathf.Max(0.05f, acceleration), v = Mathf.Max(0.05f, speed);
            float ramp = v / a;
            if (v * ramp >= length) { ramp = run * 0.5f; v = a * ramp; }       // too short to reach full speed
            t = Mathf.Clamp(t, 0f, run);
            if (t < ramp) { velocity = a * t; return 0.5f * a * t * t; }
            if (t > run - ramp) { float left = run - t; velocity = a * left; return length - 0.5f * a * left * left; }
            velocity = v;
            return 0.5f * a * ramp * ramp + v * (t - ramp);
        }

        // ------------------------------------------------------------------ the curve
        Vector3 PointAt(float distance)
        {
            int low = 0, high = lengths.Length - 1;
            while (high - low > 1)
            {
                int mid = (low + high) >> 1;
                if (lengths[mid] <= distance) low = mid; else high = mid;
            }
            float span = lengths[high] - lengths[low];
            return span > 1e-6f ? Vector3.Lerp(table[low], table[high], (distance - lengths[low]) / span) : table[low];
        }

        void Build()
        {
            int hash = smoothness;
            if (stops != null)
                for (int i = 0; i < stops.Length; i++) hash = unchecked(hash * 31 + stops[i].GetHashCode());
            if (points != null)
                for (int i = 0; i < points.Length; i++) hash = unchecked(hash * 31 + points[i].GetHashCode());
            int count = points != null ? points.Length : 0;
            if (count == builtFrom && hash == builtHash) return;
            builtFrom = count;
            builtHash = hash;
            if (count < 2) { table = Array.Empty<Vector3>(); lengths = Array.Empty<float>(); stopAt = Array.Empty<float>(); return; }

            // Catmull-Rom through every sample; the ends repeat themselves so the curve starts and stops on them
            int per = Mathf.Clamp(smoothness, 2, 32);
            table = new Vector3[(count - 1) * per + 1];
            int n = 0;
            for (int s = 0; s < count - 1; s++)
            {
                Vector3 p0 = points[Mathf.Max(s - 1, 0)], p1 = points[s], p2 = points[s + 1], p3 = points[Mathf.Min(s + 2, count - 1)];
                for (int k = 0; k < per; k++)
                {
                    float u = k / (float)per, u2 = u * u, u3 = u2 * u;
                    table[n++] = 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (3f * p1 - p0 - 3f * p2 + p3) * u3);
                }
            }
            table[n] = points[count - 1];
            lengths = new float[table.Length];
            for (int i = 1; i < table.Length; i++) lengths[i] = lengths[i - 1] + Vector3.Distance(table[i - 1], table[i]);

            // where it stands: always both ends, and the places between that `stops` names, at least 3 m apart
            float length = lengths[lengths.Length - 1];
            var list = new System.Collections.Generic.List<float> { 0f };
            if (stops != null)
            {
                var between = (float[])stops.Clone();
                Array.Sort(between);
                foreach (float part in between)
                {
                    float d = Mathf.Clamp01(part) * length;
                    if (d - list[list.Count - 1] >= 3f && length - d >= 3f) list.Add(d);
                }
            }
            list.Add(length);
            stopAt = list.ToArray();
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Build();
            if (table.Length < 2) return;
            Gizmos.matrix = transform.parent != null ? transform.parent.localToWorldMatrix : Matrix4x4.identity;
            Gizmos.color = new Color(1f, 0.7f, 0.2f);
            for (int i = 1; i < table.Length; i++) Gizmos.DrawLine(table[i - 1], table[i]);
        }
#endif
    }
}

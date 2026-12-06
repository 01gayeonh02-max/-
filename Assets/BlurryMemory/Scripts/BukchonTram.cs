using Unity.Netcode;
using UnityEngine;

namespace BlurryMemory
{
    public sealed class BukchonTram : MonoBehaviour
    {
        public float halfRoute = 27f;
        public float speed = 2.6f;
        public float dwell = 1.8f;

        public float PositionAt(double time)
        {
            float travel = 2f*halfRoute/speed;
            float cycle = 2f*(travel+dwell);
            float phase = (float)((time+travel*.22f)%cycle);
            if (phase < travel) return -halfRoute + speed*phase;
            if (phase < travel+dwell) return halfRoute;
            return Mathf.Max(-halfRoute, halfRoute-speed*(phase-travel-dwell));
        }

        void Update()
        {
            var room = NetworkManager.Singleton;
            double clock = room != null && room.IsListening ? room.ServerTime.Time : Time.timeAsDouble;
            var p = transform.localPosition;
            p.x = PositionAt(clock);
            transform.localPosition = p;
        }
    }
}

using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlurryMemory
{
    /// <summary>
    /// What makes the scenery tram a thing in the street: a solid body nobody walks through, and a ride.
    ///
    /// The body. One box on the car, moved with it. A player on foot who is in its way is moved aside, to the nearer
    /// side of the line, a little before the car reaches them (never along the line, so nobody is pushed down the
    /// track), and is set down beside the car if a wall will not let them out. Each machine does this for its own
    /// player against the same clock-driven car, so every screen agrees.
    ///
    /// The ride. The car stands for a second at each stop (DuskRailTram.stops). Near a stop E asks the host for a
    /// place; on board E asks to get off at the next stop; E again takes either back. The host alone decides, and only
    /// while the car stands: it lets a waiting player on if they are still at the stop and a place is free, and sets a
    /// leaving player down on a spot it has checked (ground under it, nothing solid, nobody there, outdoors, off the
    /// line). It drops a rider who disconnects, and everyone when the round calls the players to their mats. Who rides
    /// is told to all; every machine stands the riders in the car itself, so they do not lag behind it.
    ///
    /// E stays the pick-up key: the tram only takes it on board, or at a stop when no object is in reach.
    /// </summary>
    public sealed class DuskTramRide : MonoBehaviour
    {
        public const string MsgAsk = "dusk/tram/ask", MsgState = "dusk/tram/state", MsgEvent = "dusk/tram/event";
        public const int Places = 5;
        /// <summary>Metres from a stop's point on the line within which E asks for a place (either side of the line).</summary>
        public const float StopRange = 4.6f;
        /// <summary>A waiting player who walks further than this from the stop loses the place.</summary>
        public const float GiveUpRange = 10f;
        public const float FloorHeight = 0.72f, PlaceSpacing = 0.8f;
        // the car body in the tram's own frame (BukchonVintageTram: 1.88 wide, 5.32 long)
        public const float HalfWidth = 0.94f, HalfLength = 2.66f, BodyHeight = 2.95f, Skin = 0.36f;

        public enum Ride : byte { None, Waiting, Riding, Leaving }
        public enum Told : byte { None, Reserved, Cancelled, TooFar, Boarded, LeaveReserved, LeaveCancelled, Alighted, Blocked, Full, Cleared }

        public struct Rider
        {
            public ulong client;
            public Ride state;
            public byte stop, place;
            public int notedVisit;      // host only: the stop visit this rider was last told "full" / "blocked" at
        }

        public struct Stop
        {
            public float distance;
            public Vector3 onLine, marker, along, aside;     // aside: unit vector from the line to the marker
        }

        public static DuskTramRide Current { get; private set; }

        DuskRailTram tram;
        DuskLiarGame game;
        BoxCollider body;
        NetworkManager manager;
        CustomMessagingManager registered;
        readonly List<Rider> riders = new();                 // what every machine knows
        readonly Dictionary<ulong, Rider> hostRiders = new(); // what the host decides
        readonly List<DuskVillager> carriedFigures = new();
        Stop[] stops = System.Array.Empty<Stop>();
        int stopsBuiltFor = -1;
        bool hostDirty;
        float hostSaidAt;
        int visit, lastStanding = -1;

        // local player
        bool localCarried;
        Vector3? setDownAt;
        Vector3 lastTramPosition;
        float stuckFor;
        string toast = "";
        float toastUntil;
        Font font;
        GUIStyle line;

        // ------------------------------------------------------------------ read by the HUD and by checks
        public IReadOnlyList<Rider> Riders => riders;
        public IReadOnlyList<Stop> Stops { get { BuildStops(); return stops; } }
        public BoxCollider Body => body;
        /// <summary>Times the local player was moved out of the car's way, and times they had to be set down beside it.</summary>
        public int Pushes { get; private set; }
        public int SetDowns { get; private set; }
        public Told LastTold { get; private set; }
        public int ToldCount { get; private set; }
        public string Toast => Time.realtimeSinceStartup < toastUntil ? toast : "";
        public Ride LocalRide => Of(LocalId).state;
        public bool LocalOnBoard => localCarried;

        ulong LocalId => manager != null ? manager.LocalClientId : ulong.MaxValue;

        public Rider Of(ulong client)
        {
            for (int i = 0; i < riders.Count; i++) if (riders[i].client == client) return riders[i];
            return new Rider { client = client, state = Ride.None };
        }

        /// <summary>Where a place in the car is now, in the world.</summary>
        public Vector3 PlaceWorld(int place) =>
            transform.TransformPoint(new Vector3(0f, FloorHeight, (place - (Places - 1) * 0.5f) * PlaceSpacing));

        /// <summary>The stop nearest a point and the flat distance to its point on the line. -1 when there are none.</summary>
        public int NearestStop(Vector3 point, out float distance)
        {
            BuildStops();
            int best = -1; distance = float.MaxValue;
            for (int i = 0; i < stops.Length; i++)
            {
                float d = Flat(point, stops[i].onLine);
                if (d < distance) { distance = d; best = i; }
            }
            return best;
        }

        /// <summary>True when E pressed now is the tram's and not the pick-up's.</summary>
        public static bool TakesE(DuskLiarGame game, int pickTarget)
        {
            var ride = Current;
            return ride != null && ride.WantsE(pickTarget);
        }

        bool WantsE(int pickTarget)
        {
            var player = game != null ? game.LocalPlayer : null;
            if (player == null || !CanRideNow()) return false;
            var mine = Of(LocalId);
            if (mine.state == Ride.Riding || mine.state == Ride.Leaving) return true;
            if (pickTarget >= 0) return false;
            if (mine.state == Ride.Waiting) return true;
            return NearestStop(player.transform.position, out float d) >= 0 && d <= StopRange && game.HouseAt(player.transform.position) < 0;
        }

        // the round has the players on their mats from the scroll, and from the reveal to the vote
        static bool MatPhase(DuskPhase phase) =>
            phase == DuskPhase.Briefing || phase == DuskPhase.Reveal || phase == DuskPhase.Speech || phase == DuskPhase.FreeTalk || phase == DuskPhase.Vote || phase == DuskPhase.Guess;

        bool CanRideNow() => game != null && manager != null && manager.IsListening && !MatPhase(game.Phase);

        public string Describe()
        {
            BuildStops();
            var sb = new StringBuilder(200);
            tram.StateAt(tram.Now, out float along, out int direction, out float velocity, out int standing, out int next, out float left);
            sb.Append("tram along=").Append(along.ToString("0.00")).Append(" dir=").Append(direction).Append(" v=").Append(velocity.ToString("0.00"));
            sb.Append(" standing=").Append(standing).Append(" next=").Append(next).Append(" dwell=").Append(left.ToString("0.00"));
            sb.Append(" stops=");
            for (int i = 0; i < stops.Length; i++) sb.Append(i == 0 ? "" : "/").Append(stops[i].distance.ToString("0.0"));
            sb.Append(" riders=");
            for (int i = 0; i < riders.Count; i++) sb.Append(i == 0 ? "" : ",").Append(riders[i].client).Append(':').Append(riders[i].state).Append('@').Append(riders[i].state == Ride.Waiting ? riders[i].stop : riders[i].place);
            sb.Append(" local=").Append(LocalRide).Append(" carried=").Append(localCarried ? 1 : 0);
            sb.Append(" pushes=").Append(Pushes).Append(" setDowns=").Append(SetDowns).Append(" told=").Append(LastTold).Append('#').Append(ToldCount);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ life
        void Awake()
        {
            tram = GetComponent<DuskRailTram>();
            Current = this;
            // the body: one box, kinematic, moved with the car
            var solid = new GameObject("Tram body (solid)");
            solid.transform.SetParent(transform, false);
            body = solid.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, BodyHeight * 0.5f, 0f);
            body.size = new Vector3(HalfWidth * 2f, BodyHeight, HalfLength * 2f);
            var rigid = solid.AddComponent<Rigidbody>();
            rigid.isKinematic = true;
            rigid.useGravity = false;
            lastTramPosition = transform.position;
            Dress();
        }

        /// <summary>
        /// 2026-12-15 가연: 옛 전차 모형은 구멍이 많고 허술했다. 블렌더로 새로 만든 한 량(창마다 유리, 긴 나무 의자, 손잡이, 천장 등)을 입히고
        /// 씬에 있던 옛 모형은 그리지 않는다. 크기와 서는 자리는 그대로다(폭 1.88, 길이 5.32, 바닥 0.72).
        /// </summary>
        void Dress()
        {
            var model = Resources.Load<GameObject>("DuskTram/Tram");
            if (model == null) return;
            Material template = null;
            foreach (var old in GetComponentsInChildren<Renderer>(true))
            {
                if (template == null && old.sharedMaterial != null && old.sharedMaterial.HasProperty("_BaseColor")) template = old.sharedMaterial;
                old.enabled = false;
            }
            var shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;
            var car = Instantiate(model, transform, false);
            car.name = "Tram (new)";
            car.transform.localPosition = Vector3.zero;
            car.transform.localRotation = Quaternion.identity;
            car.transform.localScale = Vector3.one;
            foreach (var c in car.GetComponentsInChildren<Collider>(true)) Destroy(c);
            // 길이가 옆으로 나왔으면 돌려 세운다(내보내기 축에 기대지 않는다)
            var all = car.GetComponentsInChildren<Renderer>(true);
            if (all.Length == 0) return;
            // (전차는 선로를 따라 비스듬히 서 있으므로 세계 기준 상자가 아니라 전차 기준으로 잰다)
            float wide = 0f, longways = 0f;
            foreach (var f in car.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null) continue;
                var b = f.sharedMesh.bounds;
                var toCar = transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 corner = toCar.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                    wide = Mathf.Max(wide, Mathf.Abs(corner.x));
                    longways = Mathf.Max(longways, Mathf.Abs(corner.z));
                }
            }
            if (wide > longways) car.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            var glass = Resources.Load<Material>("DuskTram/TramGlass");
            var made = new System.Collections.Generic.Dictionary<string, Material>();
            Material Paint(string name)
            {
                if (made.TryGetValue(name, out var m)) return m;
                if (name.StartsWith("TramGlass") && glass != null) return made[name] = glass;
                m = template != null ? new Material(template) : new Material(shader);
                m.name = name;
                foreach (var map in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
                    if (m.HasProperty(map)) m.SetTexture(map, null);
                m.DisableKeyword("_NORMALMAP");
                m.DisableKeyword("_METALLICSPECGLOSSMAP");
                Color colour = new Color(0.5f, 0.5f, 0.5f);
                float metal = 0f, smooth = 0.3f;
                if (name.StartsWith("TramBody")) { colour = new Color(0.07f, 0.24f, 0.17f); smooth = 0.55f; }
                else if (name.StartsWith("TramCream")) { colour = new Color(0.80f, 0.73f, 0.55f); smooth = 0.4f; }
                else if (name.StartsWith("TramRoof")) { colour = new Color(0.23f, 0.24f, 0.25f); smooth = 0.2f; }
                else if (name.StartsWith("TramWood")) { colour = new Color(0.30f, 0.17f, 0.09f); smooth = 0.45f; }
                else if (name.StartsWith("TramSeat")) { colour = new Color(0.46f, 0.28f, 0.14f); smooth = 0.5f; }
                else if (name.StartsWith("TramFloor")) { colour = new Color(0.24f, 0.16f, 0.10f); smooth = 0.25f; }
                else if (name.StartsWith("TramMetal")) { colour = new Color(0.07f, 0.07f, 0.08f); metal = 0.6f; smooth = 0.45f; }
                else if (name.StartsWith("TramBrass")) { colour = new Color(0.72f, 0.52f, 0.20f); metal = 0.9f; smooth = 0.7f; }
                else if (name.StartsWith("TramPlate")) { colour = new Color(0.06f, 0.07f, 0.10f); smooth = 0.5f; }
                else if (name.StartsWith("TramLamp"))
                {
                    colour = new Color(1f, 0.88f, 0.62f);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", new Color(1f, 0.78f, 0.42f) * 2.4f);
                }
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
                if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                return made[name] = m;
            }
            foreach (var r in all)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = Paint(mats[i] != null ? mats[i].name : "Tram");
                r.sharedMaterials = mats;
            }
            // 객실 등: 저녁 골목에서 안이 따뜻하게 보인다
            var lamp = new GameObject("Tram lamp").AddComponent<Light>();
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = new Vector3(0f, 2.35f, 0f);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.80f, 0.52f);
            lamp.range = 4.2f;
            lamp.intensity = 2.2f;
            lamp.shadows = LightShadows.None;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (font != null) Destroy(font);
        }

        void BuildStops()
        {
            if (tram == null) return;
            int n = tram.StopCount;
            if (n == stopsBuiltFor) return;
            stopsBuiltFor = n;
            stops = new Stop[n];
            // the side people wait on: the one toward the mats (the yard and the plaza), where the houses are
            Vector3 home = Vector3.zero; int seats = 0;
            if (game != null) for (int i = 0; i < DuskLiarGame.SeatCount; i++) { home += game.SeatPosition(i); seats++; }
            if (seats > 0) home /= seats;
            Transform parent = transform.parent;
            for (int i = 0; i < n; i++)
            {
                float d = tram.StopDistance(i);
                Pose pose = tram.PoseAtDistance(d);
                Vector3 at = parent != null ? parent.TransformPoint(pose.position) : pose.position;
                Quaternion turn = parent != null ? parent.rotation * pose.rotation : pose.rotation;
                Vector3 right = turn * Vector3.right, forward = turn * Vector3.forward;
                right.y = 0; right.Normalize();
                Vector3 aside = seats > 0 && Vector3.Dot(home - at, right) < 0f ? -right : right;
                if (!Standable(at + aside * (HalfWidth + 0.95f), ulong.MaxValue, out _) && Standable(at - aside * (HalfWidth + 0.95f), ulong.MaxValue, out _)) aside = -aside;
                stops[i] = new Stop { distance = d, onLine = at, along = forward, aside = aside, marker = at + aside * (HalfWidth + 0.95f) };
            }
        }

        void Update()
        {
            if (game == null) game = DuskLiarGame.Current;
            var m = NetworkManager.Singleton;
            if (m == null || !m.IsListening || m.CustomMessagingManager == null)
            {
                if (manager != null) GoOffline();
                return;
            }
            manager = m;
            if (!ReferenceEquals(registered, m.CustomMessagingManager))
            {
                registered = m.CustomMessagingManager;
                registered.RegisterNamedMessageHandler(MsgAsk, (sender, reader) => { if (manager != null && manager.IsServer) { reader.ReadValueSafe(out byte stop); HostAsk(sender, stop); } });
                registered.RegisterNamedMessageHandler(MsgState, (sender, reader) => { if (sender == NetworkManager.ServerClientId) ReadState(reader); });
                registered.RegisterNamedMessageHandler(MsgEvent, (sender, reader) => { if (sender == NetworkManager.ServerClientId) { reader.ReadValueSafe(out byte told); reader.ReadValueSafe(out Vector3 at); Hear((Told)told, at); } });
            }
            var kb = Keyboard.current;
            if (kb != null && Application.isFocused && kb.eKey.wasPressedThisFrame) PressE();
            if (m.IsServer) HostTick();
        }

        void GoOffline()
        {
            manager = null;
            registered = null;
            riders.Clear();
            hostRiders.Clear();
            localCarried = false;
            setDownAt = null;
            ReleaseFigures();
        }

        // ------------------------------------------------------------------ the key
        /// <summary>What the E key does. Returns true when the tram took it (asked the host for something).</summary>
        public bool PressE()
        {
            if (game == null || manager == null) return false;
            var scroll = game.GetComponent<DuskScroll>();
            if (scroll != null && scroll.IsLocking) return false;
            int target = game.FindPickTarget();
            if (!WantsE(target)) return false;
            var player = game.LocalPlayer;
            int stop = NearestStop(player.transform.position, out _);
            var writer = new FastBufferWriter(4, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)Mathf.Clamp(stop, 0, 254));
                if (manager.IsServer) HostAsk(manager.LocalClientId, (byte)Mathf.Clamp(stop, 0, 254));
                else if (manager.IsConnectedClient) manager.CustomMessagingManager.SendNamedMessage(MsgAsk, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                else return false;
            }
            finally { writer.Dispose(); }
            return true;
        }

        // ------------------------------------------------------------------ host
        void HostAsk(ulong client, byte stop)
        {
            if (game == null || MatPhase(game.Phase)) return;
            BuildStops();
            var player = game.PlayerOf(client);
            if (player == null) return;
            hostRiders.TryGetValue(client, out var r);
            r.client = client;
            switch (r.state)
            {
                case Ride.Riding: r.state = Ride.Leaving; r.notedVisit = -1; hostRiders[client] = r; Tell(client, Told.LeaveReserved); break;
                case Ride.Leaving: r.state = Ride.Riding; hostRiders[client] = r; Tell(client, Told.LeaveCancelled); break;
                case Ride.Waiting: hostRiders.Remove(client); Tell(client, Told.Cancelled); break;
                default:
                    if (stop >= stops.Length || Flat(player.transform.position, stops[stop].onLine) > StopRange + 0.8f) { Tell(client, Told.TooFar); return; }
                    r.state = Ride.Waiting; r.stop = stop; r.notedVisit = -1;
                    hostRiders[client] = r;
                    Tell(client, Told.Reserved);
                    break;
            }
            hostDirty = true;
            HostServeStop();        // the car may be standing here right now
        }

        static readonly List<ulong> scratch = new();

        void HostTick()
        {
            if (game == null) return;
            // gone, or called to the mats
            scratch.Clear();
            bool mats = MatPhase(game.Phase);
            foreach (var pair in hostRiders)
            {
                bool here = manager.ConnectedClients.ContainsKey(pair.Key) && game.PlayerOf(pair.Key) != null;
                if (!here || mats) scratch.Add(pair.Key);
            }
            foreach (ulong client in scratch)
            {
                hostRiders.Remove(client);
                if (manager.ConnectedClients.ContainsKey(client)) Tell(client, Told.Cleared);
                hostDirty = true;
            }
            // walked off from the stop
            BuildStops();
            scratch.Clear();
            foreach (var pair in hostRiders)
            {
                if (pair.Value.state != Ride.Waiting) continue;
                var player = game.PlayerOf(pair.Key);
                if (pair.Value.stop >= stops.Length || Flat(player.transform.position, stops[pair.Value.stop].onLine) > GiveUpRange) scratch.Add(pair.Key);
            }
            foreach (ulong client in scratch) { hostRiders.Remove(client); Tell(client, Told.TooFar); hostDirty = true; }

            HostServeStop();
            if (hostDirty || Time.unscaledTime - hostSaidAt > 1f) HostSay();
        }

        // while the car stands: waiting players on, leaving players off
        void HostServeStop()
        {
            tram.StateAt(tram.Now, out _, out _, out _, out int standing, out _, out float left);
            if (standing != lastStanding) { lastStanding = standing; if (standing >= 0) visit++; }
            if (standing < 0 || left < 0.05f || standing >= stops.Length) return;
            scratch.Clear();
            foreach (var pair in hostRiders) scratch.Add(pair.Key);
            foreach (ulong client in scratch)
            {
                var r = hostRiders[client];
                var player = game.PlayerOf(client);
                if (player == null) continue;
                if (r.state == Ride.Waiting && r.stop == standing)
                {
                    if (Flat(player.transform.position, stops[standing].onLine) > StopRange + 0.8f) continue;     // not at the stop: stays waiting
                    int place = FreePlace();
                    if (place < 0)
                    {
                        if (r.notedVisit != visit) { r.notedVisit = visit; hostRiders[client] = r; Tell(client, Told.Full); }
                        continue;
                    }
                    r.state = Ride.Riding; r.place = (byte)place; r.notedVisit = -1;
                    hostRiders[client] = r;
                    Tell(client, Told.Boarded);
                    hostDirty = true;
                }
                else if (r.state == Ride.Leaving)
                {
                    if (!FindSetDown(standing, client, out Vector3 at))
                    {
                        if (r.notedVisit != visit) { r.notedVisit = visit; hostRiders[client] = r; Tell(client, Told.Blocked); }
                        continue;
                    }
                    hostRiders.Remove(client);
                    Tell(client, Told.Alighted, at);
                    hostDirty = true;
                }
            }
        }

        int FreePlace()
        {
            for (int p = 0; p < Places; p++)
            {
                bool taken = false;
                foreach (var r in hostRiders.Values) if ((r.state == Ride.Riding || r.state == Ride.Leaving) && r.place == p) { taken = true; break; }
                // from the middle outward, so two riders do not start at one end
                if (!taken) return p;
            }
            return -1;
        }

        /// <summary>A checked place to stand beside the car at a stop: the waiting side first, then along it, then the other side.</summary>
        public bool FindSetDown(int stop, ulong forClient, out Vector3 at)
        {
            BuildStops();
            at = default;
            if (stop < 0 || stop >= stops.Length) return false;
            var s = stops[stop];
            float off = HalfWidth + 0.95f;
            foreach (float side in new[] { 1f, -1f })
                foreach (float along in new[] { 0f, 1.3f, -1.3f, 2.4f, -2.4f })
                {
                    Vector3 spot = s.onLine + s.aside * side * off + s.along * along;
                    if (Standable(spot, forClient, out at)) return true;
                }
            return false;
        }

        // ground under it, nothing solid in it, nobody on it, outdoors, not on a mat
        bool Standable(Vector3 spot, ulong forClient, out Vector3 feet)
        {
            feet = spot;
            if (!Physics.Raycast(spot + Vector3.up * 1.6f, Vector3.down, out var hit, 3.2f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (body != null && hit.collider == body) return false;
            feet = hit.point;
            if (Mathf.Abs(feet.y - spot.y) > 0.6f) return false;
            if (Physics.CheckCapsule(feet + Vector3.up * 0.45f, feet + Vector3.up * 1.5f, 0.34f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (game != null)
            {
                if (game.HouseAt(feet + Vector3.up * 0.1f) >= 0) return false;
                for (int i = 0; i < DuskLiarGame.SeatCount; i++) if (Flat(feet, game.SeatPosition(i)) < 1.0f) return false;
            }
            if (manager != null && manager.SpawnManager != null)
                foreach (var o in manager.SpawnManager.SpawnedObjectsList)
                    if (o != null && o.IsPlayerObject && o.OwnerClientId != forClient && Flat(o.transform.position, feet) < 0.75f && Mathf.Abs(o.transform.position.y - feet.y) < 1.5f) return false;
            return true;
        }

        void HostSay()
        {
            hostDirty = false;
            hostSaidAt = Time.unscaledTime;
            var writer = new FastBufferWriter(8 + hostRiders.Count * 12, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)hostRiders.Count);
                foreach (var r in hostRiders.Values)
                {
                    writer.WriteValueSafe(r.client);
                    writer.WriteValueSafe((byte)r.state);
                    writer.WriteValueSafe(r.stop);
                    writer.WriteValueSafe(r.place);
                }
                foreach (ulong id in manager.ConnectedClientsIds)
                {
                    if (id == manager.LocalClientId) continue;
                    manager.CustomMessagingManager.SendNamedMessage(MsgState, id, writer, NetworkDelivery.ReliableSequenced);
                }
            }
            finally { writer.Dispose(); }
            riders.Clear();
            foreach (var r in hostRiders.Values) riders.Add(r);
        }

        void Tell(ulong client, Told told, Vector3 at = default)
        {
            if (client == manager.LocalClientId) { Hear(told, at); return; }
            var writer = new FastBufferWriter(16, Allocator.Temp);
            try
            {
                writer.WriteValueSafe((byte)told);
                writer.WriteValueSafe(at);
                manager.CustomMessagingManager.SendNamedMessage(MsgEvent, client, writer, NetworkDelivery.ReliableSequenced);
            }
            finally { writer.Dispose(); }
        }

        // ------------------------------------------------------------------ every machine
        void ReadState(FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte count);
            riders.Clear();
            for (int i = 0; i < count; i++)
            {
                var r = new Rider();
                reader.ReadValueSafe(out r.client);
                reader.ReadValueSafe(out byte state);
                reader.ReadValueSafe(out r.stop);
                reader.ReadValueSafe(out r.place);
                r.state = (Ride)state;
                riders.Add(r);
            }
        }

        void Hear(Told told, Vector3 at)
        {
            LastTold = told;
            ToldCount++;
            switch (told)
            {
                case Told.Reserved: Say("승차 예약 · 전차가 이 정류장에 서면 탑니다.  (E 취소)", 3.2f); break;
                case Told.Cancelled: Say("승차 예약을 취소했습니다."); break;
                case Told.TooFar: Say("정류장에서 멀어 승차 예약이 풀렸습니다."); break;
                case Told.Boarded: Say("전차에 탔습니다.  내리려면 E", 3.2f); break;
                case Told.LeaveReserved: Say("다음 정류장에서 내립니다.  (E 취소)", 3.2f); break;
                case Told.LeaveCancelled: Say("계속 타고 갑니다."); break;
                case Told.Alighted: setDownAt = at; Say("전차에서 내렸습니다."); break;
                case Told.Blocked: Say("내릴 자리가 막혀 있습니다. 다음 정류장에서 다시 내립니다.", 3.2f); break;
                case Told.Full: Say("전차에 자리가 없습니다. 다음에 설 때 탑니다.", 3.2f); break;
            }
            // the host's word on this player is known here at once, without waiting for the table of riders
            ulong me = LocalId;
            for (int i = riders.Count - 1; i >= 0; i--)
            {
                if (riders[i].client != me) continue;
                var r = riders[i];
                if (told == Told.Alighted || told == Told.Cleared || told == Told.Cancelled || told == Told.TooFar) { riders.RemoveAt(i); }
                else if (told == Told.LeaveReserved) { r.state = Ride.Leaving; riders[i] = r; }
                else if (told == Told.LeaveCancelled) { r.state = Ride.Riding; riders[i] = r; }
            }
        }

        void Say(string text, float seconds = 2.6f)
        {
            toast = text;
            toastUntil = Time.realtimeSinceStartup + seconds;
        }

        /// <summary>Called by the tram right after it has taken its place for this frame.</summary>
        public void AfterTramMoved()
        {
            Vector3 tramStep = transform.position - lastTramPosition;
            lastTramPosition = transform.position;
            if (game == null || manager == null || !manager.IsListening) return;

            // riders stand in the car on every screen
            ReleaseFigures();
            ulong me = LocalId;
            Rider mine = new Rider { state = Ride.None };
            for (int i = 0; i < riders.Count; i++)
            {
                var r = riders[i];
                if (r.client == me) { mine = r; continue; }
                if (r.state != Ride.Riding && r.state != Ride.Leaving) continue;
                var other = game.PlayerOf(r.client);
                if (other == null) continue;
                other.transform.position = PlaceWorld(r.place);
                var figure = other.GetComponentInChildren<DuskVillager>();
                if (figure != null) { figure.Carried = true; carriedFigures.Add(figure); }
            }

            var player = game.LocalPlayer;
            if (player == null || !player.IsSpawned) { localCarried = false; return; }
            var walker = player.GetComponent<BukchonWalker>();
            var capsule = player.GetComponent<CharacterController>();
            bool riding = (mine.state == Ride.Riding || mine.state == Ride.Leaving) && !MatPhase(game.Phase);
            if (riding)
            {
                Vector3 place = PlaceWorld(mine.place);
                if (!localCarried)
                {
                    localCarried = true;
                    setDownAt = null;
                    if (capsule != null) capsule.enabled = false;
                    if (walker != null) { walker.Carried = true; walker.StopDead(); }
                    Jump(player, place);
                }
                player.transform.position = place;
                var own = DuskVillager.Own;
                if (own != null) { own.Carried = true; carriedFigures.Add(own); }
                return;
            }
            if (localCarried)
            {
                // off: on the spot the host checked, or (called away mid-run) beside the car
                localCarried = false;
                if (walker != null) { walker.Carried = false; walker.StopDead(); }
                if (!MatPhase(game.Phase))
                {
                    Vector3 feet;
                    if (setDownAt.HasValue) feet = setDownAt.Value;
                    else if (!BesideCar(player.transform.position, out feet)) feet = player.transform.position;
                    Jump(player, feet);
                }
                if (capsule != null) capsule.enabled = true;
                setDownAt = null;
                return;
            }
            if (capsule == null || !capsule.enabled || walker == null || walker.Held || Time.deltaTime <= 0f) { stuckFor = 0f; return; }
            KeepOut(player, capsule, walker, tramStep);
        }

        void ReleaseFigures()
        {
            for (int i = 0; i < carriedFigures.Count; i++) if (carriedFigures[i] != null) carriedFigures[i].Carried = false;
            carriedFigures.Clear();
        }

        // a teleport, so no screen slides the player through the car's side
        static void Jump(NetworkObject player, Vector3 feet)
        {
            var sync = player.GetComponent<NetworkTransform>();
            bool moved = false;
            if (sync != null)
            {
                try { sync.Teleport(feet, player.transform.rotation, player.transform.localScale); moved = true; }
                catch (System.Exception) { moved = false; }
            }
            if (!moved) player.transform.position = feet;
        }

        // ------------------------------------------------------------------ the body against the player on foot
        void KeepOut(NetworkObject player, CharacterController capsule, BukchonWalker walker, Vector3 tramStep)
        {
            float dt = Time.deltaTime;
            Quaternion back = Quaternion.Inverse(transform.rotation);
            Vector3 rel = back * (player.transform.position - transform.position);
            if (rel.y < -1.2f || rel.y > BodyHeight) { stuckFor = 0f; return; }
            // the car's reach: its sides and ends, the player's own width, and half a second of where it is going
            float goes = Vector3.Dot(back * tramStep, Vector3.forward) / dt;
            float halfWidth = HalfWidth + Skin, front = HalfLength + Skin + Mathf.Max(0f, goes) * 0.5f, rear = HalfLength + Skin + Mathf.Max(0f, -goes) * 0.5f;
            if (Mathf.Abs(rel.x) >= halfWidth || rel.z >= front || rel.z <= -rear) { stuckFor = 0f; return; }

            // aside, to the nearer side of the line; never along it
            float side = rel.x >= 0f ? 1f : -1f;
            float need = side * (halfWidth + 0.02f) - rel.x;
            float rate = Mathf.Max(4.5f, Mathf.Abs(goes) * 2.2f);
            float step = Mathf.Sign(need) * Mathf.Min(Mathf.Abs(need), rate * dt);
            Vector3 right = transform.right; right.y = 0; right.Normalize();
            Vector3 before = player.transform.position;
            capsule.Move(right * step);
            float went = Vector3.Dot(player.transform.position - before, right);
            Pushes++;
            if (Mathf.Abs(went) < Mathf.Abs(step) * 0.3f) stuckFor += dt; else stuckFor = 0f;
            // a wall will not let them out that way: beside the car, where there is room
            if (stuckFor > 0.2f)
            {
                stuckFor = 0f;
                if (BesideCar(player.transform.position, out Vector3 feet))
                {
                    capsule.enabled = false;
                    Jump(player, feet);
                    capsule.enabled = true;
                    walker.StopDead();
                    SetDowns++;
                }
            }
        }

        /// <summary>The nearest checked standing place beside the car as it is now.</summary>
        public bool BesideCar(Vector3 from, out Vector3 feet)
        {
            feet = from;
            Vector3 rel = Quaternion.Inverse(transform.rotation) * (from - transform.position);
            float off = HalfWidth + Skin + 0.25f, best = float.MaxValue;
            bool found = false;
            foreach (float side in new[] { 1f, -1f })
                for (float along = -HalfLength - 1.5f; along <= HalfLength + 1.5f; along += 0.5f)
                {
                    Vector3 spot = transform.TransformPoint(new Vector3(side * off, 0f, along));
                    float d = (new Vector2(side * off, along) - new Vector2(rel.x, rel.z)).sqrMagnitude;
                    if (d >= best || !Standable(spot, LocalId, out Vector3 at)) continue;
                    best = d; feet = at; found = true;
                }
            return found;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = 0; b.y = 0;
            return Vector3.Distance(a, b);
        }

        // ------------------------------------------------------------------ what the player is told
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || game == null || manager == null || !manager.IsListening) return;
            var player = game.LocalPlayer;
            if (player == null || MatPhase(game.Phase)) return;
            string text = Toast;
            var mine = Of(LocalId);
            if (text.Length == 0)
            {
                if (mine.state == Ride.Riding) text = "전차 탑승 중  ·  E  다음 정류장에서 내리기";
                else if (mine.state == Ride.Leaving) text = "다음 정류장에서 내립니다  ·  E  취소";
                else if (mine.state == Ride.Waiting) text = "승차 예약됨 · 전차가 서면 탑니다  ·  E  취소";
                else if (game.HouseAt(player.transform.position) < 0)
                {
                    int stop = NearestStop(player.transform.position, out float d);
                    // (2026-12-15 가연: "전차 정류장 n m" 안내는 거슬려서 뺐다. 정류장에 닿았을 때만 알린다)
                    if (stop >= 0 && d <= StopRange) text = game.FindPickTarget() >= 0 ? "" : "전차 정류장  ·  E  타기 예약";
                }
            }
            if (text.Length == 0) return;
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 24);
            if (line == null) line = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            line.normal.textColor = new Color(0.96f, 0.93f, 0.86f);
            float width = Mathf.Min(Screen.width - 40f, 470f);
            var box = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.70f, width, 32f);
            GUI.depth = 40;
            var prior = GUI.color;
            GUI.color = new Color(0.055f, 0.06f, 0.07f, 0.78f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = prior;
            GUI.Label(box, text, line);
        }
    }
}

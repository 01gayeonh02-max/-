using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// The three shops of the alley: a printing house (house 01), a tailor (house 02) and a bakery (house 05).
    /// This component only installs what is supplied: for each shop it loads the model made outside
    /// (Resources/BukchonPress, BukchonSewingMachine, BukchonBakeryCase, each with a "<name>Color" map) and stands it
    /// on the scene's ShopProp_01/02/03 anchor. The ShopSign_01/02/03 anchors are only reported; their look belongs
    /// to the art side. Nothing is drawn or modelled here, and a missing model or anchor simply leaves that shop bare.
    ///
    /// A prop never closes a way: it only becomes solid when it stands clear of the line from the door to the room's
    /// standing place and does not come between that place and any shelf. Otherwise it stays walk-through and says so.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class DuskShops : MonoBehaviour
    {
        public const string PropAnchorPrefix = "ShopProp_", SignAnchorPrefix = "ShopSign_";

        [Tooltip("A supplied model is used at its own size when its height lies in this range (metres); otherwise it is scaled to the shop's height below.")]
        public Vector2 acceptedHeight = new(0.25f, 2.2f);
        [Tooltip("Height a model outside that range is scaled to: press, sewing machine, bakery case.")]
        public Vector3 fallbackHeights = new(1.35f, 0.95f, 1.2f);
        [Tooltip("Half width of the walking line door -> standing place that a solid prop must stay out of.")]
        public float wayHalfWidth = 0.6f;

        public struct Shop
        {
            public int theme;                   // 0 press, 1 tailor, 2 bakery
            public int houseNumber;             // NN of the house anchors
            public int houseIndex;              // index in DuskLiarGame.Houses, -1 when that house is not in the scene
            public bool propAnchor, signAnchor;
            public Vector3 propAt, signAt;
            public Quaternion signRotation;
            public bool modelLoaded, colourMap;
            public bool fittedToHeight;         // false = the model's own size was kept
            public Vector3 size;                // world size of the installed prop
            public float scale;
            public bool solid;                  // has a collider
            public bool inWay, hidesShelf;      // why it was left walk-through
            public int renderers;
        }

        readonly Shop[] shops = new Shop[DuskLiarContent.ShopCount];
        readonly GameObject[] props = new GameObject[DuskLiarContent.ShopCount];
        readonly List<Material> made = new();
        readonly List<GameObject> stock = new();
        static readonly string[] StockModels = { "BukchonPrintStock", "BukchonTailorStock", "BukchonBakeryStock" };
        DuskLiarGame game;

        public int StockDisplays => stock.Count;
        public int SolidStockDisplays { get; private set; }

        // ---- read by QA
        public bool Installed { get; private set; }
        public int ShopCount => shops.Length;
        public Shop ShopInfo(int theme) => shops[Mathf.Clamp(theme, 0, shops.Length - 1)];
        /// <summary>The installed model of a shop (null when the model or its anchor is missing).</summary>
        public GameObject Prop(int theme) => theme >= 0 && theme < props.Length ? props[theme] : null;
        public static string PropAnchorName(int theme) => PropAnchorPrefix + (theme + 1).ToString("00");
        public static string SignAnchorName(int theme) => SignAnchorPrefix + (theme + 1).ToString("00");
        public int PropsInstalled { get { int n = 0; foreach (var p in props) if (p != null) n++; return n; } }
        /// <summary>True when no installed prop stands in a doorway line or between a standing place and a shelf as a solid.</summary>
        public bool WaysClear
        {
            get
            {
                foreach (var s in shops) if (s.solid && (s.inWay || s.hidesShelf)) return false;
                return true;
            }
        }

        void Awake() => game = GetComponent<DuskLiarGame>();

        void Start() => Install();

        void OnDestroy()
        {
            foreach (var m in made) if (m != null) Destroy(m);
            foreach (var p in props) if (p != null) Destroy(p);
            foreach (var fixture in stock) if (fixture != null) Destroy(fixture);
        }

        /// <summary>Loads and stands the props. Safe to call again: it does nothing once done.</summary>
        public void Install()
        {
            if (Installed || game == null) return;
            Installed = true;
            var houses = game.Houses;
            var anchors = new Dictionary<string, Transform>();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name.StartsWith(PropAnchorPrefix) || t.name.StartsWith(SignAnchorPrefix) ||
                    t.name.StartsWith("ShopStock_", System.StringComparison.Ordinal) || t.name.StartsWith("ShopStockFace_", System.StringComparison.Ordinal))
                    anchors[t.name] = t;

            for (int i = 0; i < shops.Length; i++)
            {
                var shop = new Shop { theme = i, houseNumber = DuskLiarContent.ShopHouseNumbers[i], houseIndex = -1, scale = 1f };
                for (int h = 0; h < houses.Count; h++)
                    if (houses[h].number == shop.houseNumber) shop.houseIndex = h;
                if (anchors.TryGetValue(SignAnchorName(i), out var sign))
                {
                    shop.signAnchor = true;
                    shop.signAt = sign.position;
                    shop.signRotation = sign.rotation;
                }
                if (anchors.TryGetValue(PropAnchorName(i), out var anchor))
                {
                    shop.propAnchor = true;
                    shop.propAt = anchor.position;
                    Stand(ref shop, anchor);
                }
                shops[i] = shop;
                if (shop.houseIndex >= 0) StockShelves(i, shop.houseIndex, houses[shop.houseIndex], anchors);
            }
        }

        void StockShelves(int theme, int houseIndex, DuskLiarGame.House house, Dictionary<string, Transform> anchors)
        {
            var model = Resources.Load<GameObject>(StockModels[theme]);
            if (model == null) return;
            for (int slot = 1; slot <= 2; slot++)
            {
                string id = (theme + 1).ToString("00") + "_" + slot.ToString("00");
                if (!anchors.TryGetValue("ShopStock_" + id, out var floor) ||
                    !anchors.TryGetValue("ShopStockFace_" + id, out var face)) continue;
                var piece = Instantiate(model, floor);
                piece.name = StockModels[theme] + " " + slot;
                piece.transform.SetPositionAndRotation(floor.position,
                    Quaternion.LookRotation(face.position - floor.position) * model.transform.localRotation);
                stock.Add(piece);
                var modelRenderers = piece.GetComponentsInChildren<Renderer>();
                if (modelRenderers.Length == 0) continue;
                var bounds = Whole(modelRenderers);
                // its pivot is the level its foot rests at (DuskPropLevelImport); a model without that stands on its lowest point
                float pivotY = piece.transform.position.y;
                bool pivotAtFoot = pivotY >= bounds.min.y - 0.001f && pivotY <= bounds.min.y + 0.12f;
                if (!pivotAtFoot) piece.transform.position += Vector3.up * (floor.position.y - bounds.min.y);
                bounds = Whole(modelRenderers);
                var blocker = new GameObject("Stock footprint");
                blocker.transform.SetParent(floor, false);
                blocker.transform.SetPositionAndRotation(bounds.center, Quaternion.identity);
                var collider = blocker.AddComponent<BoxCollider>();
                collider.size = new Vector3(Mathf.Max(.30f, bounds.size.x - .13f), bounds.size.y, Mathf.Max(.18f, bounds.size.z - .13f));
                Physics.SyncTransforms();
                if (CrossesWay(collider.bounds, house) || Hides(collider, house, houseIndex))
                {
                    collider.enabled = false;
                    Destroy(blocker);
                }
                else SolidStockDisplays++;
            }
            string key = (theme + 1).ToString("00");
            if (anchors.TryGetValue("ShopStockFace_" + key + "_01", out var first) &&
                anchors.TryGetValue("ShopStockFace_" + key + "_02", out var second))
            {
                var fill = new GameObject("Display fill").AddComponent<Light>();
                fill.transform.SetParent(transform, false);
                fill.transform.position = Vector3.Lerp(first.position, second.position, .5f) + Vector3.up * 1.85f - house.forward * .65f;
                fill.type = LightType.Point;
                fill.color = new Color(1f, .86f, .71f);
                fill.intensity = 2.65f;
                fill.range = 5.2f;
                fill.shadows = LightShadows.None;
            }
        }

        void Stand(ref Shop shop, Transform anchor)
        {
            string resource = DuskLiarContent.ShopModels[shop.theme];
            var model = Resources.Load<GameObject>(resource);
            if (model == null) return;
            shop.modelLoaded = true;
            var prop = Instantiate(model, anchor);
            prop.name = resource + " (shop prop)";
            prop.transform.localPosition = Vector3.zero;
            prop.transform.localRotation = model.transform.localRotation;
            // square to its room: long side along the wall the stand runs along, face to the door
            // (the anchors carry no turn, and the rooms stand at an angle to the world)
            if (shop.houseIndex >= 0 && shop.houseIndex < game.Houses.Count)
                prop.transform.rotation = Quaternion.LookRotation(-game.Houses[shop.houseIndex].forward, Vector3.up) * model.transform.localRotation;
            foreach (var c in prop.GetComponentsInChildren<Collider>()) Destroy(c);      // the one box below is the only solid

            // the supplied colour map, on copies of the model's materials
            var colour = Resources.Load<Texture2D>(resource + "Color");
            shop.colourMap = colour != null;
            var renderers = prop.GetComponentsInChildren<Renderer>();
            shop.renderers = renderers.Length;
            if (colour != null)
            {
                var copies = new Dictionary<Material, Material>();
                foreach (var r in renderers)
                {
                    var shared = r.sharedMaterials;
                    for (int m = 0; m < shared.Length; m++)
                    {
                        if (shared[m] == null) continue;
                        if (!copies.TryGetValue(shared[m], out var copy))
                        {
                            copy = new Material(shared[m]) { name = shared[m].name + " (shop)" };
                            if (copy.HasProperty("_BaseMap")) copy.SetTexture("_BaseMap", colour);
                            if (copy.HasProperty("_MainTex")) copy.SetTexture("_MainTex", colour);
                            if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", Color.white);
                            copies[shared[m]] = copy;
                            made.Add(copy);
                        }
                        shared[m] = copy;
                    }
                    r.sharedMaterials = shared;
                }
            }
            if (renderers.Length == 0) { props[shop.theme] = prop; return; }

            // size: the model's own when it is plausible for a room, otherwise the shop's height
            Bounds b = Whole(renderers);
            if (b.size.y < acceptedHeight.x || b.size.y > acceptedHeight.y)
            {
                shop.fittedToHeight = true;
                shop.scale = fallbackHeights[shop.theme] / Mathf.Max(0.001f, b.size.y);
                prop.transform.localScale *= shop.scale;
                b = Whole(renderers);
            }
            // its foot stands on the anchor, centred
            // (the pieces are imported with their pivot at the level their foot rests at, a little above their lowest
            // lump: see DuskPropLevelImport. A model whose pivot is somewhere else stands on its lowest point.)
            float pivot = prop.transform.position.y;
            float footAt = pivot >= b.min.y - 0.001f && pivot <= b.min.y + 0.12f ? pivot : b.min.y;
            prop.transform.position += new Vector3(anchor.position.x - b.center.x, anchor.position.y - footAt, anchor.position.z - b.center.z);
            b = Whole(renderers);
            shop.size = b.size;
            props[shop.theme] = prop;

            // solid only where that cannot close a way or hide a shelf
            if (shop.houseIndex >= 0)
            {
                var house = game.Houses[shop.houseIndex];
                shop.inWay = CrossesWay(b, house);
                if (!shop.inWay)
                {
                    var box = prop.AddComponent<BoxCollider>();
                    box.center = prop.transform.InverseTransformPoint(b.center);
                    Vector3 s = prop.transform.lossyScale;
                    box.size = new Vector3(b.size.x / Mathf.Max(1e-4f, Mathf.Abs(s.x)), b.size.y / Mathf.Max(1e-4f, Mathf.Abs(s.y)), b.size.z / Mathf.Max(1e-4f, Mathf.Abs(s.z)));
                    Physics.SyncTransforms();
                    shop.hidesShelf = Hides(box, house, shop.houseIndex);
                    if (shop.hidesShelf) Destroy(box);
                    else shop.solid = true;
                }
            }
        }

        static Bounds Whole(Renderer[] renderers)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        // Does the footprint come within wayHalfWidth of the walk from the threshold to the standing place (and a step beyond)?
        bool CrossesWay(Bounds b, DuskLiarGame.House house)
        {
            Vector3 from = house.door - house.forward * 0.4f, to = house.inside + house.forward * 0.5f;
            const int steps = 12;
            for (int i = 0; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)steps);
                float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z);
                if (dx * dx + dz * dz < wayHalfWidth * wayHalfWidth) return true;
            }
            return false;
        }

        // Would the box cover a shelf place, or stand between the room's standing place and one?
        bool Hides(Collider box, DuskLiarGame.House house, int houseIndex)
        {
            var spots = game.ShelfSpots;
            var owner = game.ShelfHouses;
            Vector3 eye = house.inside + Vector3.up * 1.45f;
            Bounds grown = box.bounds;
            grown.Expand(0.3f);
            for (int i = 0; i < spots.Count; i++)
            {
                if (owner[i] != houseIndex) continue;
                Vector3 target = spots[i] + Vector3.up * 0.09f;
                if (grown.Contains(target)) return true;
                Vector3 d = target - eye;
                if (box.Raycast(new Ray(eye, d.normalized), out _, d.magnitude)) return true;
            }
            return false;
        }

        /// <summary>One line for logs: every shop with its house, anchors, model, size and whether it is solid.</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append("shops installed=").Append(PropsInstalled).Append('/').Append(shops.Length).Append(" waysClear=").Append(WaysClear);
            foreach (var s in shops)
            {
                sb.Append(" | ").Append(DuskLiarContent.ShopNames[s.theme]).Append(" house=").Append(s.houseNumber.ToString("00"))
                  .Append(s.houseIndex >= 0 ? "" : "(missing)")
                  .Append(' ').Append(PropAnchorName(s.theme)).Append('=').Append(s.propAnchor)
                  .Append(' ').Append(SignAnchorName(s.theme)).Append('=').Append(s.signAnchor)
                  .Append(" model=").Append(s.modelLoaded).Append(" colour=").Append(s.colourMap);
                if (props[s.theme] != null)
                    sb.Append(" size=").Append(s.size.ToString("0.00")).Append(s.fittedToHeight ? " scaled x" + s.scale.ToString("0.000") : " own size")
                      .Append(s.solid ? " solid" : s.inWay ? " walk-through(in the way)" : s.hidesShelf ? " walk-through(before a shelf)" : " walk-through");
            }
            return sb.ToString();
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BlurryMemory
{
    /// <summary>
    /// The sealed word each player receives. When the host has handed out the round (DuskPhase.Briefing) a rolled hanji
    /// scroll - green silk mount, wooden rods, a thin cord - floats down into the middle of the local player's view.
    /// Clicking it (or E) takes it in both hands and draws it open sideways; only then can the role and the directive be
    /// read, in brush writing. Clicking again rolls it up and pushes it into the pouch at the right hip, and that is
    /// what tells the host this player is ready. Nothing of the role is shown anywhere before the scroll is open.
    ///
    /// While the scroll is in the hands the pointer is free and the player's own walker is switched off (no walking, no
    /// mouse-look); both come back when it has been put away. T takes it out of the pouch again later.
    /// Everything is built at run time under the local camera: no prefab, scene or asset is changed.
    /// </summary>
    [DefaultExecutionOrder(520)]
    public sealed class DuskScroll : MonoBehaviour
    {
        public enum Stage { Hidden, Descending, Hovering, Grabbing, Unrolling, Open, Rolling, Stowing, Stowed }

        // ---- state for the HUD and for QA
        public Stage State { get; private set; } = Stage.Hidden;
        /// <summary>0 rolled .. 1 fully drawn open.</summary>
        public float OpenAmount { get; private set; }
        /// <summary>True while the scroll holds the pointer and the player cannot walk or look round.</summary>
        public bool IsLocking => State != Stage.Hidden && State != Stage.Stowed;
        /// <summary>True only while the writing can actually be read.</summary>
        public bool IsReadable => State == Stage.Open;
        public bool CanInteract => State == Stage.Hovering || State == Stage.Open;
        public bool CanTakeOut => State == Stage.Stowed && game != null && game.LocalRole >= 0 && game.LocalSeat >= 0 &&
                                  game.Phase != DuskPhase.Waiting && game.Phase != DuskPhase.Starting;
        /// <summary>What is written on it (empty until this round's role has arrived).</summary>
        public string WrittenText { get; private set; } = "";
        /// <summary>Round the scroll on screen belongs to, and how many times it has been put away in that round.</summary>
        public int ScrollRound { get; private set; } = -1;
        public int TimesStowed { get; private set; }
        /// <summary>Where the scroll and the pouch are, in the local camera's space (metres).</summary>
        public Vector3 ScrollEyePosition => body != null ? body.localPosition : Vector3.zero;
        public Vector3 PouchEyePosition => pouch != null ? pouch.localPosition : Vector3.zero;
        public bool UsingBrushFont { get; private set; }

        // ---- supplied art (made outside this code): Resources/DuskScrollRoll.fbx + DuskScrollRollColor.png, DuskScrollPaper.png
        /// <summary>True when the modelled roll (silk roll and wooden rod in one piece) is on the scroll instead of the stand-in cylinders.</summary>
        public bool UsingRollArt { get; private set; }
        /// <summary>Meshes of the modelled roll at the right end and at the left end (0 when the stand-ins are used).</summary>
        public int RollArtMeshesRight { get; private set; }
        public int RollArtMeshesLeft { get; private set; }
        public bool RollArtOnBothEnds => RollArtMeshesRight > 0 && RollArtMeshesLeft > 0;
        public bool UsingRollColourMap { get; private set; }
        /// <summary>Length (m) and radius (m) the modelled roll was fitted to, and its size as it came in.</summary>
        public float RollArtLength { get; private set; }
        public float RollArtRadius { get; private set; }
        public Vector3 RollArtSourceSize { get; private set; }
        /// <summary>Stand-in roll, rod and knob renderers still drawn (0 whenever the modelled roll is used).</summary>
        public int StandInRollRenderers { get; private set; }
        /// <summary>True when the photographed hanji (Resources/DuskScrollPaper.png) is on the face of the paper.</summary>
        public bool UsingPaperArt { get; private set; }

        [Header("Timing (seconds)")]
        public float descendSeconds = 1.7f;
        public float grabSeconds = 0.4f, unrollSeconds = 0.9f, rollSeconds = 0.7f, stowSeconds = 1.5f;

        const float PaperWidth = 0.65f, PaperHeight = 0.42f, Mount = 0.018f, ClosedHalf = 0.026f;
        static readonly Vector3 Centre = new(0f, -0.015f, 0.60f), Above = new(0f, 0.50f, 0.74f);
        static readonly Vector3 PouchShown = new(0.25f, -0.555f, 0.52f), PouchHidden = new(0.25f, -0.80f, 0.52f);
        static readonly Vector3 OverPouch = new(0.25f, 0.10f, 0.52f), InPouch = new(0.25f, -0.285f, 0.52f);

        DuskLiarGame game;
        DuskLiarStage stage;
        Transform root, body, right, left, paper, silk, cord, pouch;
        Transform[] rolls = new Transform[2];
        readonly Transform[] rollArt = new Transform[2];
        readonly Vector3[] rollArtScale = new Vector3[2];
        Material paperMaterial;
        GripHand rightHand, leftHand;
        MeshFilter textFilter;
        MeshRenderer textRenderer;
        Mesh textMesh;
        Font brush;
        bool ownsFont, textDirty;
        readonly List<Material> owned = new();
        readonly List<Line> lines = new();
        Camera builtFor;
        BukchonWalker lockedWalker;
        float time, shownHalf = -1f;
        Vector3 comeFrom = Above;
        GUIStyle hint;
        Font hintFont;

        struct Line { public string text; public int pixels; public float size, y; }

        static DuskScroll local;
        /// <summary>두루마리를 쥐는 두 손의 자리(양 끝 막대 뒤). 쥐고 있지 않으면 false. 2026-12-15부터 옛 손 모형 대신 몸(DuskVillager)의 팔이 여기로 온다.</summary>
        public static bool Grips(out Vector3 right, out Vector3 left)
        {
            right = left = default;
            if (local == null || local.rightHand == null || local.leftHand == null || !local.rightHand.Out || !local.leftHand.Out) return false;
            right = local.rightHand.Holder.position;
            left = local.leftHand.Holder.position;
            return true;
        }

        void Awake()
        {
            local = this;
            game = GetComponent<DuskLiarGame>();
            stage = GetComponent<DuskLiarStage>();
            Font.textureRebuilt += FontRebuilt;
        }

        void OnDestroy()
        {
            Font.textureRebuilt -= FontRebuilt;
            Unlock(false);
            if (root != null) Destroy(root.gameObject);
            foreach (var m in owned) if (m != null) Destroy(m);
            if (textMesh != null) Destroy(textMesh);
            foreach (var mesh in owned2) if (mesh != null) Destroy(mesh);
            if (ownsFont && brush != null) Destroy(brush);
            if (hintFont != null) Destroy(hintFont);
        }

        void FontRebuilt(Font f)
        {
            if (f == brush) textDirty = true;
        }

        // ------------------------------------------------------------------ what the player (or QA) can do
        /// <summary>The click / E: take the hovering scroll and open it, or roll the open one up and put it away.</summary>
        public bool Interact()
        {
            if (State == Stage.Hovering) return Grab();
            if (State == Stage.Open) return Stow();
            return false;
        }

        /// <summary>Takes the scroll that has floated down in both hands and draws it open.</summary>
        public bool Grab()
        {
            if (State != Stage.Hovering) return false;
            Enter(Stage.Grabbing);
            return true;
        }

        /// <summary>Rolls the open scroll and pushes it into the hip pouch; at the end the host is told (during the briefing).</summary>
        public bool Stow()
        {
            if (State != Stage.Open) return false;
            Enter(Stage.Rolling);
            return true;
        }

        /// <summary>T: takes the scroll back out of the pouch to read it again.</summary>
        public bool TakeOut()
        {
            if (!CanTakeOut || !Build()) return false;
            comeFrom = InPouch;
            WriteText();
            Enter(Stage.Descending);
            return true;
        }

        void Enter(Stage next)
        {
            State = next;
            time = 0f;
        }

        // ------------------------------------------------------------------ frame
        void Update()
        {
            if (game == null) return;
            var phase = game.Phase;
            bool playing = game.LocalSeat >= 0 && phase != DuskPhase.Waiting && phase != DuskPhase.Starting;
            if (!playing || (ScrollRound >= 0 && ScrollRound != game.Round))
            {
                // left the round, a rematch is being counted in, or the room went back to waiting: nothing is kept
                if (State != Stage.Hidden || ScrollRound >= 0) ResetScroll();
                if (!playing) return;
            }
            if (State == Stage.Hidden && phase == DuskPhase.Briefing && game.LocalRole >= 0 && ScrollRound != game.Round && Build())
            {
                ScrollRound = game.Round;
                TimesStowed = 0;
                comeFrom = Above;
                WriteText();
                Enter(Stage.Descending);
            }
            if (!Application.isFocused || DuskChat.Typing) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (CanInteract)
            {
                bool key = kb != null && (kb.eKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
                bool click = mouse != null && mouse.leftButton.wasPressedThisFrame && OverScroll(mouse.position.ReadValue());
                if (key || click) Interact();
            }
            else if (CanTakeOut && kb != null && kb.tabKey.wasPressedThisFrame) TakeOut();      // 배그식: Tab 은 가진 것 보기
        }

        /// <summary>Is this screen point (pixels, origin bottom left) on the scroll? The click test the mouse uses.</summary>
        public bool OverScroll(Vector2 screenPoint)
        {
            if (builtFor == null || body == null) return false;
            float halfW = Mathf.Max(shownHalf, ClosedHalf) + 0.07f, halfH = PaperHeight * 0.5f + 0.08f;
            Vector3 a = builtFor.WorldToScreenPoint(body.TransformPoint(new Vector3(-halfW, -halfH, 0)));
            Vector3 b = builtFor.WorldToScreenPoint(body.TransformPoint(new Vector3(halfW, halfH, 0)));
            if (a.z <= 0f || b.z <= 0f) return false;
            return screenPoint.x >= Mathf.Min(a.x, b.x) && screenPoint.x <= Mathf.Max(a.x, b.x) &&
                   screenPoint.y >= Mathf.Min(a.y, b.y) && screenPoint.y <= Mathf.Max(a.y, b.y);
        }

        static float Smooth(float k) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));

        void LateUpdate()
        {
            if (root == null) return;
            if (builtFor == null) { ResetScroll(); return; }            // the player object went away
            bool show = IsLocking;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (show) Lock(); else Unlock(true);
            if (!show) return;

            time += Time.unscaledDeltaTime;
            float wave = Time.unscaledTime;
            Vector3 at = Centre;
            float tilt = 0f, handLift = -0.4f, leftLift = 0f, rightLift = 0f;
            Vector3 pouchAt = PouchHidden;
            switch (State)
            {
                case Stage.Descending:
                {
                    float k = Mathf.Clamp01(time / descendSeconds), ease = 1f - Mathf.Pow(1f - k, 3f);
                    at = Vector3.Lerp(comeFrom, Centre, ease);
                    // drifting down like paper: a slow sway that dies out as it settles
                    at += new Vector3(Mathf.Sin(time * 2.3f) * 0.030f, Mathf.Sin(time * 3.1f) * 0.010f, 0f) * (1f - ease);
                    tilt = Mathf.Sin(time * 2.3f + 0.6f) * 9f * (1f - ease);
                    OpenAmount = 0f;
                    if (k >= 1f) Enter(Stage.Hovering);
                    break;
                }
                case Stage.Hovering:
                    at += new Vector3(0f, Mathf.Sin(wave * 1.7f) * 0.007f, 0f);
                    tilt = Mathf.Sin(wave * 1.1f) * 1.6f;
                    OpenAmount = 0f;
                    break;
                case Stage.Grabbing:
                    handLift = Mathf.Lerp(-0.4f, 0f, Smooth(time / grabSeconds));
                    at += new Vector3(0f, Mathf.Sin(wave * 1.7f) * 0.007f * (1f - Mathf.Clamp01(time / grabSeconds)), 0f);
                    OpenAmount = 0f;
                    if (time >= grabSeconds) Enter(Stage.Unrolling);
                    break;
                case Stage.Unrolling:
                    handLift = 0f;
                    OpenAmount = Smooth(time / unrollSeconds);
                    if (time >= unrollSeconds) { OpenAmount = 1f; Enter(Stage.Open); }
                    break;
                case Stage.Open:
                    handLift = 0f;
                    OpenAmount = 1f;
                    at += new Vector3(0f, Mathf.Sin(wave * 1.2f) * 0.0025f, 0f);
                    break;
                case Stage.Rolling:
                    handLift = 0f;
                    OpenAmount = 1f - Smooth(time / rollSeconds);
                    if (time >= rollSeconds) { OpenAmount = 0f; Enter(Stage.Stowing); }
                    break;
                case Stage.Stowing:
                {
                    // the left hand lets go, the pouch comes up at the right hip, the right hand carries the roll over it,
                    // pushes it in, lets go, and the pouch drops back to the hip
                    float k = Mathf.Clamp01(time / stowSeconds);
                    handLift = 0f;
                    OpenAmount = 0f;
                    leftLift = -0.45f * Smooth(k / 0.25f);
                    pouchAt = k < 0.25f ? Vector3.Lerp(PouchHidden, PouchShown, Smooth(k / 0.25f))
                            : k > 0.8f ? Vector3.Lerp(PouchShown, PouchHidden, Smooth((k - 0.8f) / 0.2f)) : PouchShown;
                    at = k < 0.4f ? Vector3.Lerp(Centre, OverPouch, Smooth(k / 0.4f))
                       : k < 0.75f ? Vector3.Lerp(OverPouch, InPouch, Smooth((k - 0.4f) / 0.35f))
                       : InPouch + (pouchAt - PouchShown);
                    rightLift = k > 0.72f ? -0.45f * Smooth((k - 0.72f) / 0.2f) : 0f;
                    tilt = -6f * Smooth(k / 0.4f);
                    if (k >= 1f) { FinishStow(); return; }
                    break;
                }
            }

            body.localPosition = at;
            body.localRotation = Quaternion.Euler(0f, 0f, tilt);
            pouch.localPosition = pouchAt;
            pouch.gameObject.SetActive(State == Stage.Stowing);

            float half = Mathf.Lerp(ClosedHalf, PaperWidth * 0.5f, OpenAmount);
            float rollRadius = Mathf.Lerp(0.024f, 0.011f, OpenAmount);
            right.localPosition = new Vector3(half, 0f, 0f);
            left.localPosition = new Vector3(-half, 0f, 0f);
            foreach (var r in rolls) if (r != null) r.localScale = new Vector3(rollRadius, PaperHeight + Mount * 2f, rollRadius);
            for (int i = 0; i < 2; i++)
            {
                if (rollArt[i] == null) continue;
                float thin = Mathf.Lerp(1f, 0.8f, OpenAmount);      // a little thinner as the paper leaves the roll
                rollArt[i].localScale = new Vector3(rollArtScale[i].x * thin, rollArtScale[i].y, rollArtScale[i].z * thin);
            }
            paper.localScale = new Vector3(half * 2f, PaperHeight, 1f);
            if (UsingPaperArt && paperMaterial != null)
            {
                // the photograph is uncovered from the middle outward, not squeezed into the narrow strip
                float seen = Mathf.Clamp01(half * 2f / PaperWidth);
                paperMaterial.SetTextureScale("_BaseMap", new Vector2(seen, 1f));
                paperMaterial.SetTextureOffset("_BaseMap", new Vector2((1f - seen) * 0.5f, 0f));
            }
            silk.localScale = new Vector3(half * 2f, PaperHeight + Mount * 2f, 1f);
            // the cord is on while it is rolled and slips off downward as the hands pull it open
            float tied = 1f - Mathf.Clamp01(OpenAmount / 0.12f);
            cord.gameObject.SetActive(tied > 0.01f);
            cord.localScale = new Vector3(1f, tied, 1f);
            cord.localPosition = new Vector3(0f, -0.10f * (1f - tied), 0f);

            bool hands = State >= Stage.Grabbing && State <= Stage.Stowing;
            rightHand.Show(hands, handLift + rightLift, 0.9f);
            leftHand.Show(hands, handLift + leftLift, 0.9f);

            if (textDirty || !Mathf.Approximately(half, shownHalf))
            {
                shownHalf = half;
                RebuildText(half);
            }
        }

        void FinishStow()
        {
            TimesStowed++;
            Enter(Stage.Stowed);
            root.gameObject.SetActive(false);
            Unlock(true);
            if (game.Phase == DuskPhase.Briefing) game.RequestStow();      // the same request the round counts: ready n / 5
        }

        void ResetScroll()
        {
            State = Stage.Hidden;
            OpenAmount = 0f;
            ScrollRound = -1;
            TimesStowed = 0;
            WrittenText = "";
            lines.Clear();
            if (root != null) root.gameObject.SetActive(false);
            Unlock(false);
        }

        // ------------------------------------------------------------------ pointer and movement
        void Lock()
        {
            var player = game.LocalPlayer;
            var walker = player != null ? player.GetComponent<BukchonWalker>() : null;
            if (walker != null && walker.enabled)
            {
                walker.enabled = false;         // this spawned instance only: no walking, no mouse-look, no click-to-capture
                lockedWalker = walker;
            }
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;
            if (DuskHandRig.Local != null && DuskHandRig.Local.gameObject.activeSelf) DuskHandRig.Local.gameObject.SetActive(false);
        }

        void Unlock(bool capturePointer)
        {
            if (lockedWalker == null) return;
            lockedWalker.enabled = true;
            lockedWalker = null;
            if (DuskHandRig.Local != null) DuskHandRig.Local.gameObject.SetActive(true);
            if (capturePointer && Application.isFocused)
            {
                Cursor.lockState = CursorLockMode.Locked;       // straight back to walking and looking
                Cursor.visible = false;
            }
        }

        // ------------------------------------------------------------------ the words
        void WriteText()
        {
            lines.Clear();
            bool liar = game.LocalIsLiar;
            var parts = new List<(string text, float size)> { (DuskLiarContent.ScrollTitle, 0.027f), ("", 0.012f) };
            if (liar)
            {
                parts.Add((DuskLiarContent.ScrollLiar, 0.054f));
                parts.Add(("", 0.017f));
                string memory = game.LocalMemory >= 0 && game.LocalMemory < DuskLiarContent.Memories.Length ? DuskLiarContent.Memories[game.LocalMemory] : "…";
                parts.Add(("“" + memory + "”", 0.037f));
                parts.Add(("", 0.012f));
                parts.Add(("남의 손을 살펴 물건을 고르고, 까닭을 말하시오.", 0.031f));
            }
            else
            {
                parts.Add((DuskLiarContent.ScrollCitizen, 0.054f));
                parts.Add(("", 0.017f));
                string directive = game.LocalCategory >= 0 && game.LocalCategory < DuskLiarContent.ScrollDirectives.Length ? DuskLiarContent.ScrollDirectives[game.LocalCategory] : "…";
                parts.Add((directive, 0.040f));
                parts.Add(("", 0.012f));
                parts.Add(("뜻에 맞는 물건 하나를 골라 오시오.", 0.031f));
            }
            var all = new System.Text.StringBuilder();
            float maxWidth = PaperWidth - 0.095f, total = 0f;
            foreach (var (text, size) in parts)
            {
                if (text.Length == 0) { lines.Add(new Line { text = "", size = size }); total += size; continue; }
                int pixels = size > 0.045f ? 128 : 96;
                foreach (string paragraph in text.Split('\n'))
                    foreach (string wrapped in Wrap(paragraph, pixels, size, maxWidth))
                    {
                        lines.Add(new Line { text = wrapped, pixels = pixels, size = size });
                        total += size * 1.33f;
                        all.Append(wrapped).Append('\n');
                    }
            }
            float fit = Mathf.Min(1f, (PaperHeight - 0.065f) / total);
            total *= fit;
            float y = total * 0.5f;
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                line.size *= fit;
                float step = line.text.Length == 0 ? line.size : line.size * 1.33f;
                line.y = y - step * 0.78f;          // baseline
                lines[i] = line;
                y -= step;
            }
            WrittenText = all.ToString().TrimEnd();
            textDirty = true;
        }

        float Advance(string text, int pixels, float size)
        {
            if (brush == null || text.Length == 0) return 0f;
            brush.RequestCharactersInTexture(text, pixels, FontStyle.Bold);
            float width = 0f;
            foreach (char c in text)
                if (brush.GetCharacterInfo(c, out var info, pixels, FontStyle.Bold)) width += info.advance;
            return width * size / pixels;
        }

        IEnumerable<string> Wrap(string text, int pixels, float size, float maxWidth)
        {
            if (Advance(text, pixels, size) <= maxWidth) { yield return text; yield break; }
            var words = text.Split(' ');
            string current = "";
            foreach (string word in words)
            {
                string tried = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && Advance(tried, pixels, size) > maxWidth)
                {
                    yield return current;
                    current = word;
                }
                else current = tried;
            }
            if (current.Length > 0) yield return current;
        }

        // Glyph quads laid on the paper; only what lies on the part already drawn open is made, so the writing comes
        // into view with the paper instead of hanging in the air.
        void RebuildText(float half)
        {
            textDirty = false;
            if (brush == null || textMesh == null) return;
            foreach (var line in lines)
                if (line.text.Length > 0) brush.RequestCharactersInTexture(line.text, line.pixels, FontStyle.Bold);
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colours = new List<Color32>();
            var tris = new List<int>();
            var ink = new Color32(0, 0, 0, 255);
            float edge = half - 0.014f;
            foreach (var line in lines)
            {
                if (line.text.Length == 0) continue;
                float scale = line.size / line.pixels;
                float pen = -Advance(line.text, line.pixels, line.size) * 0.5f;
                foreach (char c in line.text)
                {
                    if (!brush.GetCharacterInfo(c, out var info, line.pixels, FontStyle.Bold)) continue;
                    float x0 = pen + info.minX * scale, x1 = pen + info.maxX * scale;
                    float y0 = line.y + info.minY * scale, y1 = line.y + info.maxY * scale;
                    pen += info.advance * scale;
                    if (x1 <= x0 || y1 <= y0 || x0 < -edge || x1 > edge) continue;
                    int n = verts.Count;
                    verts.Add(new Vector3(x0, y0, 0)); verts.Add(new Vector3(x0, y1, 0)); verts.Add(new Vector3(x1, y1, 0)); verts.Add(new Vector3(x1, y0, 0));
                    uvs.Add(info.uvBottomLeft); uvs.Add(info.uvTopLeft); uvs.Add(info.uvTopRight); uvs.Add(info.uvBottomRight);
                    for (int k = 0; k < 4; k++) colours.Add(ink);
                    tris.Add(n); tris.Add(n + 1); tris.Add(n + 2); tris.Add(n); tris.Add(n + 2); tris.Add(n + 3);
                }
            }
            textMesh.Clear();
            textMesh.SetVertices(verts);
            textMesh.SetUVs(0, uvs);
            textMesh.SetColors(colours);
            textMesh.SetTriangles(tris, 0);
            textMesh.RecalculateBounds();
            if (textRenderer != null && brush.material != null) textRenderer.sharedMaterial = brush.material;
        }

        // ------------------------------------------------------------------ building it under the local camera
        Material Plain(string name, Color colour, float smoothness, bool glow = false)
        {
            var template = stage != null ? (glow && stage.glowTemplate != null ? stage.glowTemplate : stage.litTemplate) : null;
            var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = name;
            foreach (string map in new[] { "_BaseMap", "_BumpMap", "_EmissionMap" })
                if (m.HasProperty(map)) m.SetTexture(map, null);
            m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", glow ? colour * 0.34f : Color.black);
            owned.Add(m);
            return m;
        }

        Transform Part(string name, Transform parent, Mesh mesh, Material material, Vector3 position, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        bool Build()
        {
            var cam = game.LocalCamera;
            if (cam == null) return false;
            if (root != null && builtFor == cam) return true;
            if (root != null) Destroy(root.gameObject);
            builtFor = cam;

            if (brush == null)
            {
                brush = Resources.Load<Font>("DuskBrush");          // 나눔손글씨 붓, supplied to the project as Resources/DuskBrush.ttf
                UsingBrushFont = brush != null;
                if (brush == null)
                {
                    // until that file is there: the brush-style face Windows ships, then anything that has Hangul
                    brush = Font.CreateDynamicFontFromOSFont(new[] { "Gungsuh", "궁서", "Batang", "바탕", "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" }, 56);
                    ownsFont = true;
                }
            }

            root = new GameObject("Dusk Scroll").transform;
            root.SetParent(cam.transform, false);
            body = new GameObject("Scroll").transform;
            body.SetParent(root, false);
            right = new GameObject("Right End").transform;
            right.SetParent(body, false);
            left = new GameObject("Left End").transform;
            left.SetParent(body, false);

            var quad = Quad(1.6f);
            var face = Quad(1f);
            owned2.Add(face);
            var cylinder = Lathe(16, 0f, -0.5f, 1f, -0.5f, 1f, 0.5f, 0f, 0.5f);
            owned2.Add(quad); owned2.Add(cylinder);
            var hanji = Plain("Dusk Scroll Hanji", new Color(0.92f, 0.87f, 0.74f), 0.05f, true);
            var green = DuskCloth.Make(stage != null ? stage.litTemplate : null, "Dusk Scroll Silk", new Color(0.19f, 0.43f, 0.29f));
            green.SetFloat("_Smoothness", 0.32f);               // silk, not cotton
            owned.Add(green);
            var wood = Plain("Dusk Scroll Wood", new Color(0.34f, 0.20f, 0.11f), 0.38f);
            var knob = Plain("Dusk Scroll Knob", new Color(0.15f, 0.09f, 0.06f), 0.5f);
            var string_ = Plain("Dusk Scroll Cord", new Color(0.50f, 0.13f, 0.11f), 0.2f);

            silk = Part("Silk Mount", body, quad, green, new Vector3(0, 0, 0.0012f), Vector3.one);
            paper = Part("Hanji", body, face, hanji, Vector3.zero, Vector3.one);
            paperMaterial = hanji;
            var paperPhoto = Resources.Load<Texture2D>("DuskScrollPaper");
            UsingPaperArt = paperPhoto != null && hanji.HasProperty("_BaseMap");
            if (UsingPaperArt)
            {
                hanji.SetTexture("_BaseMap", paperPhoto);
                hanji.SetColor("_BaseColor", Color.white);
                if (hanji.HasProperty("_EmissionMap")) hanji.SetTexture("_EmissionMap", paperPhoto);     // same faint glow, in the paper's own colours
                if (hanji.HasProperty("_EmissionColor")) hanji.SetColor("_EmissionColor", new Color(0.34f, 0.34f, 0.34f));
            }
            // a narrow darker line of silk inside the mount, top and bottom, as on a mounted painting
            var textObject = new GameObject("Brush Writing");
            textObject.transform.SetParent(body, false);
            textObject.transform.localPosition = new Vector3(0, 0, -0.0015f);
            textMesh = new Mesh { name = "Dusk Scroll Writing" };
            textMesh.MarkDynamic();
            textFilter = textObject.AddComponent<MeshFilter>();
            textFilter.sharedMesh = textMesh;
            textRenderer = textObject.AddComponent<MeshRenderer>();
            textRenderer.shadowCastingMode = ShadowCastingMode.Off;
            textRenderer.receiveShadows = false;
            textRenderer.sharedMaterial = brush.material;       // the font's own material, shared and unchanged

            // The modelled roll, when it has been supplied, goes on both ends and the stand-in cylinders are not made at all.
            var rollModel = Resources.Load<GameObject>("DuskScrollRoll");
            Material rollMaterial = null;
            UsingRollArt = false;
            UsingRollColourMap = false;
            RollArtMeshesRight = RollArtMeshesLeft = StandInRollRenderers = 0;
            if (rollModel != null)
            {
                rollMaterial = Plain("Dusk Scroll Roll", Color.white, 0.25f);
                var rollColour = Resources.Load<Texture2D>("DuskScrollRollColor");
                UsingRollColourMap = rollColour != null && rollMaterial.HasProperty("_BaseMap");
                if (UsingRollColourMap) rollMaterial.SetTexture("_BaseMap", rollColour);
                else rollMaterial.SetColor("_BaseColor", new Color(0.19f, 0.43f, 0.29f));
            }
            int index = 0;
            foreach (var end in new[] { right, left })
            {
                float tall = PaperHeight + Mount * 2f;
                int slot = index++;
                rolls[slot] = null;
                rollArt[slot] = null;
                if (rollModel != null)
                {
                    int meshes = FitRoll(rollModel, end, rollMaterial, tall, slot);
                    if (slot == 0) RollArtMeshesRight = meshes; else RollArtMeshesLeft = meshes;
                    if (meshes > 0) { UsingRollArt = true; continue; }
                }
                StandInRollRenderers += 4;
                rolls[slot] = Part("Roll", end, cylinder, green, Vector3.zero, new Vector3(0.024f, tall, 0.024f));
                Part("Rod", end, cylinder, wood, Vector3.zero, new Vector3(0.0085f, tall + 0.085f, 0.0085f));
                Part("Knob Top", end, cylinder, knob, new Vector3(0, tall * 0.5f + 0.045f, 0), new Vector3(0.0135f, 0.02f, 0.0135f));
                Part("Knob Bottom", end, cylinder, knob, new Vector3(0, -tall * 0.5f - 0.045f, 0), new Vector3(0.0135f, 0.02f, 0.0135f));
            }

            cord = new GameObject("Cord").transform;
            cord.SetParent(body, false);
            Part("Band", cord, cylinder, string_, Vector3.zero, new Vector3(ClosedHalf + 0.0275f, 0.006f, 0.0275f));
            Part("Band 2", cord, cylinder, string_, new Vector3(0, 0.009f, 0), new Vector3(ClosedHalf + 0.0272f, 0.004f, 0.0272f));
            Part("Tail", cord, cylinder, string_, new Vector3(0.012f, -0.055f, -0.0285f), new Vector3(0.0016f, 0.11f, 0.0016f));
            Part("Tail 2", cord, cylinder, string_, new Vector3(-0.008f, -0.04f, -0.0285f), new Vector3(0.0016f, 0.08f, 0.0016f));
            Part("Bead", cord, cylinder, knob, new Vector3(0.012f, -0.113f, -0.0285f), new Vector3(0.0045f, 0.009f, 0.0045f));

            // the pouch at the right hip: a long cloth bag on a cord, deep enough for the rolled scroll
            var bag = Lathe(18, 0f, 0f, 0.046f, 0.012f, 0.056f, 0.08f, 0.053f, 0.275f, 0.037f, 0.305f, 0.046f, 0.335f, 0.040f, 0.33f, 0.031f, 0.30f);
            owned2.Add(bag);
            var indigo = DuskCloth.Make(stage != null ? stage.litTemplate : null, "Dusk Scroll Pouch", new Color(0.24f, 0.29f, 0.40f));
            owned.Add(indigo);
            pouch = new GameObject("Hip Pouch").transform;
            pouch.SetParent(root, false);
            Part("Bag", pouch, bag, indigo, Vector3.zero, Vector3.one);
            Part("Drawstring", pouch, cylinder, string_, new Vector3(0, 0.305f, 0), new Vector3(0.040f, 0.007f, 0.040f));
            Part("Hanging Cord", pouch, cylinder, string_, new Vector3(-0.05f, 0.42f, 0.01f), new Vector3(0.002f, 0.24f, 0.002f));

            var template = stage != null ? stage.litTemplate : null;
            // 2026-12-15: 몸이 Mixamo 캐릭터라, 두루마리를 쥔 손과 소매도 그 몸의 자리 색으로 맞춘다(살색·한복 소매 아님)
            var skin = Plain("Dusk Scroll Skin", DuskVillager.BodyColor(game.LocalSeat), 0.22f);
            var cotton = skin;
            rightHand = GripHand.Make(right, skin, cotton);
            leftHand = GripHand.Make(left, skin, cotton);
            left.localScale = new Vector3(-1f, 1f, 1f);         // the left end, rod and hand are the right ones mirrored (set after the hand is fitted)

            root.gameObject.SetActive(false);
            shownHalf = -1f;
            return true;
        }

        readonly List<Mesh> owned2 = new();

        // Puts one copy of the supplied roll on an end: centred on the rod line, its +Y length fitted to the mounted
        // paper, its own width and depth kept in proportion unless that would be too thick for the hand or too thin
        // to read as a roll. Returns how many meshes it drew (0 = nothing usable, the stand-ins are used instead).
        int FitRoll(GameObject model, Transform end, Material material, float tall, int slot)
        {
            var art = Instantiate(model, end, false);
            art.name = "Roll Art";
            art.transform.localPosition = Vector3.zero;
            foreach (var c in art.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var animator in art.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            int meshes = 0;
            bool any = false;
            var bounds = new Bounds();
            foreach (var filter in art.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null) continue;
                meshes++;
                var mats = new Material[Mathf.Max(1, filter.sharedMesh.subMeshCount)];
                for (int i = 0; i < mats.Length; i++) mats[i] = material;
                renderer.sharedMaterials = mats;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var b = filter.sharedMesh.bounds;
                Matrix4x4 toEnd = end.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var p = toEnd.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2 & 1) * 2 - 1)));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                }
            }
            if (meshes == 0 || bounds.size.y < 0.0001f)
            {
                Destroy(art);
                return 0;
            }
            float fit = tall / bounds.size.y;
            float radius = Mathf.Max(bounds.size.x, bounds.size.z) * 0.5f * fit;
            float girth = radius < 0.014f ? 0.014f / radius : radius > 0.03f ? 0.03f / radius : 1f;
            Vector3 scale = new Vector3(fit * girth, fit, fit * girth);
            art.transform.localScale = Vector3.Scale(art.transform.localScale, scale);
            art.transform.localPosition = -Vector3.Scale(bounds.center, scale);     // pivot on the middle of the roll
            rollArt[slot] = art.transform;
            rollArtScale[slot] = art.transform.localScale;
            if (slot == 0)
            {
                RollArtSourceSize = bounds.size;
                RollArtLength = tall;
                RollArtRadius = radius * girth;
            }
            return meshes;
        }

        static Mesh Quad(float uMax)
        {
            // 1 x 1, facing the viewer (-z), centred
            var m = new Mesh { name = "Dusk Scroll Quad" };
            m.SetVertices(new List<Vector3> { new(-0.5f, -0.5f, 0), new(-0.5f, 0.5f, 0), new(0.5f, 0.5f, 0), new(0.5f, -0.5f, 0) });
            m.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
            m.SetUVs(0, new List<Vector2> { new(0, 0), new(0, 1), new(uMax, 1), new(uMax, 0) });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        /// <summary>Turns a profile (radius, height pairs, bottom to top) round the y axis; the outside faces outward.</summary>
        static Mesh Lathe(int segments, params float[] profile)
        {
            int rings = profile.Length / 2;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i < rings; i++)
                for (int j = 0; j <= segments; j++)
                {
                    float a = 2f * Mathf.PI * j / segments;
                    verts.Add(new Vector3(profile[i * 2] * Mathf.Cos(a), profile[i * 2 + 1], profile[i * 2] * Mathf.Sin(a)));
                    uvs.Add(new Vector2(j / (float)segments, i / (float)(rings - 1)));
                }
            int row = segments + 1;
            for (int i = 0; i < rings - 1; i++)
                for (int j = 0; j < segments; j++)
                {
                    int a = i * row + j, up = a + row, next = a + 1, upNext = up + 1;
                    tris.Add(a); tris.Add(up); tris.Add(next);
                    tris.Add(next); tris.Add(up); tris.Add(upNext);
                }
            var m = new Mesh { name = "Dusk Scroll Lathe" };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ the two hands on the rods
        /// <summary>
        /// One copy of the first-person hand (Resources/DuskHand) closed round a rod. It is built for the right end; the
        /// left end is the same thing under a mirrored parent.
        /// </summary>
        sealed class GripHand
        {
            Transform holder;
            public Transform Holder => holder;
            public bool Out => holder != null && holder.gameObject.activeInHierarchy;
            readonly Transform[,] bones = new Transform[5, 3];
            readonly Quaternion[,] rest = new Quaternion[5, 3];
            readonly Vector3[,] axis = new Vector3[5, 3];
            Vector3 home;
            float posed = -99f;

            public static GripHand Make(Transform end, Material skin, Material cotton)
            {
                var hand = new GripHand();
                var model = Resources.Load<GameObject>("DuskHand");
                hand.holder = new GameObject("Hand").transform;
                hand.holder.SetParent(end, false);
                // behind the rod, coming up from below and outside; the fingers close round it toward the reader
                Vector3 fingers = new Vector3(-0.72f, 0.69f, 0f).normalized;
                hand.home = new Vector3(0f, -0.085f, 0.034f) - fingers * 0.078f;
                hand.holder.localPosition = hand.home;
                hand.holder.localRotation = Quaternion.LookRotation(fingers, Vector3.forward);
                model = null;                    // 2026-12-15: 옛 손 모형은 만들지 않는다. 쥘 자리(holder)만 남기고 몸의 팔이 온다
                if (model == null) return hand;

                var instance = Object.Instantiate(model, hand.holder, false);
                instance.name = "DuskHand";
                var all = instance.GetComponentsInChildren<Transform>(true);
                Transform Find(string n) { foreach (var t in all) if (t.name == n) return t; return null; }
                Transform wrist = Find("Wrist"), index = Find("F2_1"), middle = Find("F3_1"), little = Find("F5_1");
                if (wrist == null || index == null || middle == null || little == null) { Object.Destroy(instance); return hand; }

                // same alignment as DuskHandRig: wrist on the holder, fingers along +z, back of the hand +y, index at -x
                Transform frame = hand.holder;
                Vector3 P(Transform t) => frame.InverseTransformPoint(t.position);
                Vector3 forward = (P(middle) - P(wrist)).normalized;
                Vector3 side = (P(little) - P(index)).normalized;
                Vector3 up = Vector3.Cross(forward, side).normalized;
                instance.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up)) * instance.transform.localRotation;
                float reach = (P(middle) - P(wrist)).magnitude;
                if (reach > 0.0001f && Mathf.Abs(reach / 0.0983f - 1f) > 0.05f) instance.transform.localScale *= 0.0983f / reach;
                instance.transform.localPosition -= P(wrist);

                foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterial = r.name.StartsWith("Sleeve") ? cotton : skin;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    if (r is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
                }
                foreach (var animator in instance.GetComponentsInChildren<Animator>(true)) animator.enabled = false;

                Quaternion inverseFrame = Quaternion.Inverse(frame.rotation);
                for (int f = 0; f < 5; f++)
                {
                    for (int j = 0; j < 3; j++) hand.bones[f, j] = Find("F" + (f + 1) + "_" + (j + 1));
                    if (hand.bones[f, 0] == null || hand.bones[f, 1] == null) continue;
                    Vector3 along = (P(hand.bones[f, 1]) - P(hand.bones[f, 0])).normalized;
                    Vector3 toward = f == 0 ? (Vector3.right * 0.8f + Vector3.down * 0.6f).normalized : Vector3.down;
                    Vector3 curl = Vector3.Cross(along, toward).normalized;       // in the hand's frame
                    for (int j = 0; j < 3; j++)
                    {
                        var bone = hand.bones[f, j];
                        if (bone == null) continue;
                        hand.rest[f, j] = bone.localRotation;
                        // the same axis seen from the bone's parent, so it can be applied as a local turn (and mirrors with the parent)
                        Quaternion parentInFrame = inverseFrame * bone.parent.rotation;
                        hand.axis[f, j] = Quaternion.Inverse(parentInFrame) * curl;
                    }
                }
                return hand;
            }

            public void Show(bool visible, float lift, float grip)
            {
                if (holder == null) return;
                if (holder.gameObject.activeSelf != visible) holder.gameObject.SetActive(visible);
                if (!visible) return;
                holder.localPosition = home + new Vector3(0.10f * -lift, lift, 0f);     // comes up from below and a little outside
                if (Mathf.Approximately(posed, grip)) return;
                posed = grip;
                for (int f = 0; f < 5; f++)
                    for (int j = 0; j < 3; j++)
                    {
                        var bone = bones[f, j];
                        if (bone == null) continue;
                        float angle = f == 0 ? grip * (j == 0 ? 14f : j == 1 ? 22f : 30f)
                                             : grip * (j == 0 ? 48f + 2f * f : j == 1 ? 62f : 40f);
                        bone.localRotation = Quaternion.AngleAxis(angle, axis[f, j]) * rest[f, j];
                    }
            }
        }

        // ------------------------------------------------------------------ one line of help under the scroll
        void OnGUI()
        {
            if (Application.isBatchMode || !CanInteract) return;
            if (hint == null)
            {
                hintFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 24);
                hint = new GUIStyle(GUI.skin.label) { font = hintFont, fontSize = 15, alignment = TextAnchor.MiddleCenter };
                hint.normal.textColor = new Color(0.95f, 0.92f, 0.84f);
            }
            var oldMatrix = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1000f, Screen.height / 610f), 0.48f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            string text = State == Stage.Hovering ? "두루마리를 누르거나  E  ·  두 손으로 잡아 펴기"
                                                  : "다시 누르거나  E  ·  말아서 허리춤 주머니에 넣기";
            var rect = new Rect(w * 0.5f - 190, h - 104, 380, 30);
            var prior = GUI.color;
            GUI.color = new Color(0.055f, 0.06f, 0.07f, 0.78f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = prior;
            GUI.Label(rect, text, hint);
            GUI.matrix = oldMatrix;
        }

        /// <summary>One line for logs.</summary>
        public string Describe() =>
            "scroll state=" + State + " open=" + OpenAmount.ToString("0.00") + " round=" + ScrollRound + " stowed=" + TimesStowed +
            " locking=" + IsLocking + " at=" + ScrollEyePosition.ToString("0.00") + " pouch=" + PouchEyePosition.ToString("0.00") +
            " brushFont=" + UsingBrushFont + " rollArt=" + UsingRollArt + " (" + RollArtMeshesRight + "+" + RollArtMeshesLeft + " meshes, colourMap=" + UsingRollColourMap +
            ", radius=" + RollArtRadius.ToString("0.000") + ", standIns=" + StandInRollRenderers + ") paperArt=" + UsingPaperArt + " ready=" + (game != null ? game.StowedCount : 0) + "/5";
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BlurryMemory;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Assembles Assets/Scenes/BukchonDuskAlley.unity from the Blender export (ArtSource/BukchonDusk/build_alley.py).
/// Menu:  BlurryMemory > Bukchon Dusk > Build Alley Scene
/// CLI:   Unity -batchmode -quit -projectPath . -executeMethod BukchonDuskAlleyBuilder.BuildBatch
/// Touches only Assets/BlurryMemory/BukchonDusk and the one scene file. Existing scenes, the build list,
/// packages, BukchonSession/BukchonWalker and the player prefab are left as they are.
/// </summary>
public static class BukchonDuskAlleyBuilder
{
    const string Root = "Assets/BlurryMemory/BukchonDusk/";
    const string Model = Root + "BukchonDuskAlley.fbx";
    const string Mats = Root + "Materials/";
    const string Surf = Root + "Surfaces/";
    const string Gen = Root + "Textures/";
    const string ScenePath = "Assets/Scenes/BukchonDuskAlley.unity";
    const string PlayerPrefabPath = "Assets/BlurryMemory/Art/BukchonPlayer.prefab";
    const float LanternHeight = 0.71f;
    /// <summary>Extra sky turn in degrees if the sunset glow should sit elsewhere.</summary>
    const float SkyRotationOffset = 0f;

    [Serializable]
    class Layout
    {
        public float hdrSunU = -1f;
        public float previewPitchUp = 3.8f;
    }

    [MenuItem("BlurryMemory/Bukchon Dusk/Build Alley Scene")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(Build());
    }

    public static void BuildBatch() => Debug.Log(Build());

    public static string Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before building the alley scene.");
        AssetDatabase.Refresh();
        if (AssetImporter.GetAtPath(Model) == null)
            throw new InvalidOperationException(Model + " is missing. Run ArtSource/BukchonDusk/build_alley.py in Blender first.");
        Directory.CreateDirectory(Mats);
        AssetDatabase.Refresh();
        var notes = new List<string>();

        var materials = MakeMaterials();
        ConfigureModel(materials);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        var world = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
        world.name = "BukchonDuskAlley";
        var all = world.GetComponentsInChildren<Transform>(true);
        Transform Find(string n) => all.FirstOrDefault(t => t.name == n);

        int colliders = 0, renderers = 0;
        foreach (var t in all)
        {
            var filter = t.GetComponent<MeshFilter>();
            var renderer = t.GetComponent<MeshRenderer>();
            if (filter == null || renderer == null) continue;
            bool proxy = t.name.StartsWith("COL_");
            if (proxy || t.name.StartsWith("Ground"))
            {
                t.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                colliders++;
            }
            if (proxy) { renderer.enabled = false; continue; }
            renderers++;
            if (t.name == "TempLantern") continue;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
            if (t.name == "FarHills") { renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false; }
            if (t.name == "WallIvy") renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
        }
        if (colliders == 0) notes.Add("NO COLLIDERS (COL_World / Ground_* not found)");

        Transform walkStart = Find("WalkStart"), walkTurn = Find("WalkTurn"), lanternAnchor = Find("LanternAnchor"), sunFrom = Find("SunFrom");
        if (walkStart == null || walkTurn == null || lanternAnchor == null || sunFrom == null)
            throw new InvalidOperationException("Anchors WalkStart / WalkTurn / LanternAnchor / SunFrom are missing from " + Model);
        if (Mathf.Abs(walkStart.position.y - 1.6f) > 0.05f)
            notes.Add("WalkStart height is " + walkStart.position.y.ToString("0.00") + " m, expected 1.60 (check FBX axis settings)");

        var layout = ReadLayout();
        Vector3 toSun = sunFrom.position.normalized;
        Vector3 forward = walkTurn.position - walkStart.position;
        forward.y = 0;
        forward.Normalize();

        // ---- lantern: the Tripo lantern takes the anchor, the Blender stand-in is kept but switched off
        var temp = Find("TempLantern");
        string lanternNote = "stand-in lantern (TempLantern)";
        var tripoAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Tripo/TripoLantern.fbx");
        if (tripoAsset != null)
        {
            var lantern = (GameObject)PrefabUtility.InstantiatePrefab(tripoAsset);
            lantern.name = "TripoLantern";
            lantern.transform.SetParent(lanternAnchor, false);
            lantern.transform.position = lanternAnchor.position;
            var parts = lantern.GetComponentsInChildren<Renderer>();
            if (parts.Length > 0)
            {
                Bounds b = parts[0].bounds;
                foreach (var p in parts) b.Encapsulate(p.bounds);
                if (b.size.y > 0.001f && Mathf.Abs(b.size.y - LanternHeight) > 0.03f)
                {
                    lantern.transform.localScale *= LanternHeight / b.size.y;
                    notes.Add("Tripo lantern rescaled from " + b.size.y.ToString("0.00") + " m to " + LanternHeight + " m");
                }
                var paper = LanternPaperMaterial();
                foreach (var p in parts)
                {
                    var slots = p.sharedMaterials;
                    bool anyPaper = slots.Any(m => m != null && m.name.IndexOf("Paper", StringComparison.OrdinalIgnoreCase) >= 0);
                    for (int i = 0; i < slots.Length; i++)
                    {
                        string n = slots[i] != null ? slots[i].name : "";
                        bool isPaper = n.IndexOf("Paper", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool isIron = n.IndexOf("Iron", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isPaper || (!anyPaper && !isIron)) slots[i] = paper;
                    }
                    p.sharedMaterials = slots;
                }
            }
            if (temp != null) temp.gameObject.SetActive(false);
            lanternNote = "TripoLantern at LanternAnchor, TempLantern inactive";
        }

        // ---- light: low apricot sun, cool sky fill for blue-grey shade, warm lantern and window pools
        var lighting = new GameObject("Dusk Lighting").transform;
        var sun = new GameObject("Dusk Sun").AddComponent<Light>();
        sun.transform.SetParent(lighting, false);
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.LookRotation(-toSun);
        sun.color = new Color(1f, 0.64f, 0.42f);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        Vector3 lanePoint = lanternAnchor.position + (walkStart.position - lanternAnchor.position).normalized * 0.7f;
        lanePoint.y = lanternAnchor.position.y - 0.1f;
        PointLight(lighting, "Lantern Glow", lanePoint, new Color(1f, 0.50f, 0.22f), 3.2f, 6.5f);
        int glows = 0;
        foreach (var t in all.Where(t => t.name.StartsWith("GlowAnchor")))
        {
            PointLight(lighting, "Window Glow " + (++glows), t.position, new Color(1f, 0.60f, 0.30f), 2.6f, 7f);
        }
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.40f, 0.47f, 0.62f);
        RenderSettings.ambientEquatorColor = new Color(0.44f, 0.41f, 0.46f);
        RenderSettings.ambientGroundColor = new Color(0.17f, 0.15f, 0.16f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0075f;
        RenderSettings.fogColor = new Color(0.66f, 0.52f, 0.48f);
        string skyNote = MakeSky(toSun, layout);
        DynamicGI.UpdateEnvironment();

        var grade = new GameObject("Dusk Grade").AddComponent<Volume>();
        grade.transform.SetParent(lighting, false);
        grade.isGlobal = true;
        grade.sharedProfile = MakeVolumeProfile();

        // ---- network: same manager settings, session script and player prefab as the first Bukchon scene
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (prefab == null) throw new InvalidOperationException(PlayerPrefabPath + " is missing; the alley reuses the existing player.");
        var netRoot = new GameObject("Network Manager");
        var transport = netRoot.AddComponent<UnityTransport>();
        var manager = netRoot.AddComponent<NetworkManager>();
        manager.NetworkConfig.NetworkTransport = transport;
        manager.NetworkConfig.ConnectionApproval = true;
        manager.NetworkConfig.EnableSceneManagement = false;
        manager.NetworkConfig.TickRate = 25;
        manager.NetworkConfig.PlayerPrefab = prefab;
        var room = new GameObject("북촌 방 · 노을 골목").AddComponent<BukchonSession>();
        room.manager = manager;
        var arrival = room.gameObject.AddComponent<BukchonDuskArrival>();
        arrival.walkStart = walkStart;
        arrival.walkTurn = walkTurn;
        // ---- the liar round: rules, voice, yard props and HUD sit beside the session (all named-message based)
        var game = room.gameObject.AddComponent<DuskLiarGame>();
        game.walkStart = walkStart;
        game.walkTurn = walkTurn;
        room.gameObject.AddComponent<DuskLiarVoice>();
        var stage = room.gameObject.AddComponent<DuskLiarStage>();
        stage.litTemplate = materials["Trim"];
        stage.glowTemplate = materials["LanternPaperTemp"];
        room.gameObject.AddComponent<DuskLiarHud>();

        var previewObject = new GameObject("노을 골목 미리보기");
        previewObject.transform.SetPositionAndRotation(walkStart.position, Quaternion.LookRotation(forward) * Quaternion.Euler(-layout.previewPitchUp, 0, 0));
        var preview = previewObject.AddComponent<Camera>();
        preview.fieldOfView = 58f;
        preview.nearClipPlane = 0.05f;
        preview.farClipPlane = 320f;
        preview.clearFlags = CameraClearFlags.Skybox;
        preview.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        previewObject.AddComponent<AudioListener>();
        room.preview = preview;

        EditorSceneManager.MarkSceneDirty(scene);
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save " + ScenePath);
        AssetDatabase.SaveAssets();
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.LookAt(walkStart.position + forward * 6f, Quaternion.LookRotation(forward) * Quaternion.Euler(18, 0, 0), 14f);

        float lanternDistance = Vector3.Distance(walkStart.position, lanternAnchor.position);
        return "BUKCHON_DUSK_SCENE_OK " + ScenePath + " | renderers=" + renderers + " | colliders=" + colliders +
               " | window lights=" + glows + " | " + lanternNote + " | lantern " + lanternDistance.ToString("0.0") + " m from WalkStart" +
               " | WalkStart y=" + walkStart.position.y.ToString("0.00") + " | " + skyNote +
               (notes.Count > 0 ? " | NOTES: " + string.Join("; ", notes) : "");
    }

    // ------------------------------------------------------------------ materials
    struct Spec
    {
        public string name, tex;
        public bool generated, unlit, twoSided, emitMap;
        public Color tint, emission;
        public float smooth, metal;
    }

    static Spec S(string name, string tex, float r, float g, float b, float smooth = 0.1f, bool generated = false) =>
        new Spec { name = name, tex = tex, tint = new Color(r, g, b), smooth = smooth, generated = generated };

    static Dictionary<string, Material> MakeMaterials()
    {
        // Tints are the linear multipliers used in build_alley.py; they are converted to sRGB below.
        var specs = new List<Spec>
        {
            S("Earth", "PackedEarth", 0.80f, 0.74f, 0.70f, 0.06f),
            S("Stone", "RoughStone", 0.78f, 0.78f, 0.80f),
            S("StoneWarm", "RoughStone", 0.92f, 0.84f, 0.74f),
            S("Mortar", "PackedEarth", 0.30f, 0.27f, 0.25f, 0.02f),
            S("Granite", "RoughStone", 1f, 1f, 0.97f, 0.18f),
            S("Timber", "WeatheredTimber", 0.80f, 0.74f, 0.70f, 0.12f),
            S("TimberDark", "WeatheredTimber", 0.42f, 0.37f, 0.35f, 0.12f),
            S("Brick", "RedBrick", 0.96f, 0.55f, 0.40f),
            S("RoofTile", "RoofTile", 1f, 1f, 1f, 0.28f, true),
            S("TileEnd", null, 0.13f, 0.13f, 0.125f, 0.2f),
            S("Plaster", "Plaster", 1f, 1f, 1f, 0.05f, true),
            S("WindowDim", "Hanji", 0.34f, 0.33f, 0.33f, 0.05f, true),
            S("GlassDark", null, 0.05f, 0.06f, 0.08f, 0.85f),
            S("Trim", null, 0.62f, 0.60f, 0.56f, 0.3f),
            S("IvyB", null, 0.075f, 0.105f, 0.035f, 0.3f),
            S("Vine", null, 0.14f, 0.10f, 0.07f),
            S("Foliage", "CourtyardTree", 0.72f, 0.76f, 0.72f, 0.05f, true),
            S("LanternTrim", null, 0.05f, 0.04f, 0.04f, 0.4f),
            S("Collision", null, 1f, 0f, 1f),
        };
        var glow = S("WindowGlow", "Hanji", 1f, 1f, 1f, 0.05f, true);
        glow.emission = new Color(1f, 0.50f, 0.20f) * 0.95f; glow.emitMap = true; specs.Add(glow);
        var arch = S("ArchGlow", "Hanji", 1f, 0.92f, 0.8f, 0.4f, true);
        arch.emission = new Color(1f, 0.54f, 0.24f) * 1.0f; arch.emitMap = true; specs.Add(arch);
        var tempLantern = S("LanternPaperTemp", null, 1f, 0.45f, 0.22f);
        tempLantern.emission = new Color(1f, 0.36f, 0.12f) * 2f; specs.Add(tempLantern);
        var iron = S("Iron", null, 0.07f, 0.07f, 0.08f, 0.45f); iron.metal = 0.8f; specs.Add(iron);
        var rail = S("Rail", null, 0.24f, 0.18f, 0.15f, 0.44f); rail.metal = 0.66f; specs.Add(rail);
        var ivy = S("IvyA", null, 0.035f, 0.075f, 0.03f, 0.3f); ivy.twoSided = true; specs.Add(ivy);
        var hill = S("Hill", null, 0.12f, 0.115f, 0.16f); hill.unlit = true; hill.twoSided = true; specs.Add(hill);

        var result = new Dictionary<string, Material>();
        foreach (var s in specs)
        {
            var spec = s;
            if (spec.name == "IvyB") spec.twoSided = true;
            if (spec.name == "Foliage") { spec.twoSided = true; spec.unlit = true; }
            string path = Mats + spec.name + ".mat";
            var shader = Shader.Find(spec.unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            m.SetColor("_BaseColor", spec.tint.gamma);
            if (!spec.unlit)
            {
                m.SetFloat("_Smoothness", spec.smooth);
                m.SetFloat("_Metallic", spec.metal);
            }
            if (spec.tex != null)
            {
                string folder = spec.generated ? Gen : Surf, ext = spec.generated ? ".png" : ".jpg";
                var colour = Tex(folder + spec.tex + "_Color" + ext, false);
                var normal = Tex(folder + spec.tex + "_Normal" + ext, true);
                if (colour != null) m.SetTexture("_BaseMap", colour);
                if (normal != null && !spec.unlit)
                {
                    m.SetTexture("_BumpMap", normal);
                    m.SetFloat("_BumpScale", 1f);
                    m.EnableKeyword("_NORMALMAP");
                }
                if (spec.emitMap && colour != null) m.SetTexture("_EmissionMap", colour);
            }
            if (spec.emission.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", spec.emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            if (spec.twoSided) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; }
            if (spec.name == "Foliage")
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.28f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            EditorUtility.SetDirty(m);
            result[spec.name] = m;
        }
        AssetDatabase.SaveAssets();
        return result;
    }

    static Material LanternPaperMaterial()
    {
        string path = Mats + "LanternPaper.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        // Photographed paper carries its own transmitted-light gradient and fine ribs.
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        m.SetTexture("_BaseMap", Tex(Root + "Tripo/LanternPaper.png", false));
        m.SetColor("_BaseColor", new Color(1.08f, 0.93f, 0.86f));
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Tex(string path, bool normal)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return null;
        bool changed = false;
        var wanted = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != wanted) { importer.textureType = wanted; changed = true; }
        if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; changed = true; }
        if (importer.anisoLevel < 4) { importer.anisoLevel = 4; changed = true; }
        if (changed) importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void ConfigureModel(Dictionary<string, Material> materials)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importBlendShapes = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.isReadable = false;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.useFileScale = true;
        importer.globalScale = 1f;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        foreach (var pair in materials)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------------ sky, grade, lights
    static Layout ReadLayout()
    {
        var layout = new Layout();
        string file = Root + "BukchonDuskLayout.json";
        if (File.Exists(file)) JsonUtility.FromJsonOverwrite(File.ReadAllText(file), layout);
        return layout;
    }

    static string MakeSky(Vector3 toSun, Layout layout)
    {
        string hdr = new[] { Surf + "BukchonApricotSky.hdr", Surf + "QwantaniSunset.hdr" }
            .FirstOrDefault(p => AssetImporter.GetAtPath(p) != null);
        if (hdr == null)
        {
            RenderSettings.skybox = null;
            return "sky: no HDR found in Surfaces";
        }
        var importer = AssetImporter.GetAtPath(hdr) as TextureImporter;
        if (importer != null)
        {
            bool changed = false;
            if (importer.textureShape != TextureImporterShape.Texture2D) { importer.textureShape = TextureImporterShape.Texture2D; changed = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
            if (importer.wrapModeU != TextureWrapMode.Repeat || importer.wrapModeV != TextureWrapMode.Clamp)
            {
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
                changed = true;
            }
            if (importer.maxTextureSize < 2048) { importer.maxTextureSize = 2048; changed = true; }
            if (changed) importer.SaveAndReimport();
        }
        string path = Mats + "DuskSky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Skybox/Panoramic");
        if (sky == null) { sky = new Material(shader); AssetDatabase.CreateAsset(sky, path); }
        else sky.shader = shader;
        sky.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture>(hdr));
        sky.SetFloat("_Mapping", 1f);
        sky.SetFloat("_ImageType", 0f);
        sky.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
        sky.DisableKeyword("_MAPPING_6_FRAMES_LAYOUT");
        sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));
        sky.SetFloat("_Exposure", 1f);
        // Skybox/Panoramic maps u = 0.5 - longitude / 360 with longitude = atan2(z, x); _Rotation adds to that longitude.
        float rotation = SkyRotationOffset;
        if (layout.hdrSunU >= 0f)
        {
            float sunLongitude = Mathf.Atan2(toSun.z, toSun.x) * Mathf.Rad2Deg;
            rotation += sunLongitude - (0.5f - layout.hdrSunU) * 360f;
        }
        rotation = Mathf.Repeat(rotation, 360f);
        sky.SetFloat("_Rotation", rotation);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        return "sky=" + Path.GetFileName(hdr) + " rotation=" + rotation.ToString("0.0");
    }

    static VolumeProfile MakeVolumeProfile()
    {
        string path = Root + "BukchonDuskGrade.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        var bloom = Keep(profile, profile.Add<Bloom>(true));
        bloom.threshold.value = 1.1f;
        bloom.intensity.value = 0.28f;
        bloom.scatter.value = 0.65f;
        var tone = Keep(profile, profile.Add<Tonemapping>(true));
        tone.mode.value = TonemappingMode.Neutral;
        var colour = Keep(profile, profile.Add<ColorAdjustments>(true));
        colour.postExposure.value = 0.15f;
        colour.contrast.value = 12f;
        colour.saturation.value = 6f;
        var split = Keep(profile, profile.Add<ShadowsMidtonesHighlights>(true));
        split.shadows.value = new Vector4(0.90f, 0.97f, 1.12f, 0f);      // blue-grey shade
        split.midtones.value = new Vector4(1f, 1f, 1f, 0f);
        split.highlights.value = new Vector4(1.05f, 1f, 0.94f, 0f);      // apricot highlights
        var vignette = Keep(profile, profile.Add<Vignette>(true));
        vignette.intensity.value = 0.22f;
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    static T Keep<T>(VolumeProfile profile, T component) where T : VolumeComponent
    {
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);
        return component;
    }

    static void PointLight(Transform parent, string name, Vector3 position, Color colour, float intensity, float range)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.transform.SetParent(parent, false);
        light.transform.position = position;
        light.type = LightType.Point;
        light.color = colour;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
    }
}

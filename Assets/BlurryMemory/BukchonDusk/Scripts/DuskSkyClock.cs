using System.Collections.Generic;
using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// The sky of one round in the dusk alley. While players wait it is a bright morning. From the moment the host
    /// hands out the scrolls (five players) it follows DuskLiarGame.SkyProgress, which every client derives from the
    /// host's start time on the network's server clock: morning, full day, and at the end the approved apricot sunset,
    /// which is exactly the scene as it was built. There is no night: once the sunset is reached it stays. Waiting and
    /// a rematch bring the morning back.
    ///
    /// The scene's own HDRI stays: only its tint and exposure are turned, on a copy of the skybox material made at run
    /// time. The key light (colour, strength, height), the three ambient colours, the fog and the strength of the
    /// lantern / window lights follow the same number. No asset is written; everything is put back on destroy.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class DuskSkyClock : MonoBehaviour
    {
        [Tooltip("Where on the way (0..1) full daylight is reached; after it the light turns toward the sunset.")]
        [Range(0.2f, 0.8f)] public float dayAt = 0.42f;
        [Tooltip("Seconds for the morning to come back when the room returns to waiting or a rematch starts.")]
        public float returnSeconds = 2.5f;
        [Tooltip("판의 끝이 씬에 지어 둔 어두운 해 질 녘 쪽으로 얼마나 가는가(1 = 끝까지). 2026-12-22 가연: 하늘이 어두워 우울하다 → 금빛 노을에서 멈춘다.")]
        [Range(0.2f, 1f)] public float duskCap = 0.3f;
        [Tooltip("자유 시간(대기)에 보이는 때. 0 아침 .. dayAt 한낮.")]
        [Range(0f, 1f)] public float freeTimeAt = 0.37f;

        [Header("Bright morning (relative to the built sunset where marked x)")]
        public Color morningSkyTint = new(0.34f, 0.52f, 0.88f, 0.5f);
        public float morningSkyExposureX = 1.05f;
        public Color morningSun = new(1.0f, 0.93f, 0.82f);
        public float morningSunIntensityX = 1.2f, morningSunHeightX = 2.6f;
        public Color morningAmbientSky = new(0.58f, 0.68f, 0.84f), morningAmbientEquator = new(0.60f, 0.62f, 0.64f), morningAmbientGround = new(0.38f, 0.34f, 0.29f);
        public Color morningFog = new(0.74f, 0.80f, 0.86f);
        public float morningFogDensityX = 0.7f, morningLampX = 0.6f, morningReflectionX = 1.15f;

        [Header("Full day")]
        public Color daySkyTint = new(0.30f, 0.50f, 0.92f, 0.5f);
        public float daySkyExposureX = 1.10f;
        public Color daySun = new(1.0f, 0.97f, 0.91f);
        public float daySunIntensityX = 1.45f, daySunHeightX = 4.6f;
        public Color dayAmbientSky = new(0.62f, 0.71f, 0.86f), dayAmbientEquator = new(0.64f, 0.65f, 0.65f), dayAmbientGround = new(0.44f, 0.39f, 0.32f);
        public Color dayFog = new(0.74f, 0.84f, 0.95f);
        public float dayFogDensityX = 0.55f, dayLampX = 0.5f, dayReflectionX = 1.2f;
        // ---- read by QA
        /// <summary>The host's number (same on every client), 0 morning .. 1 the approved sunset.</summary>
        public float Progress => game != null ? game.SkyProgress : 0f;
        /// <summary>What is on screen: equal to Progress during a round, easing back to 0 (morning) after it.</summary>
        public float ShownProgress { get; private set; }
        public Color SkyTint { get; private set; }
        public float SkyExposure { get; private set; }
        public Color SunColor { get; private set; }
        public float SunIntensity { get; private set; }
        public Vector3 SunDirection { get; private set; }
        public Color FogColor { get; private set; }
        public Color AmbientEquator { get; private set; }
        public float LampScale { get; private set; } = 1f;
        public Material RuntimeSky => sky;

        struct Look
        {
            public Color skyTint, sun, ambientSky, ambientEquator, ambientGround, fog;
            public float skyExposure, sunIntensity, sunHeight, fogDensity, lamp, reflection;

            public static Look Lerp(in Look a, in Look b, float t) => new Look
            {
                skyTint = Color.Lerp(a.skyTint, b.skyTint, t), sun = Color.Lerp(a.sun, b.sun, t),
                ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t), ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
                ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t), fog = Color.Lerp(a.fog, b.fog, t),
                skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t), sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
                sunHeight = Mathf.Lerp(a.sunHeight, b.sunHeight, t), fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
                lamp = Mathf.Lerp(a.lamp, b.lamp, t), reflection = Mathf.Lerp(a.reflection, b.reflection, t)
            };
        }

        DuskLiarGame game;
        Material sky, originalSky;
        Light sun;
        Quaternion sunRotation;
        Look sunset;
        readonly List<(Light light, float intensity)> lamps = new();
        bool captured, hasTint, hasExposure;
        float applied = -1f;

        void Awake() => game = GetComponent<DuskLiarGame>();

        void Start() => Capture();

        void Capture()
        {
            if (captured) return;
            captured = true;
            originalSky = RenderSettings.skybox;
            if (originalSky != null)
            {
                sky = new Material(originalSky) { name = originalSky.name + " (round)" };     // the asset is never written
                hasTint = sky.HasProperty("_Tint");
                hasExposure = sky.HasProperty("_Exposure");
                RenderSettings.skybox = sky;
            }
            sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sun = l; break; }
            if (sun != null) sunRotation = sun.transform.rotation;
            sunset = new Look
            {
                skyTint = hasTint ? sky.GetColor("_Tint") : new Color(0.5f, 0.5f, 0.5f, 0.5f),
                skyExposure = hasExposure ? sky.GetFloat("_Exposure") : 1f,
                sun = sun != null ? sun.color : Color.white, sunIntensity = sun != null ? sun.intensity : 1f, sunHeight = 1f,
                ambientSky = RenderSettings.ambientSkyColor, ambientEquator = RenderSettings.ambientEquatorColor, ambientGround = RenderSettings.ambientGroundColor,
                fog = RenderSettings.fogColor, fogDensity = RenderSettings.fogDensity, lamp = 1f, reflection = RenderSettings.reflectionIntensity
            };
            // the scene's own lantern and window lights (not anything a player carries or the seats' arrival lights)
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Point && (l.name.StartsWith("Window Glow") || l.name.StartsWith("Lantern Glow")))
                    lamps.Add((l, l.intensity));
        }

        void OnDestroy()
        {
            if (!captured) return;
            duskCap = 1f;
            Apply(1f);          // the scene as it was built
            if (RenderSettings.skybox == sky) RenderSettings.skybox = originalSky;
            if (sky != null) Destroy(sky);
        }

        Look Made(Color skyTint, float exposureX, Color sunColour, float intensityX, float heightX, Color aSky, Color aEquator, Color aGround,
                  Color fog, float fogX, float lamp, float reflectionX) => new Look
        {
            skyTint = skyTint, skyExposure = sunset.skyExposure * exposureX, sun = sunColour, sunIntensity = sunset.sunIntensity * intensityX,
            sunHeight = heightX, ambientSky = aSky, ambientEquator = aEquator, ambientGround = aGround,
            fog = fog, fogDensity = sunset.fogDensity * fogX, lamp = lamp, reflection = sunset.reflection * reflectionX
        };

        // 0 morning, dayAt full day, 1 the scene exactly as built (the approved sunset); nothing darker than that exists
        Look At(float p)
        {
            var day = Made(daySkyTint, daySkyExposureX, daySun, daySunIntensityX, daySunHeightX, dayAmbientSky, dayAmbientEquator, dayAmbientGround,
                           dayFog, dayFogDensityX, dayLampX, dayReflectionX);
            if (p >= dayAt) return Look.Lerp(day, sunset, Mathf.Clamp01((p - dayAt) / (1f - dayAt)) * duskCap);
            var morning = Made(morningSkyTint, morningSkyExposureX, morningSun, morningSunIntensityX, morningSunHeightX, morningAmbientSky,
                               morningAmbientEquator, morningAmbientGround, morningFog, morningFogDensityX, morningLampX, morningReflectionX);
            return Look.Lerp(morning, day, Mathf.Clamp01(p / dayAt));
        }
        void LateUpdate()
        {
            if (!captured) return;
            // 자유 시간(판이 돌지 않는 대기)은 밝은 낮이다
            float target = game != null && !game.SkyRunning && game.Phase == DuskPhase.Waiting ? freeTimeAt : Progress;
            // A round is shown exactly as the host's clock has it; only the way back to the sunset is eased locally.
            bool running = game != null && game.SkyRunning;
            ShownProgress = running || target >= ShownProgress ? target
                : Mathf.MoveTowards(ShownProgress, target, Time.unscaledDeltaTime / Mathf.Max(0.05f, returnSeconds));
            if (Mathf.Abs(ShownProgress - applied) < 0.0002f) return;
            Apply(ShownProgress);
        }

        void Apply(float p)
        {
            applied = p;
            var look = At(p);
            if (sky != null)
            {
                if (hasTint) sky.SetColor("_Tint", look.skyTint);
                if (hasExposure) sky.SetFloat("_Exposure", look.skyExposure);
            }
            if (sun != null)
            {
                // same compass bearing as the HDRI's sun: high by day, down to where the scene was lit for the sunset
                Vector3 forward = sunRotation * Vector3.forward;
                Vector3 flat = new Vector3(forward.x, 0f, forward.z);
                if (flat.sqrMagnitude > 0.0001f)
                {
                    float height = Mathf.Min(Mathf.Asin(Mathf.Clamp(-forward.y, -1f, 1f)) * look.sunHeight, 62f * Mathf.Deg2Rad);
                    Vector3 turned = flat.normalized * Mathf.Cos(height) - Vector3.up * Mathf.Sin(height);
                    sun.transform.rotation = Quaternion.LookRotation(turned);
                }
                sun.color = look.sun;
                sun.intensity = look.sunIntensity;
                SunDirection = -sun.transform.forward;
            }
            RenderSettings.ambientSkyColor = look.ambientSky;
            RenderSettings.ambientEquatorColor = look.ambientEquator;
            RenderSettings.ambientGroundColor = look.ambientGround;
            RenderSettings.fogColor = look.fog;
            RenderSettings.fogDensity = look.fogDensity;
            RenderSettings.reflectionIntensity = look.reflection;
            foreach (var (light, intensity) in lamps)
                if (light != null) light.intensity = intensity * look.lamp;

            SkyTint = look.skyTint;
            SkyExposure = look.skyExposure;
            SunColor = look.sun;
            SunIntensity = look.sunIntensity;
            FogColor = look.fog;
            AmbientEquator = look.ambientEquator;
            LampScale = look.lamp;
        }

        /// <summary>One line for logs: the host's number, what is shown, and the values it led to.</summary>
        public string Describe() =>
            "sky progress=" + Progress.ToString("0.0000") + " shown=" + ShownProgress.ToString("0.0000") +
            " tint=" + SkyTint + " exposure=" + SkyExposure.ToString("0.000") + " sun=" + SunColor + " x" + SunIntensity.ToString("0.000") +
            " dir=" + SunDirection.ToString("0.000") + " fog=" + FogColor + " ambientEq=" + AmbientEquator + " lamps=x" + LampScale.ToString("0.00");
    }
}

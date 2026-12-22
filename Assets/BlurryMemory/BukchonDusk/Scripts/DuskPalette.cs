using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BlurryMemory
{
    /// <summary>
    /// 색을 살린다(2026-12-22 가연: "어두운 하늘과 흙빛이 우울하다"). 씬과 재질 자산은 건드리지 않고 실행 중에만 덮는다.
    ///   · 땅(Earth)을 밝은 황톳빛으로: 같은 무늬에 색만 곱한 사본 재질을 땅 렌더러에 건다.
    ///   · 화면 전체: 채도와 밝기를 조금 올리고 가장자리 어둠(비네트)을 줄이는 전역 볼륨을 하나 얹는다(씬의 Dusk Grade 위에).
    /// 하늘과 햇빛은 DuskSkyClock 이 맡는다(자유 시간은 한낮, 판의 끝도 어두운 해 질 녘까지 가지 않고 금빛 노을에서 멈춘다).
    /// </summary>
    public sealed class DuskPalette : MonoBehaviour
    {
        [Tooltip("땅 무늬에 곱하는 색(1보다 크면 밝아진다).")]
        public Color earthTint = new Color(1.28f, 1.24f, 1.14f, 1f);
        [Range(-50f, 60f)] public float saturation = 12f;
        [Range(-1f, 1.5f)] public float exposure = 0.10f;
        [Range(-20f, 30f)] public float contrast = 4f;
        [Range(0f, 0.5f)] public float vignette = 0.12f;

        /// <summary>검수용: 색을 바꾼 땅 렌더러 수.</summary>
        public int Recoloured { get; private set; }
        readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        VolumeProfile profile;

        IEnumerator Start()
        {
            // 마을 꾸밈(DuskToys 가 골목 재질을 이름으로 찾아 입힌다)이 선 뒤에
            yield return null;
            yield return null;
            if (Application.isBatchMode) yield break;
            foreach (var drawn in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var shared = drawn.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    var m = shared[i];
                    if (m == null || (m.name != "Earth" && !m.name.StartsWith("Earth "))) continue;
                    if (!copies.TryGetValue(m, out var copy))
                    {
                        copy = new Material(m) { name = m.name + " (bright)" };
                        if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", m.GetColor("_BaseColor") * earthTint);
                        copies[m] = copy;
                    }
                    shared[i] = copy;
                    changed = true;
                }
                if (!changed) continue;
                drawn.sharedMaterials = shared;
                Recoloured++;
            }

            var holder = new GameObject("Dusk Palette Volume");
            holder.transform.SetParent(transform, false);
            var volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 20f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var grade = profile.Add<ColorAdjustments>(true);
            grade.saturation.Override(saturation);
            grade.postExposure.Override(exposure);
            grade.contrast.Override(contrast);
            var edge = profile.Add<Vignette>(true);
            edge.intensity.Override(vignette);
            volume.sharedProfile = profile;
        }

        void OnDestroy()
        {
            foreach (var copy in copies.Values) if (copy != null) Destroy(copy);
            if (profile != null) Destroy(profile);
        }
    }
}

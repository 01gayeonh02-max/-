using UnityEditor;
using UnityEngine;

namespace BlurryMemory.EditorTools
{
    /// <summary>
    /// Import settings for the dusk alley's cloth textures (Resources/DuskCloth_Color.png, DuskCloth_Normal.png) and the
    /// template material Resources/DuskCloth.mat that DuskCloth.Make copies at run time. Runs by itself when the editor
    /// compiles; nothing else in the project is touched.
    /// </summary>
    public sealed class DuskClothImport : AssetPostprocessor
    {
        const string Folder = "Assets/BlurryMemory/BukchonDusk/Resources/";
        const string ColourPath = Folder + "DuskCloth_Color.png", NormalPath = Folder + "DuskCloth_Normal.png", MaterialPath = Folder + "DuskCloth.mat";

        void OnPreprocessTexture()
        {
            if (assetPath != ColourPath && assetPath != NormalPath) return;
            Configure((TextureImporter)assetImporter, assetPath == NormalPath);
        }

        static bool Configure(TextureImporter importer, bool normal)
        {
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool changed = importer.textureType != type || importer.sRGBTexture == normal || !importer.mipmapEnabled ||
                           importer.wrapMode != TextureWrapMode.Repeat || importer.filterMode != FilterMode.Trilinear ||
                           importer.anisoLevel != 8 || importer.maxTextureSize != 1024;
            importer.textureType = type;
            importer.sRGBTexture = !normal;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.maxTextureSize = 1024;
            return changed;
        }

        [InitializeOnLoadMethod]
        static void Queue() => EditorApplication.delayCall += Ensure;

        [MenuItem("BlurryMemory/Bukchon Dusk/Refresh Cloth Material")]
        public static void Ensure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (var (path, normal) in new[] { (ColourPath, false), (NormalPath, true) })
            {
                if (AssetImporter.GetAtPath(path) is TextureImporter importer && Configure(importer, normal)) importer.SaveAndReimport();
            }
            var colour = AssetDatabase.LoadAssetAtPath<Texture2D>(ColourPath);
            var bump = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (colour == null || bump == null || shader == null) return;

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool create = material == null;
            if (create) material = new Material(shader) { name = "DuskCloth" };
            bool dirty = create || material.shader != shader || material.GetTexture("_BaseMap") != colour || material.GetTexture("_BumpMap") != bump ||
                         !Mathf.Approximately(material.GetFloat("_BumpScale"), DuskCloth.NormalStrength) ||
                         !Mathf.Approximately(material.GetFloat("_Smoothness"), DuskCloth.Smoothness) || !material.IsKeywordEnabled("_NORMALMAP");
            if (!dirty) return;
            material.shader = shader;
            material.SetTexture("_BaseMap", colour);
            material.SetTexture("_BumpMap", bump);
            material.SetFloat("_BumpScale", DuskCloth.NormalStrength);
            material.EnableKeyword("_NORMALMAP");
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", DuskCloth.Smoothness);
            material.SetFloat("_Metallic", 0f);
            if (create) AssetDatabase.CreateAsset(material, MaterialPath);
            else EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
        }
    }
}

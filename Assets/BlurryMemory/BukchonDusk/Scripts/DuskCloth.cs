using UnityEngine;

namespace BlurryMemory
{
    /// <summary>
    /// Woven cotton for the dusk alley's clothes: a neutral (colourless) weave and its normal map made from Poly Haven
    /// "Rough Linen" (CC0) by ArtSource/BukchonDusk/build_people.py, tinted per garment. Used only for cloth
    /// (coat, collar, tie, trousers, socks, the first-person sleeve); skin, hair, eyes and shoes never get it.
    /// The garment meshes carry real UVs: one repeat of the weave is 0.35 m of cloth.
    /// </summary>
    public static class DuskCloth
    {
        public const string TemplateResource = "DuskCloth", ColourResource = "DuskCloth_Color", NormalResource = "DuskCloth_Normal";
        public const float NormalStrength = 0.4f, Smoothness = 0.03f;

        /// <summary>A new cloth material in the given tint. The caller owns (and destroys) it.</summary>
        public static Material Make(Material fallbackTemplate, string name, Color tint)
        {
            // Resources/DuskCloth.mat (written by Editor/DuskClothImport) keeps the normal-mapped shader variant in builds
            var template = Resources.Load<Material>(TemplateResource);
            Material m;
            if (template != null) m = new Material(template);
            else
            {
                m = fallbackTemplate != null ? new Material(fallbackTemplate) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                var colour = Resources.Load<Texture2D>(ColourResource);
                var normal = Resources.Load<Texture2D>(NormalResource);
                if (colour != null) m.SetTexture("_BaseMap", colour);
                m.SetTextureScale("_BaseMap", Vector2.one);
                m.SetTextureOffset("_BaseMap", Vector2.zero);
                if (normal != null)
                {
                    m.SetTexture("_BumpMap", normal);
                    m.SetFloat("_BumpScale", NormalStrength);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            m.name = name;
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", Smoothness);
            m.SetFloat("_Metallic", 0f);
            return m;
        }

        public static bool IsCloth(string kind) =>
            kind == "Coat" || kind == "Collar" || kind == "Tie" || kind == "Trousers" || kind == "Sock" || kind == "Cotton";
    }
}

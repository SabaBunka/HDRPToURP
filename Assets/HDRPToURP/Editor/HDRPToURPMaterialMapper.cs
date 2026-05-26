using System.Collections.Generic;
using UnityEngine;

namespace HDRPToURP.Editor
{
    public enum HDRPToURPMaterialTargetMode
    {
        Default,
        ForceLit,
        ForceUnlit
    }

    public static class HDRPToURPMaterialMapper
    {
        static readonly Dictionary<string, string> ShaderNameMap = new()
        {
            { "HDRP/Lit", "Universal Render Pipeline/Lit" },
            { "HDRP/Unlit", "Universal Render Pipeline/Unlit" },
            { "HDRP/TerrainLit", "Universal Render Pipeline/Terrain/Lit" },
            { "HDRP/Decal", "Shader Graphs/Decal" },
            { "HDRP/ParticleLit", "Universal Render Pipeline/Particles/Lit" },
            { "HDRP/ParticleUnlit", "Universal Render Pipeline/Particles/Unlit" },
        };

        static readonly (string hdrp, string urp)[] TexturePropertyMap =
        {
            ("_BaseColorMap", "_BaseMap"),
            ("_UnlitColorMap", "_BaseMap"),
            ("_MainTex", "_BaseMap"),
            ("_NormalMap", "_BumpMap"),
            ("_DetailMap", "_DetailAlbedoMap"),
            ("_DetailNormalMap", "_DetailNormalMap"),
            ("_EmissiveColorMap", "_EmissionMap"),
            ("_MetallicGlossMap", "_MetallicGlossMap"),
            ("_OcclusionMap", "_OcclusionMap"),
            ("_ParallaxMap", "_ParallaxMap"),
        };

        static readonly (string hdrp, string urp)[] ColorPropertyMap =
        {
            ("_BaseColor", "_BaseColor"),
            ("_UnlitColor", "_BaseColor"),
            ("_Color", "_BaseColor"),
            ("_EmissiveColor", "_EmissionColor"),
            ("_EmissionColor", "_EmissionColor"),
        };

        static readonly (string hdrp, string urp)[] FloatPropertyMap =
        {
            ("_NormalScale", "_BumpScale"),
            ("_Smoothness", "_Smoothness"),
            ("_Metallic", "_Metallic"),
            ("_Cutoff", "_Cutoff"),
            ("_OcclusionStrength", "_OcclusionStrength"),
            ("_Parallax", "_Parallax"),
        };

        public static bool TryConvert(Material material, out string message) =>
            TryConvert(material, HDRPToURPMaterialTargetMode.Default, out message);

        public static bool TryConvert(
            Material material,
            HDRPToURPMaterialTargetMode targetMode,
            out string message)
        {
            message = string.Empty;
            if (material == null)
            {
                message = "Material is null.";
                return false;
            }

            var sourceShaderName = material.shader != null ? material.shader.name : "(missing shader)";
            if (!HDRPToURPScanner.IsHdrpMaterial(material))
            {
                message = "Not an HDRP shader.";
                return false;
            }

            var targetShaderName = ResolveUrpShaderName(sourceShaderName, targetMode);
            var targetShader = Shader.Find(targetShaderName);
            if (targetShader == null)
            {
                message = $"URP shader not found: {targetShaderName}";
                return false;
            }

            var savedProperties = CaptureProperties(material);
            material.shader = targetShader;
            ApplyProperties(material, savedProperties, targetShader);

            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", 0f);
            if (material.HasProperty("_Blend"))
                material.SetFloat("_Blend", 0f);

            message = $"{sourceShaderName} -> {targetShaderName}";
            return true;
        }

        public static string ResolveUrpShaderName(
            string hdrpShaderName,
            HDRPToURPMaterialTargetMode targetMode = HDRPToURPMaterialTargetMode.Default)
        {
            if (targetMode == HDRPToURPMaterialTargetMode.ForceLit)
                return "Universal Render Pipeline/Lit";

            if (targetMode == HDRPToURPMaterialTargetMode.ForceUnlit)
                return "Universal Render Pipeline/Unlit";

            if (ShaderNameMap.TryGetValue(hdrpShaderName, out var mapped))
                return mapped;

            if (hdrpShaderName.Contains("Unlit"))
                return "Universal Render Pipeline/Unlit";

            if (hdrpShaderName.Contains("Terrain"))
                return "Universal Render Pipeline/Terrain/Lit";

            if (hdrpShaderName.Contains("Particle"))
                return "Universal Render Pipeline/Particles/Lit";

            return "Universal Render Pipeline/Lit";
        }

        static Dictionary<string, object> CaptureProperties(Material material)
        {
            var data = new Dictionary<string, object>();
            var shader = material.shader;
            if (shader == null)
                return data;

            var count = shader.GetPropertyCount();
            for (var i = 0; i < count; i++)
            {
                var name = shader.GetPropertyName(i);
                var type = shader.GetPropertyType(i);
                switch (type)
                {
                    case UnityEngine.Rendering.ShaderPropertyType.Texture:
                        data[name] = material.GetTexture(name);
                        data[name + "_ST"] = material.GetTextureScale(name);
                        data[name + "_Offset"] = material.GetTextureOffset(name);
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Color:
                        data[name] = material.GetColor(name);
                        break;
                    case UnityEngine.Rendering.ShaderPropertyType.Float:
                    case UnityEngine.Rendering.ShaderPropertyType.Range:
                        data[name] = material.GetFloat(name);
                        break;
                }
            }

            return data;
        }

        static void ApplyProperties(Material material, Dictionary<string, object> data, Shader targetShader)
        {
            CopyMappedTextures(material, data);
            CopyMappedColors(material, data);
            CopyMappedFloats(material, data);
            CopyMaskMap(material, data);

            foreach (var pair in data)
            {
                if (!pair.Key.EndsWith("_ST") && !pair.Key.EndsWith("_Offset") &&
                    targetShader.FindPropertyIndex(pair.Key) >= 0)
                {
                    ApplySingleProperty(material, pair.Key, pair.Value);
                }
            }
        }

        static void CopyMappedTextures(Material material, Dictionary<string, object> data)
        {
            foreach (var (hdrp, urp) in TexturePropertyMap)
            {
                if (!data.TryGetValue(hdrp, out var value) || value is not Texture texture)
                    continue;
                if (!material.HasProperty(urp))
                    continue;

                material.SetTexture(urp, texture);
                if (data.TryGetValue(hdrp + "_ST", out var scale) && scale is Vector2 scaleVec)
                    material.SetTextureScale(urp, scaleVec);
                if (data.TryGetValue(hdrp + "_Offset", out var offset) && offset is Vector2 offsetVec)
                    material.SetTextureOffset(urp, offsetVec);
            }
        }

        static void CopyMappedColors(Material material, Dictionary<string, object> data)
        {
            foreach (var (hdrp, urp) in ColorPropertyMap)
            {
                if (!data.TryGetValue(hdrp, out var value) || value is not Color color)
                    continue;
                if (material.HasProperty(urp))
                    material.SetColor(urp, color);
            }
        }

        static void CopyMappedFloats(Material material, Dictionary<string, object> data)
        {
            foreach (var (hdrp, urp) in FloatPropertyMap)
            {
                if (!data.TryGetValue(hdrp, out var value) || value is not float floatValue)
                    continue;
                if (material.HasProperty(urp))
                    material.SetFloat(urp, floatValue);
            }
        }

        static void CopyMaskMap(Material material, Dictionary<string, object> data)
        {
            if (!data.TryGetValue("_MaskMap", out var maskValue) || maskValue is not Texture maskMap)
                return;

            if (material.HasProperty("_MetallicGlossMap"))
                material.SetTexture("_MetallicGlossMap", maskMap);

            if (data.TryGetValue("_Metallic", out var metallic) && metallic is float metallicValue &&
                material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", metallicValue);
        }

        static void ApplySingleProperty(Material material, string propertyName, object value)
        {
            switch (value)
            {
                case Texture texture when material.HasProperty(propertyName):
                    material.SetTexture(propertyName, texture);
                    break;
                case Color color when material.HasProperty(propertyName):
                    material.SetColor(propertyName, color);
                    break;
                case float floatValue when material.HasProperty(propertyName):
                    material.SetFloat(propertyName, floatValue);
                    break;
            }
        }
    }
}

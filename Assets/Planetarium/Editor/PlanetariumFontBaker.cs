using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Planetarium.Editor
{
    public static class PlanetariumFontBaker
    {
        private const string Root = "Assets/Planetarium/";
        private const int PointSize = 48;
        private const int Padding = 6;

        [MenuItem("Tools/Planetarium/Rebuild SDF Fonts")]
        public static void Bake()
        {
            FontEngine.InitializeFontEngine();
            var observation = BakeFont("ObservationFont", 2048, false);
            BakeFont("ConstellationFont", 2048, true);
            BakeFont("ObjectLabelFont", 1024, true);
            SaveSkyOutline(observation);
            AssetDatabase.SaveAssets();
        }

        private static TMP_FontAsset BakeFont(string name, int atlasSize, bool outlined)
        {
            var source = AssetDatabase.LoadAssetAtPath<Font>(Root + "Editor/Fonts/" + name + ".ttf");
            if (!source || FontEngine.LoadFontFace(source, PointSize) != FontEngineError.Success)
                throw new InvalidOperationException($"Cannot read the subset font {name}.");

            // The Chinese culture also contains characters outside the Basic Multilingual Plane.
            var codePoints = new List<uint>();
            for (uint code = 32; code <= 0xFFFF; code++)
                if (FontEngine.TryGetGlyphIndex(code, out uint index) && index != 0)
                    codePoints.Add(code);
            var culture = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "Resources/ChineseSkyCulture.txt");
            if (culture)
            {
                var supplementary = new SortedSet<uint>();
                string text = culture.text;
                for (int i = 0; i < text.Length; i++)
                {
                    if (!char.IsSurrogatePair(text, i))
                        continue;
                    uint code = (uint)char.ConvertToUtf32(text, i++);
                    if (FontEngine.TryGetGlyphIndex(code, out uint index) && index != 0)
                        supplementary.Add(code);
                }
                // TMP 6000.3's bulk importer reconstructs code points from UTF-16 units.
                foreach (uint code in supplementary)
                {
                    foreach (char unit in char.ConvertFromUtf32((int)code))
                        codePoints.Add(unit);
                }
            }
            if (codePoints.Count == 0)
                throw new InvalidOperationException($"No supported characters found in {name}.");

            string outputName = name + "Sdf";
            // Keep the original glyph resolution while including localized city names.
            int atlasHeight = name == "ObservationFont" ? 4096 : atlasSize;
            var baked = TMP_FontAsset.CreateFontAsset(source, PointSize, Padding, GlyphRenderMode.SDFAA,
                atlasSize, atlasHeight, AtlasPopulationMode.Dynamic, false);
            if (!baked.TryAddCharacters(codePoints.ToArray(), out uint[] missing, true))
            {
                UnityEngine.Object.DestroyImmediate(baked);
                throw new InvalidOperationException($"{name} {atlasSize}px atlas could not add code points {string.Join(", ", missing ?? Array.Empty<uint>())}.");
            }
            baked.atlasPopulationMode = AtlasPopulationMode.Static;
            baked.name = outputName;
            baked.atlasTexture.name = outputName + " Atlas";
            baked.material.name = outputName + " Material";
            // The menu and sky labels face the viewer. Keep the contour crisp through their small pose changes.
            baked.material.SetFloat("_Sharpness", 0.28f);
            baked.material.SetFloat("_PerspectiveFilter", 0.5f);
            if (outlined)
                SetOutline(baked.material);

            string path = Root + "Resources/" + outputName + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing)
            {
                // Preserve the font, material and texture references across rebakes.
                var atlas = existing.atlasTexture;
                var material = existing.material;
                var temporaryAtlas = baked.atlasTexture;
                var temporaryMaterial = baked.material;
                EditorUtility.CopySerialized(temporaryAtlas, atlas);
                EditorUtility.CopySerialized(temporaryMaterial, material);
                material.SetTexture(ShaderUtilities.ID_MainTex, atlas);
                baked.atlasTextures[0] = atlas;
                baked.material = material;
                EditorUtility.CopySerialized(baked, existing);
                // TMP owns these references in OnDestroy. Give it back its temporary resources.
                baked.atlasTextures[0] = temporaryAtlas;
                baked.material = temporaryMaterial;
                UnityEngine.Object.DestroyImmediate(baked);
                baked = existing;
                baked.ReadFontAssetDefinition();
            }
            else
            {
                AssetDatabase.CreateAsset(baked, path);
                AssetDatabase.AddObjectToAsset(baked.atlasTexture, baked);
                AssetDatabase.AddObjectToAsset(baked.material, baked);
            }
            EditorUtility.SetDirty(baked);
            EditorUtility.SetDirty(baked.atlasTexture);
            EditorUtility.SetDirty(baked.material);
            Debug.Log($"{baked.name}: {codePoints.Count} characters, {atlasSize}x{atlasHeight} static SDF.");
            return baked;
        }

        private static void SaveSkyOutline(TMP_FontAsset observation)
        {
            const string path = Root + "Resources/ObservationSkyOutline.mat";
            var outline = new Material(observation.material) { name = "ObservationSkyOutline" };
            SetOutline(outline);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(outline, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(outline);
            }
            else
            {
                AssetDatabase.CreateAsset(outline, path);
            }
        }

        private static void SetOutline(Material material)
        {
            material.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(6, 12, 22, 220));
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.07f);
            material.SetFloat("_Sharpness", 0.36f);
            material.EnableKeyword(ShaderUtilities.Keyword_Outline);
        }
    }
}



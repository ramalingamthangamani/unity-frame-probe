using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.SceneManagement;

namespace VRKneeSurgery.DevTools.Perf.EditorTools
{
    /// <summary>
    /// Finds the textures a scene draws straight out of a <c>.glb</c> / <c>.gltf</c> model and
    /// moves them to ordinary texture files, so the build compresses them.
    ///
    /// <b>⚠ A TEXTURE EMBEDDED IN A GLB IS SHIPPED UNCOMPRESSED.</b> The glTF importer decodes each
    /// embedded image into an RGBA32 texture and stores it inside the model asset. It is not a
    /// texture FILE, so Unity's texture importer never sees it: no ASTC, no size cap, whatever the
    /// project's texture settings say. A 2048² image costs about 21 MB that way against well under
    /// 1 MB compressed. Measured 2026-12-01: three models carried 1.75 GB of the 2.1 GB build
    /// (theatre 1.2 GB, lobby 446 MB, one forceps 107 MB), which is what put the headset at
    /// 3.3 GB of graphics memory.
    ///
    /// <b>WHAT THE FIX DOES, AND DOES NOT, TOUCH.</b> The model file is not changed and neither is
    /// its prefab link: meshes still come from it. Each embedded texture a renderer actually uses
    /// is written out once as a PNG beside the model (<c>&lt;Model&gt;_Textures/</c>), each embedded
    /// material is copied to a material asset pointing at those files, and the scene's renderers
    /// are repointed at the copies (as ordinary prefab overrides). The embedded originals are then
    /// referenced by nothing in the scene, so the build leaves them out.
    ///
    /// ⚠ The pixels are copied exactly and imported as plain (Default) textures in the colour
    /// space they had, never as "Normal map": the model's shaders already read them raw, and a
    /// re-encoded normal map would be decoded twice.
    ///
    /// ⚠ It changes the OPEN scenes and saves nothing — look at the result, then save. Running it
    /// again does nothing (it finds no embedded material left), so a repeated call is harmless.
    /// ⚠ Re-importing a model in a way that renames its materials does not undo this; a NEW model
    /// dropped into a scene is embedded again until this is run — <c>EmbeddedModelTextureTests</c>
    /// fails the build when that happens.
    /// </summary>
    internal static class EmbeddedModelTextures
    {
        private const string Menu = "Tools/VR Knee Surgery/Dev/";

        /// <summary>Longest side an extracted texture is imported at. Tune per file in its inspector afterwards.</summary>
        private const int MaxTextureSize = 2048;

        private static bool _running;

        // ── The rules (pure; tested) ──────────────────────────────────────────

        /// <summary>Whether an asset path is a glTF model, i.e. anything inside it bypasses the texture importer.</summary>
        internal static bool IsModelPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return false;
            return assetPath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) ||
                   assetPath.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Where a model's extracted textures and materials live: a folder beside it.</summary>
        internal static string ExtractedFolder(string modelPath)
        {
            string directory = Path.GetDirectoryName(modelPath)?.Replace('\\', '/') ?? "Assets";
            return directory + "/" + Path.GetFileNameWithoutExtension(modelPath).Trim() + "_Textures";
        }

        /// <summary>A file name that is stable for one sub-asset and cannot collide with a namesake.</summary>
        internal static string FileStem(string objectName, long localId)
        {
            var stem = new StringBuilder();
            foreach (char c in string.IsNullOrEmpty(objectName) ? "unnamed" : objectName)
                stem.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');

            ulong id = unchecked((ulong)localId);
            return stem + "_" + (id % 0xFFFFFF).ToString("x6");
        }

        /// <summary>What an uncompressed RGBA32 texture of this size costs, mip chain included.</summary>
        internal static long UncompressedBytes(int width, int height, bool mipmaps) =>
            (long)(width * (double)height * 4.0 * (mipmaps ? 4.0 / 3.0 : 1.0));

        // ── Census ────────────────────────────────────────────────────────────

        internal readonly struct Use
        {
            public readonly Renderer Renderer;
            public readonly int Slot;
            public readonly Material Material;

            public Use(Renderer renderer, int slot, Material material)
            {
                Renderer = renderer;
                Slot = slot;
                Material = material;
            }
        }

        internal sealed class Census
        {
            /// <summary>Every renderer slot whose material draws at least one embedded texture.</summary>
            public readonly List<Use> Uses = new List<Use>();

            /// <summary>The embedded textures those slots draw, each once, with the model it lives in.</summary>
            public readonly Dictionary<Texture2D, string> Textures = new Dictionary<Texture2D, string>();

            public long Bytes
            {
                get
                {
                    long bytes = 0;
                    foreach (Texture2D texture in Textures.Keys)
                        bytes += UncompressedBytes(texture.width, texture.height, texture.mipmapCount > 1);
                    return bytes;
                }
            }
        }

        /// <summary>What <paramref name="scene"/> draws out of model files. Inactive objects count: they ship too.</summary>
        internal static Census Find(Scene scene)
        {
            var census = new Census();
            if (!scene.IsValid() || !scene.isLoaded) return census;

            var checkedMaterials = new Dictionary<Material, bool>();

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int slot = 0; slot < materials.Length; slot++)
                    {
                        Material material = materials[slot];
                        if (material == null) continue;

                        if (!checkedMaterials.TryGetValue(material, out bool embedded))
                        {
                            embedded = CollectEmbedded(material, census.Textures);
                            checkedMaterials[material] = embedded;
                        }

                        if (embedded) census.Uses.Add(new Use(renderer, slot, material));
                    }
                }
            }

            return census;
        }

        private static bool CollectEmbedded(Material material, Dictionary<Texture2D, string> into)
        {
            bool any = false;
            foreach (int id in material.GetTexturePropertyNameIDs())
            {
                if (!(material.GetTexture(id) is Texture2D texture)) continue;

                string path = AssetDatabase.GetAssetPath(texture);
                if (!IsModelPath(path)) continue;

                into[texture] = path;
                any = true;
            }
            return any;
        }

        // ── Menu items ────────────────────────────────────────────────────────

        [MenuItem(Menu + "Report Embedded Model Textures (Open Scenes)")]
        public static void Report()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded) Debug.Log(Describe(scene, Find(scene)));
            }
        }

        private static string Describe(Scene scene, Census census)
        {
            var perModel = new Dictionary<string, (int count, long bytes)>();
            foreach (KeyValuePair<Texture2D, string> entry in census.Textures)
            {
                perModel.TryGetValue(entry.Value, out (int count, long bytes) sum);
                Texture2D t = entry.Key;
                perModel[entry.Value] = (sum.count + 1, sum.bytes + UncompressedBytes(t.width, t.height, t.mipmapCount > 1));
            }

            var parts = new List<string>
            {
                $"[EmbeddedTextures] {scene.name}: {census.Textures.Count} texture(s) drawn straight out of model files, " +
                $"about {Megabytes(census.Bytes)} uncompressed in a build, on {census.Uses.Count} renderer slot(s)"
            };
            foreach (KeyValuePair<string, (int count, long bytes)> model in perModel)
                parts.Add($"{model.Key}: {model.Value.count} ({Megabytes(model.Value.bytes)})");

            if (census.Textures.Count == 0) parts.Add("nothing to do");
            return string.Join(" | ", parts);
        }

        [MenuItem(Menu + "Compress Embedded Model Textures (Open Scenes)")]
        public static void Compress()
        {
            if (_running)
            {
                Debug.LogWarning("[EmbeddedTextures] Already running; this call is ignored.");
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[EmbeddedTextures] Refused: not in Play mode. Scene changes made in Play are discarded.");
                return;
            }

            _running = true;
            try
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (scene.IsValid() && scene.isLoaded) Compress(scene);
                }
            }
            finally
            {
                _running = false;
                EditorUtility.ClearProgressBar();
            }
        }

        private static void Compress(Scene scene)
        {
            Census census = Find(scene);
            if (census.Textures.Count == 0)
            {
                Debug.Log($"[EmbeddedTextures] {scene.name}: no renderer draws a texture embedded in a model. Nothing to do.");
                return;
            }

            long before = census.Bytes;

            // 1. One PNG per embedded texture, imported once with the settings it had.
            var extracted = new Dictionary<Texture2D, string>();
            int written = 0, index = 0;
            foreach (KeyValuePair<Texture2D, string> entry in census.Textures)
            {
                Texture2D texture = entry.Key;
                EditorUtility.DisplayProgressBar("Compress embedded model textures",
                                                 $"{scene.name}: {texture.name}", index++ / (float)census.Textures.Count);

                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(texture, out _, out long localId);
                string folder = ExtractedFolder(entry.Value);
                Directory.CreateDirectory(folder);

                string path = folder + "/" + FileStem(texture.name, localId) + ".png";
                extracted[texture] = path;

                if (File.Exists(path)) continue;

                File.WriteAllBytes(path, EncodePng(texture));
                ImportRules.Pending[path] = new ImportRules.Settings(texture);
                written++;
            }

            AssetDatabase.Refresh();
            ImportRules.Pending.Clear();

            // 2. One material asset per embedded material; a project material is repointed in place.
            var replacement = new Dictionary<Material, Material>();
            int copied = 0, repointed = 0;
            foreach (Use use in census.Uses)
            {
                if (replacement.ContainsKey(use.Material)) continue;

                string materialPath = AssetDatabase.GetAssetPath(use.Material);
                Material target;

                if (IsModelPath(materialPath))
                {
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(use.Material, out _, out long localId);
                    string folder = ExtractedFolder(materialPath) + "/Materials";
                    Directory.CreateDirectory(folder);
                    string path = folder + "/" + FileStem(use.Material.name, localId) + ".mat";

                    target = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (target == null)
                    {
                        target = new Material(use.Material) { name = use.Material.name };
                        AssetDatabase.CreateAsset(target, path);
                        copied++;
                    }
                }
                else if (!string.IsNullOrEmpty(materialPath))
                {
                    target = use.Material;      // a material file of the project's own: fix it where it is
                    repointed++;
                }
                else
                {
                    Debug.LogWarning($"[EmbeddedTextures] '{use.Material.name}' on '{use.Renderer.name}' is not an asset " +
                                     "(a scene-only material); left as it is.", use.Renderer);
                    continue;
                }

                if (!Repoint(target, extracted)) continue;
                replacement[use.Material] = target;
            }

            AssetDatabase.SaveAssets();

            // 3. The scene's renderers draw the copies.
            int slots = 0;
            var touched = new HashSet<Renderer>();
            foreach (Use use in census.Uses)
            {
                if (!replacement.TryGetValue(use.Material, out Material target) || target == use.Material) continue;

                if (touched.Add(use.Renderer)) Undo.RecordObject(use.Renderer, "Compress embedded model textures");

                Material[] materials = use.Renderer.sharedMaterials;
                materials[use.Slot] = target;
                use.Renderer.sharedMaterials = materials;
                slots++;
            }

            foreach (Renderer renderer in touched)
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                EditorUtility.SetDirty(renderer);
            }
            if (touched.Count > 0) EditorSceneManager.MarkSceneDirty(scene);

            long left = Find(scene).Bytes;
            Debug.Log($"[EmbeddedTextures] {scene.name}: {census.Textures.Count} embedded texture(s), about {Megabytes(before)} " +
                      $"uncompressed, moved to texture files ({written} written, {census.Textures.Count - written} already there) | " +
                      $"{copied} material(s) copied, {repointed} project material(s) repointed | {slots} renderer slot(s) on " +
                      $"{touched.Count} renderer(s) repointed | still embedded: {Megabytes(left)} | " +
                      "THE SCENE IS NOT SAVED: look at it, then save.");
        }

        /// <summary>Point every embedded texture of <paramref name="material"/> at its extracted file. False if one is missing.</summary>
        private static bool Repoint(Material material, Dictionary<Texture2D, string> extracted)
        {
            bool changed = false;
            foreach (int id in material.GetTexturePropertyNameIDs())
            {
                if (!(material.GetTexture(id) is Texture2D texture)) continue;
                if (!extracted.TryGetValue(texture, out string path)) continue;

                var file = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (file == null)
                {
                    Debug.LogError($"[EmbeddedTextures] '{path}' did not import; '{material.name}' is left on the embedded " +
                                   "texture. Nothing that uses it was repointed.", material);
                    return false;
                }

                material.SetTexture(id, file);
                changed = true;
            }

            if (changed) EditorUtility.SetDirty(material);
            return true;
        }

        /// <summary>
        /// The texture's pixels as a PNG. An embedded texture is not readable, so it is drawn into
        /// a render target of the SAME colour space and read back: the bytes come out as they went in.
        /// </summary>
        private static byte[] EncodePng(Texture2D source)
        {
            bool srgb = GraphicsFormatUtility.IsSRGBFormat(source.graphicsFormat);

            var target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32,
                                                    srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, !srgb);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                copy.Apply(false, false);
                return copy.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        // ── Proof that the copies are the originals ───────────────────────────

        /// <summary>
        /// Compares every extracted texture file with the embedded texture it was copied from.
        ///
        /// A copy that came out upside-down, or in the wrong colour space, would still import, still
        /// be assigned and still draw — as a room that looks subtly or wildly wrong. Both textures
        /// are drawn small into the same kind of target and compared; compression alone moves the
        /// figure by a percent or two, a flip or a colour-space slip by far more.
        /// </summary>
        [MenuItem(Menu + "Verify Extracted Model Textures")]
        public static void Verify()
        {
            int compared = 0, wrong = 0;
            double worst = 0.0;
            string worstPath = "none";

            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D"))
            {
                string modelPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsModelPath(modelPath)) continue;

                string folder = ExtractedFolder(modelPath);
                if (!AssetDatabase.IsValidFolder(folder)) continue;

                foreach (UnityEngine.Object sub in AssetDatabase.LoadAllAssetsAtPath(modelPath))
                {
                    if (!(sub is Texture2D embedded)) continue;

                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(embedded, out _, out long localId);
                    string path = folder + "/" + FileStem(embedded.name, localId) + ".png";
                    var file = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (file == null) continue;      // not used by any scene, so never extracted

                    double difference = Difference(embedded, file);
                    compared++;
                    if (difference > worst) { worst = difference; worstPath = path; }
                    if (difference > MaxDifference)
                    {
                        wrong++;
                        Debug.LogError($"[EmbeddedTextures] '{path}' differs from its embedded original by " +
                                       $"{difference:0.000} (limit {MaxDifference:0.000}): flipped, or the wrong colour space.", file);
                    }
                }
            }

            string verdict = wrong == 0 ? "ALL MATCH" : $"{wrong} DO NOT MATCH";
            Debug.Log($"[EmbeddedTextures] verify: {verdict} | {compared} extracted texture(s) compared with their embedded " +
                      $"originals | worst difference {worst:0.000} ({worstPath}) | limit {MaxDifference:0.000}");
        }

        /// <summary>
        /// Mean absolute difference per channel (0–1) above which a copy is not the original.
        /// Measured 2026-12-01 over 113 textures, compared at native size: compression reads up to
        /// 0.019. A flip or a colour-space slip on an ordinary texture reads well above 0.1.
        /// </summary>
        private const double MaxDifference = 0.04;

        private const int ProbeSize = 1024;

        private static double Difference(Texture2D a, Texture2D b)
        {
            // Compared at the original's own size (capped): shrinking a fine pattern aliases, and
            // two mip chains built by different importers alias differently.
            int width = Mathf.Min(a.width, ProbeSize), height = Mathf.Min(a.height, ProbeSize);
            Color32[] pa = Probe(a, width, height), pb = Probe(b, width, height);

            long sum = 0;
            for (int i = 0; i < pa.Length; i++)
                sum += Math.Abs(pa[i].r - pb[i].r) + Math.Abs(pa[i].g - pb[i].g) +
                       Math.Abs(pa[i].b - pb[i].b) + Math.Abs(pa[i].a - pb[i].a);

            return sum / (pa.Length * 4.0 * 255.0);
        }

        /// <summary>The texture drawn into a small linear target: what a shader would read from it.</summary>
        private static Color32[] Probe(Texture2D source, int width, int height)
        {
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32,
                                                    RenderTextureReadWrite.Linear);
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        private static string Megabytes(long bytes) => (bytes / (1024.0 * 1024.0)).ToString("0") + " MB";

        /// <summary>
        /// Gives an extracted PNG, on its FIRST import only, the settings its embedded original
        /// had. It acts on nothing but the files this tool has just written, so a setting changed
        /// in the inspector afterwards is never put back.
        /// </summary>
        private sealed class ImportRules : AssetPostprocessor
        {
            internal readonly struct Settings
            {
                public readonly bool Srgb, Mipmaps;
                public readonly TextureWrapMode WrapU, WrapV;
                public readonly FilterMode Filter;
                public readonly int Aniso;

                public Settings(Texture2D source)
                {
                    Srgb = GraphicsFormatUtility.IsSRGBFormat(source.graphicsFormat);
                    Mipmaps = source.mipmapCount > 1;
                    WrapU = source.wrapModeU;
                    WrapV = source.wrapModeV;
                    Filter = source.filterMode;
                    Aniso = source.anisoLevel;
                }
            }

            internal static readonly Dictionary<string, Settings> Pending = new Dictionary<string, Settings>();

            private void OnPreprocessTexture()
            {
                if (!Pending.TryGetValue(assetPath, out Settings settings)) return;

                var importer = (TextureImporter)assetImporter;
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = settings.Srgb;
                importer.mipmapEnabled = settings.Mipmaps;
                importer.wrapModeU = settings.WrapU;
                importer.wrapModeV = settings.WrapV;
                importer.filterMode = settings.Filter;
                importer.anisoLevel = settings.Aniso;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.isReadable = false;
                importer.maxTextureSize = MaxTextureSize;
                importer.textureCompression = TextureImporterCompression.Compressed;
            }
        }
    }
}

using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace VRKneeSurgery.DevTools.Perf.EditorTools
{
    /// <summary>
    /// What each OPEN scene would cost to draw and to hold, counted from the scene as authored.
    ///
    /// <b>THE FIGURE THAT MATTERS IS "ACTIVE AT LOAD" AGAINST "ALL".</b> Step-gated content is
    /// authored switched off, so it is in memory but is not drawn. The gap between the two
    /// columns is the most a content split could ever take off the frame: if nearly everything
    /// heavy is already off at load, splitting the scene buys memory and load time, not frame
    /// rate.
    ///
    /// It is a census, not a measurement: nothing here knows what a camera can see, what the
    /// procedure switches on later, or what is spawned at runtime (cut pieces, the nurse's
    /// instrument row). The frame probe is the measurement. Read-only: it changes and saves
    /// nothing. One line per scene, joined with " | ", so an agent reading the console gets all
    /// of it.
    /// </summary>
    internal static class SceneCostReport
    {
        [MenuItem("Tools/VR Knee Surgery/Dev/Report Scene Cost")]
        public static void Report()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded) Debug.Log(Describe(scene));
            }
        }

        internal static string Describe(Scene scene)
        {
            long trisAll = 0, trisActive = 0, skinnedTrisAll = 0, skinnedTrisActive = 0;
            int renderersAll = 0, renderersActive = 0, skinnedAll = 0, skinnedActive = 0;
            int shadowCasters = 0, offscreenSkinned = 0;
            int canvasesAll = 0, canvasesActive = 0, textsAll = 0, textsActive = 0;
            int updatersAll = 0, updatersActive = 0, lightsRealtime = 0, particles = 0;

            var materialsActive = new HashSet<Material>();
            var shadersActive = new HashSet<Shader>();
            var texturesAll = new HashSet<Texture>();
            var texturesActive = new HashSet<Texture>();
            var meshesAll = new HashSet<Mesh>();
            var heaviest = new List<KeyValuePair<long, string>>();

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer is ParticleSystemRenderer) continue;

                    bool active = renderer.enabled && renderer.gameObject.activeInHierarchy;
                    Mesh mesh = MeshOf(renderer);
                    long tris = Triangles(mesh);
                    bool skinned = renderer is SkinnedMeshRenderer;

                    if (mesh != null) meshesAll.Add(mesh);

                    renderersAll++;
                    trisAll += tris;
                    if (skinned) { skinnedAll++; skinnedTrisAll += tris; }

                    if (active)
                    {
                        renderersActive++;
                        trisActive += tris;
                        heaviest.Add(new KeyValuePair<long, string>(tris, renderer.name));
                        if (skinned) { skinnedActive++; skinnedTrisActive += tris; }
                        if (renderer.shadowCastingMode != ShadowCastingMode.Off) shadowCasters++;
                        if (skinned && ((SkinnedMeshRenderer)renderer).updateWhenOffscreen) offscreenSkinned++;
                    }

                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (material == null) continue;

                        if (active)
                        {
                            materialsActive.Add(material);
                            if (material.shader != null) shadersActive.Add(material.shader);
                        }

                        foreach (int id in material.GetTexturePropertyNameIDs())
                        {
                            Texture texture = material.GetTexture(id);
                            if (texture == null) continue;

                            texturesAll.Add(texture);
                            if (active) texturesActive.Add(texture);
                        }
                    }
                }

                foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
                {
                    canvasesAll++;
                    if (canvas.enabled && canvas.gameObject.activeInHierarchy) canvasesActive++;
                }

                foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    textsAll++;
                    if (text.enabled && text.gameObject.activeInHierarchy) textsActive++;
                }

                foreach (SkinnedColliderUpdater updater in root.GetComponentsInChildren<SkinnedColliderUpdater>(true))
                {
                    updatersAll++;
                    if (updater.enabled && updater.gameObject.activeInHierarchy) updatersActive++;
                }

                foreach (Light light in root.GetComponentsInChildren<Light>(true))
                    if (light.enabled && light.gameObject.activeInHierarchy &&
                        light.lightmapBakeType != LightmapBakeType.Baked) lightsRealtime++;

                particles += root.GetComponentsInChildren<ParticleSystem>(true).Length;
            }

            long meshBytes = 0;
            foreach (Mesh mesh in meshesAll) meshBytes += Profiler.GetRuntimeMemorySizeLong(mesh);

            return string.Join(" | ", new[]
            {
                $"[SceneCost] {scene.name}",
                $"renderers active {renderersActive} of {renderersAll}",
                $"triangles active {trisActive:N0} of {trisAll:N0}",
                $"skinned active {skinnedActive} of {skinnedAll} ({skinnedTrisActive:N0} of {skinnedTrisAll:N0} tris, " +
                    $"{offscreenSkinned} update off-screen)",
                $"shadow casters active {shadowCasters}",
                $"realtime lights {lightsRealtime}",
                $"canvases active {canvasesActive} of {canvasesAll}",
                $"TMP texts active {textsActive} of {textsAll}",
                $"skinned collider updaters active {updatersActive} of {updatersAll}",
                $"particle systems {particles}",
                $"materials active {materialsActive.Count}, shaders {shadersActive.Count}",
                $"textures active {texturesActive.Count} ({Megabytes(TextureBytes(texturesActive))}) of " +
                    $"{texturesAll.Count} ({Megabytes(TextureBytes(texturesAll))}), as the EDITOR holds them",
                $"meshes {meshesAll.Count} ({Megabytes(meshBytes)})",
                "heaviest active: " + Heaviest(heaviest, 10)
            });
        }

        /// <summary>The few renderers that hold most of what is drawn, heaviest first.</summary>
        private static string Heaviest(List<KeyValuePair<long, string>> renderers, int count)
        {
            renderers.Sort((a, b) => b.Key.CompareTo(a.Key));

            var parts = new List<string>();
            for (int i = 0; i < renderers.Count && i < count; i++)
                parts.Add($"{renderers[i].Value} {renderers[i].Key:N0}");

            return parts.Count > 0 ? string.Join(", ", parts) : "none";
        }

        private static Mesh MeshOf(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;

            var filter = renderer.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        /// <summary>Triangles in a mesh, counted from its index buffers (no array is copied).</summary>
        internal static long Triangles(Mesh mesh)
        {
            if (mesh == null) return 0;

            long triangles = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
                if (mesh.GetTopology(sub) == MeshTopology.Triangles)
                    triangles += mesh.GetIndexCount(sub) / 3;

            return triangles;
        }

        private static long TextureBytes(HashSet<Texture> textures)
        {
            long bytes = 0;
            foreach (Texture texture in textures) bytes += Profiler.GetRuntimeMemorySizeLong(texture);
            return bytes;
        }

        private static string Megabytes(long bytes) => (bytes / (1024.0 * 1024.0)).ToString("0") + " MB";
    }
}

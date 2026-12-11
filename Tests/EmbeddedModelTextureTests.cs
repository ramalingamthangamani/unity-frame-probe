using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace VRKneeSurgery.DevTools.Perf.EditorTools.Tests
{
    /// <summary>
    /// A texture embedded in a model file ships uncompressed, and nothing about the scene shows
    /// it. These hold the rule's small print, and fail the build when a scene that ships goes
    /// back to drawing gigabytes out of a <c>.glb</c>.
    /// </summary>
    public class EmbeddedModelTextureTests
    {
        /// <summary>Embedded pixels a shipping scene may still draw. A stray icon is tolerable; a room is not.</summary>
        private const long BudgetBytes = 8L * 1024 * 1024;

        [Test]
        public void Only_gltf_models_count_as_embedding_their_textures()
        {
            Assert.IsTrue(EmbeddedModelTextures.IsModelPath("Assets/Models/Hospital/OT_05.glb"));
            Assert.IsTrue(EmbeddedModelTextures.IsModelPath("Assets/Models/a.GLTF"));
            Assert.IsFalse(EmbeddedModelTextures.IsModelPath("Assets/Models/a.fbx"), "an FBX's textures are separate files");
            Assert.IsFalse(EmbeddedModelTextures.IsModelPath("Assets/Models/OT_05_Textures/wall_0001ab.png"));
            Assert.IsFalse(EmbeddedModelTextures.IsModelPath(null));
        }

        [Test]
        public void Extracted_files_live_beside_their_model_under_names_that_cannot_collide()
        {
            Assert.AreEqual("Assets/Models/mainmenu/lobby_lowpoly 4_Textures",
                            EmbeddedModelTextures.ExtractedFolder("Assets/Models/mainmenu/lobby_lowpoly 4.glb"));

            string a = EmbeddedModelTextures.FileStem("wall base/colour", 11);
            string b = EmbeddedModelTextures.FileStem("wall base/colour", 12);
            Assert.AreNotEqual(a, b, "two sub-assets of one name are two files");
            StringAssert.StartsWith("wall_base_colour_", a);
            StringAssert.DoesNotContain("/", a);
        }

        [Test]
        public void An_uncompressed_2048_texture_costs_about_21_megabytes()
        {
            long bytes = EmbeddedModelTextures.UncompressedBytes(2048, 2048, true);
            Assert.AreEqual(21.3, bytes / (1024.0 * 1024.0), 0.1);
            Assert.AreEqual(16.0, EmbeddedModelTextures.UncompressedBytes(2048, 2048, false) / (1024.0 * 1024.0), 0.01);
        }

        [Test]
        public void No_scene_that_ships_draws_its_textures_out_of_a_model_file()
        {
            foreach (EditorBuildSettingsScene entry in EditorBuildSettings.scenes)
            {
                if (!entry.enabled) continue;

                Scene scene = SceneManager.GetSceneByPath(entry.path);
                bool opened = false;
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(entry.path, OpenSceneMode.Additive);
                    opened = true;
                }

                try
                {
                    EmbeddedModelTextures.Census census = EmbeddedModelTextures.Find(scene);
                    Assert.LessOrEqual(census.Bytes, BudgetBytes,
                        $"{entry.path} draws {census.Textures.Count} texture(s) straight out of model files: about " +
                        $"{census.Bytes / (1024 * 1024)} MB uncompressed in a build. Open the scene and run " +
                        "Tools > VR Knee Surgery > Dev > Compress Embedded Model Textures (Open Scenes), then save.");
                }
                finally
                {
                    if (opened) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
    }
}

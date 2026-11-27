using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Boreal.Animals.Editor
{
    // Renders Grubby into the project's app icon: the creature in three-quarter view on a rounded card in the
    // seed panel's colours, with a soft accent glow behind it. The icon is saved to IconPath, set as the default
    // icon for every platform, and loaded by the pause menu. It is built once when missing; the menu item
    // rebuilds it, for example after Grubby's model or colours change.
    public static class AppIconBuilder
    {
        public const string IconPath = "Assets/Branding/Resources/AppIcon.png";
        private const string RebuildMenu = "Tools/Ecosystem/Rebuild App Icon";
        private const string PrefabPath = GrubbyModelImport.Folder + "/Grubby.prefab";

        private const int IconSize = 1024;
        // Rendered larger than needed, then sampled down, so the edges come out smooth.
        private const int RenderSize = 1536;
        // Mid-bite, so the mouth is open and the teeth and tongue show.
        private const string PoseClip = "Bite";
        private const float PoseShare = 0.4f;
        // The camera looks at the face from this many degrees to the side and this many degrees above.
        private const float ViewYaw = 28f;
        private const float ViewPitch = 18f;
        // Bumped when the look changes, so an older icon is rebuilt on the next script reload.
        private const int Version = 3;
        private const string VersionKey = "Boreal.AppIconBuilder.Version";

        // The seed panel's palette (WorldSeedPanel), so the icon and the in-game UI read as one.
        private static readonly Color CardTop = new Color32(24, 46, 46, 255);
        private static readonly Color CardBottom = new Color32(10, 17, 19, 255);
        private static readonly Color Accent = new Color32(94, 214, 168, 255);
        private static readonly Color Border = new Color(1f, 1f, 1f, 0.10f);

        [MenuItem(RebuildMenu)]
        private static void RebuildFromMenu()
        {
            if (Build()) Debug.Log($"App icon rebuilt from Grubby at {IconPath}.");
        }

        [InitializeOnLoadMethod]
        private static void BuildIfMissing()
        {
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
            if (File.Exists(IconPath) && EditorPrefs.GetInt(VersionKey, 0) >= Version) return;
            EditorApplication.delayCall += BuildWhenIdle;
        }

        private static void BuildWhenIdle()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.delayCall += BuildWhenIdle;
                return;
            }
            if (Build()) Debug.Log($"App icon built from Grubby at {IconPath}.");
        }

        public static bool Build()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"Grubby's prefab isn't at {PrefabPath}, so the app icon wasn't built.");
                return false;
            }

            RenderCreature(prefab, out Texture2D onBlack, out Texture2D onWhite);
            Texture2D icon = Compose(onBlack, onWhite);
            Object.DestroyImmediate(onBlack);
            Object.DestroyImmediate(onWhite);

            Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
            File.WriteAllBytes(IconPath, icon.EncodeToPNG());
            Object.DestroyImmediate(icon);
            AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(IconPath);
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = IconSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();

            Texture2D saved = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { saved }, IconKind.Any);
            AssetDatabase.SaveAssets();
            EditorPrefs.SetInt(VersionKey, Version);
            return true;
        }

        // Renders the creature twice, over black and over white, so its coverage can be worked out exactly
        // from the difference even where the render pipeline doesn't keep alpha.
        private static void RenderCreature(GameObject prefab, out Texture2D onBlack, out Texture2D onWhite)
        {
            PreviewRenderUtility preview = new PreviewRenderUtility();
            try
            {
                GameObject creature = preview.InstantiatePrefabInScene(prefab);
                AnimationClip pose = AssetDatabase.LoadAllAssetsAtPath(GrubbyModelImport.ModelPath)
                    .OfType<AnimationClip>()
                    .FirstOrDefault(clip => clip.name == PoseClip);
                if (pose != null) pose.SampleAnimation(creature, pose.length * PoseShare);

                Renderer[] renderers = creature.GetComponentsInChildren<Renderer>();
                Bounds bounds = renderers[0].bounds;
                foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);

                Camera camera = preview.camera;
                camera.fieldOfView = 22f;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 100f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                float radius = bounds.extents.magnitude;
                float distance = radius / Mathf.Sin(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                Vector3 face = FaceDirection(creature, bounds.center);
                Vector3 view = Quaternion.AngleAxis(ViewYaw, Vector3.up) * face;
                view = Quaternion.AngleAxis(-ViewPitch, Vector3.Cross(view, Vector3.up)) * view;
                camera.transform.position = bounds.center + view.normalized * distance;
                camera.transform.LookAt(bounds.center);
                camera.farClipPlane = distance + radius * 2f;

                // Set from the camera, so the face is always lit: a warm key light from the upper left, a cool fill
                // from the right, and teal ambient light like the forest's.
                Quaternion cameraRotation = camera.transform.rotation;
                preview.lights[0].intensity = 1.15f;
                preview.lights[0].color = new Color(1f, 0.97f, 0.92f);
                preview.lights[0].transform.rotation = cameraRotation * Quaternion.Euler(32f, 38f, 0f);
                preview.lights[1].intensity = 0.45f;
                preview.lights[1].color = new Color(0.75f, 0.92f, 1f);
                preview.lights[1].transform.rotation = cameraRotation * Quaternion.Euler(8f, -55f, 0f);
                preview.ambientColor = new Color(0.22f, 0.3f, 0.3f);

                onBlack = RenderOver(preview, Color.black);
                onWhite = RenderOver(preview, Color.white);
            }
            finally
            {
                preview.Cleanup();
            }
        }

        // Level direction from the body's centre to its mouth, found from the vertices drawn with the mouth and teeth
        // materials in the posed mesh. Falls back to the model's forward.
        private static Vector3 FaceDirection(GameObject creature, Vector3 centre)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            Mesh baked = new Mesh();
            foreach (Renderer renderer in creature.GetComponentsInChildren<Renderer>())
            {
                Mesh mesh;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    skinned.BakeMesh(baked, true);
                    mesh = baked;
                }
                else
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                    mesh = filter.sharedMesh;
                }

                Material[] materials = renderer.sharedMaterials;
                Vector3[] vertices = mesh.vertices;
                Matrix4x4 toWorld = renderer is SkinnedMeshRenderer
                    ? Matrix4x4.TRS(renderer.transform.position, renderer.transform.rotation, Vector3.one)
                    : renderer.transform.localToWorldMatrix;
                for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                {
                    string name = materials[sub] != null ? materials[sub].name : "";
                    if (!name.Contains("Mouth") && !name.Contains("Teeth")) continue;
                    foreach (int index in mesh.GetIndices(sub))
                    {
                        sum += toWorld.MultiplyPoint3x4(vertices[index]);
                        count++;
                    }
                }
            }
            Object.DestroyImmediate(baked);

            Vector3 direction = count > 0 ? sum / count - centre : creature.transform.forward;
            direction.y = 0f;
            return direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
        }

        private static Texture2D RenderOver(PreviewRenderUtility preview, Color background)
        {
            preview.camera.backgroundColor = background;
            preview.BeginStaticPreview(new Rect(0f, 0f, RenderSize, RenderSize));
            preview.Render(true, false);
            return preview.EndStaticPreview();
        }

        private static Texture2D Compose(Texture2D onBlack, Texture2D onWhite)
        {
            int width = onBlack.width;
            int height = onBlack.height;
            Color[] black = onBlack.GetPixels();
            Color[] white = onWhite.GetPixels();
            Color[] creature = new Color[black.Length];
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int index = 0; index < black.Length; index++)
            {
                Color b = black[index];
                Color w = white[index];
                float alpha = Mathf.Clamp01(1f - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3f);
                Color colour = alpha > 0.002f ? b / alpha : Color.clear;
                colour.a = alpha;
                creature[index] = colour;
                if (alpha > 0.05f)
                {
                    int x = index % width, y = index / width;
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                    minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                }
            }
            if (maxX < 0) { minX = minY = 0; maxX = width - 1; maxY = height - 1; }
            Texture2D source = new Texture2D(width, height, TextureFormat.RGBAFloat, false) { wrapMode = TextureWrapMode.Clamp };
            source.SetPixels(creature);
            source.Apply();

            // The creature fills about three quarters of the card, a little below centre so it stands on its shadow.
            Vector2 spriteSize = new Vector2(maxX - minX + 1, maxY - minY + 1);
            float scale = 0.74f * IconSize / Mathf.Max(spriteSize.x, spriteSize.y);
            Vector2 drawnSize = spriteSize * scale;
            Vector2 drawnMin = new Vector2((IconSize - drawnSize.x) * 0.5f, IconSize * 0.15f);
            float groundY = drawnMin.y + drawnSize.y * 0.04f;

            const float margin = IconSize * 0.035f;
            const float cornerRadius = IconSize * 0.22f;
            Vector2 centre = Vector2.one * (IconSize * 0.5f);
            Vector2 halfCard = Vector2.one * (IconSize * 0.5f - margin);
            Vector2 glowCentre = new Vector2(IconSize * 0.5f, drawnMin.y + drawnSize.y * 0.55f);

            Color[] pixels = new Color[IconSize * IconSize];
            for (int y = 0; y < IconSize; y++)
            {
                for (int x = 0; x < IconSize; x++)
                {
                    Vector2 point = new Vector2(x + 0.5f, y + 0.5f);
                    float distance = RoundedRectDistance(point, centre, halfCard, cornerRadius);
                    float cardCoverage = Mathf.Clamp01(0.5f - distance);
                    if (cardCoverage <= 0f) { pixels[y * IconSize + x] = Color.clear; continue; }

                    Color colour = Color.Lerp(CardBottom, CardTop, Mathf.SmoothStep(0f, 1f, point.y / IconSize));
                    float glow = Mathf.Exp(-Mathf.Pow(Vector2.Distance(point, glowCentre) / (IconSize * 0.36f), 2f));
                    colour = Color.Lerp(colour, Accent, 0.26f * glow);

                    // A mossy patch for it to stand on, and a contact shadow right under it.
                    Vector2 ground = new Vector2((point.x - centre.x) / (drawnSize.x * 0.62f), (point.y - groundY) / (IconSize * 0.07f));
                    float patch = Mathf.Clamp01(1f - ground.magnitude);
                    colour = Color.Lerp(colour, Accent * 0.55f, 0.35f * Mathf.SmoothStep(0f, 1f, patch * 2.2f));
                    Vector2 contact = new Vector2((point.x - centre.x) / (drawnSize.x * 0.42f), (point.y - groundY) / (IconSize * 0.035f));
                    colour = Color.Lerp(colour, Color.black, 0.45f * Mathf.Exp(-contact.sqrMagnitude * 2.5f));

                    Vector2 uv = new Vector2(minX + (point.x - drawnMin.x) / scale, minY + (point.y - drawnMin.y) / scale);
                    if (uv.x >= 0f && uv.y >= 0f && uv.x < width && uv.y < height)
                    {
                        Color body = source.GetPixelBilinear(uv.x / width, uv.y / height);
                        colour = Color.Lerp(colour, body, body.a);
                    }

                    float ring = Mathf.Clamp01(0.5f - distance) - Mathf.Clamp01(0.5f - distance - IconSize * 0.004f);
                    colour = Color.Lerp(colour, Color.white, Border.a * ring);
                    colour.a = cardCoverage;
                    pixels[y * IconSize + x] = colour;
                }
            }
            Object.DestroyImmediate(source);

            Texture2D icon = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false);
            icon.SetPixels(pixels);
            icon.Apply();
            return icon;
        }

        private static float RoundedRectDistance(Vector2 point, Vector2 centre, Vector2 halfSize, float radius)
        {
            float x = Mathf.Abs(point.x - centre.x) - (halfSize.x - radius);
            float y = Mathf.Abs(point.y - centre.y) - (halfSize.y - radius);
            float outside = new Vector2(Mathf.Max(x, 0f), Mathf.Max(y, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(x, y), 0f) - radius;
        }
    }
}

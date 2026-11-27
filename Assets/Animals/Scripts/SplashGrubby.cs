using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Boreal.Animals
{
    // The live Grubby on the title splash: the real rig and clips, on a little stage far below the world with its own
    // camera and lights. The stage camera fills the whole splash behind the type, clearing to the splash's dark green
    // into a texture with no alpha channel, so nothing of the world can show through Grubby. It crawls in from the
    // right, stops, and takes a bite towards the title, then idles until the splash leaves. The renderer's full-screen
    // atmospheric fog would wash the stage out (it sits deep below the world), so it is switched off for the stage
    // camera alone. Built by TitleSplash; nothing without Grubby's look.
    public sealed class SplashGrubby : MonoBehaviour
    {
        // An unused layer, so the stage camera sees only Grubby, and far below the world, past the main camera's reach.
        const int StageLayer = 30;
        static readonly Vector3 StagePosition = new Vector3(0f, -5000f, 0f);

        // Timeline, in seconds of splash time.
        const float CrawlStart = 0.35f;
        const float CrawlDuration = 2f;
        const float BiteAt = 2.7f;
        // When the bite lands, for the title's little jolt.
        const float ChompAt = BiteAt + 0.22f;
        const float ChompDuration = 0.35f;
        // While the world is building, frames can take seconds; the timeline moves at most one 30 fps step a frame so
        // the crawl and the bite are seen rather than skipped.
        const float LongestStep = 1f / 30f;

        // Grubby faces towards the title and a little towards the camera.
        const float FacingYaw = 62f;
        // Where Grubby comes to rest across the screen, 0 at the left edge and 1 at the right.
        const float RestingAcross = 0.74f;
        const float CameraDistance = 3.8f;
        const float CameraHeight = 0.95f;
        const float LookHeight = 0.36f;
        const float FieldOfView = 28f;

        static readonly Color Backdrop = new Color32(14, 22, 24, 255);
        static readonly int FogStrengthId = Shader.PropertyToID("_BorealFogStrength");
        static readonly int StateId = Animator.StringToHash("State");
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int BiteId = Animator.StringToHash("Bite");
        const int IdlingState = 0;
        const int WanderingState = 1;

        Transform holder;
        Animator animator;
        Camera stageCamera;
        RenderTexture texture;
        RawImage view;
        float crawlFrom = -3f;
        float age;
        bool bitten;
        float worldFogStrength;

        public float Age => age;

        // A pulse from 0 to 1 and back as the bite lands.
        public float Chomp
        {
            get
            {
                float t = (age - ChompAt) / ChompDuration;
                return t <= 0f || t >= 1f ? 0f : Mathf.Sin(t * Mathf.PI);
            }
        }

        public static SplashGrubby Create(RawImage target)
        {
            GrubbyLook look = GrubbyLook.Current;
            if (look == null || look.rig == null) return null;

            GameObject stage = new GameObject("Splash Grubby Stage");
            stage.transform.position = StagePosition;
            SplashGrubby grubby = stage.AddComponent<SplashGrubby>();
            grubby.Build(look, target);
            return grubby;
        }

        void Build(GrubbyLook look, RawImage target)
        {
            holder = new GameObject("Holder").transform;
            holder.SetParent(transform, false);
            holder.localRotation = Quaternion.Euler(0f, FacingYaw, 0f);

            Transform rig = Instantiate(look.rig, holder).transform;
            rig.localPosition = Vector3.zero;
            rig.localRotation = look.turned ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            foreach (Transform child in rig.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = StageLayer;
            animator = rig.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
            }

            stageCamera = new GameObject("Stage Camera").AddComponent<Camera>();
            stageCamera.transform.SetParent(transform, false);
            stageCamera.fieldOfView = FieldOfView;
            stageCamera.nearClipPlane = 0.05f;
            stageCamera.farClipPlane = 30f;
            stageCamera.clearFlags = CameraClearFlags.SolidColor;
            stageCamera.backgroundColor = Backdrop;
            stageCamera.cullingMask = 1 << StageLayer;
            stageCamera.allowHDR = false;

            // Lights of their own, short enough to reach nothing but Grubby: warm from the upper left of the view,
            // cool from the right.
            AddLight(new Vector3(2.2f, 2.6f, 2.8f), new Color(1f, 0.95f, 0.88f), 4.5f);
            AddLight(new Vector3(-2.2f, 1.2f, 2f), new Color(0.7f, 0.9f, 1f), 1.8f);

            RenderPipelineManager.beginCameraRendering += BeforeCameraRenders;
            RenderPipelineManager.endCameraRendering += AfterCameraRenders;

            view = target;
            FitToScreen();
            holder.localPosition = new Vector3(crawlFrom, 0f, 0f);
        }

        void AddLight(Vector3 localPosition, Color colour, float intensity)
        {
            Light light = new GameObject("Stage Light").AddComponent<Light>();
            light.transform.SetParent(holder.parent, false);
            light.transform.localPosition = localPosition;
            light.type = LightType.Point;
            light.range = 10f;
            light.color = colour;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << StageLayer;
        }

        // One texture the size of the screen, and the camera moved sideways so Grubby's resting place falls at
        // RestingAcross; the crawl starts just past the right edge.
        void FitToScreen()
        {
            int width = Mathf.Max(64, Screen.width);
            int height = Mathf.Max(64, Screen.height);
            if (texture != null && texture.width == width && texture.height == height) return;

            if (texture != null)
            {
                stageCamera.targetTexture = null;
                texture.Release();
                Destroy(texture);
            }

            // No alpha channel: every pixel shows as drawn, whatever the shaders write to alpha.
            RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
                ? RenderTextureFormat.RGB111110Float
                : RenderTextureFormat.RGB565;
            texture = new RenderTexture(width, height, 24, format) { name = "Splash Grubby", antiAliasing = 4 };
            stageCamera.targetTexture = texture;
            view.texture = texture;

            float aspect = (float)width / height;
            float halfHeight = CameraDistance * Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfWidth = halfHeight * aspect;
            // The camera looks along -Z, so the screen's right is -X.
            float across = (RestingAcross - 0.5f) * 2f * halfWidth;
            stageCamera.transform.localPosition = new Vector3(across, CameraHeight, CameraDistance);
            stageCamera.transform.LookAt(transform.TransformPoint(new Vector3(across, LookHeight, 0f)));
            crawlFrom = -(halfWidth - across) - 1.2f;
        }

        void Update()
        {
            age += Mathf.Min(Time.unscaledDeltaTime, LongestStep);
            FitToScreen();

            // Eases to a stop, like an animal arriving rather than a slide.
            float t = Mathf.Clamp01((age - CrawlStart) / CrawlDuration);
            float eased = 1f - (1f - t) * (1f - t);
            holder.localPosition = new Vector3(Mathf.Lerp(crawlFrom, 0f, eased), 0f, 0f);

            if (animator != null)
            {
                bool crawling = age >= CrawlStart && t < 0.96f;
                animator.SetInteger(StateId, crawling ? WanderingState : IdlingState);
                animator.SetFloat(SpeedId, 1f);
                if (!bitten && age >= BiteAt)
                {
                    bitten = true;
                    animator.SetTrigger(BiteId);
                }
            }
        }

        void BeforeCameraRenders(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering != stageCamera) return;
            worldFogStrength = Shader.GetGlobalFloat(FogStrengthId);
            Shader.SetGlobalFloat(FogStrengthId, 0f);
        }

        void AfterCameraRenders(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering == stageCamera) Shader.SetGlobalFloat(FogStrengthId, worldFogStrength);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCameraRenders;
            RenderPipelineManager.endCameraRendering -= AfterCameraRenders;
            if (stageCamera != null) stageCamera.targetTexture = null;
            if (texture != null)
            {
                texture.Release();
                Destroy(texture);
            }
        }
    }
}

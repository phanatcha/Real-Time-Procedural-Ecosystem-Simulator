using Boreal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Boreal.Animals
{
    // The title card shown when the simulator starts: the project's code and name, the team and the advisor, set
    // as plain type across the whole screen on the seed panel's dark green, with a live Grubby (SplashGrubby) that
    // crawls in on the right and takes a bite towards the title, which jolts. It fades in, holds, and fades out, or
    // leaves sooner on any key or click. Adds itself to every scene.
    [DisallowMultipleComponent]
    public sealed class TitleSplash : MonoBehaviour
    {
        public static bool IsShowing { get; private set; }

        const string ProjectCode = "SGN6-2026";
        const string ProjectTitle = "Real-time Procedural\nEcosystem Simulator";
        static readonly (string name, string id)[] Team =
        {
            ("Phanatcha Thedthong", "6622780789"),
            ("Napat Pankaew", "6622771515"),
            ("Min Khant Kyaw", "6722790290"),
        };
        const string Advisor = "Prof. Dr. Sanggyu Nam";

        const float FadeDuration = 0.6f;
        const float HoldDuration = 5f;
        const float MinimumBeforeSkip = 0.5f;

        const float Margin = 120f;
        const float RowHeight = 44f;

        // The seed panel's palette.
        static readonly Color BackdropColor = new Color32(14, 22, 24, 255);
        static readonly Color PrimaryTextColor = new Color32(236, 243, 240, 255);
        static readonly Color SecondaryTextColor = new Color32(163, 184, 177, 255);
        static readonly Color MutedTextColor = new Color32(112, 133, 127, 255);
        static readonly Color AccentColor = new Color32(94, 214, 168, 255);

        TMP_FontAsset regularFont;
        CanvasGroup root;
        CanvasGroup content;
        RectTransform title;
        Vector2 titleRest;
        SplashGrubby grubby;
        float age;
        float leaveAt = FadeDuration + HoldDuration;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AddToScene()
        {
            if (FindAnyObjectByType<TitleSplash>() != null) return;
            GameObject splash = new GameObject("Title Splash", typeof(RectTransform));
            splash.SetActive(false);
            splash.AddComponent<TitleSplash>().Build();
            splash.SetActive(true);
        }

        void OnEnable()
        {
            IsShowing = true;
            GodCamera.InputBlocked = true;
        }

        void OnDisable()
        {
            IsShowing = false;
            if (!PauseMenu.IsOpen) GodCamera.InputBlocked = false;
        }

        void Update()
        {
            // At most one 30 fps step a frame, so the card isn't over before it is seen while the world builds.
            age += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            if (age < leaveAt && age >= MinimumBeforeSkip && SkipPressed()) leaveAt = age;

            // The type fades in over the backdrop; on leaving, everything fades out to the world.
            content.alpha = Smooth(age / FadeDuration);
            root.alpha = 1f - Smooth((age - leaveAt) / FadeDuration);
            if (age > leaveAt) root.blocksRaycasts = false;
            if (age >= leaveAt + FadeDuration) Destroy(gameObject);

            if (grubby != null) title.anchoredPosition = titleRest + Vector2.left * (10f * grubby.Chomp);
        }

        void OnDestroy()
        {
            if (grubby != null) Destroy(grubby.gameObject);
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static bool SkipPressed()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            return (keyboard != null && keyboard.anyKey.wasPressedThisFrame) ||
                   (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame));
        }

        void Build()
        {
            regularFont = WorldSeedPanel.UiFont(false);

            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            root = gameObject.AddComponent<CanvasGroup>();

            Image backdrop = WorldSeedPanel.CreateImage("Backdrop", transform, null, BackdropColor);
            backdrop.raycastTarget = true;
            WorldSeedPanel.Stretch(backdrop.rectTransform, 0f, 0f, 0f, 0f);

            // Grubby's stage fills the screen behind the type; without Grubby's look the plain backdrop shows.
            RawImage view = WorldSeedPanel.CreateRect("Grubby", transform).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            WorldSeedPanel.Stretch(view.rectTransform, 0f, 0f, 0f, 0f);
            grubby = SplashGrubby.Create(view);
            if (grubby == null) Destroy(view.gameObject);

            // The type spans the whole screen, held in from its edges by the margin.
            RectTransform page = WorldSeedPanel.CreateRect("Page", transform);
            WorldSeedPanel.Stretch(page, Margin, Margin, Margin, Margin);
            content = page.gameObject.AddComponent<CanvasGroup>();
            content.alpha = 0f;

            TextMeshProUGUI code = CreateText(page, ProjectCode, 22f, MutedTextColor, TextAlignmentOptions.TopLeft);
            code.characterSpacing = 12f;
            Pin(code.rectTransform, new Vector2(0f, 1f), Vector2.zero, new Vector2(600f, 30f));

            // The title fills the middle of the left side.
            TextMeshProUGUI titleText = CreateText(page, ProjectTitle, 100f, PrimaryTextColor, TextAlignmentOptions.BottomLeft);
            titleText.lineSpacing = -8f;
            title = titleText.rectTransform;
            Pin(title, new Vector2(0f, 0.5f), new Vector2(0f, -40f), new Vector2(1200f, 260f), new Vector2(0f, 0f));
            titleRest = title.anchoredPosition;


            // The one touch of colour, under the title.
            Image accent = WorldSeedPanel.CreateImage("Accent", page, null, AccentColor);
            Pin(accent.rectTransform, new Vector2(0f, 0.5f), new Vector2(4f, -90f), new Vector2(72f, 4f));

            // The team along the bottom left, the advisor in the bottom right.
            TextMeshProUGUI teamLabel = CreateText(page, "Team", 20f, MutedTextColor, TextAlignmentOptions.BottomLeft);
            Pin(teamLabel.rectTransform, Vector2.zero, new Vector2(0f, Team.Length * RowHeight + 14f), new Vector2(400f, 28f));
            for (int index = 0; index < Team.Length; index++)
            {
                float y = (Team.Length - 1 - index) * RowHeight;
                TextMeshProUGUI name = CreateText(page, Team[index].name, 28f, SecondaryTextColor, TextAlignmentOptions.BottomLeft);
                Pin(name.rectTransform, Vector2.zero, new Vector2(0f, y), new Vector2(380f, RowHeight));
                TextMeshProUGUI id = CreateText(page, Team[index].id, 28f, MutedTextColor, TextAlignmentOptions.BottomLeft);
                Pin(id.rectTransform, Vector2.zero, new Vector2(400f, y), new Vector2(240f, RowHeight));
            }

            TextMeshProUGUI advisorLabel = CreateText(page, "Advisor", 20f, MutedTextColor, TextAlignmentOptions.BottomRight);
            Pin(advisorLabel.rectTransform, Vector2.right, new Vector2(0f, RowHeight + 14f), new Vector2(400f, 28f));
            TextMeshProUGUI advisor = CreateText(page, Advisor, 28f, SecondaryTextColor, TextAlignmentOptions.BottomRight);
            Pin(advisor.rectTransform, Vector2.right, Vector2.zero, new Vector2(600f, RowHeight));
        }

        // Pins a rect to a point of the page (0-1 on each axis), by its matching corner unless a pivot is given.
        static void Pin(RectTransform rect, Vector2 anchor, Vector2 offset, Vector2 size, Vector2? pivot = null)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot ?? anchor;
            rect.sizeDelta = size;
            rect.anchoredPosition = offset;
        }

        TextMeshProUGUI CreateText(Transform parent, string text, float size, Color color, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI label = WorldSeedPanel.CreateRect(text, parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = regularFont;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.richText = false;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }
    }
}

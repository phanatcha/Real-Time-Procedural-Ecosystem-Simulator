using Boreal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Boreal.Animals
{
    // The pause menu: Escape opens a card in the seed panel's style over a dimmed world, which holds the
    // simulation still and offers to resume or to quit to the desktop. Escape or Resume closes it. While an
    // animal is selected, Escape lets go of it first, as before. Adds itself to every scene.
    // Runs before the Animal Inspector, so it sees the selection before Escape clears it.
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class PauseMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        // True while the pause menu or the title splash covers the screen, so IMGUI panels, which draw over every
        // canvas, step aside.
        public static bool CoversScreen => IsOpen || TitleSplash.IsShowing;

        const float CardWidth = 420f;
        const float CardHeight = 352f;
        const float Padding = 28f;
        const float ContentWidth = CardWidth - 2f * Padding;
        const float CornerRadius = 18f;
        const float ControlRadius = 10f;
        const float ButtonHeight = 46f;
        const float ShadowBlur = 28f;
        const float ShadowDrop = 10f;
        const float IconSize = 88f;
        const float AnimationDuration = 0.18f;

        // The seed panel's palette.
        static readonly Color ScrimColor = new Color32(4, 9, 10, 165);
        static readonly Color CardColor = new Color32(14, 22, 24, 245);
        static readonly Color CardBorderColor = new Color(1f, 1f, 1f, 0.09f);
        static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.5f);
        static readonly Color PrimaryTextColor = new Color32(236, 243, 240, 255);
        static readonly Color SecondaryTextColor = new Color32(163, 184, 177, 255);
        static readonly Color MutedTextColor = new Color32(112, 133, 127, 255);
        static readonly Color AccentColor = new Color32(94, 214, 168, 255);
        static readonly Color AccentHoverColor = new Color32(128, 228, 190, 255);
        static readonly Color AccentPressedColor = new Color32(70, 186, 143, 255);
        static readonly Color OnAccentTextColor = new Color32(9, 32, 25, 255);
        static readonly Color ControlColor = new Color(1f, 1f, 1f, 0.05f);
        static readonly Color ControlHoverColor = new Color(1f, 1f, 1f, 0.09f);
        static readonly Color ControlPressedColor = new Color(1f, 1f, 1f, 0.13f);
        static readonly Color ControlBorderColor = new Color(1f, 1f, 1f, 0.1f);
        static readonly Color OnAccentKeycapColor = new Color(0f, 0f, 0f, 0.14f);

        TMP_FontAsset regularFont;
        TMP_FontAsset strongFont;
        CanvasGroup group;
        RectTransform card;
        TextMeshProUGUI details;
        AnimalInspector inspector;
        SeedManager seedManager;

        float openAmount;
        bool pausedSimulation;
        float speedBeforeOpen = 1f;
        float timeScaleBeforeOpen = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AddToScene()
        {
            if (FindAnyObjectByType<PauseMenu>() != null) return;
            GameObject root = new GameObject("Pause Menu", typeof(RectTransform));
            // Built while inactive, so every UI component is set up before its OnEnable runs.
            root.SetActive(false);
            DontDestroyOnLoad(root);
            root.AddComponent<PauseMenu>().Build();
            root.SetActive(true);
        }

        void Start()
        {
            if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            }
            ApplyOpenAmount();
        }

        void OnDestroy()
        {
            if (IsOpen) Close();
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                if (IsOpen) Close();
                else if (!TitleSplash.IsShowing && !GodCamera.IsTypingInUI() && !HasSelectedAnimal()) Open();
            }

            float target = IsOpen ? 1f : 0f;
            if (openAmount != target)
            {
                openAmount = Mathf.MoveTowards(openAmount, target, Time.unscaledDeltaTime / AnimationDuration);
                ApplyOpenAmount();
            }
        }

        bool HasSelectedAnimal()
        {
            if (inspector == null) inspector = FindAnyObjectByType<AnimalInspector>();
            return inspector != null && inspector.Selected != null;
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            GodCamera.InputBlocked = true;
            group.blocksRaycasts = true;
            group.interactable = true;

            SpeciesManager manager = SpeciesManager.Instance;
            pausedSimulation = false;
            if (manager != null)
            {
                // A safety pause already holds the world still and is lifted from the HUD, so it is left alone.
                if (!manager.IsSafetyPaused && manager.simulationSpeed > 0f)
                {
                    speedBeforeOpen = manager.simulationSpeed;
                    manager.simulationSpeed = 0f;
                    pausedSimulation = true;
                }
            }
            else
            {
                timeScaleBeforeOpen = Time.timeScale;
                Time.timeScale = 0f;
                pausedSimulation = true;
            }

            RefreshDetails(manager);
            ClearSelection();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            GodCamera.InputBlocked = false;
            group.blocksRaycasts = false;
            group.interactable = false;

            if (pausedSimulation)
            {
                SpeciesManager manager = SpeciesManager.Instance;
                if (manager != null)
                {
                    if (manager.simulationSpeed <= 0f) manager.simulationSpeed = speedBeforeOpen;
                }
                else
                {
                    Time.timeScale = timeScaleBeforeOpen;
                }
                pausedSimulation = false;
            }
            ClearSelection();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void RefreshDetails(SpeciesManager manager)
        {
            if (seedManager == null) seedManager = FindAnyObjectByType<SeedManager>();
            string world = seedManager != null ? seedManager.SeedString : null;
            string line = "";
            if (manager != null)
            {
                float simulated = Mathf.Max(0f, Time.time - manager.WorldStartTime);
                int minutes = Mathf.FloorToInt(simulated / 60f);
                string time = minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m {Mathf.FloorToInt(simulated % 60f):00}s";
                line = $"{manager.TotalPopulation} animals  ·  {manager.SpeciesAliveCount} species  ·  {time} simulated";
            }
            if (!string.IsNullOrEmpty(world)) line = line.Length > 0 ? $"{world}\n{line}" : world;
            details.text = line.Length > 0 ? line : "The world holds still while this is open.";
        }

        void ApplyOpenAmount()
        {
            float eased = openAmount * openAmount * (3f - 2f * openAmount);
            group.alpha = eased;
            card.localScale = Vector3.one * Mathf.Lerp(0.95f, 1f, eased);
            card.anchoredPosition = new Vector2(0f, Mathf.Lerp(-12f, 0f, eased));
        }

        static void ClearSelection()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        void Build()
        {
            regularFont = WorldSeedPanel.UiFont(false);
            strongFont = WorldSeedPanel.UiFont(true);

            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 |
                                               AdditionalCanvasShaderChannels.Normal |
                                               AdditionalCanvasShaderChannels.Tangent;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            // The scrim swallows clicks, so nothing in the world is picked while the menu is open.
            Image scrim = WorldSeedPanel.CreateImage("Scrim", transform, null, ScrimColor);
            scrim.raycastTarget = true;
            WorldSeedPanel.Stretch(scrim.rectTransform, 0f, 0f, 0f, 0f);

            card = WorldSeedPanel.CreateRect("Card", transform);
            WorldSeedPanel.PlaceCentre(card, CardWidth, CardHeight);

            Image shadow = WorldSeedPanel.CreateImage("Shadow", card, WorldSeedPanel.ShadowSprite(CornerRadius, ShadowBlur), ShadowColor);
            WorldSeedPanel.Stretch(shadow.rectTransform, -ShadowBlur, -ShadowBlur - ShadowDrop, -ShadowBlur, -ShadowBlur + ShadowDrop);
            Image background = WorldSeedPanel.CreateImage("Background", card, WorldSeedPanel.RoundedSprite(CornerRadius), CardColor);
            background.raycastTarget = true;
            WorldSeedPanel.Stretch(background.rectTransform, 0f, 0f, 0f, 0f);
            Image border = WorldSeedPanel.CreateImage("Border", card, WorldSeedPanel.RoundedSprite(CornerRadius, 1f), CardBorderColor);
            WorldSeedPanel.Stretch(border.rectTransform, 0f, 0f, 0f, 0f);

            // Grubby, from the app icon.
            Texture2D iconTexture = Resources.Load<Texture2D>("AppIcon");
            if (iconTexture != null)
            {
                RawImage icon = WorldSeedPanel.CreateRect("Icon", card).gameObject.AddComponent<RawImage>();
                icon.texture = iconTexture;
                icon.raycastTarget = false;
                PlaceTop(icon.rectTransform, 26f, IconSize, IconSize);
            }
            else
            {
                Image dot = WorldSeedPanel.CreateImage("Icon", card, WorldSeedPanel.CircleSprite(IconSize * 0.5f), AccentColor);
                PlaceTop(dot.rectTransform, 26f + IconSize * 0.25f, IconSize * 0.5f, IconSize * 0.5f);
            }

            RectTransform eyebrow = WorldSeedPanel.CreateRect("Eyebrow", card);
            PlaceTop(eyebrow, 128f, 100f, 16f);
            Image eyebrowDot = WorldSeedPanel.CreateImage("Dot", eyebrow, WorldSeedPanel.CircleSprite(8f), AccentColor);
            WorldSeedPanel.PlaceLeft(eyebrowDot.rectTransform, 12f, 8f, 8f);
            TextMeshProUGUI eyebrowText = CreateText("Label", eyebrow, "PAUSED", 12f, SecondaryTextColor, true, TextAlignmentOptions.MidlineLeft);
            eyebrowText.characterSpacing = 14f;
            WorldSeedPanel.PlaceLeft(eyebrowText.rectTransform, 28f, 72f, 16f);

            TextMeshProUGUI title = CreateText("Title", card, "The world is holding still", 24f, PrimaryTextColor, true, TextAlignmentOptions.Center);
            PlaceTop(title.rectTransform, 150f, ContentWidth, 32f);

            details = CreateText("Details", card, "", 13f, MutedTextColor, false, TextAlignmentOptions.Center);
            details.textWrappingMode = TextWrappingModes.Normal;
            details.lineSpacing = 8f;
            PlaceTop(details.rectTransform, 186f, ContentWidth, 38f);

            Button resume = CreateButton("Resume", 236f, "Resume", true, out RectTransform resumeRect);
            resume.onClick.AddListener(Close);
            AddKeycap(resumeRect, "ESC");

            Button quit = CreateButton("Quit", 236f + ButtonHeight + 10f, "Quit to desktop", false, out _);
            quit.onClick.AddListener(Quit);
        }

        Button CreateButton(string objectName, float top, string label, bool primary, out RectTransform rect)
        {
            Image background = WorldSeedPanel.CreateImage(objectName, card, WorldSeedPanel.RoundedSprite(ControlRadius), Color.white);
            background.raycastTarget = true;
            rect = background.rectTransform;
            PlaceTop(rect, top, ContentWidth, ButtonHeight);
            if (!primary)
            {
                Image outline = WorldSeedPanel.CreateImage("Outline", rect, WorldSeedPanel.RoundedSprite(ControlRadius, 1f), ControlBorderColor);
                WorldSeedPanel.Stretch(outline.rectTransform, 0f, 0f, 0f, 0f);
            }

            TextMeshProUGUI text = CreateText("Label", rect, label, 15f, primary ? OnAccentTextColor : PrimaryTextColor, true, TextAlignmentOptions.Center);
            WorldSeedPanel.Stretch(text.rectTransform, 0f, 0f, 0f, 0f);

            Button button = background.gameObject.AddComponent<Button>();
            WorldSeedPanel.SetUpSelectable(button, background, primary
                ? WorldSeedPanel.Tints(AccentColor, AccentHoverColor, AccentPressedColor)
                : WorldSeedPanel.Tints(ControlColor, ControlHoverColor, ControlPressedColor));
            return button;
        }

        void AddKeycap(RectTransform button, string key)
        {
            RectTransform keycap = WorldSeedPanel.CreateRect("Shortcut", button);
            keycap.anchorMin = keycap.anchorMax = new Vector2(1f, 0.5f);
            keycap.pivot = new Vector2(1f, 0.5f);
            keycap.sizeDelta = new Vector2(38f, 22f);
            keycap.anchoredPosition = new Vector2(-12f, 0f);
            Image cap = WorldSeedPanel.CreateImage("Keycap", keycap, WorldSeedPanel.RoundedSprite(5f), OnAccentKeycapColor);
            WorldSeedPanel.Stretch(cap.rectTransform, 0f, 0f, 0f, 0f);
            TextMeshProUGUI label = CreateText("Key", keycap, key, 10f, OnAccentTextColor, true, TextAlignmentOptions.Center);
            label.characterSpacing = 8f;
            WorldSeedPanel.Stretch(label.rectTransform, 0f, 0f, 0f, 0f);
        }

        TextMeshProUGUI CreateText(string objectName, Transform parent, string content, float size, Color color,
                                   bool strong, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI text = WorldSeedPanel.CreateRect(objectName, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = strong ? strongFont : regularFont;
            // Without a heavier face, bold is drawn by thickening the regular one.
            if (strong && strongFont == regularFont) text.fontStyle = FontStyles.Bold;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = false;
            text.raycastTarget = false;
            text.text = content;
            return text;
        }

        // Centres a rect horizontally, its top a distance below the card's top.
        static void PlaceTop(RectTransform rect, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(0f, -top);
        }
    }
}

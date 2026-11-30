using System;
using System.Collections.Generic;
using System.IO;
using Boreal.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Boreal.Animals
{
    // In-game trait charts (item 30): C shows or hides a panel of time-resolved trait histograms with the neutral
    // marker genes (item 56) drawn behind each real gene as a grey expected-drift band, and amber warnings on any gene
    // where 20%+ of sampled animals sit at its minimum or maximum limit (item 54). Samples inherited genomes directly
    // (never seasonal modifiers) every 10 simulated seconds, and retains extinct species' histories alongside living
    // ones. Adds itself to scenes with a Species Manager.
    [DisallowMultipleComponent]
    public sealed class TraitChartsView : MonoBehaviour
    {
        public enum Tab
        {
            Headline,
            OtherGenes,
            LoadAndPerks
        }

        public static TraitChartsView Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AddToScene()
        {
            if (FindAnyObjectByType<TraitChartsView>() == null && FindAnyObjectByType<SpeciesManager>() != null)
            {
                new GameObject("Trait Charts").AddComponent<TraitChartsView>();
            }
        }

        public bool visible;
        public Tab activeTab = Tab.Headline;
        [Tooltip("Simulated seconds between trait samples, matching the run recorder.")]
        [Min(1f)] public float sampleInterval = 10f;
        [Tooltip("Show full allowed gene bounds instead of zooming around the observed range and neutral band.")]
        public bool fullLimits;
        [Tooltip("All, Largest, or an explicit species name (including extinct species).")]
        public string scope = TraitHistoryBook.AllScope;

        const string LargestScope = "Largest";
        const int Columns = 4;
        const int CellWidth = 196;
        const int CellHeight = 60;
        const int CellGapX = 12;
        const int HeaderGapY = 20;
        const int RowStrideY = CellHeight + HeaderGapY + 6;

        static readonly Color32 CanvasClear = new Color32(0, 0, 0, 0);
        static readonly Color32 PlotBg = new Color32(16, 20, 24, 240);
        static readonly Color32 PlotWinter = new Color32(34, 52, 78, 240);
        static readonly Color32 PlotBorder = new Color32(52, 62, 70, 255);
        static readonly Color32 NeutralFill = new Color32(78, 84, 92, 245);
        static readonly Color32 BaselineDot = new Color32(124, 132, 140, 255);
        static readonly Color32 HistLow = new Color32(38, 138, 128, 255);
        static readonly Color32 HistHigh = new Color32(118, 238, 208, 255);
        static readonly Color32 MeanInside = new Color32(242, 246, 250, 255);
        static readonly Color32 MeanSelected = new Color32(255, 218, 92, 255);
        static readonly Color32 LimitEdge = new Color32(255, 152, 56, 255);

        readonly SimulationSampleSchedule schedule = new SimulationSampleSchedule();
        TraitHistoryBook book = new TraitHistoryBook();
        readonly List<(string species, AnimalGenome genome)> sampleScratch = new List<(string, AnimalGenome)>();
        readonly List<CellDescriptor> cells = new List<CellDescriptor>();

        int worldRevision = -1;
        float intervalNow = 10f;
        Texture2D canvas;
        Color32[] pixels;
        bool dirty = true;
        GUIStyle boxStyle, headerStyle, rangeStyle, buttonStyle, activeButtonStyle, subStyle;

        struct CellDescriptor
        {
            public Rect rect;
            public string title;
            public string topLabel;
            public string bottomLabel;
        }

        public TraitHistoryBook Book => book;

        void OnEnable()
        {
            if (Active == null) Active = this;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
        }

        void OnDestroy()
        {
            if (canvas != null) Destroy(canvas);
        }

        void Update()
        {
            SpeciesManager manager = SpeciesManager.Instance;
            if (manager == null) return;

            SampleIfDue(manager);

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && !GodCamera.IsTypingInUI() && keyboard.cKey.wasPressedThisFrame)
            {
                visible = !visible;
                if (visible) dirty = true;
            }

            if (visible && dirty) Redraw(manager);
        }

        public void SampleNow(SpeciesManager manager)
        {
            if (manager == null) return;
            EnsureWorld(manager);
            float simulated = Mathf.Max(0f, Time.time - manager.WorldStartTime);
            RecordCurrentGenomes(manager, simulated);
        }

        void SampleIfDue(SpeciesManager manager)
        {
            EnsureWorld(manager);
            double simulated = Math.Max(0.0, Time.timeAsDouble - manager.WorldStartTime);
            if (!schedule.Take(simulated, intervalNow)) return;

            int before = book.All.Samples.Count;
            RecordCurrentGenomes(manager, (float)simulated);
            // When TraitHistory decimates by 2x, double the sampling interval so points stay evenly spaced.
            if (before >= TraitCharts.DefaultMaxSamples && book.All.Samples.Count < before)
            {
                intervalNow *= 2f;
            }
        }

        void EnsureWorld(SpeciesManager manager)
        {
            if (manager.WorldRevision == worldRevision) return;
            worldRevision = manager.WorldRevision;
            intervalNow = Mathf.Max(1f, sampleInterval);
            schedule.Reset();
            book = new TraitHistoryBook();
            if (scope != TraitHistoryBook.AllScope && scope != LargestScope) scope = TraitHistoryBook.AllScope;
            dirty = true;
        }

        void RecordCurrentGenomes(SpeciesManager manager, float simulated)
        {
            sampleScratch.Clear();
            foreach (SeekFood animal in manager.ActiveAgents)
            {
                if (animal == null || !animal.IsAlive || animal.Genome == null || !animal.Genome.IsValid) continue;
                sampleScratch.Add((animal.speciesName, animal.Genome));
            }
            bool winter = SeasonClock.IsRunning &&
                          SeasonClock.Active.SeasonName.EndsWith("winter", StringComparison.OrdinalIgnoreCase);
            book.RecordSample(simulated, sampleScratch, winter);
            dirty = true;
        }

        TraitHistory ResolveScope(SpeciesManager manager, out string scopeLabel)
        {
            if (scope == LargestScope)
            {
                string largest = LargestSpecies(manager);
                if (!string.IsNullOrEmpty(largest))
                {
                    TraitHistory found = book.ForSpecies(largest);
                    if (found != null)
                    {
                        scopeLabel = $"Largest species ({largest})";
                        return found;
                    }
                }
            }
            else if (scope != TraitHistoryBook.AllScope)
            {
                TraitHistory specific = book.ForSpecies(scope);
                if (specific != null)
                {
                    bool alive = manager != null && manager.SpeciesPopulation.TryGetValue(scope, out int n) && n > 0;
                    scopeLabel = alive ? $"Species {scope}" : $"Species {scope} (extinct)";
                    return specific;
                }
            }

            scopeLabel = "All live animals";
            return book.All;
        }

        static string LargestSpecies(SpeciesManager manager)
        {
            if (manager == null) return null;
            string best = null;
            int bestCount = 0;
            foreach (KeyValuePair<string, int> pair in manager.SpeciesPopulation)
            {
                if (pair.Value > bestCount)
                {
                    bestCount = pair.Value;
                    best = pair.Key;
                }
            }
            return best;
        }

        public void Redraw(SpeciesManager manager)
        {
            dirty = false;
            cells.Clear();
            TraitHistory history = ResolveScope(manager, out _);
            int cellCount = activeTab == Tab.Headline ? TraitCharts.HeadlineGenes.Length
                          : activeTab == Tab.OtherGenes ? TraitCharts.OtherGenes.Length
                          : 1 + TraitCharts.RealPerks.Length;
            int rows = Mathf.CeilToInt(cellCount / (float)Columns);
            int texWidth = Columns * CellWidth + (Columns - 1) * CellGapX;
            int texHeight = rows * RowStrideY - 6;

            if (canvas == null || canvas.width != texWidth || canvas.height != texHeight)
            {
                if (canvas != null) Destroy(canvas);
                canvas = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false)
                {
                    name = "Trait Charts",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,
                    hideFlags = HideFlags.HideAndDontSave
                };
                pixels = new Color32[texWidth * texHeight];
            }

            for (int i = 0; i < pixels.Length; i++) pixels[i] = CanvasClear;

            for (int i = 0; i < cellCount; i++)
            {
                int col = i % Columns;
                int row = i / Columns;
                int cellX = col * (CellWidth + CellGapX);
                // GUI coordinates have y=0 at top; Texture2D has y=0 at bottom.
                int guiY = row * RowStrideY + HeaderGapY;
                int texY = texHeight - guiY - CellHeight;
                Rect guiRect = new Rect(cellX, guiY, CellWidth, CellHeight);

                if (activeTab == Tab.Headline)
                {
                    cells.Add(PaintGeneCell(history, TraitCharts.HeadlineGenes[i], cellX, texY, texWidth, guiRect));
                }
                else if (activeTab == Tab.OtherGenes)
                {
                    cells.Add(PaintGeneCell(history, TraitCharts.OtherGenes[i], cellX, texY, texWidth, guiRect));
                }
                else if (i == 0)
                {
                    cells.Add(PaintLoadCell(history, cellX, texY, texWidth, guiRect));
                }
                else
                {
                    cells.Add(PaintPerkCell(history, TraitCharts.RealPerks[i - 1], cellX, texY, texWidth, guiRect));
                }
            }

            canvas.SetPixels32(pixels);
            canvas.Apply(false);
        }

        CellDescriptor PaintGeneCell(TraitHistory history, AnimalGene gene, int ox, int oy, int stride, Rect guiRect)
        {
            history.PlotRange(gene, fullLimits, out float yMin, out float yMax);
            IReadOnlyList<TraitSample> samples = history.Samples;
            int count = samples.Count;
            PaintCellBackground(samples, ox, oy, stride);

            if (count > 0 && history.HasBaseline)
            {
                int startY = ValueToY(history.StartMean(gene), yMin, yMax);
                int compare = history.CompareLatestToNeutral(gene);
                for (int px = 1; px < CellWidth - 1; px++)
                {
                    int s = ColumnSample(px, count);
                    TraitSample sample = samples[s];

                    // 1. Grey neutral drift band derived from MarkerA/B/C in this gene's mutation units.
                    history.NeutralBandAt(s, gene, out float nLow, out float nHigh);
                    int ny0 = ValueToY(nLow, yMin, yMax);
                    int ny1 = ValueToY(nHigh, yMin, yMax);
                    for (int py = ny0; py <= ny1; py++) pixels[(oy + py) * stride + ox + px] = NeutralFill;
                    if (px % 4 < 2) pixels[(oy + startY) * stride + ox + px] = BaselineDot;

                    if (sample.count <= 0) continue;

                    // 2. Time-resolved histogram slice of inherited values.
                    for (int py = 1; py < CellHeight - 1; py++)
                    {
                        float v0 = YToValue(py - 0.5f, yMin, yMax);
                        float v1 = YToValue(py + 0.5f, yMin, yMax);
                        float share = sample.ShareBetween(gene, v0, v1);
                        if (share <= 0f) continue;
                        float intensity = Mathf.Sqrt(Mathf.Clamp01(share * 2.5f));
                        Color32 hist = Color32.Lerp(HistLow, HistHigh, intensity);
                        pixels[(oy + py) * stride + ox + px] = Blend(pixels[(oy + py) * stride + ox + px], hist, 0.35f + 0.60f * intensity);
                    }

                    // 3. Gene-limit pile-up warning edge (item 54).
                    if (sample.AtMinShare(gene) >= TraitCharts.LimitWarningShare)
                    {
                        pixels[(oy + 1) * stride + ox + px] = LimitEdge;
                        pixels[(oy + 2) * stride + ox + px] = LimitEdge;
                    }
                    if (sample.AtMaxShare(gene) >= TraitCharts.LimitWarningShare)
                    {
                        pixels[(oy + CellHeight - 2) * stride + ox + px] = LimitEdge;
                        pixels[(oy + CellHeight - 3) * stride + ox + px] = LimitEdge;
                    }
                }

                // 4. Mean trajectory curve.
                Color32 lineColour = compare != 0 ? MeanSelected : MeanInside;
                int prevX = -1, prevY = -1;
                for (int s = 0; s < count; s++)
                {
                    if (samples[s].count <= 0) { prevX = -1; continue; }
                    int x = SampleColumn(s, count);
                    int y = ValueToY(samples[s].Mean(gene), yMin, yMax);
                    if (prevX >= 0) PlotLine(ox + prevX, oy + prevY, ox + x, oy + y, stride, lineColour);
                    else pixels[(oy + y) * stride + ox + x] = lineColour;
                    prevX = x;
                    prevY = y;
                }
            }

            TraitSample latest = history.LatestNonEmpty();
            string name = TraitCharts.ShortName(gene);
            string title;
            if (latest == null)
            {
                title = $"<b>{name}</b>  <color=#8fa09a>—</color>";
            }
            else
            {
                string val = TraitCharts.FormatValue(gene, latest.Mean(gene));
                float minShare = latest.AtMinShare(gene), maxShare = latest.AtMaxShare(gene);
                int cmp = history.CompareLatestToNeutral(gene);
                string badge;
                if (minShare >= TraitCharts.LimitWarningShare)
                    badge = $" <color=#ff9838>[{minShare * 100f:0}% min]</color>";
                else if (maxShare >= TraitCharts.LimitWarningShare)
                    badge = $" <color=#ff9838>[{maxShare * 100f:0}% max]</color>";
                else if (cmp > 0)
                    badge = " <color=#ffda5c>[>neutral]</color>";
                else if (cmp < 0)
                    badge = " <color=#ffda5c>[<neutral]</color>";
                else
                {
                    float delta = latest.Mean(gene) - history.StartMean(gene);
                    badge = $" <color=#8fa09a>({(delta >= 0f ? "+" : "")}{delta:0.##})</color>";
                }
                title = $"<b>{name}</b> {val}{badge}";
            }

            return new CellDescriptor
            {
                rect = guiRect,
                title = title,
                topLabel = TraitCharts.FormatValue(gene, yMax),
                bottomLabel = TraitCharts.FormatValue(gene, yMin)
            };
        }

        CellDescriptor PaintLoadCell(TraitHistory history, int ox, int oy, int stride, Rect guiRect)
        {
            IReadOnlyList<TraitSample> samples = history.Samples;
            int count = samples.Count;
            PaintCellBackground(samples, ox, oy, stride);
            int maxLoad = 4;
            for (int i = 0; i < count; i++)
                if (samples[i].count > 0) maxLoad = Mathf.Max(maxLoad, samples[i].loadMax + 1);
            float yMin = 0f, yMax = maxLoad;

            if (count > 0)
            {
                for (int px = 1; px < CellWidth - 1; px++)
                {
                    TraitSample sample = samples[ColumnSample(px, count)];
                    if (sample.count <= 0) continue;
                    for (int py = 1; py < CellHeight - 1; py++)
                    {
                        int b0 = Mathf.FloorToInt(YToValue(py - 0.5f, yMin, yMax));
                        int b1 = Mathf.FloorToInt(YToValue(py + 0.5f, yMin, yMax));
                        float share = sample.LoadShareBetween(b0, b1);
                        if (share <= 0f) continue;
                        float intensity = Mathf.Sqrt(Mathf.Clamp01(share * 2f));
                        Color32 hist = Color32.Lerp(HistLow, HistHigh, intensity);
                        pixels[(oy + py) * stride + ox + px] = Blend(pixels[(oy + py) * stride + ox + px], hist, 0.35f + 0.60f * intensity);
                    }
                }

                int prevX = -1, prevMeanY = -1, prevMinY = -1;
                for (int s = 0; s < count; s++)
                {
                    if (samples[s].count <= 0) { prevX = -1; continue; }
                    int x = SampleColumn(s, count);
                    int meanY = ValueToY(samples[s].loadMean, yMin, yMax);
                    int minY = ValueToY(samples[s].loadMin, yMin, yMax);
                    if (prevX >= 0)
                    {
                        PlotLine(ox + prevX, oy + prevMinY, ox + x, oy + minY, stride, LimitEdge);
                        PlotLine(ox + prevX, oy + prevMeanY, ox + x, oy + meanY, stride, MeanInside);
                    }
                    prevX = x; prevMeanY = meanY; prevMinY = minY;
                }
            }

            TraitSample latest = history.LatestNonEmpty();
            string label = latest == null
                ? "<b>Harmful load</b>  —"
                : $"<b>Harmful load</b> {latest.loadMean:0.##} <color=#ff9838>(min {latest.loadMin})</color>";
            return new CellDescriptor { rect = guiRect, title = label, topLabel = $"{maxLoad}", bottomLabel = "0" };
        }

        CellDescriptor PaintPerkCell(TraitHistory history, AnimalPerk perk, int ox, int oy, int stride, Rect guiRect)
        {
            IReadOnlyList<TraitSample> samples = history.Samples;
            int count = samples.Count;
            PaintCellBackground(samples, ox, oy, stride);
            float yMax = fullLimits ? 1f : 0.2f;
            if (!fullLimits)
            {
                for (int i = 0; i < count; i++)
                {
                    if (samples[i].count <= 0) continue;
                    yMax = Mathf.Max(yMax, samples[i].PerkShare(perk) * 1.15f, samples[i].PerkShare(AnimalPerk.Marker) * 1.15f);
                }
                yMax = Mathf.Clamp(yMax, 0.1f, 1f);
            }

            if (count > 0)
            {
                for (int px = 1; px < CellWidth - 1; px++)
                {
                    TraitSample sample = samples[ColumnSample(px, count)];
                    if (sample.count <= 0) continue;
                    // Grey neutral reference band up to Perk_Marker's share at the same time.
                    int markerY = ValueToY(sample.PerkShare(AnimalPerk.Marker), 0f, yMax);
                    for (int py = 1; py <= markerY; py++) pixels[(oy + py) * stride + ox + px] = NeutralFill;
                }

                int prevX = -1, prevY = -1;
                for (int s = 0; s < count; s++)
                {
                    if (samples[s].count <= 0) { prevX = -1; continue; }
                    int x = SampleColumn(s, count);
                    int y = ValueToY(samples[s].PerkShare(perk), 0f, yMax);
                    if (prevX >= 0) PlotLine(ox + prevX, oy + prevY, ox + x, oy + y, stride, MeanSelected);
                    else pixels[(oy + y) * stride + ox + x] = MeanSelected;
                    prevX = x; prevY = y;
                }
            }

            TraitSample latest = history.LatestNonEmpty();
            string name = AnimalPerks.PerkName(perk);
            name = char.ToUpperInvariant(name[0]) + name.Substring(1);
            string label = latest == null
                ? $"<b>{name}</b>  —"
                : $"<b>{name}</b> {latest.PerkShare(perk) * 100f:0.#}% <color=#8fa09a>(marker {latest.PerkShare(AnimalPerk.Marker) * 100f:0.#}%)</color>";
            return new CellDescriptor { rect = guiRect, title = label, topLabel = $"{yMax * 100f:0}%", bottomLabel = "0%" };
        }

        void PaintCellBackground(IReadOnlyList<TraitSample> samples, int ox, int oy, int stride)
        {
            int count = samples.Count;
            for (int px = 0; px < CellWidth; px++)
            {
                bool borderX = px == 0 || px == CellWidth - 1;
                bool winter = count > 0 && samples[ColumnSample(px, count)].winter;
                Color32 bg = winter ? PlotWinter : PlotBg;
                for (int py = 0; py < CellHeight; py++)
                {
                    bool border = borderX || py == 0 || py == CellHeight - 1;
                    pixels[(oy + py) * stride + ox + px] = border ? PlotBorder : bg;
                }
            }
        }

        static int ColumnSample(int px, int sampleCount) =>
            sampleCount <= 1 ? 0 : Mathf.Clamp(Mathf.RoundToInt((px - 1f) * (sampleCount - 1f) / Mathf.Max(1f, CellWidth - 3f)), 0, sampleCount - 1);

        static int SampleColumn(int sampleIndex, int sampleCount) =>
            sampleCount <= 1 ? 1 : 1 + Mathf.Clamp(Mathf.RoundToInt(sampleIndex * (CellWidth - 3f) / (sampleCount - 1f)), 0, CellWidth - 3);

        static int ValueToY(float value, float yMin, float yMax)
        {
            float t = yMax > yMin ? Mathf.Clamp01((value - yMin) / (yMax - yMin)) : 0.5f;
            return 1 + Mathf.RoundToInt(t * (CellHeight - 3));
        }

        static float YToValue(float py, float yMin, float yMax) =>
            Mathf.Lerp(yMin, yMax, Mathf.Clamp01((py - 1f) / Mathf.Max(1f, CellHeight - 3f)));

        static Color32 Blend(Color32 back, Color32 front, float alpha)
        {
            float a = Mathf.Clamp01(alpha);
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(back.r, front.r, a)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(back.g, front.g, a)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(back.b, front.b, a)),
                255);
        }

        void PlotLine(int x0, int y0, int x1, int y1, int stride, Color32 colour)
        {
            int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
            int dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
            int error = dx + dy;
            while (true)
            {
                int index = y0 * stride + x0;
                if (index >= 0 && index < pixels.Length) pixels[index] = colour;
                if (x0 == x1 && y0 == y1) break;
                int doubled = 2 * error;
                if (doubled >= dy) { error += dy; x0 += sx; }
                if (doubled <= dx) { error += dx; y0 += sy; }
            }
        }

        public bool SaveChart(string path)
        {
            Redraw(SpeciesManager.Instance);
            if (canvas == null || book.All.Samples.Count == 0) return false;
            File.WriteAllBytes(path, canvas.EncodeToPNG());
            var summary = new List<string>();
            foreach (CellDescriptor cell in cells) summary.Add(cell.title);
            File.WriteAllLines(Path.ChangeExtension(path, ".txt"), summary);
            return true;
        }

        void EnsureStyles()
        {
            if (boxStyle != null) return;
            boxStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 12, richText = true };
            headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, richText = true, clipping = TextClipping.Clip };
            headerStyle.normal.textColor = Color.white;
            subStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, richText = true };
            subStyle.normal.textColor = new Color(0.8f, 0.86f, 0.84f);
            rangeStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontSize = 9 };
            rangeStyle.normal.textColor = new Color(0.75f, 0.82f, 0.80f, 0.85f);
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 11 };
            activeButtonStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, fontStyle = FontStyle.Bold };
            activeButtonStyle.normal.textColor = new Color(0.45f, 0.95f, 0.82f);
        }

        void OnGUI()
        {
            // IMGUI draws over every canvas, so it steps aside for the pause menu and the title splash.
            if (PauseMenu.CoversScreen) return;
            SpeciesManager manager = SpeciesManager.Instance;
            if (!visible || manager == null) return;
            EnsureStyles();
            if (canvas == null) Redraw(manager);

            TraitHistory history = ResolveScope(manager, out string scopeLabel);
            float width = (canvas != null ? canvas.width : 820) + 24f;
            float height = 60f + (canvas != null ? canvas.height : 260) + 26f;
            Rect panel = new Rect(Mathf.Max(10f, (Screen.width - width) * 0.5f),
                                  Mathf.Max(10f, (Screen.height - height) * 0.5f), width, height);

            GUI.Box(panel, $"<b>Inherited trait charts</b>   {scopeLabel}   C: hide", boxStyle);

            // Toolbar: tabs, scope (including extinct species), and vertical scale mode.
            float bx = panel.x + 12f, by = panel.y + 26f;
            if (TabButton(ref bx, by, 92f, "Headline (12)", activeTab == Tab.Headline)) { activeTab = Tab.Headline; Redraw(manager); }
            if (TabButton(ref bx, by, 96f, "Other genes", activeTab == Tab.OtherGenes)) { activeTab = Tab.OtherGenes; Redraw(manager); }
            if (TabButton(ref bx, by, 98f, "Load & perks", activeTab == Tab.LoadAndPerks)) { activeTab = Tab.LoadAndPerks; Redraw(manager); }
            bx += 8f;
            if (TabButton(ref bx, by, 72f, "All live", scope == TraitHistoryBook.AllScope)) { scope = TraitHistoryBook.AllScope; Redraw(manager); }
            if (TabButton(ref bx, by, 72f, "Largest", scope == LargestScope)) { scope = LargestScope; Redraw(manager); }
            if (book.SpeciesNames.Count > 0 && GUI.Button(new Rect(bx, by, 96f, 20f), "Next species", buttonStyle))
            {
                CycleSpecies();
                Redraw(manager);
            }
            bx += book.SpeciesNames.Count > 0 ? 104f : 4f;
            if (TabButton(ref bx, by, 86f, fullLimits ? "Full limits" : "Auto scale", fullLimits))
            {
                fullLimits = !fullLimits;
                Redraw(manager);
            }

            if (canvas == null) return;
            Rect plotArea = new Rect(panel.x + 12f, panel.y + 54f, canvas.width, canvas.height);
            GUI.DrawTexture(plotArea, canvas);

            foreach (CellDescriptor cell in cells)
            {
                Rect r = new Rect(plotArea.x + cell.rect.x, plotArea.y + cell.rect.y, cell.rect.width, cell.rect.height);
                GUI.Label(new Rect(r.x, r.y - HeaderGapY + 2f, r.width, HeaderGapY), cell.title, headerStyle);
                GUI.Label(new Rect(r.xMax - 54f, r.y + 1f, 50f, 12f), cell.topLabel, rangeStyle);
                GUI.Label(new Rect(r.xMax - 54f, r.yMax - 13f, 50f, 12f), cell.bottomLabel, rangeStyle);
            }

            float span = history.LatestTime;
            GUI.Label(new Rect(plotArea.x, panel.yMax - 22f, plotArea.width, 18f),
                      $"Teal: inherited distribution over {span:0} s   Grey band: neutral marker drift (item 56)   " +
                      "Gold: mean outside neutral   Orange edge: ≥20% at gene limit (item 54)",
                      subStyle);
        }

        bool TabButton(ref float x, float y, float width, string label, bool active)
        {
            bool clicked = GUI.Button(new Rect(x, y, width, 20f), label, active ? activeButtonStyle : buttonStyle);
            x += width + 4f;
            return clicked;
        }

        void CycleSpecies()
        {
            IReadOnlyList<string> list = book.SpeciesNames;
            if (list.Count == 0) { scope = TraitHistoryBook.AllScope; return; }
            int current = -1;
            for (int i = 0; i < list.Count; i++) if (list[i] == scope) { current = i; break; }
            scope = list[(current + 1) % list.Count];
        }
    }
}

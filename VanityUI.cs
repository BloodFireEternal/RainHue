using BepInEx.Configuration;
using RoR2;
using RoR2.UI;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RoR2CharacterHue
{
    /// <summary>
    /// The PALETTE button (character select) and the VANITY panel, styled after Risk of Rain 2's UI:
    /// dark translucent panels, thin pale-blue outlines, small caps labels.
    /// Tabs: BODY (3 color sliders) and one per skill (what color it follows + Attack color).
    /// </summary>
    internal class VanityUI : MonoBehaviour
    {
        // ---- RoR2-style palette ----
        private static readonly Color PanelBg = new Color(0.04f, 0.055f, 0.08f, 0.93f);
        private static readonly Color Outline = new Color(0.72f, 0.84f, 0.96f, 0.45f);
        private static readonly Color Accent = new Color(0.80f, 0.92f, 1.00f, 1f);
        private static readonly Color Dim = new Color(0.60f, 0.68f, 0.78f, 1f);
        private static readonly Color BtnBg = new Color(0.11f, 0.15f, 0.20f, 0.96f);
        private static readonly Color BtnSel = new Color(0.62f, 0.78f, 0.94f, 0.98f);
        private static readonly Color Ink = new Color(0.04f, 0.06f, 0.09f, 1f);

        private static readonly string[] TabNames = { "BODY", "PARTS", "PRIMARY", "SECONDARY", "UTILITY", "SPECIAL" };
        private static readonly string[] FollowNames = { "OFF", "SUIT", "BUBBLE", "LIGHTS", "WEAPONS", "ATTACK" };

        private Canvas canvas;
        private RectTransform paletteButton, panel, content;
        private bool open;
        private int tab; // 0 = body, 1 = parts, 2..5 = skills
        private int partsPage;
        private SurvivorProfile profile;
        private TMP_FontAsset font;
        private Sprite rainbow;
        private float nextCheck;

        private void Awake()
        {
            var go = gameObject;
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            BuildPaletteButton();
            paletteButton.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;

            bool lobby = FindObjectOfType<CharacterSelectController>() != null;
            ModelRecolor.RefreshAll(false); // lobby previews, skin swaps AND the in-run body
            if (!lobby && open) Close();
            if (open)
            {
                var now = ModelRecolor.ProfileInScene();
                if (now != null && now != profile) { profile = now; Rebuild(); }
            }
            paletteButton.gameObject.SetActive(lobby && !open);
        }

        // ------------------------------------------------------------------ open / close

        private void Open()
        {
            profile = ModelRecolor.ProfileInScene() ?? Plugin.Profiles[0];

            if (font == null)
                foreach (var t in FindObjectsOfType<HGTextMeshProUGUI>())
                    if (t.font != null) { font = t.font; break; }

            if (panel == null) BuildPanel();
            open = true;
            panel.gameObject.SetActive(true);
            paletteButton.gameObject.SetActive(false);
            Rebuild();
        }

        private void Close()
        {
            open = false;
            if (panel != null) panel.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ static chrome

        private void BuildPaletteButton()
        {
            var rt = NewRect("PaletteButton", transform);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(40, 40);
            rt.sizeDelta = new Vector2(190, 54);
            Frame(rt);
            AddButton(rt, BtnBg, Open);
            var stripe = NewRect("stripe", rt); Place(stripe, 0, 0, 5, 54); stripe.gameObject.AddComponent<Image>().color = Accent;
            Label(rt, "PALETTE", 22, 0, 12, 160, 30, 24, Accent, TextAlignmentOptions.Left);
            paletteButton = rt;
        }

        private void BuildPanel()
        {
            panel = NewRect("VanityPanel", transform);
            panel.anchorMin = panel.anchorMax = new Vector2(1, 0.5f);
            panel.pivot = new Vector2(1, 0.5f);
            panel.anchoredPosition = new Vector2(-40, 0);
            panel.sizeDelta = new Vector2(580, 760);
            panel.gameObject.AddComponent<Image>().color = PanelBg;
            Frame(panel);

            var stripe = NewRect("stripe", panel); Place(stripe, 0, 0, 6, 760); stripe.gameObject.AddComponent<Image>().color = Accent;
            content = NewRect("content", panel);
            Place(content, 0, 0, 580, 760);
        }

        // ------------------------------------------------------------------ dynamic content

        private void Rebuild()
        {
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);

            Label(content, "VANITY", 34, 34, 18, 400, 44, 36, Accent, TextAlignmentOptions.Left);
            Label(content, profile.Display.ToUpperInvariant(), 34, 62, 18, 400, 24, 18, Dim, TextAlignmentOptions.Left);
            Divider(content, 34, 98, 512);

            // tabs
            for (int i = 0; i < TabNames.Length; i++)
            {
                int idx = i;
                var b = MakeButton(content, TabNames[i], 34 + i * 86, 112, 82, 38, 13, tab == i);
                b.onClick.AddListener(() => { tab = idx; Rebuild(); });
            }

            if (tab == 0) BuildBodyTab(); else if (tab == 1) BuildPartsTab(); else BuildSkillTab(tab - 2);

            // footer
            Divider(content, 34, 676, 512);
            MakeButton(content, "RESET", 34, 692, 150, 44, 18, false).onClick.AddListener(() =>
            {
                profile.Reset(); Plugin.OnProfileChanged(); Rebuild();
            });
            MakeButton(content, "CLOSE", 396, 692, 150, 44, 18, false).onClick.AddListener(Close);
        }

        private void BuildBodyTab()
        {
            Label(content, "PARTS", 34, 164, 18, 400, 24, 16, Dim, TextAlignmentOptions.Left);
            HueRow("SUIT", "main body", profile.PartHue[0], 48, 190, profile.Present[0]);
            HueRow("BUBBLE", "visor / glass", profile.PartHue[1], 200, 292, profile.Present[1]);
            HueRow("LIGHTS", "glowing parts", profile.PartHue[2], 120, 394, profile.Present[2]);
            HueRow("WEAPONS", "guns, bows, arrows, blades", profile.PartHue[3], 0, 496, profile.Present[3]);
            Label(content, "A slider sets that part to exactly the color shown. OFF keeps the original look. Pick a survivor or skin in the lobby to edit it. Wrong part? Use the PARTS tab.",
                34, 598, 18, 512, 44, 14, Dim, TextAlignmentOptions.TopLeft);
        }

        private void BuildSkillTab(int slot)
        {
            Label(content, TabNames[slot + 2] + " SKILL COLOR", 34, 170, 18, 400, 24, 16, Dim, TextAlignmentOptions.Left);
            Label(content, "FOLLOWS", 34, 204, 18, 300, 24, 18, Accent, TextAlignmentOptions.Left);
            for (int i = 0; i < FollowNames.Length; i++)
            {
                int val = i;
                var b = MakeButton(content, FollowNames[i], 34 + i * 86, 236, 82, 42, 13, profile.Follow[slot].Value == i);
                b.onClick.AddListener(() => { profile.Follow[slot].Value = val; Plugin.OnProfileChanged(); Rebuild(); });
            }
            Label(content, "SUIT / BUBBLE / LIGHTS / WEAPONS = that part's color.  ATTACK = the separate attack color below.",
                34, 288, 18, 512, 40, 14, Dim, TextAlignmentOptions.TopLeft);

            Divider(content, 34, 340, 512);
            HueRow("ATTACK COLOR", "recolors all FX that follow it", profile.AttackHue, 190, 356);
        }

        private static readonly string[] PartNames = { "SUIT", "BUBBLE", "LIGHTS", "WEAPON" };

        private void BuildPartsTab()
        {
            Label(content, "MESHES", 34, 164, 18, 200, 24, 16, Dim, TextAlignmentOptions.Left);
            Label(content, "Tap a button to assign that mesh to a part.", 190, 166, 18, 356, 22, 13, Dim, TextAlignmentOptions.Right);

            var model = ModelRecolor.ModelInScene();
            var infos = model != null ? model.baseRendererInfos : null;
            if (infos == null || infos.Length == 0)
            {
                Label(content, "No model found. Pick a survivor in the lobby.", 34, 210, 18, 512, 30, 16, Dim, TextAlignmentOptions.Left);
                return;
            }

            // one row per distinct mesh name
            var seen = new System.Collections.Generic.HashSet<string>();
            var rows = new System.Collections.Generic.List<CharacterModel.RendererInfo>();
            foreach (var info in infos)
                if (info.renderer != null && seen.Add(info.renderer.name)) rows.Add(info);

            const int perPage = 6;
            int pages = Mathf.Max(1, (rows.Count + perPage - 1) / perPage);
            partsPage = Mathf.Clamp(partsPage, 0, pages - 1);

            for (int i = 0; i < perPage; i++)
            {
                int idx = partsPage * perPage + i;
                if (idx >= rows.Count) break;
                var info = rows[idx];
                string name = info.renderer.name;
                var mat = info.defaultMaterial;
                float y = 196 + i * 74;

                int ov = profile.GetOverride(name);
                var auto = PartClassifier.Classify(info.renderer, mat);
                string state = ov == -2 ? "AUTO" : ov == 9 ? "KEEP" : PartNames[ov];

                var frame = NewRect("rowbg", content); Place(frame, 34, y, 512, 64);
                frame.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.04f);
                Label(content, name, 46, y + 6, 18, 330, 26, 17, Accent, TextAlignmentOptions.Left);
                Label(content, (mat != null ? mat.name : "-") + "  \u2022  auto: " + PartNames[(int)auto],
                      46, y + 34, 18, 330, 22, 12, Dim, TextAlignmentOptions.Left);

                var btn = MakeButton(content, state, 392, y + 11, 142, 42, 15, ov != -2);
                btn.onClick.AddListener(() =>
                {
                    // AUTO -> SUIT -> BUBBLE -> WEAPON -> KEEP -> AUTO
                    int next = ov == -2 ? 0 : ov == 0 ? 1 : ov == 1 ? 3 : ov == 3 ? 9 : -2;
                    profile.SetOverride(name, next);
                    Plugin.OnProfileChanged();
                    Rebuild();
                });
            }

            if (pages > 1)
            {
                MakeButton(content, "<", 34, 630, 60, 36, 18, false).onClick.AddListener(() => { partsPage = (partsPage + pages - 1) % pages; Rebuild(); });
                MakeButton(content, ">", 486, 630, 60, 36, 18, false).onClick.AddListener(() => { partsPage = (partsPage + 1) % pages; Rebuild(); });
                Label(content, "PAGE " + (partsPage + 1) + " / " + pages, 100, 636, 18, 380, 26, 15, Dim, TextAlignmentOptions.Center);
            }
        }

        // One labelled hue slider + swatch + ON/OFF toggle. The toggle and slider stay in sync live.
        private void HueRow(string title, string sub, ConfigEntry<int> entry, int defaultHue, float y, bool present = true)
        {
            Label(content, title, 34, y, 18, 210, 26, 20, Accent, TextAlignmentOptions.Left);
            Label(content, present ? sub : "not on this survivor", 220, y + 4, 18, 200, 22, 13, Dim, TextAlignmentOptions.Right);
            var valueText = Label(content, "", 424, y + 1, 18, 122, 26, 20, Accent, TextAlignmentOptions.Right);

            var frame = NewRect("frame", content); Place(frame, 32, y + 34, 384, 30);
            frame.gameObject.AddComponent<Image>().color = Outline;

            var sr = NewRect("slider", content); Place(sr, 34, y + 36, 380, 26);
            var track = sr.gameObject.AddComponent<Image>();
            track.sprite = Rainbow();
            var slider = sr.gameObject.AddComponent<Slider>();

            var area = NewRect("area", sr);
            area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(5, 0); area.offsetMax = new Vector2(-5, 0);
            var handle = NewRect("handle", area);
            handle.anchorMin = new Vector2(0, 0); handle.anchorMax = new Vector2(0, 1);
            handle.sizeDelta = new Vector2(10, 10);
            var handleImg = handle.gameObject.AddComponent<Image>();
            handleImg.color = Color.white;

            slider.handleRect = handle;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0; slider.maxValue = 359; slider.wholeNumbers = true;
            slider.SetValueWithoutNotify(entry.Value >= 0 ? entry.Value : defaultHue);

            var swatch = NewRect("swatch", content); Place(swatch, 426, y + 34, 30, 30);
            var swImg = swatch.gameObject.AddComponent<Image>();
            var swFrame = NewRect("swf", swatch); swFrame.anchorMin = Vector2.zero; swFrame.anchorMax = Vector2.one;
            swFrame.offsetMin = new Vector2(-2, -2); swFrame.offsetMax = new Vector2(2, 2);
            swFrame.SetAsFirstSibling(); swFrame.gameObject.AddComponent<Image>().color = Outline;

            var toggle = MakeButton(content, "OFF", 470, y + 34, 76, 30, 15, false);
            var toggleBg = (Image)toggle.targetGraphic;
            var toggleText = toggle.GetComponentInChildren<TMP_Text>();

            // Single place that makes every visual match the saved value.
            Action refresh = () =>
            {
                bool on = entry.Value >= 0;
                valueText.text = on ? Mathf.RoundToInt(slider.value) + "\u00B0" : "OFF";
                valueText.color = on ? Accent : Dim;
                track.color = on ? Color.white : new Color(1, 1, 1, 0.35f);
                swImg.color = on ? Color.HSVToRGB(Mathf.Clamp01(slider.value / 360f), 0.85f, 1f) : new Color(0.25f, 0.28f, 0.32f, 1f);
                toggleBg.color = on ? BtnSel : BtnBg;
                if (toggleText != null) { toggleText.text = on ? "ON" : "OFF"; toggleText.color = on ? Ink : Accent; }
            };
            refresh();

            slider.onValueChanged.AddListener(v =>
            {
                entry.Value = Mathf.RoundToInt(v); // dragging switches the part ON
                refresh();
                Plugin.OnProfileChanged();
            });

            toggle.onClick.AddListener(() =>
            {
                if (entry.Value >= 0) entry.Value = -1;                       // ON -> OFF (vanilla)
                else entry.Value = Mathf.RoundToInt(slider.value);            // OFF -> ON at the slider's color
                refresh();
                Plugin.OnProfileChanged();
            });
        }

        // ------------------------------------------------------------------ UI helpers

        private Sprite Rainbow()
        {
            if (rainbow != null) return rainbow;
            var t = new Texture2D(360, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 360; i++) t.SetPixel(i, 0, Color.HSVToRGB(i / 360f, 0.85f, 1f));
            t.Apply();
            rainbow = Sprite.Create(t, new Rect(0, 0, 360, 1), new Vector2(0.5f, 0.5f));
            return rainbow;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Frame(RectTransform rt)
        {
            // four 2px edges = thin pale outline
            Edge(rt, "t", 0, 1, 0, 1, 0, 0, 0, -2, true);
            Edge(rt, "b", 0, 0, 0, 0, 0, 0, 0, 2, true);
            Edge(rt, "l", 0, 0, 0, 1, 0, 0, 2, 0, false);
            Edge(rt, "r", 1, 0, 1, 1, 0, 0, 2, 0, false);
        }

        private static void Edge(RectTransform parent, string n, float ax0, float ay0, float ax1, float ay1,
                                 float ox, float oy, float w, float h, bool horizontal)
        {
            var e = NewRect("edge_" + n, parent);
            e.anchorMin = new Vector2(ax0, ay0);
            e.anchorMax = new Vector2(horizontal ? 1 : ax1, horizontal ? ay1 : 1);
            e.offsetMin = Vector2.zero; e.offsetMax = Vector2.zero;
            if (horizontal) { e.pivot = new Vector2(0.5f, ay0); e.sizeDelta = new Vector2(0, 2); }
            else { e.pivot = new Vector2(ax0, 0.5f); e.sizeDelta = new Vector2(2, 0); }
            var img = e.gameObject.AddComponent<Image>();
            img.color = Outline; img.raycastTarget = false;
        }

        private static void Divider(RectTransform parent, float x, float y, float w)
        {
            var d = NewRect("divider", parent); Place(d, x, y, w, 2);
            var img = d.gameObject.AddComponent<Image>(); img.color = Outline; img.raycastTarget = false;
        }

        private TMP_Text Label(RectTransform parent, string text, float x, float y, float _, float w, float h,
                               float size, Color color, TextAlignmentOptions align)
        {
            var rt = NewRect("label", parent);
            Place(rt, x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
            t.raycastTarget = false; t.enableWordWrapping = true;
            return t;
        }

        private static void AddButton(RectTransform rt, Color bg, UnityEngine.Events.UnityAction onClick)
        {
            var img = rt.gameObject.GetComponent<Image>() ?? rt.gameObject.AddComponent<Image>();
            img.color = bg;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var c = b.colors;
            c.normalColor = new Color(0.85f, 0.85f, 0.85f);
            c.highlightedColor = Color.white;
            c.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            b.colors = c;
            b.onClick.AddListener(onClick);
        }

        private Button MakeButton(RectTransform parent, string text, float x, float y, float w, float h,
                                  float size, bool selected)
        {
            var rt = NewRect("btn_" + text, parent);
            Place(rt, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = selected ? BtnSel : BtnBg;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var c = b.colors;
            c.normalColor = new Color(0.85f, 0.85f, 0.85f);
            c.highlightedColor = Color.white;
            c.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            b.colors = c;
            Frame(rt);
            Label(rt, text, 0, 0, 0, w, h, size, selected ? Ink : Accent, TextAlignmentOptions.Center);
            return b;
        }
    }
}

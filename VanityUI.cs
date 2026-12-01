using BepInEx.Configuration;
using RoR2;
using RoR2.UI;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RoR2CharacterHue
{
    /// <summary>
    /// The PALETTE button (character select + pause menu) and the VANITY panel, styled after Risk of Rain 2's UI.
    /// Top: a list of everything that can be colored (parts, attacks and their layers, item effects).
    /// Bottom: Hue / Saturation / Brightness editor for the selected entry, plus an enable switch.
    /// MESHES view: manually assign any mesh to a part.
    /// </summary>
    internal class VanityUI : MonoBehaviour
    {
        // ---- RoR2-style palette ----
        private static readonly Color PanelBg = new Color(0.04f, 0.055f, 0.08f, 0.94f);
        private static readonly Color Outline = new Color(0.72f, 0.84f, 0.96f, 0.45f);
        private static readonly Color Accent = new Color(0.80f, 0.92f, 1.00f, 1f);
        private static readonly Color Dim = new Color(0.60f, 0.68f, 0.78f, 1f);
        private static readonly Color BtnBg = new Color(0.11f, 0.15f, 0.20f, 0.96f);
        private static readonly Color BtnSel = new Color(0.62f, 0.78f, 0.94f, 0.98f);
        private static readonly Color Ink = new Color(0.04f, 0.06f, 0.09f, 1f);

        private enum Kind { Part, All, Skill, Layer, Item, Channel }
        private static readonly string[] FollowNames = { "OFF", "SUIT", "BUBBLE", "LIGHTS", "WEAPONS", "ALL" };
        private static readonly string[] PartNames = { "SUIT", "BUBBLE", "LIGHTS", "WEAPON" };

        private Canvas canvas;
        private RectTransform paletteButton, panel, content;
        private TMP_Text paletteLabel, hoverLabel;
        private bool meshes;
        private Button template;
        private RectTransform leftPanel;
        private CanvasGroup leftGroup;
        private float leftAlpha = 1f;
        private ScrollRect scroll;
        private float nextCheck;
        private bool open;
        private int view;               // 0 = colors, 1 = meshes
        private Kind selKind = Kind.Part;
        private int selA, selB;
        private string selItem;
        private SurvivorProfile profile;
        private TMP_FontAsset font;
        private Sprite rainbow, greyRamp, darkRamp;
        private int partsPage;
        private readonly List<Action> listRefreshers = new List<Action>();

        // ------------------------------------------------------------------ lifecycle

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

        private SkillIcon[] icons = new SkillIcon[0];
        private float nextIcons, nextMenu;
        private bool menuCached;

        private void LateUpdate()
        {
            if (Time.unscaledTime < nextApply) return;
            nextApply = Time.unscaledTime + 0.25f;
            foreach (var ic in icons) if (ic != null) IconPatches.Apply(ic);
        }
        private float nextApply;

        private void Update()
        {
            // F8 always works, even if the menu detection below misses a screen.
            if (Input.GetKeyDown(KeyCode.F8)) { if (open) Close(); else Open(); }
            if (Input.GetKeyDown(KeyCode.F9)) { Plugin.PlaceInGame.Value = !Plugin.PlaceInGame.Value; Plugin.Log.LogInfo("[UI] place inside game panel: " + Plugin.PlaceInGame.Value); if (open) { Close(); Open(); } }
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.75f;

            try
            {
                ModelRecolor.RefreshAll(false); // lobby previews, skin swaps AND the in-run body
                try { ModelRecolor.RefreshAllies(); } catch { }
                try
                {
                    var meBody = Plugin.LocalBody();
                    var meProf = meBody != null ? Plugin.FindProfile(meBody.name) : null;
                    if (false)
                    {
                        bool alt = Plugin.IsCorrupted(meBody);
                        if (meProf.AltForm != alt) { meProf.AltForm = alt; Plugin.OnProfileChanged(); }
                    }
                }
                catch { }
                if (Time.unscaledTime > nextIcons) { nextIcons = Time.unscaledTime + 2f; icons = FindObjectsOfType<SkillIcon>(); }

            }
            catch (Exception e) { LogOnce("update", e); }

            try
            {
            // The palette is reachable from character select and from the in-run pause menu.
                if (Time.unscaledTime > nextMenu)
                {
                    nextMenu = Time.unscaledTime + 1.5f;
                    menuCached = FindObjectOfType<CharacterSelectController>() != null || FindObjectOfType<PauseScreenController>() != null;
                }
                bool menu = menuCached;
                if (open && panel == null) open = false; // the game's canvas (and our panel in it) went away
                if (!menu && open) Close();
                if (open)
                {
                    var now = ModelRecolor.ProfileInScene();
                    if (now != null && now != profile) { profile = now; selKind = Kind.Part; selA = 0; Rebuild(); }
                }
                if (menu && !paletteStyled) { paletteStyled = true; CaptureStyle(); RestylePalette(); }
                if (!menu) paletteStyled = false;
                paletteButton.gameObject.SetActive(menu);
                if (paletteLabel != null) paletteLabel.text = open ? "ARMORY" : "PALETTE";
            }
            catch (Exception e) { LogOnce("menu", e); }
        }

        private readonly HashSet<string> logged = new HashSet<string>();
        private void LogOnce(string what, Exception e)
        {
            if (logged.Add(what + e.Message)) Plugin.Log.LogError("[UI] " + what + " failed: " + e);
        }

        private void Open()
        {
            profile = ModelRecolor.ProfileInScene() ?? Plugin.Profiles[0];
            if (font == null)
                foreach (var t in FindObjectsOfType<HGTextMeshProUGUI>())
                    if (t.font != null) { font = t.font; break; }
            CaptureStyle();
            if (panel != null) Destroy(panel.gameObject);
            BuildPanel();
            PlacePanel();
            open = true;
            panel.gameObject.SetActive(true);
            Rebuild();
            paletteButton.SetAsLastSibling();
        }

        private void Close()
        {
            open = false;
            if (panel != null) panel.gameObject.SetActive(false);
            if (leftGroup != null) { leftGroup.alpha = leftAlpha; leftGroup.blocksRaycasts = true; leftGroup.interactable = true; }
            leftGroup = null;
            try { Plugin.Instance.Config.Save(); } catch { }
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
            AddButton(rt, BtnBg, () => { if (open) Close(); else Open(); });
            var stripe = NewRect("stripe", rt); Place(stripe, 0, 0, 5, 54); stripe.gameObject.AddComponent<Image>().color = Accent;
            paletteLabel = Label(rt, "PALETTE", 22, 12, 160, 30, 24, Accent, TextAlignmentOptions.Left);
            paletteButton = rt;
        }

        private void BuildPanel()
        {
            panel = NewRect("VanityPanel", transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0, 1);
            panel.pivot = new Vector2(0, 1);
            panel.anchoredPosition = new Vector2(30, -20);
            panel.sizeDelta = new Vector2(660, 840);
            panel.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.04f, 0.06f, 0.99f);
            Frame(panel);
            var stripe = NewRect("stripe", panel); Place(stripe, 0, 0, 6, 840); stripe.gameObject.AddComponent<Image>().color = Accent;
            content = NewRect("content", panel);
            Place(content, 0, 0, 660, 840);
        }

        // ------------------------------------------------------------------ dynamic content

        private void Rebuild()
        {
            scroll = null;
            listRefreshers.Clear();
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);

            Label(content, "VANITY", 34, 18, 300, 44, 36, Accent, TextAlignmentOptions.Left);
            Label(content, profile.Display.ToUpperInvariant(), 34, 58, 300, 24, 18, Dim, TextAlignmentOptions.Left);
            string[] tabs = { "SKIN", "ATTACK", "ITEMS" };
            for (int i = 0; i < 3; i++)
            {
                int v = i;
                MakeButton(content, tabs[i], 300 + i * 112, 24, 106, 40, 16, view == i).onClick.AddListener(() =>
                {
                    view = v; meshes = false;
                    selKind = v == 0 ? Kind.Part : v == 1 ? Kind.All : Kind.Item; selItem = null; selA = 0; selB = 0;
                    Rebuild();
                });
            }
            if (false)
            {
                MakeButton(content, "NORMAL FORM", 300, 66, 150, 26, 13, !profile.AltForm).onClick.AddListener(() => { profile.AltForm = false; Plugin.OnProfileChanged(); Rebuild(); });
                MakeButton(content, "CORRUPTED FORM", 458, 66, 168, 26, 13, profile.AltForm).onClick.AddListener(() => { profile.AltForm = true; Plugin.OnProfileChanged(); Rebuild(); });
            }
            Divider(content, 34, 94, 592);

            try { if (view == 0 && meshes) BuildMeshesView(); else BuildColorsView(); }
            catch (Exception e) { Plugin.Log.LogError("[UI] list/editor failed: " + e); }

            Divider(content, 34, 786, 592);
            MakeButton(content, "RESET", 34, 796, 100, 34, 15, false).onClick.AddListener(() =>
            {
                profile.Reset(); Plugin.OnProfileChanged(); Rebuild();
            });
            try { BuildPresetBar(); } catch (Exception e) { Plugin.Log.LogError("[UI] preset bar failed: " + e); }
            MakeButton(content, "CLOSE", 548, 796, 78, 34, 14, false).onClick.AddListener(Close);
        }

        // ---------------------------------------------------------------- saved color profiles

        private int presetIdx;

        private string PresetDir()
        {
            string d = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "RainHue");
            d = System.IO.Path.Combine(d, profile.Display);
            System.IO.Directory.CreateDirectory(d);
            return d;
        }

        private List<string> PresetNames()
        {
            var l = new List<string>();
            try { foreach (var f in System.IO.Directory.GetFiles(PresetDir(), "*.txt")) l.Add(System.IO.Path.GetFileNameWithoutExtension(f)); }
            catch { }
            l.Sort();
            return l;
        }

        private void BuildPresetBar()
        {
            var names = PresetNames();
            presetIdx = names.Count == 0 ? 0 : Mathf.Clamp(presetIdx, 0, names.Count - 1);
            string cur = names.Count == 0 ? "NO PROFILES" : names[presetIdx].ToUpperInvariant();
            MakeButton(content, "<", 142, 796, 34, 34, 16, false).onClick.AddListener(() => { if (names.Count > 0) { presetIdx = (presetIdx + names.Count - 1) % names.Count; Rebuild(); } });
            Label(content, cur, 178, 802, 130, 26, 13, Accent, TextAlignmentOptions.Center);
            MakeButton(content, ">", 310, 796, 34, 34, 16, false).onClick.AddListener(() => { if (names.Count > 0) { presetIdx = (presetIdx + 1) % names.Count; Rebuild(); } });
            MakeButton(content, "LOAD", 350, 796, 62, 34, 13, false).onClick.AddListener(() =>
            {
                if (names.Count == 0) return;
                try { profile.Import(System.IO.File.ReadAllText(System.IO.Path.Combine(PresetDir(), names[presetIdx] + ".txt"))); } catch { }
                Plugin.OnProfileChanged(); Rebuild();
            });
            MakeButton(content, "SAVE", 416, 796, 62, 34, 13, false).onClick.AddListener(() =>
            {
                int n = 1;
                while (names.Contains("Profile " + n)) n++;
                try { System.IO.File.WriteAllText(System.IO.Path.Combine(PresetDir(), "Profile " + n + ".txt"), profile.Export()); } catch { }
                presetIdx = PresetNames().IndexOf("Profile " + n);
                Rebuild();
            });
            MakeButton(content, "DEL", 482, 796, 58, 34, 13, false).onClick.AddListener(() =>
            {
                if (names.Count == 0) return;
                try { System.IO.File.Delete(System.IO.Path.Combine(PresetDir(), names[presetIdx] + ".txt")); } catch { }
                Rebuild();
            });
        }

        // ---------------------------------------------------------------- colors view

        private void BuildColorsView()
        {
            try { BuildColorsViewInner(); } finally { }
        }

        private void BuildColorsViewInner()
        {
            hoverLabel = Label(content, "", 34, 388, 592, 46, 14, Dim, TextAlignmentOptions.TopLeft);
            if (view == 0)
            {
                // only the parts this survivor actually has (all four until a model has been seen)
                bool any = profile.Present[0] || profile.Present[1] || profile.Present[2] || profile.Present[3];
                int col = 0;
                for (int i = 0; i < 4; i++)
                {
                    if (any && !profile.Present[i]) continue;
                    int idx = i;
                    Box(34 + col * 112, 112, 106, 84, PartNames[i], () => profile.Part(idx).Value, Kind.Part, idx, 0, null, PartHelp[i]);
                    col++;
                }
                var mb = MakeButton(content, "MESHES", 34, 214, 150, 40, 15, false);
                mb.onClick.AddListener(() => { meshes = true; Rebuild(); });
                Label(content, "Wrong piece colored? Assign meshes by hand.", 196, 222, 430, 26, 13, Dim, TextAlignmentOptions.Left);
            }
            else if (view == 1)
            {
                Box(34, 110, 106, 64, "ALL ATTACKS", () => profile.AllAttacks.Value, Kind.All, 0, 0, null, "Every attack that follows ALL uses this color.");
                for (int s0 = 0; s0 < 4; s0++)
                {
                    int slot = s0;
                    Box(34 + (s0 + 1) * 112, 110, 106, 64, profile.SkillName(s0).ToUpperInvariant() + "\n" + SurvivorProfile.SlotShort[s0], () => profile.Skill(slot).Value,
                        Kind.Skill, slot, 0, null, "Colors all of " + profile.SkillName(slot) + ". Pick a part of the attack below to color it separately.", false, 12);
                }
                bool skill = selKind == Kind.Skill || selKind == Kind.Layer;
                if (skill)
                {
                    int slot = selA;
                    Label(content, profile.SkillName(slot).ToUpperInvariant() + " \u2022 PARTS OF THE ATTACK", 34, 178, 592, 22, 13, Dim, TextAlignmentOptions.Left);
                    var allowed = profile.AllowedLayers(slot);
                    for (int k = 0; k < allowed.Length; k++)
                    {
                        int layer = allowed[k];
                        Box(34 + (k % 5) * 112, 200 + (k / 5) * 64, 106, 58, SurvivorProfile.LayerLabels[layer].ToUpperInvariant(), () => profile.Layer(slot, layer).Value,
                            Kind.Layer, slot, layer, null, LayerHelp[layer]);
                    }
                }
                else Label(content, "Pick a skill to color its parts (muzzle, projectile, impact...) separately.", 34, 182, 592, 40, 14, Dim, TextAlignmentOptions.TopLeft);

                // extras: magic elements, acid, allies, pods
                var chans = profile.Channels();
                Label(content, "EXTRAS", 34, 330, 300, 20, 13, Dim, TextAlignmentOptions.Left);
                for (int c = 0; c < chans.Count && c < 5; c++)
                {
                    var def = chans[c];
                    Box(34 + c * 112, 350, 106, 34, def.Label.ToUpperInvariant(), () => profile.Channel(def.Id).Value, Kind.Channel, 0, 0, def.Id,
                        "Colors " + def.Label.ToLowerInvariant() + " (effects and models that match).", false, 11);
                }
            }
            else
            {
                var owned = ItemFx.OwnedWithEffects(Plugin.LocalBody());
                if (owned.Count == 0)
                    Label(content, "Items with effects (missiles, on-kill, on-hit) appear here during a run. Open the ARMORY from the pause menu.", 34, 112, 592, 60, 15, Dim, TextAlignmentOptions.TopLeft);
                int n = 0;
                foreach (var name in owned)
                {
                    if (n >= 14) break;
                    string it = name;
                    Box(34 + (n % 2) * 300, 112 + (n / 2) * 34, 292, 30, ItemFx.DisplayName(it).ToUpperInvariant(), () => profile.Item(it).Value,
                        Kind.Item, 0, 0, it, "Colors this item's effects.", true);
                    n++;
                }
            }
            Canvas.ForceUpdateCanvases();
            try { BuildEditor(); } catch (Exception e) { Plugin.Log.LogError("[UI] editor failed: " + e); }
        }

        private static readonly string[] PartHelp = {
            "The main body, armor and cloth.", "Glass, visors and domes.", "Glowing parts, emissive lights and trim.", "Guns, bows, arrows, blades and held items." };
        private static readonly string[] LayerHelp = {
            "Flash and sparks right at the weapon when you fire.", "The bolt, arrow or shot while it flies.",
            "Sparks and explosions where it lands.", "Ground rings, zones and pulses.",
            "Beams, tracers, chains and trails.", "Turrets, mines, shields and walls you place.", "Auras and dash/blink effects around you.",
            "The body or armor of what you place (turrets, mines, pylons, fists).", "The glowing parts: lights, eyes and energy on it." };

        private void Box(float x, float y, float w, float h, string text, Func<Tint> tint, Kind kind, int a, int b, string item, string help, bool wide = false, float fontSize = 15)
        {
            bool selected = selKind == kind && selA == a && (kind != Kind.Layer || selB == b) && (kind != Kind.Item && kind != Kind.Channel || selItem == item);
            var rt = NewRect("box", content);
            Place(rt, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = selected ? BtnSel : BtnBg;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var c = btn.colors;
            c.normalColor = new Color(0.85f, 0.85f, 0.85f); c.highlightedColor = Color.white; c.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            btn.colors = c;
            Frame(rt);

            var sw = NewRect("swatch", rt);
            if (wide) { sw.anchorMin = sw.anchorMax = new Vector2(1, 0.5f); sw.pivot = new Vector2(1, 0.5f); sw.anchoredPosition = new Vector2(-8, 0); sw.sizeDelta = new Vector2(18, 18); }
            else { sw.anchorMin = sw.anchorMax = new Vector2(0.5f, 0); sw.pivot = new Vector2(0.5f, 0); sw.anchoredPosition = new Vector2(0, 8); sw.sizeDelta = new Vector2(w - 24, 14); }
            var swImg = sw.gameObject.AddComponent<Image>(); swImg.raycastTarget = false;
            Action refresh = () => swImg.color = SwatchColor(tint());
            refresh();
            listRefreshers.Add(refresh);

            var t = Label(rt, text, wide ? 10 : 4, wide ? 3 : 6, wide ? w - 40 : w - 8, wide ? h - 6 : h - 30, wide ? 13 : fontSize,
                          selected ? Ink : Accent, wide ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Top);
            t.enableWordWrapping = !wide;

            var trig = rt.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { if (hoverLabel != null) hoverLabel.text = help; });
            trig.triggers.Add(enter);
            var exit = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => { if (hoverLabel != null) hoverLabel.text = ""; });
            trig.triggers.Add(exit);

            btn.onClick.AddListener(() => { selKind = kind; selA = a; selB = b; selItem = item; Rebuild(); });
        }

        private static Color SwatchColor(Tint t) => t.On
            ? Color.HSVToRGB(Mathf.Clamp01(t.Hue / 360f), Mathf.Clamp01(0.85f * (1 + t.Sat / 100f)), Mathf.Clamp01(1f + t.Bright / 100f))
            : new Color(0.22f, 0.25f, 0.29f, 1f);

        private void RefreshList() { foreach (var r in listRefreshers) r(); }

        private TintEntry SelectedEntry(out string title)
        {
            switch (selKind)
            {
                case Kind.Part: title = PartNames[selA]; return profile.Part(selA);
                case Kind.All: title = "ALL ATTACKS"; return profile.AllAttacks;
                case Kind.Channel: { var cd = profile.ChannelById(selItem ?? ""); title = (cd != null ? cd.Label : "EXTRA").ToUpperInvariant(); return profile.Channel(selItem ?? "drones"); }
                case Kind.Skill: title = profile.SkillName(selA).ToUpperInvariant(); return profile.Skill(selA);
                case Kind.Layer: title = profile.SkillName(selA).ToUpperInvariant() + "  •  " + SurvivorProfile.LayerLabels[selB].ToUpperInvariant(); return profile.Layer(selA, selB);
                default: title = ItemFx.DisplayName(selItem ?? "").ToUpperInvariant(); return profile.Item(selItem ?? "none");
            }
        }

        private void BuildEditor()
        {
            var e = SelectedEntry(out string title);
            Divider(content, 34, 444, 592);
            Label(content, title, 34, 454, 420, 30, 22, Accent, TextAlignmentOptions.Left);

            var toggle = MakeButton(content, "OFF", 470, 452, 156, 34, 15, false);
            var toggleBg = (Image)toggle.targetGraphic;
            var toggleText = toggle.GetComponentInChildren<TMP_Text>();

            Bar hueBar = null;
            Action refreshToggle = () =>
            {
                bool on = e.On;
                toggleBg.color = on ? BtnSel : BtnBg;
                if (toggleText != null) { toggleText.text = on ? "CHANGED" : "NOT CHANGED"; toggleText.color = on ? Ink : Accent; }
            };
            Action live = () => { refreshToggle(); RefreshList(); };            // cheap, while dragging
            Action changed = () => { live(); Plugin.OnProfileChanged(); };   // applied to the model on release

            hueBar = SliderRow("HUE", 496, e.Hue, 0, 359, e.DefaultHue, Rainbow(), v => v + "°", changed, () => e.On, live);
            SliderRow("SATURATION", 566, e.Sat, -100, 100, 0, GreyRamp(), v => (v > 0 ? "+" : "") + v + "%", changed, () => e.On, live);
            SliderRow("BRIGHTNESS", 636, e.Bright, -100, 100, 0, DarkRamp(), v => (v > 0 ? "+" : "") + v + "%", changed, () => e.On, live);
            refreshToggle();

            toggle.onClick.AddListener(() =>
            {
                if (e.On) e.Hue.Value = -1;
                else e.Hue.Value = hueBar.Value;
                changed();
                Rebuild();
            });

            // skill entries: what the attack follows when it has no color of its own
            if (selKind == Kind.Skill)
            {
                Label(content, "WHEN NOT CHANGED, FOLLOW", 34, 704, 300, 22, 14, Dim, TextAlignmentOptions.Left);
                for (int i = 0; i < FollowNames.Length; i++)
                {
                    int val = i, slot = selA;
                    MakeButton(content, FollowNames[i], 34 + i * 99, 730, 94, 40, 13, profile.Follow[slot].Value == i)
                        .onClick.AddListener(() => { profile.Follow[slot].Value = val; Plugin.OnProfileChanged(); Rebuild(); });
                }
            }
            else if (selKind == Kind.Layer)
                Label(content, "Overrides the skill's color for just this part of the attack.", 34, 710, 592, 40, 14, Dim, TextAlignmentOptions.TopLeft);
            else if (selKind == Kind.All)
                Label(content, "Skills set to follow ALL use this color for their attacks.", 34, 710, 592, 40, 14, Dim, TextAlignmentOptions.TopLeft);
            else if (selKind == Kind.Item)
                Label(content, "Colors this item's effects (missiles, on-kill, on-hit).", 34, 710, 592, 40, 14, Dim, TextAlignmentOptions.TopLeft);
            else
                Label(content, "Change a slider to switch this part on. Wrong mesh? See MESHES.", 34, 710, 592, 40, 14, Dim, TextAlignmentOptions.TopLeft);
        }

        /// <summary>Simple drag bar (Unity's Slider proved unreliable inside the lobby UI).</summary>
        private class Bar : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IPointerUpHandler
        {
            public RectTransform Track, Handle;
            public int Min, Max, Value;
            public Action<int> OnChange;
            public Action OnRelease;
            public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { if (OnRelease != null) OnRelease(); }
            public void SetValue(int v, bool notify)
            {
                Value = Mathf.Clamp(v, Min, Max);
                float t = Max == Min ? 0f : (float)(Value - Min) / (Max - Min);
                Handle.anchorMin = Handle.anchorMax = new Vector2(t, 0.5f);
                Handle.anchoredPosition = Vector2.zero;
                if (notify && OnChange != null) OnChange(Value);
            }
            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { Drag(e); }
            public void OnDrag(UnityEngine.EventSystems.PointerEventData e) { Drag(e); }
            private void Drag(UnityEngine.EventSystems.PointerEventData e)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(Track, e.position, e.pressEventCamera, out var l))
                {
                    float t = Mathf.InverseLerp(Track.rect.xMin, Track.rect.xMax, l.x);
                    SetValue(Mathf.RoundToInt(Mathf.Lerp(Min, Max, t)), true);
                }
            }
        }

        /// <summary>A labelled bar row bound to a config entry. Dragging a hue bar that is OFF turns it on.</summary>
        private Bar SliderRow(string label, float y, ConfigEntry<int> entry, int min, int max, int fallback,
                              Sprite track, Func<int, string> fmt, Action changed, Func<bool> active, Action live)
        {
            Label(content, label, 34, y, 240, 22, 16, Accent, TextAlignmentOptions.Left);
            var valueText = Label(content, "", 380, y, 246, 22, 16, Accent, TextAlignmentOptions.Right);

            var frame = NewRect("frame", content); Place(frame, 32, y + 26, 596, 30);
            var fi = frame.gameObject.AddComponent<Image>(); fi.color = Outline; fi.raycastTarget = false;
            var tr = NewRect("track", content); Place(tr, 34, y + 28, 592, 26);
            var trackImg = tr.gameObject.AddComponent<Image>();
            trackImg.sprite = track; trackImg.color = Color.white;
            var handle = NewRect("handle", tr);
            handle.sizeDelta = new Vector2(10, 38);
            var hi = handle.gameObject.AddComponent<Image>(); hi.color = Color.white; hi.raycastTarget = false;
            var hf = NewRect("hf", handle); hf.anchorMin = Vector2.zero; hf.anchorMax = Vector2.one;
            hf.offsetMin = new Vector2(-2, -2); hf.offsetMax = new Vector2(2, 2);
            hf.SetAsFirstSibling();
            var hfi = hf.gameObject.AddComponent<Image>(); hfi.color = Ink; hfi.raycastTarget = false;

            bool isHue = min == 0 && max == 359;
            var bar = tr.gameObject.AddComponent<Bar>();
            bar.Track = tr; bar.Handle = handle; bar.Min = min; bar.Max = max;

            Action visuals = () =>
            {
                bool on = active();
                valueText.text = isHue && !on ? "OFF" : fmt(bar.Value);
                valueText.color = on ? Accent : Dim;
                trackImg.color = on ? Color.white : new Color(1, 1, 1, 0.45f);
            };
            bar.OnChange = v => { entry.Value = v; live(); visuals(); };
            bar.OnRelease = () => changed();
            bar.SetValue(isHue && entry.Value < 0 ? fallback : entry.Value, false);
            visuals();
            return bar;
        }

        // ---------------------------------------------------------------- meshes view

        private void BuildMeshesView()
        {
            MakeButton(content, "< BACK", 34, 104, 120, 30, 14, false).onClick.AddListener(() => { meshes = false; Rebuild(); });
            Label(content, "Tap a button to assign that mesh to a part.", 190, 106, 436, 22, 13, Dim, TextAlignmentOptions.Right);

            var model = ModelRecolor.ModelInScene();
            var infos = model != null ? model.baseRendererInfos : null;
            if (infos == null || infos.Length == 0)
            {
                Label(content, "No model found. Pick a survivor in the lobby, or open this from the pause menu in a run.", 34, 150, 592, 60, 16, Dim, TextAlignmentOptions.TopLeft);
                return;
            }

            var seen = new HashSet<string>();
            var rows = new List<CharacterModel.RendererInfo>();
            foreach (var info in infos)
                if (info.renderer != null && seen.Add(info.renderer.name)) rows.Add(info);

            const int perPage = 8;
            int pages = Mathf.Max(1, (rows.Count + perPage - 1) / perPage);
            partsPage = Mathf.Clamp(partsPage, 0, pages - 1);

            for (int i = 0; i < perPage; i++)
            {
                int idx = partsPage * perPage + i;
                if (idx >= rows.Count) break;
                var info = rows[idx];
                string name = info.renderer.name;
                var mat = info.defaultMaterial;
                float y = 138 + i * 76;

                int ov = profile.GetOverride(name);
                var auto = PartClassifier.Classify(info.renderer, mat);
                string state = ov == -2 ? "AUTO" : ov == 9 ? "KEEP" : PartNames[ov];

                var frame = NewRect("rowbg", content); Place(frame, 34, y, 592, 68);
                frame.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.04f);
                Label(content, name, 46, y + 8, 400, 26, 17, Accent, TextAlignmentOptions.Left);
                Label(content, (mat != null ? mat.name : "-") + "  •  auto: " + PartNames[(int)auto], 46, y + 38, 410, 22, 12, Dim, TextAlignmentOptions.Left);

                var btn = MakeButton(content, state, 470, y + 12, 144, 44, 15, ov != -2);
                btn.onClick.AddListener(() =>
                {
                    int next = ov == -2 ? 0 : ov == 0 ? 1 : ov == 1 ? 3 : ov == 3 ? 9 : -2;
                    profile.SetOverride(name, next);
                    Plugin.OnProfileChanged();
                    Rebuild();
                });
            }

            if (pages > 1)
            {
                MakeButton(content, "<", 34, 742, 60, 34, 18, false).onClick.AddListener(() => { partsPage = (partsPage + pages - 1) % pages; Rebuild(); });
                MakeButton(content, ">", 566, 742, 60, 34, 18, false).onClick.AddListener(() => { partsPage = (partsPage + 1) % pages; Rebuild(); });
                Label(content, "PAGE " + (partsPage + 1) + " / " + pages, 100, 746, 460, 26, 15, Dim, TextAlignmentOptions.Center);
            }
        }

        // ------------------------------------------------------------------ game UI integration

        private bool styleDumped, paletteStyled;

        private void RestylePalette()
        {
            if (template == null) return;
            var btn = CloneButton((RectTransform)transform, "PALETTE", 0, 0, 190, 54, 24, false);
            if (btn == null) return;
            var rt = (RectTransform)btn.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero; rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(40, 40); rt.sizeDelta = new Vector2(190, 54);
            btn.onClick.AddListener(() => { if (open) Close(); else Open(); });
            var lab = btn.GetComponentInChildren<TMP_Text>(true);
            if (paletteButton != null) Destroy(paletteButton.gameObject);
            paletteButton = rt; if (lab != null) paletteLabel = lab;
        }

        /// <summary>Borrow the game's own button + panel look, and find the character panel to cover.</summary>
        private void CaptureStyle()
        {
            template = null; leftPanel = null;
            try
            {
                Transform root = null;
                var csc = FindObjectOfType<CharacterSelectController>();
                if (csc != null) root = csc.transform;
                else { var ps = FindObjectOfType<PauseScreenController>(); if (ps != null) root = ps.transform; }
                if (root == null) return;

                Button best = null; int bestScore = -1;
                foreach (var b in root.GetComponentsInChildren<HGButton>(true))
                {
                    if (b.GetComponent<Image>() == null || b.GetComponentInChildren<TMP_Text>(true) == null) continue;
                    if (b.transform.IsChildOf(transform)) continue;
                    string n = b.name.ToLowerInvariant();
                    int score = (n.Contains("back") ? 3 : 0) + (n.Contains("ready") ? 2 : 0) + (n.Contains("button") ? 1 : 0);
                    var rt0 = b.transform as RectTransform;
                    if (rt0 != null && rt0.rect.width > 40 && rt0.rect.width < 700) score += 1;
                    if (score > bestScore) { best = b; bestScore = score; }
                }
                template = best;

                foreach (var t in root.GetComponentsInChildren<RectTransform>(true))
                    if (t.name.IndexOf("LeftHandPanel", StringComparison.OrdinalIgnoreCase) >= 0) { leftPanel = t; break; }

                if (!styleDumped)
                {
                    styleDumped = true;
                    Plugin.Log.LogInfo("[UI] template button: " + (template != null ? template.name : "none") + ", left panel: " + (leftPanel != null ? leftPanel.name : "none"));
                    foreach (Transform c in root)
                        Plugin.Log.LogInfo("[UI] root child: " + c.name);
                    if (leftPanel != null)
                        foreach (Transform c in leftPanel)
                            Plugin.Log.LogInfo("[UI] leftpanel child: " + c.name);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[UI] style capture failed: " + e.Message); }
        }

        /// <summary>Sit exactly over the game's character panel (hiding it while open); fall back to the left edge.</summary>
        private void PlacePanel()
        {
            float scale = 1f;
            try
            {
                if (Plugin.PlaceInGame.Value && leftPanel != null && leftPanel.gameObject.activeInHierarchy && leftPanel.parent is RectTransform parent)
                {
                    // Live INSIDE the game's own canvas, in the slot of its character panel, so it scales, sorts and
                    // behaves like the rest of the selection UI.
                    var c = new Vector3[4];
                    leftPanel.GetWorldCorners(c); // 0 bottom-left, 1 top-left, 2 top-right, 3 bottom-right
                    Vector3 tl = parent.InverseTransformPoint(c[1]), br = parent.InverseTransformPoint(c[3]);
                    float w = br.x - tl.x, h = tl.y - br.y;
                    if (w > 50 && h > 50)
                    {
                        panel.SetParent(parent, false);
                        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
                        panel.pivot = new Vector2(0, 1);
                        panel.anchoredPosition = new Vector2(tl.x - parent.rect.center.x, tl.y - parent.rect.center.y);
                        scale = Mathf.Min(w / 660f, h / 840f);
                        panel.SetAsLastSibling();
                        SetLayer(panel.gameObject, parent.gameObject.layer);

                        leftGroup = leftPanel.GetComponent<CanvasGroup>() ?? leftPanel.gameObject.AddComponent<CanvasGroup>();
                        leftAlpha = leftGroup.alpha;
                        leftGroup.alpha = 0f; leftGroup.blocksRaycasts = false; leftGroup.interactable = false;

                        var src = leftPanel.GetComponent<Image>();
                        var dst = panel.GetComponent<Image>();
                        if (src != null && src.sprite != null && dst != null) { dst.sprite = src.sprite; dst.type = src.type; dst.color = new Color(src.color.r, src.color.g, src.color.b, Mathf.Max(0.97f, src.color.a)); }
                        panel.localScale = new Vector3(scale, scale, 1f);
                        Plugin.Log.LogInfo("[UI] armory placed inside " + parent.name + " over " + leftPanel.name + " scale " + scale.ToString("0.00"));
                        return;
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[UI] place failed: " + e.Message); }
            // fallback: our own overlay at the left edge
            panel.anchorMin = panel.anchorMax = new Vector2(0, 1);
            panel.pivot = new Vector2(0, 1);
            panel.anchoredPosition = new Vector2(30, -20);
            panel.localScale = new Vector3(scale, scale, 1f);
        }

        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform c in go.transform) SetLayer(c.gameObject, layer); }

        private static readonly HashSet<string> KeepTypes = new HashSet<string>
            { "HGButton", "MPButton", "Canvas", "RefreshCanvasDrawOrder", "CanvasGroup", "Button", "ButtonSkinController", "MPEventSystemLocator", "Image", "CanvasRenderer", "HGTextMeshProUGUI", "TextMeshProUGUI", "LayoutElement", "RectTransform", "Transform" };

        /// <summary>A button cloned from the game's own, so it has the exact same look. Null if no template.</summary>
        private Button CloneButton(RectTransform parent, string text, float x, float y, float w, float h, float size, bool selected)
        {
            if (template == null || !Plugin.GameStyle.Value) return null;
            try
            {
                var go = Instantiate(template.gameObject, parent, false);
                go.name = "btn_" + text;
                go.SetActive(true);
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                    if (c != null && !KeepTypes.Contains(c.GetType().Name)) Destroy(c);
                var rt = (RectTransform)go.transform;
                Place(rt, x, y, w, h);
                var btn = go.GetComponent<Button>();
                if (btn == null) { Destroy(go); return null; }
                btn.onClick = new Button.ButtonClickedEvent();
                btn.interactable = true;
                TMP_Text label = go.GetComponentInChildren<TMP_Text>(true);
                if (label != null)
                {
                    label.text = text; label.fontSize = size; label.alignment = TextAlignmentOptions.Center;
                    label.enableWordWrapping = false; label.overflowMode = TextOverflowModes.Ellipsis;
                    var lr = label.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = new Vector2(4, 0); lr.offsetMax = new Vector2(-4, 0);
                }
                if (selected) { var f = NewRect("sel", rt); f.anchorMin = Vector2.zero; f.anchorMax = Vector2.one; f.offsetMin = f.offsetMax = Vector2.zero; Frame(f, Accent, 3); }
                return btn;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[UI] clone button failed: " + e.Message); return null; }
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

        private static Sprite Ramp(Color a, Color b)
        {
            var t = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 64; i++) t.SetPixel(i, 0, Color.Lerp(a, b, i / 63f));
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, 64, 1), new Vector2(0.5f, 0.5f));
        }
        private Sprite GreyRamp() => greyRamp != null ? greyRamp : (greyRamp = Ramp(new Color(0.45f, 0.45f, 0.45f), new Color(0.3f, 0.75f, 1f)));
        private Sprite DarkRamp() => darkRamp != null ? darkRamp : (darkRamp = Ramp(new Color(0.05f, 0.05f, 0.06f), new Color(0.95f, 0.97f, 1f)));

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer; // must match the game's UI layer or its UI camera will not draw it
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

        private static void Frame(RectTransform rt) { Frame(rt, Outline, 2); }

        private static void Frame(RectTransform rt, Color color, float thick)
        {
            Edge(rt, "t", 0, 1, true, color, thick);
            Edge(rt, "b", 0, 0, true, color, thick);
            Edge(rt, "l", 0, 0, false, color, thick);
            Edge(rt, "r", 1, 0, false, color, thick);
        }

        private static void Edge(RectTransform parent, string n, float ax, float ay, bool horizontal, Color color, float thick)
        {
            var e = NewRect("edge_" + n, parent);
            if (horizontal)
            {
                e.anchorMin = new Vector2(0, ay); e.anchorMax = new Vector2(1, ay);
                e.pivot = new Vector2(0.5f, ay); e.sizeDelta = new Vector2(0, thick);
            }
            else
            {
                e.anchorMin = new Vector2(ax, 0); e.anchorMax = new Vector2(ax, 1);
                e.pivot = new Vector2(ax, 0.5f); e.sizeDelta = new Vector2(thick, 0);
            }
            e.anchoredPosition = Vector2.zero;
            var img = e.gameObject.AddComponent<Image>();
            img.color = color; img.raycastTarget = false;
        }

        private static void Divider(RectTransform parent, float x, float y, float w)
        {
            var d = NewRect("divider", parent); Place(d, x, y, w, 2);
            var img = d.gameObject.AddComponent<Image>(); img.color = Outline; img.raycastTarget = false;
        }

        private TMP_Text Label(RectTransform parent, string text, float x, float y, float w, float h,
                               float size, Color color, TextAlignmentOptions align, float padX = 0)
        {
            var rt = NewRect("label", parent);
            Place(rt, x + padX, y, w, h);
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
            c.normalColor = new Color(0.85f, 0.85f, 0.85f); c.highlightedColor = Color.white; c.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            b.colors = c;
            b.onClick.AddListener(onClick);
        }

        private Button MakeButton(RectTransform parent, string text, float x, float y, float w, float h, float size, bool selected)
        {
            var cl = CloneButton(parent, text, x, y, w, h, size, selected);
            if (cl != null) return cl;
            var rt = NewRect("btn_" + text, parent);
            Place(rt, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = selected ? BtnSel : BtnBg;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var c = b.colors;
            c.normalColor = new Color(0.85f, 0.85f, 0.85f); c.highlightedColor = Color.white; c.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            b.colors = c;
            Frame(rt);
            Label(rt, text, 0, 0, w, h, size, selected ? Ink : Accent, TextAlignmentOptions.Center);
            return b;
        }
    }
}

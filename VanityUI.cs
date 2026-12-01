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
        private static readonly Color PanelBg = new Color(0.05f, 0.06f, 0.07f, 0.42f);
        private static readonly Color Outline = new Color(0.82f, 0.84f, 0.87f, 0.60f);
        private static readonly Color Accent = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color Dim = new Color(0.68f, 0.71f, 0.75f, 1f);
        private static readonly Color BtnBg = new Color(0.10f, 0.11f, 0.13f, 0.55f);
        private static readonly Color BtnSel = new Color(0.88f, 0.90f, 0.93f, 0.92f);
        private static readonly Color Ink = new Color(0.07f, 0.08f, 0.10f, 1f);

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
                    if (meProf != null && meProf.Display == "Void Fiend")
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
                if (menu) { try { TryAddTab(); } catch (Exception te) { LogOnce("tab", te); } }
                else gameTab = null;
                if (!menu) paletteStyled = false;
                paletteButton.gameObject.SetActive(menu && (Plugin.External.Value || (Plugin.ShowPalette.Value && (gameTab == null || open))));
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
            if (paletteLabel != null) paletteLabel.text = "ARMORY";
            panel.gameObject.SetActive(true);
            Rebuild();
            paletteButton.SetAsLastSibling();
        }

        private void Close()
        {
            open = false;
            if (paletteLabel != null) paletteLabel.text = "PALETTE";
            if (panel != null) panel.gameObject.SetActive(false);
            RestoreHidden();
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
            panel.sizeDelta = new Vector2(PanelW, 840);
            panel.gameObject.AddComponent<Image>().color = new Color(0.05f, 0.06f, 0.07f, 0.80f);
            Frame(panel);
            var stripe = NewRect("stripe", panel); Place(stripe, 0, 0, 6, 840); stripe.gameObject.AddComponent<Image>().color = Accent;
            content = NewRect("content", panel);
            Place(content, 0, 0, PanelW, 840);
        }

        // ------------------------------------------------------------------ dynamic content

        private void Rebuild()
        {
            RowW = Mathf.Round((PanelW - 68f) * (PanelW > 700 ? 0.50f : 0.516f));
            PX = 34f + RowW + 18f; PW = PanelW - 34f - PX; WS = Mathf.Clamp(PW - 50f, 140f, 260f);
            scroll = null;
            listRefreshers.Clear();
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);

            Label(content, "ARMORY", 34, 18, 300, 44, 36, Accent, TextAlignmentOptions.Left);
            Label(content, profile.Display.ToUpperInvariant(), 34, 58, 300, 24, 18, Dim, TextAlignmentOptions.Left);
            string[] tabs = { "APPEARANCE", "SKILLS", "EXTRAS" };
            for (int i = 0; i < 3; i++)
            {
                int v = i;
                MakeButton(content, tabs[i], 200 + i * 142, 24, 136, 40, 14, view == i).onClick.AddListener(() =>
                {
                    view = v; meshes = false;
                    selKind = v == 0 ? Kind.Part : v == 1 ? Kind.All : Kind.Item; selItem = null; selA = 0; selB = 0;
                    Rebuild();
                });
            }
            if (profile.Display == "Void Fiend")
            {
                MakeButton(content, "NORMAL FORM", 200, 66, 150, 26, 13, !profile.AltForm).onClick.AddListener(() => { profile.AltForm = false; Plugin.OnProfileChanged(); Rebuild(); });
                MakeButton(content, "CORRUPTED FORM", 358, 66, 168, 26, 13, profile.AltForm).onClick.AddListener(() => { profile.AltForm = true; Plugin.OnProfileChanged(); Rebuild(); });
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

        private const float RowX = 34, ListTop = 104;
        private static float RowH = 50, RowPitch = 55;
        private static float PanelW = 660f, RowW = 340f;

        private void BuildColorsViewInner()
        {
            float y = ListTop;
            hoverLabel = null;
            RowH = view == 2 ? 36f : 50f; RowPitch = view == 2 ? 41f : 55f;
            if (profile.AltForm && profile.Display == "Void Fiend" && view != 2)
            {
                selKind = Kind.Part; selA = 0; selB = 0; selItem = null;
                Row(y, "CORRUPTED FORM", "One color for the whole form and its skills.", () => profile.Part(0).Value, Kind.Part, 0, 0, null, "C", false);
            }
            else if (view == 0)
            {
                bool any = profile.Present[0] || profile.Present[1] || profile.Present[2] || profile.Present[3];
                for (int i = 0; i < 4; i++)
                {
                    if (any && !profile.Present[i]) continue;
                    int idx = i;
                    Row(y, PartNames[i], PartHelp[i], () => profile.Part(idx).Value, Kind.Part, idx, 0, null, PartNames[i].Substring(0, 1), false); y += RowPitch;
                }
                if (profile.Display == "Void Fiend")
                {
                    Row(y, "BLACK HOLE", "The void in its hand and its blasts.", () => profile.Channel("hand").Value, Kind.Channel, 0, 0, "hand", "B", false); y += RowPitch;
                }
                var mb = MakeButton(content, "MESHES", RowX, y + 8, 150, 36, 14, false);
                mb.onClick.AddListener(() => { meshes = true; Rebuild(); });
                Label(content, "Wrong piece colored? Assign by hand.", RowX + 158, y + 12, 190, 30, 11, Dim, TextAlignmentOptions.Left);
            }
            else if (view == 1)
            {
                Row(y, "ALL ATTACKS", "Every attack that follows ALL.", () => profile.AllAttacks.Value, Kind.All, 0, 0, null, "*", false); y += RowPitch;
                for (int s0 = 0; s0 < 4; s0++)
                {
                    int slot = s0;
                    Row(y, profile.SkillName(s0).ToUpperInvariant(), SurvivorProfile.SlotShort[s0] + " skill", () => profile.Skill(slot).Value, Kind.Skill, slot, 0, null, (s0 + 1).ToString(), false); y += RowPitch;
                    if ((selKind == Kind.Skill || selKind == Kind.Layer) && selA == slot)
                    {
                        foreach (int layer in profile.AllowedLayers(slot))
                        {
                            int ly = layer;
                            Row(y, SurvivorProfile.LayerLabels[ly].ToUpperInvariant(), LayerHelp[ly], () => profile.Layer(slot, ly).Value, Kind.Layer, slot, ly, null, "", true); y += RowPitch;
                        }
                    }
                }
            }
            else
            {
                if (!((selKind == Kind.Channel || selKind == Kind.Item) && selItem != null))
                {
                    var ch0 = profile.Channels();
                    if (ch0.Count > 0) { selKind = Kind.Channel; selItem = ch0[0].Id; }
                    else { var o0 = ItemFx.OwnedWithEffects(Plugin.LocalBody()); if (o0.Count > 0) { selKind = Kind.Item; selItem = o0[0]; } }
                }
                int rows = 0;
                foreach (var def0 in profile.Channels())
                {
                    var def = def0;
                    Row(y, def.Label.ToUpperInvariant(), "Effects and models that match.", () => profile.Channel(def.Id).Value, Kind.Channel, 0, 0, def.Id, def.Label.Substring(0, 1), false); y += RowPitch;
                    if (++rows >= 6) break;
                }
                foreach (var fx in ItemFx.Fixed)
                {
                    if (rows >= 16) break;
                    string fk = fx.key;
                    Row(y, fx.label.ToUpperInvariant(), fk.StartsWith("fx_") ? "Buff and shield effects." : "Item effects.", () => profile.Item(fk).Value, Kind.Item, 0, 0, fk, fx.label.Substring(0, 1), false); y += RowPitch; rows++;
                }
                var owned = ItemFx.OwnedWithEffects(Plugin.LocalBody());
                owned.RemoveAll(x => ItemFx.IsFixed(x));
                foreach (var name in owned)
                {
                    if (rows >= 16) break;
                    string it = name;
                    Row(y, ItemFx.DisplayName(it).ToUpperInvariant(), "Item effects.", () => profile.Item(it).Value, Kind.Item, 0, 0, it, ItemFx.DisplayName(it).Substring(0, 1), false); y += RowPitch; rows++;
                }
            }
            Canvas.ForceUpdateCanvases();
            try { BuildEditor(); } catch (Exception e) { Plugin.Log.LogError("[UI] editor failed: " + e); }
        }

        private static Sprite circle;
        private static Sprite CircleSprite()
        {
            if (circle != null) return circle;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - n / 2f + 0.5f) * (x - n / 2f + 0.5f) + (y - n / 2f + 0.5f) * (y - n / 2f + 0.5f));
                float a = Mathf.Clamp01(n / 2f - d);
                px[y * n + x] = new Color(1, 1, 1, a);
            }
            tex.SetPixels32(px); tex.Apply();
            return circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        private static Sprite wheel;
        private static Sprite WheelSprite()
        {
            if (wheel != null) return wheel;
            const int n = 192;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float R = n / 2f;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float dx = x - R + 0.5f, dy = y - R + 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(R - d);
                float hue = Mathf.Repeat(90f - Mathf.Atan2(dy, dx) * Mathf.Rad2Deg, 360f) / 360f;
                var c = Color.HSVToRGB(hue, Mathf.Clamp01(d / R), 1f); c.a = a;
                px[y * n + x] = c;
            }
            tex.SetPixels32(px); tex.Apply();
            return wheel = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        /// <summary>One list row: icon tile, name and description, color circle (see the layout sketch).</summary>
        private void Row(float y, string name, string desc, Func<Tint> tint, Kind kind, int a, int b, string item, string glyph, bool indent)
        {
            bool selected = selKind == kind && selA == a && (kind != Kind.Layer || selB == b) && ((kind != Kind.Item && kind != Kind.Channel) || selItem == item);
            float x = RowX + (indent ? 22 : 0), w = RowW - (indent ? 22 : 0);
            var rt = NewRect("row", content);
            Place(rt, x, y, w, RowH);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = selected ? BtnSel : BtnBg;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var cs = btn.colors;
            cs.normalColor = new Color(0.85f, 0.85f, 0.85f); cs.highlightedColor = Color.white; cs.pressedColor = new Color(0.65f, 0.65f, 0.65f);
            btn.colors = cs;
            Frame(rt);

            var tile = NewRect("icon", rt); Place(tile, 0, 0, RowH, RowH);
            Frame(tile);
            if (!string.IsNullOrEmpty(glyph)) Label(tile, glyph, 0, 6, RowH, RowH - 12, 22, selected ? Ink : Accent, TextAlignmentOptions.Center);
            if (RowH < 44f)
                Label(rt, name, RowH + 8, 0, w - RowH - 62, RowH, 13, selected ? Ink : Accent, TextAlignmentOptions.MidlineLeft);
            else
            {
                Label(rt, name, RowH + 8, 3, w - RowH - 62, 22, 14, selected ? Ink : Accent, TextAlignmentOptions.Left);
                var dl = Label(rt, desc, RowH + 8, 24, w - RowH - 62, 24, 10, selected ? Ink : Dim, TextAlignmentOptions.TopLeft);
                dl.enableWordWrapping = true; dl.overflowMode = TextOverflowModes.Ellipsis;
            }

            var ring = NewRect("ring", rt);
            ring.anchorMin = ring.anchorMax = new Vector2(1, 0.5f); ring.pivot = new Vector2(1, 0.5f);
            ring.anchoredPosition = new Vector2(-8, 0); ring.sizeDelta = new Vector2(RowH < 44f ? 26 : 36, RowH < 44f ? 26 : 36);
            var ri = ring.gameObject.AddComponent<Image>(); ri.sprite = CircleSprite(); ri.color = Outline; ri.raycastTarget = false;
            var sw = NewRect("color", ring);
            sw.anchorMin = Vector2.zero; sw.anchorMax = Vector2.one; sw.offsetMin = new Vector2(3, 3); sw.offsetMax = new Vector2(-3, -3);
            var swImg = sw.gameObject.AddComponent<Image>(); swImg.sprite = CircleSprite(); swImg.raycastTarget = false;
            Action refresh = () => swImg.color = SwatchColor(tint());
            refresh();
            listRefreshers.Add(refresh);

            btn.onClick.AddListener(() => { selKind = kind; selA = a; selB = b; selItem = item; Rebuild(); });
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

        // right column: color wheel with saturation and brightness bars (see the layout sketch)
        private static string copied;
        private static float PX = 392, PW = 234, WS = 170;

        private void BuildEditor()
        {
            var e = SelectedEntry(out string title);
            var v = NewRect("pickerDivider", content); Place(v, PX - 8, ListTop, 2, 640); v.gameObject.AddComponent<Image>().color = Outline;
            var tl = Label(content, title, PX, ListTop - 2, PW, 26, 16, Accent, TextAlignmentOptions.Left);
            tl.overflowMode = TextOverflowModes.Ellipsis; tl.enableWordWrapping = false;

            var toggle = MakeButton(content, "NOT CHANGED", PX, ListTop + WS + 78, PW, 34, 14, false);
            var toggleBg = (Image)toggle.targetGraphic;
            var toggleText = toggle.GetComponentInChildren<TMP_Text>();
            var hueText = Label(content, "", PX, ListTop + WS + 44, PW, 24, 14, Accent, TextAlignmentOptions.Center);

            Action refreshToggle = () =>
            {
                bool on = e.On;
                toggleBg.color = on ? BtnSel : BtnBg;
                if (toggleText != null) { toggleText.text = on ? "CHANGED" : "NOT CHANGED"; toggleText.color = on ? Ink : Accent; }
            };
            Action live = () => { refreshToggle(); RefreshList(); };
            Action changed = () => { live(); Plugin.OnProfileChanged(); };

            // hue wheel
            var wr = NewRect("wheel", content); Place(wr, PX, ListTop + 34, WS, WS);
            var wi = wr.gameObject.AddComponent<Image>(); wi.sprite = WheelSprite();
            var mk = NewRect("mark", wr); mk.anchorMin = mk.anchorMax = new Vector2(0.5f, 0.5f); mk.sizeDelta = new Vector2(16, 16);
            var mki = mk.gameObject.AddComponent<Image>(); mki.sprite = CircleSprite(); mki.color = Color.white; mki.raycastTarget = false;
            var mkIn = NewRect("in", mk); mkIn.anchorMin = Vector2.zero; mkIn.anchorMax = Vector2.one; mkIn.offsetMin = new Vector2(3, 3); mkIn.offsetMax = new Vector2(-3, -3);
            var mkInImg = mkIn.gameObject.AddComponent<Image>(); mkInImg.sprite = CircleSprite(); mkInImg.raycastTarget = false;
            var wheelComp = wr.gameObject.AddComponent<HueWheel>();
            wheelComp.Rect = wr; wheelComp.Mark = mk;
            Action wheelVisuals = () =>
            {
                bool on = e.On;
                int hue = e.Hue.Value < 0 ? e.DefaultHue : e.Hue.Value;
                float sat01 = Mathf.Clamp01((e.Sat.Value + 100f) / 200f);
                float ang = (90f - hue) * Mathf.Deg2Rad, rad = WS / 2f * sat01;
                mk.anchoredPosition = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
                mkInImg.color = Color.HSVToRGB(hue / 360f, sat01, 1f);
                wi.color = on ? Color.white : new Color(1, 1, 1, 0.5f);
                hueText.text = on ? "HUE " + hue + "\u00b0   SAT " + (e.Sat.Value > 0 ? "+" : "") + e.Sat.Value : "OFF";
                hueText.color = on ? Accent : Dim;
            };
            wheelComp.OnChange = (h, s) => { e.Hue.Value = h; e.Sat.Value = s; live(); wheelVisuals(); };
            wheelComp.OnRelease = () => changed();
            wheelVisuals();

            // saturation and brightness: tall bars beside the wheel

            VBar("BRI", PX + WS + 14, e.Bright, DarkRamp(), live, changed, () => e.On);
            refreshToggle();
            toggle.onClick.AddListener(() =>
            {
                if (e.On) e.Hue.Value = -1; else e.Hue.Value = e.DefaultHue;
                changed();
                Rebuild();
            });

            // copy / paste a color (also goes through the system clipboard as "hue,sat,bright")
            float cy = ListTop + WS + 78 + 40;
            MakeButton(content, "COPY", PX, cy, PW / 2 - 3, 32, 14, false).onClick.AddListener(() =>
            {
                int hh = e.Hue.Value < 0 ? e.DefaultHue : e.Hue.Value;
                string s = hh + "," + e.Sat.Value + "," + e.Bright.Value;
                try { GUIUtility.systemCopyBuffer = s; } catch { }
                copied = s;
            });
            MakeButton(content, "PASTE", PX + PW / 2 + 3, cy, PW / 2 - 3, 32, 14, false).onClick.AddListener(() =>
            {
                string s = copied;
                try { var sys = GUIUtility.systemCopyBuffer; if (!string.IsNullOrEmpty(sys) && sys.Split(',').Length == 3) s = sys; } catch { }
                if (string.IsNullOrEmpty(s)) return;
                var parts = s.Split(',');
                if (parts.Length != 3 || !int.TryParse(parts[0].Trim(), out int ph) || !int.TryParse(parts[1].Trim(), out int ps) || !int.TryParse(parts[2].Trim(), out int pb)) return;
                e.Hue.Value = Mathf.Clamp(ph, 0, 359); e.Sat.Value = Mathf.Clamp(ps, -100, 100); e.Bright.Value = Mathf.Clamp(pb, -100, 100);
                changed();
                Rebuild();
            });

            string help = selKind == Kind.Skill ? "Colors the whole attack. Open its parts below to color them separately; parts without a color follow it."
                : selKind == Kind.Layer ? "Overrides the attack's color for just this part."
                : selKind == Kind.All ? "Skills set to follow ALL use this color."
                : selKind == Kind.Item ? "Colors this item's effects (missiles, on-kill, on-hit)."
                : selKind == Kind.Channel ? "Colors everything of this kind: effects and models."
                : "Drag the wheel to pick a color. Wrong piece? See MESHES.";
            Label(content, help, PX, ListTop + WS + 166, PW, 120, 13, Dim, TextAlignmentOptions.TopLeft);
        }

        /// <summary>Tall bar bound to a config entry (-100..100, bottom to top).</summary>
        private void VBar(string label, float x, ConfigEntry<int> entry, Sprite ramp, Action live, Action changed, Func<bool> active)
        {
            float len = WS; const float wd = 22;
            var fr = NewRect("vframe", content); Place(fr, x - 2, ListTop + 32, wd + 4, len + 4); fr.gameObject.AddComponent<Image>().color = Outline;
            var tr = NewRect("vtrack", content); Place(tr, x, ListTop + 34, wd, len);
            var vis = NewRect("vis", tr); vis.anchorMin = vis.anchorMax = new Vector2(0.5f, 0.5f); vis.sizeDelta = new Vector2(len, wd); vis.localRotation = Quaternion.Euler(0, 0, 90);
            var vi = vis.gameObject.AddComponent<Image>(); vi.sprite = ramp; vi.raycastTarget = false;
            var hit = tr.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0.01f);
            var handle = NewRect("handle", tr); handle.sizeDelta = new Vector2(wd + 8, 8);
            var hi = handle.gameObject.AddComponent<Image>(); hi.color = Color.white; hi.raycastTarget = false;
            var bar = tr.gameObject.AddComponent<Bar>();
            bar.Track = tr; bar.Handle = handle; bar.Min = -100; bar.Max = 100; bar.Vertical = true;
            var vt = Label(content, "", x - 10, ListTop + 34 + len + 4, wd + 20, 18, 11, Accent, TextAlignmentOptions.Center);
            Action vis2 = () => { vt.text = label + "\n" + (bar.Value > 0 ? "+" : "") + bar.Value; vi.color = active() ? Color.white : new Color(1, 1, 1, 0.5f); };
            bar.OnChange = val => { entry.Value = val; live(); vis2(); };
            bar.OnRelease = () => changed();
            bar.SetValue(entry.Value, false);
            vis2();
        }

        private class HueWheel : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IPointerUpHandler
        {
            public RectTransform Rect, Mark;
            public Action<int, int> OnChange;
            public Action OnRelease;
            public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { if (OnRelease != null) OnRelease(); }
            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { Pick(e); }
            public void OnDrag(UnityEngine.EventSystems.PointerEventData e) { Pick(e); }
            private void Pick(UnityEngine.EventSystems.PointerEventData e)
            {
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Rect, e.position, e.pressEventCamera, out var l)) return;
                l -= Rect.rect.center; // the rect pivots at its corner, the wheel is centered
                float hue = Mathf.Repeat(90f - Mathf.Atan2(l.y, l.x) * Mathf.Rad2Deg, 360f);
                float r = Mathf.Clamp01(l.magnitude / Mathf.Max(1f, Rect.rect.width / 2f));
                if (OnChange != null) OnChange(Mathf.Clamp(Mathf.RoundToInt(hue), 0, 359), Mathf.Clamp(Mathf.RoundToInt(r * 200f - 100f), -100, 100));
            }
        }

        /// <summary>Simple drag bar (Unity's Slider proved unreliable inside the lobby UI).</summary>
        private class Bar : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IPointerUpHandler
        {
            public RectTransform Track, Handle;
            public int Min, Max, Value;
            public bool Vertical;
            public Action<int> OnChange;
            public Action OnRelease;
            public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { if (OnRelease != null) OnRelease(); }
            public void SetValue(int v, bool notify)
            {
                Value = Mathf.Clamp(v, Min, Max);
                float t = Max == Min ? 0f : (float)(Value - Min) / (Max - Min);
                Handle.anchorMin = Handle.anchorMax = Vertical ? new Vector2(0.5f, t) : new Vector2(t, 0.5f);
                Handle.anchoredPosition = Vector2.zero;
                if (notify && OnChange != null) OnChange(Value);
            }
            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { Drag(e); }
            public void OnDrag(UnityEngine.EventSystems.PointerEventData e) { Drag(e); }
            private void Drag(UnityEngine.EventSystems.PointerEventData e)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(Track, e.position, e.pressEventCamera, out var l))
                {
                    float t = Vertical ? Mathf.InverseLerp(Track.rect.yMin, Track.rect.yMax, l.y) : Mathf.InverseLerp(Track.rect.xMin, Track.rect.xMax, l.x);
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

        private Button gameTab;
        private bool treeDumped;

        /// <summary>Adds an ARMORY tab to the right of the game's own tab row (Overview / Loadout) in the lobby.</summary>
        private void TryAddTab()
        {
            if (gameTab != null || Plugin.External.Value) return;
            var csc = FindObjectOfType<CharacterSelectController>();
            if (csc == null) return;
            HGButton loadout = null;
            foreach (var b in csc.GetComponentsInChildren<HGButton>(true))
            {
                if (b.transform.IsChildOf(transform)) continue;
                var tx = b.GetComponentInChildren<TMP_Text>(true);
                string s = ((tx != null ? tx.text : "") + " " + b.name).ToLowerInvariant();
                if (s.Contains("loadout")) { loadout = b; break; }
            }
            if (!treeDumped)
            {
                treeDumped = true;
                foreach (var t in csc.GetComponentsInChildren<RectTransform>(true))
                {
                    int d = 0; for (var p = t; p != csc.transform && p != null; p = p.parent as RectTransform) d++;
                    var hb = t.GetComponent<HGButton>();
                    if (d <= 5 && (hb != null || d <= 3)) Plugin.Log.LogInfo("[UI] tree " + new string(' ', d) + t.name + (hb != null ? " [HGButton '" + (t.GetComponentInChildren<TMP_Text>(true) != null ? t.GetComponentInChildren<TMP_Text>(true).text : "") + "']" : ""));
                }
                Plugin.Log.LogInfo("[UI] loadout tab: " + (loadout != null ? loadout.name : "not found"));
            }
            if (loadout == null || !loadout.gameObject.activeInHierarchy) return;

            var src = (RectTransform)loadout.transform;
            var go = Instantiate(loadout.gameObject, src.parent, false);
            go.name = "ArmoryTab";
            foreach (var c in go.GetComponentsInChildren<Component>(true))
                if (c != null && !KeepTypes.Contains(c.GetType().Name)) Destroy(c);
            var btn = go.GetComponent<Button>();
            if (btn == null) { Destroy(go); return; }
            btn.onClick = new Button.ButtonClickedEvent();
            btn.interactable = true;
            var lab = go.GetComponentInChildren<TMP_Text>(true);
            if (lab != null) lab.text = "ARMORY";
            var rt = (RectTransform)go.transform;
            go.transform.SetSiblingIndex(src.GetSiblingIndex() + 1);
            if (src.parent.GetComponent<LayoutGroup>() == null)
                rt.anchoredPosition = src.anchoredPosition + new Vector2((src.rect.width + 6f) * (src.lossyScale.x != 0 ? 1f : 1f), 0f);
            btn.onClick.AddListener(() => { if (!open) Open(); });
            // the game's other tabs bring its pages back
            foreach (Transform sib in src.parent)
            {
                var other = sib.GetComponent<HGButton>();
                if (other != null && other.gameObject != go) other.onClick.AddListener(() => { if (open) Close(); });
            }
            gameTab = btn;
            Plugin.Log.LogInfo("[UI] ARMORY tab added next to " + loadout.name);
        }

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
            PanelW = 660f; panel.sizeDelta = new Vector2(660f, 840f);
            { var cr1 = content as RectTransform; if (cr1 != null) Place(cr1, 0, 0, 660, 840); }
            try
            {
                if (!Plugin.External.Value && Plugin.PlaceInGame.Value && leftPanel != null && leftPanel.gameObject.activeInHierarchy && gameTab != null)
                {
                    // Fill the game's character-details page: keep its tab row (Overview / Skills / Loadout / Armory)
                    // and swap only the page below it for the armory. Works in the panel's own space (it is tilted in 3D).
                    RectTransform info = null;
                    foreach (Transform c in leftPanel)
                        if (c.name.StartsWith("SurvivorInfoPanel") && c.gameObject.activeSelf && c is RectTransform r0) { info = r0; break; }
                    if (info != null && gameTab.transform.IsChildOf(info))
                    {
                        RestoreHidden();
                        var chain = new HashSet<Transform>();
                        for (var t = gameTab.transform; t != null && t != info; t = t.parent) chain.Add(t);
                        // lowest edge of the tab row, in the info panel's own space
                        var tc = new Vector3[4];
                        ((RectTransform)gameTab.transform).GetWorldCorners(tc);
                        float tabBottom = Mathf.Min(info.InverseTransformPoint(tc[0]).y, info.InverseTransformPoint(tc[1]).y);
                        for (var node = (Transform)info; node != null; )
                        {
                            Transform next = null;
                            foreach (Transform c in node)
                            {
                                if (chain.Contains(c)) { next = c; continue; }
                                if (!c.gameObject.activeSelf || c == panel) continue;
                                var cr = c as RectTransform;
                                float cy = cr != null ? info.InverseTransformPoint(cr.TransformPoint(cr.rect.center)).y : 0f;
                                if (cy < tabBottom) HidePage(c.gameObject);
                            }
                            node = next != null && next != gameTab.transform ? next : null;
                        }
                        float w = info.rect.width, h = tabBottom - info.rect.yMin - 6f;
                        if (w > 50 && h > 50)
                        {
                            panel.SetParent(info, false);
                            var le = panel.GetComponent<LayoutElement>() ?? panel.gameObject.AddComponent<LayoutElement>();
                            le.ignoreLayout = true;
                            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
                            panel.pivot = new Vector2(0.5f, 1f);
                            scale = h / 840f;
                            PanelW = Mathf.Clamp(w / scale, 660f, 1000f);
                            if (w / scale < 660f) scale = w / 660f;
                            panel.sizeDelta = new Vector2(PanelW, 840f);
                            var cr0 = content as RectTransform; if (cr0 != null) Place(cr0, 0, 0, PanelW, 840);
                            panel.anchoredPosition = new Vector2(0f, tabBottom - info.rect.center.y - 4f);
                            panel.localScale = new Vector3(scale, scale, 1f);
                            panel.SetAsLastSibling();
                            SetLayer(panel.gameObject, info.gameObject.layer);
                            var dst = panel.GetComponent<Image>();
                            if (dst != null) dst.color = PanelBg;
                            Plugin.Log.LogInfo("[UI] armory flipped into " + info.name + " under the tab row, scale " + scale.ToString("0.00") + ", hid " + hiddenInfo.Count);
                            return;
                        }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[UI] place failed: " + e.Message); }
            // fallback: our own overlay at the left edge
            panel.SetParent(transform, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0, 1);
            panel.pivot = new Vector2(0, 1);
            float px = 30f;
            try
            {
                // sit to the right of the character selector
                var cv = GetComponent<Canvas>();
                float sf = cv != null && cv.scaleFactor > 0 ? cv.scaleFactor : 1f;
                if (leftPanel != null)
                {
                    var c = new Vector3[4];
                    leftPanel.GetWorldCorners(c);
                    var sp = RectTransformUtility.WorldToScreenPoint(null, c[2]);
                    px = sp.x / sf + 16f;
                }
                float maxX = Screen.width / sf - 660f * scale - 10f;
                px = Mathf.Clamp(px, 10f, Mathf.Max(10f, maxX));
            }
            catch { }
            panel.anchoredPosition = new Vector2(px, -20);
            panel.localScale = new Vector3(scale, scale, 1f);
        }

        private class Hidden { public CanvasGroup G; public float A; public bool B, Added; }
        private readonly List<Hidden> hiddenInfo = new List<Hidden>();
        // hide a page without deactivating it, so the game's layout around it does not reshuffle
        private void HidePage(GameObject go)
        {
            var g = go.GetComponent<CanvasGroup>(); bool added = false;
            if (g == null) { g = go.AddComponent<CanvasGroup>(); added = true; }
            hiddenInfo.Add(new Hidden { G = g, A = g.alpha, B = g.blocksRaycasts, Added = added });
            g.alpha = 0f; g.blocksRaycasts = false;
        }
        private void RestoreHidden()
        {
            foreach (var h in hiddenInfo)
            {
                if (h.G == null) continue;
                h.G.alpha = h.A; h.G.blocksRaycasts = h.B;
                if (h.Added) Destroy(h.G);
            }
            hiddenInfo.Clear();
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

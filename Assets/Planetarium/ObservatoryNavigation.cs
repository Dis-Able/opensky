using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Planetarium
{
    internal sealed partial class ObservatoryPanel
    {
        private PanelMotion skySettingsMotion;
        private PanelMotion landscapeMotion;
        private PanelMotion cultureMotion;
        private PanelMotion guideMotion;
        private PanelMotion exitMotion;
        private TextMeshProUGUI cultureValue;
        private Image compassDial;
        private Sprite dialSprite;
        private Texture2D iconAtlas;
        private Sprite[] toolbarIcons;

        private bool HasToolbar(Page current) => current is Page.Menu or Page.Search or Page.Guide or Page.Exit or Page.SkySettings or Page.Culture or
            Page.Landscape or Page.Location or Page.North or Page.Music or Page.Display or Page.Catalogue or Page.Gallery ||
            current == Page.Credits && creditReturn == Page.Display;

        private PanelMotion BuildToolbar()
        {
            var toolbar = MakePanel("Horizon toolbar", new Vector2(0, ToolbarStartY), new Vector2(654, 74));
            toolbarIcons = MakeToolbarIcons(out iconAtlas);
            int slot = 0;
            AddTool("星空", 0, Page.SkySettings,
                () => page is Page.SkySettings or Page.Culture or Page.Catalogue or Page.Gallery);
            AddTool("查询", 6, Page.Search, () => page == Page.Search);
            AddTool("地景", 1, Page.Landscape, () => page == Page.Landscape);
            AddTool("地点", 2, Page.Location, () => page is Page.Location or Page.North, EditFromCurrent);
            AddTool("音乐", 3, Page.Music, () => page == Page.Music);
            AddTool("显示", 4, Page.Display, () => page == Page.Display || page == Page.Credits && creditReturn == Page.Display);
            AddTool("隐藏UI", 9, Page.Hidden, null);
            AddTool("指南", 8, Page.Guide, () => page == Page.Guide);
            AddTool("退出", 5, Page.Exit, () => page == Page.Exit);
            return toolbar;

            void AddTool(string title, int index, Page destination, Func<bool> active, Action navigate = null)
            {
                var button = MakeControl(toolbar.Rect, title, new Vector2((slot++ - 4f) * 71f, 0f),
                    new Vector2(66, 60), destination == Page.Hidden ? 18 : 20,
                    () =>
                    {
                        if (page == destination)
                            ShowMenu();
                        else if (navigate != null)
                            navigate();
                        else
                            SetPage(destination);
                    }, active, showSwitch: false);
                button.Quiet = true;
                button.ExactHitOnly = destination == Page.Exit;
                button.Label.rectTransform.anchoredPosition = new Vector2(0, -13);
                button.Label.rectTransform.sizeDelta = new Vector2(64, 26);
                button.Icon = WorldUi.Image(button.Content, new Vector2(0, 12), new Vector2(26, 26), Secondary);
                button.Icon.sprite = toolbarIcons[index];
                button.Icon.preserveAspect = true;
            }
        }

        private void BuildHorizonPages(bool supportsPassthrough)
        {
            BuildGuide();
            exitMotion = MakePanel("Exit application", Vector2.zero, new Vector2(356, 144));
            WorldUi.Text(exitMotion.Rect, font, "退出应用", new Vector2(0, 29), new Vector2(300, 42), 26, Ink);
            var confirm = MakeControl(exitMotion.Rect, "确认退出", new Vector2(-82, -30),
                new Vector2(150, 48), 21, QuitApplication);
            confirm.ExactHitOnly = true;
            confirm.Destructive = true;
            MakeControl(exitMotion.Rect, "返回", new Vector2(82, -30), new Vector2(150, 48), 21, ShowMenu);

            skySettingsMotion = MakePanel("Sky settings", Vector2.zero, new Vector2(510, 210));
            var skyPage = skySettingsMotion.Rect;
            AddPageHeader(skyPage, "星空", 71);
            var pickCulture = MakeControl(skyPage, "星空文化", new Vector2(0, 20), new Vector2(462, 44), 22,
                () => SetPage(Page.Culture));
            PlaceRowLabel(pickCulture, 462);
            cultureValue = WorldUi.Text(pickCulture.Content, font, CultureName, new Vector2(83, 0),
                new Vector2(216, 36), 20, Secondary, TextAlignmentOptions.Right);
            WorldUi.Text(pickCulture.Content, font, "›", new Vector2(210, 0), new Vector2(28, 38), 27, Accent);
            AddSkyToggle("星座连线", -119f, -32f, () => Lines = !Lines, () => Lines);
            AddSkyToggle("地平网格", 119f, -32f, () => Grid = !Grid, () => Grid);
            AddSkyToggle("天体标签", -119f, -80f, () => ShowObjectLabels = !ShowObjectLabels, () => ShowObjectLabels);
            MakeControl(skyPage, "深空目录  ›", new Vector2(119f, -80f), new Vector2(224, 41), 21,
                () => SetPage(Page.Catalogue));

            cultureMotion = MakePanel("Sky culture picker", Vector2.zero, new Vector2(510, 204));
            var culturePage = cultureMotion.Rect;
            AddPageHeader(culturePage, "星空文化", 66, () => SetPage(Page.SkySettings));
            AddCultureChoice("现代星座", "88 个现代星座", 6, false);
            AddCultureChoice("中国传统星空", "三垣、二十八宿与星官", -56, true);

            landscapeMotion = MakePanel("Landscape settings", Vector2.zero, new Vector2(510, supportsPassthrough ? 232 : 184));
            var landscapePage = landscapeMotion.Rect;
            float top = supportsPassthrough ? 82 : 58;
            AddPageHeader(landscapePage, "地景", top);
            AddLandscapeChoice("沙漠", -174, LandscapeKind.Desert);
            AddLandscapeChoice("海滩", -58, LandscapeKind.Beach);
            AddLandscapeChoice("原野", 58, LandscapeKind.Field);
            AddLandscapeChoice("草原", 174, LandscapeKind.Prairie);
            MakeControl(landscapePage, "隐藏地景", new Vector2(-119, top - 108), new Vector2(224, 43), 21,
                () => GroundHidden = !GroundHidden, () => GroundHidden);
            MakeControl(landscapePage, "低地平线", new Vector2(119, top - 108), new Vector2(224, 43), 21,
                () => LowHorizon = !LowHorizon, () => LowHorizon);
            if (supportsPassthrough)
                MakeControl(landscapePage, "透视背景", new Vector2(0, top - 158), new Vector2(462, 43), 21,
                    () => Passthrough = !Passthrough, () => Passthrough);

            void AddSkyToggle(string title, float x, float y, Action toggle, Func<bool> active) =>
                MakeControl(skyPage, title, new Vector2(x, y), new Vector2(224, 41), 21, toggle, active);

            void AddCultureChoice(string title, string subtitle, float y, bool traditional)
            {
                var choice = MakeControl(culturePage, title, new Vector2(0, y), new Vector2(462, 53), 23, () =>
                {
                    if (TraditionalSky != traditional)
                    {
                        TraditionalSky = traditional;
                        Lines = true;
                        cultureValue.text = CultureName;
                        SaveDisplay();
                    }
                }, () => TraditionalSky == traditional, showSwitch: false);
                PlaceRowLabel(choice, 462);
                WorldUi.Text(choice.Content, font, subtitle, new Vector2(75, 0),
                    new Vector2(208, 35), 18, Secondary, TextAlignmentOptions.Right);
                choice.Mark = WorldUi.Image(choice.Content, new Vector2(204, 0), new Vector2(26, 26), Color.clear);
                choice.Mark.sprite = toolbarIcons[7];
            }

            void AddLandscapeChoice(string title, float x, LandscapeKind kind) =>
                MakeControl(landscapePage, title, new Vector2(x, top - 56), new Vector2(108, 43), 22,
                    () =>
                    {
                        Landscape = kind;
                        GroundHidden = false;
                    }, () => !GroundHidden && Landscape == kind, showSwitch: false);
        }

        private void BuildGuide()
        {
            guideMotion = MakePanel("Observation guide", Vector2.zero, new Vector2(600, 480));
            var guide = guideMotion.Rect;
            AddPageHeader(guide, "操作指南", 202);
            AddSection("选中天体", 149, "看向天体，拇指和食指轻捏后松开。\n注视约 1.5 秒会出现准星，也可以直接点选。");
            AddSection("放大与缩小", 52, "在星空中捏住，向胸前拉可放大，向前推可缩小。\n松手保持倍率。选中后，缩放中心锁定在天体上。");
            AddSection("查看与取消", -45, "点信息卡查看详情。点空白星空取消选中，\n缩放中心会重新跟随视线。");
            AddSection("使用手柄", -142, "用射线指向天体，按下并松开扳机选中。\n向上推摇杆放大，向下推缩小。");

            void AddSection(string title, float y, string text)
            {
                WorldUi.Text(guide, font, title, new Vector2(0, y), new Vector2(544, 32),
                    21, Accent, TextAlignmentOptions.Left);
                WorldUi.Text(guide, font, text, new Vector2(0, y - 43), new Vector2(544, 60),
                    20, Ink, TextAlignmentOptions.Left);
            }
        }

        private static void QuitApplication()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#else
            Application.Quit();
#endif
        }

        private string CultureName => TraditionalSky ? "中国传统星空" : "现代星座";

        private void AddPageHeader(RectTransform parent, string title, float y, Action back = null)
        {
            float edge = parent.rect.width * 0.5f - 24f;
            WorldUi.Text(parent, font, title, new Vector2(-edge + 112, y), new Vector2(224, 44),
                28, Ink, TextAlignmentOptions.Left);
            MakeControl(parent, "返回", new Vector2(edge - 44, y), new Vector2(88, 42), 20, back ?? ShowMenu);
        }

        private static void PlaceRowLabel(Control control, float width)
        {
            control.Label.alignment = TextAlignmentOptions.Left;
            control.Label.rectTransform.sizeDelta = new Vector2(width * 0.44f, control.Content.rect.height);
            control.Label.rectTransform.anchoredPosition = new Vector2(-width * 0.28f + 16f, 0f);
        }

        private void BuildCompassFace(Vector2 size)
        {
            dialSprite = MakeCompassDial();
            compassDial = WorldUi.Image(compass.Content, Vector2.zero, size, Color.white);
            compassDial.name = "Engraved heading scale";
            compassDial.sprite = dialSprite;
        }

        private static Sprite MakeCompassDial()
        {
            const int size = 160;
            var pixels = new Color32[size * size];
            Color top = new Color32(35, 52, 62, 242);
            Color bottom = new Color32(10, 19, 27, 246);
            Color rim = new Color32(132, 174, 186, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) / (size * 0.5f) - Vector2.one;
                    float radius = p.magnitude;
                    float angle = Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg;
                    float major = Mathf.Abs(Mathf.DeltaAngle(angle, Mathf.Round(angle / 45f) * 45f));
                    float minor = Mathf.Abs(Mathf.DeltaAngle(angle, Mathf.Round(angle / 15f) * 15f));
                    float rimAmount = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.005f, 0.024f, Mathf.Abs(radius - 0.963f)));
                    float tick = Mathf.Max(0f, 1f - minor / 1.4f) * (major < 1.4f ? 0.72f : 0.37f);
                    tick *= Mathf.InverseLerp(major < 1.4f ? 0.79f : 0.84f, 0.88f, radius) *
                        (1f - Mathf.InverseLerp(0.91f, 0.93f, radius));
                    Color color = Color.Lerp(bottom, top, p.y * 0.5f + 0.5f);
                    color = Color.Lerp(color, rim, Mathf.Max(tick, rimAmount * (0.48f + 0.2f * p.y)));
                    color.a *= 1f - Mathf.InverseLerp(0.98f, 1.005f, radius);
                    pixels[y * size + x] = color;
                }
            }
            var texture = CreateTexture("Compass face", size, pixels);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
        }

        private static Sprite[] MakeToolbarIcons(out Texture2D atlas)
        {
            const int cell = 64;
            const int count = 10;
            var pixels = new Color32[cell * cell * count];
            for (int y = 0; y < cell; y++)
            for (int x = 0; x < cell; x++)
            {
                var p = new Vector2((x + 0.5f) / cell, (y + 0.5f) / cell);
                for (int icon = 0; icon < count; icon++)
                {
                    float distance = IconDistance(icon, p);
                    byte alpha = (byte)Mathf.RoundToInt(255f * (1f - Mathf.InverseLerp(0.022f, 0.038f, distance)));
                    pixels[y * cell * count + icon * cell + x] = new Color32(255, 255, 255, alpha);
                }
            }
            atlas = new Texture2D(cell * count, cell, TextureFormat.RGBA32, false) { name = "Horizon toolbar icons", wrapMode = TextureWrapMode.Clamp };
            atlas.SetPixels32(pixels);
            atlas.Apply(false, true);
            var sprites = new Sprite[count];
            for (int i = 0; i < count; i++)
                sprites[i] = Sprite.Create(atlas, new Rect(i * cell, 0, cell, cell), Vector2.one * 0.5f);
            return sprites;
        }

        private static float IconDistance(int icon, Vector2 p)
        {
            float Segment(float ax, float ay, float bx, float by)
            {
                Vector2 a = new(ax, ay);
                Vector2 ab = new Vector2(bx, by) - a;
                return (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude;
            }
            float Ring(float x, float y, float r) => Mathf.Abs((p - new Vector2(x, y)).magnitude - r);
            static float Closest(float a, float b, float c, float d = 1f, float e = 1f) =>
                Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, Mathf.Min(d, e)));

            switch (icon)
            {
                case 0:
                    return Closest(Ring(0.50f, 0.50f, 0.32f), Ring(0.50f, 0.50f, 0.11f),
                        Mathf.Max(0f, (p - new Vector2(0.75f, 0.71f)).magnitude - 0.055f));
                case 1:
                    return Closest(Segment(0.12f, 0.23f, 0.42f, 0.77f), Segment(0.42f, 0.77f, 0.63f, 0.40f),
                        Segment(0.58f, 0.47f, 0.71f, 0.65f), Segment(0.71f, 0.65f, 0.9f, 0.23f),
                        Segment(0.12f, 0.23f, 0.9f, 0.23f));
                case 2:
                    float top = p.y >= 0.60f ? Ring(0.50f, 0.60f, 0.24f) : 1f;
                    return Closest(top, Ring(0.50f, 0.61f, 0.078f),
                        Segment(0.26f, 0.60f, 0.50f, 0.15f), Segment(0.74f, 0.60f, 0.50f, 0.15f));
                case 3:
                    return Closest(Segment(0.18f, 0.41f, 0.18f, 0.59f), Segment(0.34f, 0.28f, 0.34f, 0.72f),
                        Segment(0.50f, 0.16f, 0.50f, 0.84f), Segment(0.66f, 0.30f, 0.66f, 0.70f),
                        Segment(0.82f, 0.41f, 0.82f, 0.59f));
                case 4:
                    return Closest(Segment(0.19f, 0.30f, 0.81f, 0.30f), Segment(0.19f, 0.70f, 0.81f, 0.70f),
                        Segment(0.64f, 0.20f, 0.64f, 0.40f), Segment(0.39f, 0.60f, 0.39f, 0.80f));
                case 5:
                    float arc = p.y > 0.60f && Mathf.Abs(p.x - 0.5f) < 0.13f ? 1f : Ring(0.50f, 0.46f, 0.31f);
                    return Mathf.Min(arc, Segment(0.50f, 0.47f, 0.50f, 0.87f));
                case 6:
                    return Mathf.Min(Ring(0.43f, 0.57f, 0.26f), Segment(0.62f, 0.38f, 0.86f, 0.14f));
                case 8:
                    return Closest(Ring(0.5f, 0.5f, 0.355f), Segment(0.5f, 0.32f, 0.5f, 0.52f),
                        Mathf.Max(0f, (p - new Vector2(0.5f, 0.67f)).magnitude - 0.021f));
                case 9:
                    float slash = Segment(0.18f, 0.83f, 0.82f, 0.17f);
                    float lid = Ring(0.5f, p.y >= 0.5f ? 0.32f : 0.68f, 0.43f);
                    float eye = Mathf.Min(lid, Ring(0.5f, 0.5f, 0.12f));
                    return Mathf.Min(slash, Mathf.Max(eye, 0.09f - slash));
                default:
                    return Mathf.Min(Segment(0.22f, 0.48f, 0.40f, 0.29f), Segment(0.40f, 0.29f, 0.79f, 0.71f));
            }
        }
    }
}

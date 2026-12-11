using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Planetarium
{
    internal sealed partial class ObservatoryPanel
    {
        private const string Prefs = "Planetarium.Display.v1.";
        private static readonly (string Title, string Credit)[] GeneralCredits =
        {
            ("银河影像", "ESO/S. Brunier\nCC BY 4.0"),
            ("行星表面影像", "Solar System Scope\nCC BY 4.0"),
            ("恒星目录", "HYG Database v4.0\nDavid Nash · The Astronomy Nexus\nCC BY-SA 4.0"),
            ("现代星座", "Stellarium 25.4 · modern_iau\nAlan MacRobert · Sky & Telescope\nCC BY-SA 4.0"),
            ("中国传统星空", "Stellarium 25.4 · Sun Shuwei · Karrie Berglund\nCC BY-SA 4.0"),
            ("深空目录", "OpenNGC · Mattia Verga\nCC BY-SA 4.0"),
            ("巡天影像", "Digitized Sky Survey · STScI / NASA\nColor HiPS · CDS · NASA/IPAC IRSA\nCC BY-NC-SA 4.0"),
            ("天体位置", "Astronomy Engine v2.1.19\nDon Cross · MIT"),
            ("离线时区边界", "Timezone Boundary Builder · ODbL 1.0\n© OpenStreetMap contributors\nUnicode CLDR · Unicode License v3"),
            ("观测地城市", "Natural Earth · Public domain\nGeoNames · CC BY 4.0"),
            ("地景", "Poly Haven · CC0 1.0\nGoegap · Fish Hoek Beach\nSunflowers · Evening Road 01"),
            ("音乐", "Cosmic Navigation · Synth-thetic\nOuter Space Loop · wipics\nGates to Infinity · Tsorthan Grove\nCC0 1.0"),
            ("字体", "Noto Sans SC · Adobe\nLiberation Sans · Google / Red Hat\nSIL Open Font License 1.1")
        };
        private static int GalleryCreditStart => GeneralCredits.Length;
        private static readonly string[] MrModes = { "柔和", "明亮", "增强" };
        private static readonly string[] TimeSteps = { "分钟", "小时", "天", "月", "年" };
        private const string DateFormat = "yyyyMMddHHmm";
        private static readonly (DateField Field, string Unit, int Width)[] DateFields =
        {
            (DateField.Year, "年", 4), (DateField.Month, "月", 2), (DateField.Day, "日", 2),
            (DateField.Hour, "时", 2), (DateField.Minute, "分", 2)
        };
        private PanelMotion timeOptionsMotion;
        private PanelMotion dateMotion;
        private PanelMotion displayMotion;
        private PanelMotion creditsMotion;
        private TextMeshProUGUI creditTitle;
        private TextMeshProUGUI creditText;
        private int creditIndex;
        private TextMeshProUGUI zoneText;
        private readonly TextMeshProUGUI[] dateValues = new TextMeshProUGUI[DateFields.Length];
        private TextMeshProUGUI dateStatus;
        private TextMeshProUGUI stepStatus;
        private Control dateEarlier;
        private Control dateLater;
        private RectTransform returnCue;
        private TextMeshProUGUI returnArrow;
        private TextMeshProUGUI returnLabel;
        private RawImage bodyPortrait;
        private string dateDigits = "";
        private string latestDateDigits = "";
        private int stepIndex = 2;
        private bool dateReplace;

        internal ClockZoneMode ZoneMode { get; private set; }
        internal bool AllowIp { get; private set; }
        internal bool SimulateAtmosphere { get; private set; } = true;
        internal int LightPollution { get; private set; }
        internal bool LargeUi { get; private set; }
        internal bool HighContrast { get; private set; }
        internal bool ReducedMotion { get; private set; }
        internal bool BrightPhotos { get; private set; }
        internal bool MilkyWay { get; private set; } = true;
        internal bool HipsSurvey { get; private set; } = true;
        internal bool TraditionalSky { get; private set; }
        internal int MrExposure { get; private set; } = 1;
        internal string ObservationStep => TimeSteps[stepIndex];
        internal event Action<ClockZoneMode> ZoneChanged;
        internal event Func<DateTime, bool?, string> DateApplied;

        private void BuildOptions(RectTransform timeOptions, bool supportsPassthrough)
        {
            zoneText = WorldUi.Text(timeOptions, font, "", new Vector2(-63, 11), new Vector2(308, 29), 17,
                Secondary, TextAlignmentOptions.Left);
            stepStatus = WorldUi.Text(timeOptions, font, "", new Vector2(0, -65), new Vector2(438, 25), 17, Warning);
            MakeControl(timeOptions, "步长", new Vector2(0, -28), new Vector2(135, 41), 20,
                () => { stepIndex = (stepIndex + 1) % TimeSteps.Length; UpdateStep(); SaveDisplay(); });
            MakeControl(timeOptions, "收起", new Vector2(176, 51), new Vector2(80, 42), 19,
                () => SetPage(Page.Time)).Quiet = true;
            MakeControl(timeOptions, "日期", new Vector2(88, 51), new Vector2(78, 42), 20, () =>
            {
                dateDigits = latestDateDigits;
                dateReplace = true;
                ResetDateFeedback();
                SetPage(Page.Date);
            });
            UpdateStep();

            dateMotion = MakePanel("Observation date and time zone", Vector2.zero, new Vector2(560, 454));
            var date = dateMotion.Rect;
            WorldUi.Text(date, font, "日期与时区", new Vector2(-143, 190), new Vector2(238, 44), 29, Ink,
                TextAlignmentOptions.Left);
            MakeControl(date, "返回", new Vector2(208, 190), new Vector2(92, 44), 22, () => SetPage(Page.TimeOptions));
            string[] modes = { "观测地时区", "设备时区", "UTC" };
            for (int i = 0; i < modes.Length; i++)
            {
                var mode = (ClockZoneMode)i;
                MakeControl(date, modes[i], new Vector2(-170 + 170 * i, 142), new Vector2(158, 43), 21, () =>
                {
                    ZoneMode = mode;
                    ZoneChanged?.Invoke(mode);
                    dateDigits = latestDateDigits;
                    dateReplace = true;
                    ResetDateFeedback();
                    SaveDisplay();
                }, () => ZoneMode == mode, showSwitch: false);
            }

            for (int i = 0; i < DateFields.Length; i++)
            {
                var field = DateFields[i];
                float x = (i - 2) * 102f;
                dateValues[i] = WorldUi.Text(date, font, "", new Vector2(x, 53), new Vector2(100, 42), 28, Ink);
                dateValues[i].richText = true;
                dateValues[i].name = $"Date value {field.Field}";
                var up = MakeControl(date, "↑", new Vector2(x, 94), new Vector2(82, 36), 23,
                    () => StepDate(field.Field, true));
                up.Background.name = $"Date {field.Field} +1";
                var down = MakeControl(date, "↑", new Vector2(x, 13), new Vector2(82, 36), 23,
                    () => StepDate(field.Field, false));
                down.Background.name = $"Date {field.Field} -1";
                down.Label.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
            }
            const string keys = "1234567890";
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i].ToString();
                float x = (i % 5 - 2) * 102f;
                float y = -32f - i / 5 * 45f;
                MakeControl(date, key, new Vector2(x, y), new Vector2(91, 40), 24, () => EditDate(key));
            }
            MakeControl(date, "清空", new Vector2(-170, -122), new Vector2(158, 41), 22, () => EditDate("清空"));
            MakeControl(date, "退格", new Vector2(0, -122), new Vector2(158, 41), 22, () => EditDate("退格"));
            MakeControl(date, "应用", new Vector2(170, -122), new Vector2(158, 41), 22, () => ApplyDate(null));
            dateEarlier = MakeControl(date, "较早", new Vector2(-84, -169), new Vector2(150, 40), 22, () => ApplyDate(false));
            dateLater = MakeControl(date, "较晚", new Vector2(84, -169), new Vector2(150, 40), 22, () => ApplyDate(true));
            dateStatus = WorldUi.Text(date, font, "", new Vector2(0, -204), new Vector2(508, 31), 19, Secondary);

            float displayHeight = supportsPassthrough ? 422f : 366f;
            displayMotion = MakePanel("Observation display options", Vector2.zero, new Vector2(540, displayHeight));
            var display = displayMotion.Rect;
            float top = displayHeight * 0.5f - 32f;
            AddPageHeader(display, "显示与可达性", top);
            var size = new Vector2(238, 44);
            DisplayToggle("放大界面", -125, top - 53, () => LargeUi = !LargeUi, () => LargeUi);
            DisplayToggle("高对比界面", 125, top - 53, () => HighContrast = !HighContrast, () => HighContrast);
            DisplayToggle("简化动画", -125, top - 107, () => ReducedMotion = !ReducedMotion, () => ReducedMotion);
            DisplayToggle("增强深空亮度", 125, top - 107, () => BrightPhotos = !BrightPhotos, () => BrightPhotos);
            DisplayToggle("银河影像", -125, top - 161, () => MilkyWay = !MilkyWay, () => MilkyWay);
            DisplayToggle("巡天影像", 125, top - 161, () => HipsSurvey = !HipsSurvey, () => HipsSurvey);
            if (supportsPassthrough)
            {
                var exposure = MakeControl(display, "", new Vector2(0, top - 215), new Vector2(488, 44), 21, null);
                void SetExposureLabel() => exposure.Label.text = "透视星光 · " + MrModes[MrExposure];
                SetExposureLabel();
                exposure.Press = () =>
                {
                    MrExposure = (MrExposure + 1) % 3;
                    SetExposureLabel();
                    SaveDisplay();
                };
            }

            float airRow = top - (supportsPassthrough ? 269f : 215f);
            DisplayToggle("模拟大气", -125, airRow, () => SimulateAtmosphere = !SimulateAtmosphere, () => SimulateAtmosphere);
            var pollution = MakeControl(display, "", new Vector2(125, airRow), size, 21, null);
            string[] skies = { "暗夜", "郊区", "城市" };
            void UpdatePollution() => pollution.Label.text = "光污染 · " + skies[LightPollution];
            UpdatePollution();
            pollution.Press = () =>
            {
                if (!SimulateAtmosphere)
                    SimulateAtmosphere = true;
                else
                    LightPollution = (LightPollution + 1) % skies.Length;
                UpdatePollution();
                SaveDisplay();
            };

            void DisplayToggle(string text, float x, float y, Action toggle, Func<bool> active)
            {
                MakeControl(display, text, new Vector2(x, y), size, 22, toggle, active);
            }

            MakeControl(display, "素材与鸣谢  ›", new Vector2(0, -displayHeight * 0.5f + 39f), new Vector2(488, 44), 21, () =>
            {
                creditReturn = Page.Display;
                creditIndex = 0;
                ShowCredits(0);
                SetPage(Page.Credits);
            });
            creditsMotion = MakePanel("Image and data credits", Vector2.zero, new Vector2(648, 494));
            var credits = creditsMotion.Rect;
            creditTitle = WorldUi.Text(credits, font, "", new Vector2(-57, 204), new Vector2(470, 46), 29, Ink,
                TextAlignmentOptions.Left);
            MakeControl(credits, "返回", new Vector2(246, 204), new Vector2(90, 44), 22, () => SetPage(creditReturn));
            creditText = WorldUi.Text(credits, font, "", new Vector2(0, -4), new Vector2(596, 322), 22, Ink,
                TextAlignmentOptions.MidlineLeft);
            creditText.textWrappingMode = TextWrappingModes.Normal;
            creditText.enableAutoSizing = true;
            creditText.fontSizeMin = 15;
            creditText.fontSizeMax = 22;
            MakeControl(credits, "上一项", new Vector2(-144, -204), new Vector2(148, 48), 22, () => ShowCredits(-1));
            MakeControl(credits, "下一项", new Vector2(144, -204), new Vector2(148, 48), 22, () => ShowCredits(1));

            returnCue = Rounded(root, Vector2.zero, new Vector2(174, 43), new Color32(12, 23, 39, 220), roundedFill)
                .rectTransform;
            returnCue.gameObject.name = "Offscreen target cue";
            returnArrow = WorldUi.Text(returnCue, font, "↑", new Vector2(-60, 0), new Vector2(40, 37), 27, Accent);
            returnLabel = WorldUi.Text(returnCue, font, "", new Vector2(22, 0), new Vector2(112, 35), 20, Ink);
            returnCue.gameObject.SetActive(false);
            bodyPortrait = new GameObject("Solar system portrait", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            bodyPortrait.rectTransform.SetParent(objectPage, false);
            bodyPortrait.rectTransform.sizeDelta = new Vector2(126f, 126f);
            bodyPortrait.rectTransform.anchoredPosition = new Vector2(150f, -27f);
            bodyPortrait.raycastTarget = false;
            bodyPortrait.enabled = false;
        }

        private Page creditReturn = Page.Display;

        private void ShowCredits(int direction)
        {
            var objects = DeepSkyTargets.Targets;
            int count = objects.Length + GalleryCreditStart;
            creditIndex = (creditIndex + direction + count) % count;
            string name, text;
            if (creditIndex < GalleryCreditStart)
                (name, text) = GeneralCredits[creditIndex];
            else
            {
                var photo = objects[creditIndex - GalleryCreditStart];
                (name, text) = (photo.Name, photo.Credit);
            }
            creditTitle.text = name;
            creditText.text = text;
        }

        internal void SetBodyPortrait(Texture texture)
        {
            if (bodyPortrait.texture == texture)
                return;
            bodyPortrait.texture = texture;
            bodyPortrait.enabled = texture != null;
            objectDetails.rectTransform.sizeDelta = new Vector2(texture ? 286 : 428, 182);
            objectDetails.rectTransform.anchoredPosition = new Vector2(texture ? -71 : 0, -33);
        }

        private void UpdateReturnCue(Camera eye, Vector3 projected, bool shown)
        {
            if (shown)
            {
                Vector3 view = eye.transform.InverseTransformDirection(projected);
                Vector2 edge = new(view.x, view.y);
                if (edge.sqrMagnitude < 0.00001f)
                    edge = Vector2.right;
                float factor = Mathf.Min(319f / Mathf.Max(Mathf.Abs(edge.x), 0.001f),
                    205f / Mathf.Max(Mathf.Abs(edge.y), 0.001f));
                returnCue.anchoredPosition = edge * factor;
                returnArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f,
                    Mathf.Atan2(-edge.x, edge.y) * Mathf.Rad2Deg);
                returnLabel.text = view.z < -0.8f ? "目标在身后" : "选中目标";
            }
            if (returnCue.gameObject.activeSelf != shown)
                returnCue.gameObject.SetActive(shown);
        }

        internal void ShowStepResult(string message) => stepStatus.text = message;

        private void UpdateStep()
        {
            // Date and time entry use the same selected unit as both adjacent step buttons.
            timeStepBack.Label.text = "−1 " + ObservationStep;
            timeStepForward.Label.text = "+1 " + ObservationStep;
        }

        private void EditDate(string key)
        {
            switch (key)
            {
                case "清空": dateDigits = ""; break;
                case "退格":
                    if (dateDigits.Length > 0)
                        dateDigits = dateDigits[..^1];
                    break;
                default:
                    if (dateReplace)
                        dateDigits = "";
                    if (dateDigits.Length < DateFormat.Length)
                        dateDigits += key;
                    break;
            }
            dateReplace = false;
            ResetDateFeedback();
        }

        private void StepDate(DateField field, bool increase)
        {
            if (!TryReadDate(out var wall))
                return;
            if (!ObservationClock.TryStepDate(wall, field, increase, out var adjusted))
            {
                dateStatus.text = $"支持 {ObservationClock.FirstYear}–{ObservationClock.LastYear} 年";
                return;
            }
            dateDigits = adjusted.ToString(DateFormat, Invariant);
            ResetDateFeedback();
        }

        private bool TryReadDate(out DateTime wall)
        {
            if (DateTime.TryParseExact(dateDigits, DateFormat, Invariant, DateTimeStyles.None, out wall))
                return true;
            dateStatus.text = "请输入完整有效的日期与时间";
            return false;
        }

        private void ApplyDate(bool? later)
        {
            if (!TryReadDate(out var wall))
                return;
            string result = DateApplied?.Invoke(wall, later) ?? "";
            dateStatus.text = result;
            bool dateAmbiguous = result == "时刻重复，请选较早或较晚";
            dateEarlier.Background.gameObject.SetActive(dateAmbiguous);
            dateLater.Background.gameObject.SetActive(dateAmbiguous);
            if (result.Length == 0)
                SetPage(Page.Time);
        }

        private void ResetDateFeedback()
        {
            dateEarlier.Background.gameObject.SetActive(false);
            dateLater.Background.gameObject.SetActive(false);
            string value = dateDigits.PadRight(DateFormat.Length, '·');
            int offset = 0;
            for (int i = 0; i < DateFields.Length; i++)
            {
                var field = DateFields[i];
                dateValues[i].text = $"{value.Substring(offset, field.Width)}<size=18> {field.Unit}</size>";
                offset += field.Width;
            }
            dateStatus.text = "输入或微调后点应用";
        }

        private void LoadDisplay(bool supportsPassthrough)
        {
            bool Read(string name, bool initial) => PlayerPrefs.GetInt(Prefs + name, initial ? 1 : 0) == 1;
            AllowIp = Read(nameof(AllowIp), true);
            SimulateAtmosphere = Read(nameof(SimulateAtmosphere), true);
            LightPollution = Mathf.Clamp(PlayerPrefs.GetInt(Prefs + nameof(LightPollution), 0), 0, 2);
            Grid = Read(nameof(Grid), false);
            Lines = Read(nameof(Lines), true);
            TraditionalSky = Read(nameof(TraditionalSky), false);
            GroundHidden = Read(nameof(GroundHidden), false);
            LowHorizon = Read(nameof(LowHorizon), true);
            ShowObjectLabels = Read(nameof(ShowObjectLabels), true);
            LargeUi = Read(nameof(LargeUi), false);
            HighContrast = Read(nameof(HighContrast), false);
            ReducedMotion = Read(nameof(ReducedMotion), false);
            MilkyWay = Read(nameof(MilkyWay), true);
            HipsSurvey = Read(nameof(HipsSurvey), true);
            BrightPhotos = Read(nameof(BrightPhotos), false);
            ShowDeepSkyLabels = Read(nameof(ShowDeepSkyLabels), true);
            Passthrough = supportsPassthrough && Read(nameof(Passthrough), false);
            Landscape = (LandscapeKind)Mathf.Clamp(PlayerPrefs.GetInt(Prefs + nameof(Landscape), (int)LandscapeKind.Prairie), 0, 3);
            ZoneMode = (ClockZoneMode)Mathf.Clamp(PlayerPrefs.GetInt(Prefs + nameof(ZoneMode), 0), 0, 2);
            MrExposure = Mathf.Clamp(PlayerPrefs.GetInt(Prefs + nameof(MrExposure), 1), 0, 2);
            stepIndex = Mathf.Clamp(PlayerPrefs.GetInt(Prefs + "Step", 2), 0, TimeSteps.Length - 1);
        }

        private void SaveDisplay()
        {
            void Write(string name, bool value) => PlayerPrefs.SetInt(Prefs + name, value ? 1 : 0);
            Write(nameof(AllowIp), AllowIp);
            Write(nameof(SimulateAtmosphere), SimulateAtmosphere);
            PlayerPrefs.SetInt(Prefs + nameof(LightPollution), LightPollution);
            Write(nameof(Grid), Grid);
            Write(nameof(Lines), Lines);
            Write(nameof(TraditionalSky), TraditionalSky);
            Write(nameof(GroundHidden), GroundHidden);
            Write(nameof(LowHorizon), LowHorizon);
            Write(nameof(ShowObjectLabels), ShowObjectLabels);
            Write(nameof(LargeUi), LargeUi);
            Write(nameof(HighContrast), HighContrast);
            Write(nameof(ReducedMotion), ReducedMotion);
            Write(nameof(MilkyWay), MilkyWay);
            Write(nameof(HipsSurvey), HipsSurvey);
            Write(nameof(BrightPhotos), BrightPhotos);
            Write(nameof(ShowDeepSkyLabels), ShowDeepSkyLabels);
            if (canUsePassthrough)
                Write(nameof(Passthrough), Passthrough);
            PlayerPrefs.SetInt(Prefs + nameof(Landscape), (int)Landscape);
            PlayerPrefs.SetInt(Prefs + nameof(ZoneMode), (int)ZoneMode);
            PlayerPrefs.SetInt(Prefs + nameof(MrExposure), MrExposure);
            PlayerPrefs.SetInt(Prefs + "Step", stepIndex);
            PlayerPrefs.Save();
        }
    }
}

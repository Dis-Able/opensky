using TMPro;
using System;
using System.Collections.Generic;
using System.Globalization;
using CosineKitty;
using UnityEngine;
using UnityEngine.UI;

namespace Planetarium
{
    internal sealed partial class ObservatoryPanel
    {
        private static readonly Color32 Panel = new(13, 20, 29, 238);
        private static readonly Color32 Edge = new(147, 169, 183, 45);
        private static readonly Color32 SwitchOff = new(51, 64, 73, 255);
        private static readonly Color32 Surface = new(34, 44, 55, 155);
        private static readonly Color32 Active = new(37, 58, 61, 225);
        private static readonly Color32 Hover = new(50, 66, 76, 233);
        private static readonly Color32 Ink = new(239, 246, 248, 255);
        private static readonly Color32 Secondary = new(186, 203, 212, 255);
        private static readonly Color32 Accent = new(179, 232, 212, 255);
        private static readonly Color32 ExitFill = new(153, 43, 52, 250);
        private static readonly Color32 ExitHover = new(185, 52, 61, 255);
        private static readonly Color32 ExitPressed = new(124, 31, 40, 255);
        private static readonly Color32 ExitRim = new(255, 164, 158, 255);
        private static readonly Color32 Warning = new(255, 169, 149, 255);
        private static readonly Vector2 PageSize = new(560, 356);
        private static readonly Vector2 CompassPosition = new(0, -272);
        private static readonly Vector2 TimePosition = new(125f, -272f);
        private const float CompassRadius = 40f;
        private const float TimelineRailWidth = 414f;
        private const float CompassTouchRadius = 50f;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        private readonly RectTransform root;
        private readonly CanvasGroup interfaceGroup;
        // Start above the resting compass and clear even the 522-unit search page when open.
        private const float ToolbarStartY = -174f;
        private const float ToolbarOpenY = -310f;
        private readonly RectTransform utilityRoot;
        private readonly RectTransform locationPage;
        private readonly PanelMotion menuMotion;
        private readonly PanelMotion locationMotion;
        private readonly PanelMotion musicMotion;
        private readonly PanelMotion northMotion;
        private readonly TextMeshProUGUI northBadge;
        private readonly TextMeshProUGUI northDetails;
        private readonly RectTransform northAim;
        private readonly TextMeshProUGUI northCountdown;
        private readonly Sprite roundedFill;
        private readonly Sprite roundedEdge;
        private readonly PanelMotion timeMotion;
        private readonly Control timeChip;
        private readonly Control timeline;
        private readonly Control timeStepBack;
        private readonly Control timeStepForward;
        private readonly bool canUsePassthrough;
        private readonly TextMeshProUGUI timeCaption;
        private readonly TextMeshProUGUI timeDigits;
        private readonly TextMeshProUGUI timelineStamp;
        private readonly TextMeshProUGUI timelineContext;
        private string siteCaption = "";
        private string zoneCaption = "";
        private readonly TextMeshProUGUI[] timelineTicks = new TextMeshProUGUI[5];
        private readonly RectTransform timeThumb;
        private readonly Texture2D daylightTexture;
        private readonly Sprite daylightSprite;
        private readonly Color32[] daylightPixels = new Color32[65];
        private DateTimeOffset cachedWindowStart;
        private DateTimeOffset cachedWindowEnd;
        private double cachedLatitude;
        private double cachedLongitude;
        private Control focused;
        private Control pressed;
        private Page page;


        private enum Page { Sky, Hidden, Menu, SkySettings, Culture, Landscape, Location, Object, Time, TimeOptions, Music, North, Date, Display, Credits, Catalogue, Gallery, Search, Guide, Exit }
        private readonly List<PanelMotion> panels = new();
        private readonly TextMeshProUGUI notice;
        private readonly TextMeshProUGUI locationCity;
        private readonly TextMeshProUGUI locationStatus;
        private double cityLatitude = double.NaN;
        private double cityLongitude;
        private string cityFromIp;
        private readonly TextMeshProUGUI locationMode;
        private readonly TextMeshProUGUI locationMetadata;
        private DeviceLocationFix? displayedFix;
        private DeviceLocationStatus? displayedLocationStatus;
        private bool displayedCurrentFix;
        private bool displayedManualMode;
        private readonly TextMeshProUGUI inputStatus;
        private DeepSkyTargets.Target selectedPhoto;
        private readonly Image compassNeedle;
        private readonly TextMeshProUGUI[] cardinalLabels = new TextMeshProUGUI[4];
        private readonly Control compass;
        private readonly Control latitudeField;
        private readonly Control longitudeField;
        private readonly Texture2D compassTexture;
        private readonly Sprite compassSprite;
        private readonly TMP_FontAsset font;
        private Quaternion anchor;
        private bool placed;
        private float heading;
        private float displayedHeading = float.PositiveInfinity;

        private readonly Control singleTarget;
        private readonly Control firstTarget;
        private readonly Control secondTarget;
        private readonly TextMeshProUGUI northHint;
        private readonly TextMeshProUGUI northSite;
        private bool dualReference;
        private int firstTargetId = -1;
        private int secondTargetId = -1;
        private int referenceSlot;
        private Func<int> currentTarget;
        private Func<int, int, bool> canUseReference;
        private bool cachedAtmosphere;
        private bool draftChanged;
        private bool editingLongitude;
        private bool replaceOnNextKey;
        private bool hasSelection;
        private string latitude = "";
        private string longitude = "";
        private double displayedLatitude;
        private double displayedLongitude;

        internal bool Manual { get; private set; }
        internal bool GroundHidden { get; private set; }
        internal bool LowHorizon { get; private set; } = true;
        internal LandscapeKind Landscape { get; private set; } = LandscapeKind.Prairie;
        internal bool Grid { get; private set; }
        internal bool Lines { get; private set; }
        internal bool ShowObjectLabels { get; private set; } = true;
        internal bool Passthrough { get; private set; }
        internal bool UiHidden => page == Page.Hidden;
        internal bool BlocksSky => page is not (Page.Sky or Page.Hidden or Page.Object);
        internal bool TimelineVisible => page is Page.Time or Page.TimeOptions;
        internal bool ObjectVisible => page == Page.Object;
        internal event Action UseAutomaticLocation;
        internal event Action RetryDeviceLocation;
        internal event Action<double, double> CoordinatesApplied;
        internal event Action SelectionCleared;
        internal event Action TimelineOpened;
        internal event Action<int> ShiftObservationDay;
        internal event Action ReturnToCurrentTime;
        internal event Action<bool> IpPermissionChanged;
        internal event Action<int, int, bool> CelestialCalibrationStarted;
        internal event Action NorthCalibrationStarted;
        internal event Action NorthCalibrationCancelled;
        internal event Action NorthReset;

        internal sealed class Control
        {
            internal Image Background;
            internal TextMeshProUGUI Label;
            internal Action Press;
            internal Func<bool> IsOn;
            internal RectTransform Content;
            internal RectTransform Parent;
            internal Rect HitArea;
            internal bool ExactHitOnly;
            internal bool Destructive;
            internal Image Border;
            internal Image Track;
            internal Image Thumb;
            internal Image Icon;
            internal Image Mark;
            internal bool Quiet;
            internal float Focus;
            internal float Down;
            internal float Toggle;
            internal float Pulse;
        }

        internal ObservatoryPanel(Transform owner, TMP_FontAsset font, ObservatoryMusic music, bool supportsPassthrough)
        {
            this.font = font;
            canUsePassthrough = supportsPassthrough;
            LoadDisplay(supportsPassthrough);
            root = WorldUi.Canvas("Observation interface", owner, new Vector2(800, 700), 0.00188f);
            roundedFill = MakeRoundedSprite(false);
            roundedEdge = MakeRoundedSprite(true);
            root.GetComponent<Canvas>().sortingOrder = 20;
            interfaceGroup = root.gameObject.AddComponent<CanvasGroup>();

            utilityRoot = new GameObject("Compass and clock", typeof(RectTransform))
                .GetComponent<RectTransform>();
            utilityRoot.SetParent(root, false);
            utilityRoot.sizeDelta = root.sizeDelta;
            var dialSize = Vector2.one * (CompassRadius * 2f);
            compass = MakeControl(utilityRoot, "", CompassPosition, dialSize, 22, ToggleMenu, round: false);
            compass.Background.name = "Compass menu button";
            compass.Background.color = Color.clear;
            BuildCompassFace(dialSize);
            compassTexture = MakeCompassTexture();
            compassSprite = Sprite.Create(compassTexture, new Rect(0, 0, compassTexture.width, compassTexture.height),
                Vector2.one * 0.5f);
            compassNeedle = WorldUi.Image(compass.Content, Vector2.zero, new Vector2(17, 27), Accent);
            compassNeedle.sprite = compassSprite;

            string[] directions = { "北", "东", "南", "西" };
            for (int i = 0; i < directions.Length; i++)
            {
                cardinalLabels[i] = WorldUi.Text(compass.Content, font, directions[i], Vector2.zero,
                    new Vector2(24, 23), 15, i == 0 ? Accent : Secondary);
            }

            timeChip = MakeControl(utilityRoot, "", TimePosition, new Vector2(145f, 70f), 22, ToggleTimeline, round: false);
            timeChip.Background.name = "Observation time button";
            timeChip.Background.sprite = roundedFill;
            timeChip.Background.type = Image.Type.Sliced;
            timeChip.Background.color = Color.clear;
            timeCaption = WorldUi.Text(timeChip.Content, font, "当前时间", new Vector2(0f, -17f),
                new Vector2(118f, 26f), 17, Secondary, TextAlignmentOptions.Left);
            timeDigits = WorldUi.Text(timeChip.Content, font, "", new Vector2(0f, 11f),
                new Vector2(118f, 39f), 32, Ink, TextAlignmentOptions.Left);

            northBadge = WorldUi.Text(utilityRoot, font, "场景北", new Vector2(0, -330), new Vector2(158, 28), 18, Secondary);
            northAim = new GameObject("North alignment guide", typeof(RectTransform)).GetComponent<RectTransform>();
            northAim.SetParent(root, false);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                WorldUi.Image(northAim, new Vector2(13 * sign, 0), new Vector2(12, 2), Accent);
                WorldUi.Image(northAim, new Vector2(0, 13 * sign), new Vector2(2, 12), Accent);
            }
            northCountdown = WorldUi.Text(northAim, font, "", new Vector2(0, 82), new Vector2(640, 104), 23, Ink);
            northAim.gameObject.SetActive(false);

            inputStatus = WorldUi.Text(utilityRoot, font, "", new Vector2(165, -327), new Vector2(294, 32),
                18, Warning);

            menuMotion = BuildToolbar();
            BuildHorizonPages(supportsPassthrough);

            northMotion = MakePanel("North calibration", Vector2.zero, new Vector2(560, 466));
            var northPage = northMotion.Rect;
            AddPageHeader(northPage, "真北校准", 195, () => SetPage(Page.Location));
            var half = new Vector2(238, 44);
            var full = new Vector2(494, 44);
            MakeControl(northPage, "平视北方校准", new Vector2(-128, 141), half,
                21, () => NorthCalibrationStarted?.Invoke());
            MakeControl(northPage, "恢复场景北", new Vector2(128, 141), half,
                21, () => NorthReset?.Invoke());
            MakeControl(northPage, "单星校准", new Vector2(-128, 81), half, 21,
                () => SetReferenceMode(false), () => !dualReference, showSwitch: false);
            MakeControl(northPage, "双星校准", new Vector2(128, 81), half, 21,
                () => SetReferenceMode(true), () => dualReference, showSwitch: false);
            northSite = WorldUi.Text(northPage, font, "", new Vector2(0, 32), new Vector2(494, 32), 18, Secondary);
            northSite.overflowMode = TextOverflowModes.Ellipsis;
            singleTarget = MakeControl(northPage, "选择天体", new Vector2(0, -14), full, 21, () => PickReference(1));
            firstTarget = MakeControl(northPage, "第一颗", new Vector2(-128, -14), half, 20, () => PickReference(1));
            secondTarget = MakeControl(northPage, "第二颗", new Vector2(128, -14), half, 20, () => PickReference(2));
            firstTarget.Label.overflowMode = secondTarget.Label.overflowMode = TextOverflowModes.Ellipsis;
            northHint = WorldUi.Text(northPage, font, "", new Vector2(0, -60), new Vector2(504, 34), 18, Secondary);
            MakeControl(northPage, "开始对准", new Vector2(0, -107), full, 22,
                () => CelestialCalibrationStarted?.Invoke(firstTargetId, secondTargetId, dualReference));
            northDetails = WorldUi.Text(northPage, font, "当前使用场景北。", new Vector2(0, -176),
                new Vector2(498, 72), 19, Secondary);
            northDetails.textWrappingMode = TextWrappingModes.Normal;

            locationMotion = MakePanel("Observation location", Vector2.zero, new Vector2(PageSize.x, 514));
            locationPage = locationMotion.Rect;
            WorldUi.Text(locationPage, font, "观测地点", new Vector2(-173, 218), new Vector2(162, 44), 30, Ink,
                TextAlignmentOptions.Left);
            MakeControl(locationPage, "使用设备", new Vector2(-29, 218), new Vector2(106, 44), 21, SetAutomatic);
            MakeControl(locationPage, "重新定位", new Vector2(86, 218), new Vector2(110, 44), 21,
                () =>
                {
                    Manual = false;
                    draftChanged = false;
                    RetryDeviceLocation?.Invoke();
                });
            MakeControl(locationPage, "返回", new Vector2(211, 218), new Vector2(86, 44), 21, ShowMenu);
            MakeControl(locationPage, "北向校准", new Vector2(190, -141), new Vector2(126, 45), 21,
                () => SetPage(Page.North));
            locationCity = WorldUi.Text(locationPage, font, "", new Vector2(-100, 169), new Vector2(308, 40),
                26, Ink, TextAlignmentOptions.Left);
            locationCity.overflowMode = TextOverflowModes.Ellipsis;
            locationCity.enableAutoSizing = true;
            locationCity.fontSizeMin = 19;
            locationCity.fontSizeMax = 26;
            locationMode = WorldUi.Text(locationPage, font, "", new Vector2(156, 169), new Vector2(196, 30),
                20, Accent, TextAlignmentOptions.Right);
            locationStatus = WorldUi.Text(locationPage, font, "", new Vector2(-162, 133), new Vector2(184, 29),
                18, Secondary, TextAlignmentOptions.Left);
            locationMetadata = WorldUi.Text(locationPage, font, "", new Vector2(98, 133), new Vector2(312, 29),
                18, Secondary, TextAlignmentOptions.Right);
            locationMetadata.enableAutoSizing = true;
            locationMetadata.fontSizeMin = 15;
            locationMetadata.fontSizeMax = 18;
            locationMetadata.overflowMode = TextOverflowModes.Ellipsis;
            latitudeField = MakeControl(locationPage, "纬度", new Vector2(-130, 91), new Vector2(248, 44), 24,
                () => SelectField(false), () => !editingLongitude, showSwitch: false);
            longitudeField = MakeControl(locationPage, "经度", new Vector2(130, 91), new Vector2(248, 44), 24,
                () => SelectField(true), () => editingLongitude, showSwitch: false);

            string[] keys = { "7", "8", "9", "退格", "4", "5", "6", "清空", "1", "2", "3", "±", "0", ".", "应用" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                float x = (i % 4 - 1.5f) * 130f;
                float y = 39f - (i / 4) * 44f;
                float width = 118f;
                if (key == "应用")
                {
                    x += 65f;
                    width = 248f;
                }
                MakeControl(locationPage, key, new Vector2(x, y), new Vector2(width, 41), 25, () => Edit(key));
            }
            notice = WorldUi.Text(locationPage, font, "", new Vector2(-73, -141), new Vector2(362, 42), 19,
                Secondary, TextAlignmentOptions.Left);
            MakeControl(locationPage, "IP 定位", new Vector2(-167, -201), new Vector2(174, 44), 20, () =>
            {
                AllowIp = !AllowIp;
                SaveDisplay();
                IpPermissionChanged?.Invoke(AllowIp);
            }, () => AllowIp);
            WorldUi.Text(locationPage, font, "系统定位失败时，允许 ipwho.is\n按公网 IP 估算城市，可能有偏差",
                new Vector2(96, -201), new Vector2(321, 55), 17, Secondary, TextAlignmentOptions.Left);
            notice.overflowMode = TextOverflowModes.Ellipsis;

            BuildTargetCards();

            musicMotion = MakePanel("Observation music", Vector2.zero, new Vector2(PageSize.x, 390f));
            var musicPage = musicMotion.Rect;
            WorldUi.Text(musicPage, font, "背景音乐", new Vector2(-134, 156), new Vector2(240, 48), 31, Ink,
                TextAlignmentOptions.Left);
            MakeControl(musicPage, "返回", new Vector2(202, 156), new Vector2(104, 50), 23, ShowMenu);
            for (int i = 1; i < ObservatoryMusic.Tracks.Length; i++)
            {
                int index = i;
                var track = ObservatoryMusic.Tracks[i];
                var button = MakeControl(musicPage, track.Name, new Vector2(0, 119 - i * 65), new Vector2(508, 56),
                    24, () => music.Choose(index), () => music.Selection == index);
                button.Label.alignment = TextAlignmentOptions.Left;
                button.Label.rectTransform.sizeDelta = new Vector2(294, 56);
                button.Label.rectTransform.anchoredPosition = new Vector2(-86, 0);
                WorldUi.Text(button.Content, font, track.Credit, new Vector2(69, 0), new Vector2(324, 44),
                    17, Secondary, TextAlignmentOptions.Right);
            }
            MakeControl(musicPage, "关闭音乐", new Vector2(0, -142), new Vector2(508, 56), 24,
                () => music.Choose(0), () => music.Selection == 0);

            timeMotion = MakePanel("Observation timeline", new Vector2(0, -140), new Vector2(638, 78));
            var timePage = timeMotion.Rect;
            var contextStrip = Rounded(timePage, new Vector2(0, -62), new Vector2(600, 32),
                new Color32(11, 19, 25, 154), roundedFill);
            timelineContext = WorldUi.Text(contextStrip.rectTransform, font, "", Vector2.zero,
                new Vector2(578, 30), 18, Secondary);
            timelineContext.enableAutoSizing = true;
            timelineContext.fontSizeMin = 15;
            timelineContext.fontSizeMax = 18;
            timelineContext.overflowMode = TextOverflowModes.Ellipsis;
            MakeControl(timePage, "现在", new Vector2(183f, 0f), new Vector2(74f, 46f), 19,
                () => ReturnToCurrentTime?.Invoke()).Quiet = true;
            MakeControl(timePage, "设置", new Vector2(266f, 0f), new Vector2(78f, 46f), 19,
                () => SetPage(page == Page.TimeOptions ? Page.Time : Page.TimeOptions),
                () => page == Page.TimeOptions, showSwitch: false).Quiet = true;

            const float rulerX = -82f;
            timeline = MakeControl(timePage, "", new Vector2(rulerX, 9), new Vector2(444, 43), 20, null);
            timeline.ExactHitOnly = true;
            timeline.Background.name = "Time scrub rail";
            timeline.Quiet = true;
            daylightTexture = new Texture2D(daylightPixels.Length, 1, TextureFormat.RGBA32, false)
            {
                name = "Solar altitude timeline",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            daylightSprite = Sprite.Create(daylightTexture, new Rect(0, 0, daylightPixels.Length, 1), Vector2.one * 0.5f);
            var bar = WorldUi.Image(timeline.Content, Vector2.zero, new Vector2(TimelineRailWidth, 5f), Color.white);
            bar.sprite = daylightSprite;
            timeThumb = Rounded(timeline.Content, Vector2.zero, new Vector2(10f, 19f), Secondary, roundedFill).rectTransform;
            for (int i = 0; i < timelineTicks.Length; i++)
            {
                float x = rulerX + (i / 4f - 0.5f) * TimelineRailWidth;
                WorldUi.Image(timePage, new Vector2(x, -4f), new Vector2(1.2f, 5f), Secondary);
                timelineTicks[i] = WorldUi.Text(timePage, font, "", new Vector2(x, -21f),
                    new Vector2(55f, 24f), 17, Secondary);
            }

            timeOptionsMotion = MakePanel("Observation time settings", Vector2.zero, new Vector2(480, 166));
            var options = timeOptionsMotion.Rect;
            timelineStamp = WorldUi.Text(options, font, "", new Vector2(-84f, 51f),
                new Vector2(266f, 43f), 23, Ink, TextAlignmentOptions.Left);
            timeStepBack = MakeControl(options, "前一天", new Vector2(-151f, -28f), new Vector2(135f, 41f), 20,
                () => ShiftObservationDay?.Invoke(-1));
            timeStepForward = MakeControl(options, "后一天", new Vector2(151f, -28f), new Vector2(135f, 41f), 20,
                () => ShiftObservationDay?.Invoke(1));

            BuildOptions(options, supportsPassthrough);
            BuildCatalogue();
            BuildGallery();
            SetPage(Page.Sky);
            RefreshStyles(null);
        }

        internal void UpdatePose(Transform head, Quaternion worldToHorizontal, float deltaTime)
        {
            if (page == Page.Search)
                UpdateSearchInput();
            Quaternion level = Quaternion.LookRotation(head.forward,
                Mathf.Abs(head.forward.y) < 0.98f ? Vector3.up : head.up);
            if (!placed)
            {
                anchor = level;
                placed = true;
            }
            anchor = Quaternion.Slerp(anchor, level, 1f - Mathf.Exp(-12f * deltaTime));
            anchor = Quaternion.RotateTowards(level, anchor, 5f);
            root.SetPositionAndRotation(head.position + anchor * (Vector3.forward * 2.12f), anchor);
            root.localScale = Vector3.one * (LargeUi ? 0.00208f : 0.00188f);
            AnimateInterface(deltaTime);

            if (northAim.gameObject.activeSelf)
                northAim.SetPositionAndRotation(head.position + head.forward * 2.12f, Quaternion.LookRotation(head.forward, head.up));

            Vector3 forward = worldToHorizontal * head.forward;
            if (forward.x * forward.x + forward.z * forward.z > 0.0025f)
                heading = SkyCatalogue.HorizontalCoordinates(forward).x;
            if (float.IsInfinity(displayedHeading) || Mathf.Abs(Mathf.DeltaAngle(displayedHeading, heading)) >= 0.2f)
            {
                displayedHeading = heading;
                for (int i = 0; i < cardinalLabels.Length; i++)
                {
                    float angle = (i * 90f - heading) * Mathf.Deg2Rad;
                    cardinalLabels[i].rectTransform.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 26f;
                }
                compassNeedle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, heading);
            }
        }

        internal void ConfigureReferences(Func<int> selected, Func<int, int, bool> eligible)
        {
            currentTarget = selected;
            canUseReference = eligible;
        }

        private void SetReferenceMode(bool dual)
        {
            dualReference = dual;
            singleTarget.Background.gameObject.SetActive(!dual);
            firstTarget.Background.gameObject.SetActive(dual);
            secondTarget.Background.gameObject.SetActive(dual);
            northHint.text = dual
                ? $"依次对准两颗天体，方位相差至少 {PlanetariumPrototype.MinimumReferenceSeparation:0}°。"
                : "选月球、行星或亮星，用中央准星对准实物。";
            string first = firstTargetId < 0 ? "选择天体" : search.ReferenceName(firstTargetId);
            singleTarget.Label.text = firstTargetId < 0 ? first : "参照天体 · " + first;
            firstTarget.Label.text = firstTargetId < 0 ? "选择第一颗" : "1 · " + first;
            secondTarget.Label.text = secondTargetId < 0 ? "选择第二颗" : "2 · " + search.ReferenceName(secondTargetId);
        }

        private void PickReference(int slot)
        {
            if (slot == 2 && firstTargetId < 0)
            {
                SetNorthStatus(null, "请先选择第一颗天体。");
                return;
            }
            referenceSlot = slot;
            SetPage(Page.Search);
        }

        private void SelectReference(int target)
        {
            SetNorthStatus(null, "请核对观测地点，确认后开始对准。");
            if (referenceSlot == 1)
            {
                firstTargetId = target;
                if (!canUseReference(secondTargetId, target))
                    secondTargetId = -1;
            }
            else
                secondTargetId = target;
            SetPage(Page.North);
        }

        internal void SetNorthStatus(string badge, string details)
        {
            if (badge != null)
            {
                northBadge.text = badge;
                northBadge.color = badge == "真北" ? Accent : Secondary;
            }
            northDetails.text = details;
        }

        internal void ShowNorthCountdown(int seconds)
            => ShowNorthGuide(seconds > 0 ? $"对准北方   {seconds}" : "");

        internal void ShowNorthGuide(string message)
        {
            bool active = message.Length > 0 && page == Page.North;
            northCountdown.text = message;
            northAim.gameObject.SetActive(active);
            northMotion.SetVisible(page == Page.North && !active);
            LayoutNavigation();
        }

        internal void SetLocationStatus(DeviceLocationStatus status, DeviceLocationFix? fix, bool currentFix)
        {
            string reported = Manual ? "" : fix?.City ?? "";
            bool siteChanged = cityLatitude != displayedLatitude || cityLongitude != displayedLongitude ||
                cityFromIp != reported || displayedManualMode != Manual || displayedFix.HasValue != fix.HasValue;
            if (siteChanged)
            {
                cityLatitude = displayedLatitude;
                cityLongitude = displayedLongitude;
                cityFromIp = reported;
                if (!Manual && !fix.HasValue)
                    locationCity.text = "北京";
                else
                {
                    bool useReported = reported.Length > 0 && font.HasCharacters(reported);
                    double distance = double.NaN;
                    string name = useReported ? reported : ObservationCities.Nearest(cityLatitude, cityLongitude, out distance);
                    locationCity.text = name.Length == 0 ? "附近未匹配到城市" :
                        distance >= 5 ? FormattableString.Invariant($"{name}附近 · 约 {distance:0} km") : name + "附近";
                }
            }
            if (!siteChanged && displayedLocationStatus == status && displayedFix?.Timestamp == fix?.Timestamp &&
                displayedCurrentFix == currentFix && displayedManualMode == Manual)
                return;

            displayedLocationStatus = status;
            displayedFix = fix;
            displayedCurrentFix = currentFix;
            displayedManualMode = Manual;

            string mode = Manual ? "手动坐标" : !fix.HasValue ? "默认地点" :
                !currentFix || fix.Value.Cached ? "上次定位" :
                fix.Value.Source == LocationSource.Ip ? "IP 估算" :
                fix.Value.Source == LocationSource.Network ? "网络定位" : fix.Value.Approximate ? "低精度定位" : "设备定位";
            locationMode.text = "当前 · " + mode;
            siteCaption = mode + " · " + locationCity.text;
            northSite.text = siteCaption;
            UpdateTimelineContext();
            if (Manual)
            {
                locationStatus.text = "按坐标估算城市";
                locationMetadata.text = "";
                return;
            }
            locationStatus.text = status switch
            {
                DeviceLocationStatus.Waiting => "等待设备定位",
                DeviceLocationStatus.PermissionPrompt => "等待定位授权",
                DeviceLocationStatus.PermissionDenied => "未授予定位权限",
                DeviceLocationStatus.PermissionTimeout => "未收到定位授权",
                DeviceLocationStatus.Locating => "正在获取设备位置",
                DeviceLocationStatus.IpLocating => "正在估算所在城市",
                DeviceLocationStatus.IpFailed => "IP 定位失败",
                DeviceLocationStatus.Located => !currentFix ? "位置已过时" :
                    fix.Value.Source == LocationSource.Ip ? "城市级估算" : fix.Value.Cached ? "已使用定位缓存" :
                    fix.Value.Approximate ? "已获取低精度定位" : "已获取设备位置",
                DeviceLocationStatus.SystemOff => "系统定位已关闭",
                DeviceLocationStatus.Unavailable => "设备定位不可用",
                DeviceLocationStatus.Expired => "定位缓存已过期",
                DeviceLocationStatus.Inaccurate => "定位精度不足",
                DeviceLocationStatus.NoNewFix => "未取得新的位置",
                DeviceLocationStatus.Suspended => "设备定位已暂停",
                DeviceLocationStatus.Unsupported => Application.isEditor ? "编辑器无设备定位" : "此设备无定位服务",
                _ => "定位超时"
            };

            if (fix.HasValue)
            {
                var sample = fix.Value;
                if (sample.AccuracyMeters <= 0)
                {
                    locationMetadata.text = sample.Timestamp.ToLocalTime().ToString("MM-dd HH:mm", Invariant)
                        + (sample.Source == LocationSource.Ip ? "  ·  网络出口可能有偏差" : "  ·  上次观测地");
                    return;
                }
                string accuracy = sample.AccuracyMeters < 1000f
                    ? string.Format(Invariant, "{0:0} m", sample.AccuracyMeters)
                    : string.Format(Invariant, "{0:0.#} km", sample.AccuracyMeters / 1000f);
                locationMetadata.text = sample.Timestamp.ToLocalTime().ToString("MM-dd HH:mm:ss", Invariant)
                    + "  ·  精度约 " + accuracy;
            }
            else
            {
                locationMetadata.text = status switch
                {
                    DeviceLocationStatus.PermissionDenied or DeviceLocationStatus.PermissionTimeout => "在系统设置授权后重试",
                    DeviceLocationStatus.SystemOff => "打开系统定位后重试",
                    DeviceLocationStatus.TimedOut or DeviceLocationStatus.Expired or DeviceLocationStatus.Inaccurate or
                        DeviceLocationStatus.Unavailable => "可重新定位或输入坐标",
                    _ => ""
                };
            }
        }

        internal void UpdateReadout(ObservationClock observation, DateTimeOffset realNow, double lat, double lon)
        {
            var now = observation.Local(observation.Instant(realNow));
            timeCaption.text = observation.Caption(now, realNow);
            timeDigits.text = now.ToString("HH:mm", Invariant);
            latestDateDigits = now.ToString(DateFormat, Invariant);
            if (page == Page.Location && !Manual && !draftChanged &&
                (displayedLatitude != lat || displayedLongitude != lon))
            {
                latitude = lat.ToString("0.#####", Invariant);
                longitude = lon.ToString("0.#####", Invariant);
                RefreshDraft();
            }
            displayedLatitude = lat;
            displayedLongitude = lon;

            if (!TimelineVisible)
                return;
            timelineStamp.text = now.ToString("yyyy-MM-dd   HH:mm", Invariant);
            zoneText.text = observation.ZoneLabel + now.ToString("  'UTC'zzz", Invariant);
            string zone = observation.ZoneSummary(now);
            if (zoneCaption != zone)
            {
                zoneCaption = zone;
                UpdateTimelineContext();
            }
            timeThumb.anchoredPosition = new Vector2((observation.CurrentFraction(realNow) - 0.5f) * TimelineRailWidth, 0f);
            UpdateDaylightScale(observation, lat, lon);
        }

        private void UpdateTimelineContext()
        {
            timelineContext.text = zoneCaption + "     " + siteCaption;
        }

        internal bool IsTimeline(Control control) => control == timeline;

        internal bool TryTimelineFraction(Ray ray, out float fraction)
        {
            fraction = 0f;
            if (!TimelineVisible || !new Plane(root.forward, root.position).Raycast(ray, out float distance))
                return false;
            Vector3 local = timeline.Background.rectTransform.InverseTransformPoint(ray.GetPoint(distance));
            fraction = Mathf.Clamp01(local.x / TimelineRailWidth + 0.5f);
            return true;
        }

        internal Vector3 TimelineRight => root.right;

        private void UpdateDaylightScale(ObservationClock observation, double latitude, double longitude)
        {
            if (cachedWindowStart == observation.WindowStart && cachedWindowEnd == observation.WindowEnd &&
                cachedLatitude == latitude && cachedLongitude == longitude && cachedAtmosphere == SimulateAtmosphere)
                return;

            cachedWindowStart = observation.WindowStart;
            cachedWindowEnd = observation.WindowEnd;
            cachedAtmosphere = SimulateAtmosphere;
            cachedLatitude = latitude;
            cachedLongitude = longitude;
            var observer = new Observer(latitude, longitude, 0);
            Color night = new Color32(53, 61, 88, 255);
            Color dusk = new Color32(93, 73, 91, 255);
            Color day = new Color32(78, 111, 125, 255);
            for (int i = 0; i < daylightPixels.Length; i++)
            {
                var time = new AstroTime(observation.TimeAt((double)i / (daylightPixels.Length - 1)).UtcDateTime);
                var sun = Astronomy.Equator(Body.Sun, time, observer, EquatorEpoch.OfDate, Aberration.Corrected);
                float altitude = (float)Astronomy.Horizon(time, observer, sun.ra, sun.dec, SimulateAtmosphere ? Refraction.Normal : Refraction.None).altitude;
                float twilight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-18f, -3f, altitude));
                float daylight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, 13f, altitude));
                daylightPixels[i] = Color.Lerp(Color.Lerp(night, dusk, twilight), day, daylight);
            }
            daylightTexture.SetPixels32(daylightPixels);
            daylightTexture.Apply(false);
            for (int i = 0; i < timelineTicks.Length; i++)
                timelineTicks[i].text = observation.Local(observation.TimeAt(i / 4.0)).ToString("HH:mm", Invariant);
        }

        internal void SetInputStatus(string message)
        {
            if (inputStatus.text != message)
                inputStatus.text = message;
        }

        internal void SetSelection(string name, string description, string descriptionLong = "", string credit = "",
            DeepSkyTargets.Target photo = null, string kind = "", string summaryValue = "")
        {
            hasSelection = !string.IsNullOrEmpty(name);
            if (selectionName.text != name)
            {
                placedCard = null;
                cardSide = CardSide.None;
                targetInView = false;
            }
            selectionKind.text = summaryValue.Length == 0 ? kind : kind + "  ·  " + summaryValue;
            selectionName.text = name;
            selectionDetail.text = description;
            SetBodyPortrait(null);
            objectKind.text = kind;
            objectName.text = name;
            objectDetails.text = descriptionLong;
            objectCredit.text = credit;
            selectedPhoto = photo;
            objectSource.Background.gameObject.SetActive(photo != null);
            if (!hasSelection && page == Page.Object)
                SetPage(Page.Sky);
            UpdateTargetCardVisibility();
        }

        private PanelMotion Foreground => page switch
        {
            Page.SkySettings => skySettingsMotion,
            Page.Culture => cultureMotion,
            Page.Landscape => landscapeMotion,
            Page.Location => locationMotion,
            Page.Object => detailsMotion,
            Page.Time => timeMotion,
            Page.TimeOptions => timeOptionsMotion,
            Page.Music => musicMotion,
            Page.North => northMotion,
            Page.Date => dateMotion,
            Page.Display => displayMotion,
            Page.Credits => creditsMotion,
            Page.Catalogue => catalogueMotion,
            Page.Gallery => galleryMotion,
            Page.Search => searchMotion,
            Page.Guide => guideMotion,
            Page.Exit => exitMotion,
            Page.Sky => summaryMotion,
            _ => null
        };

        private void LayoutNavigation()
        {
            menuMotion.SetVisible(HasToolbar(page) && !northAim.gameObject.activeSelf);
        }

        internal Control Hit(Ray ray, out bool overPanel, out float distance, bool gaze)
        {
            overPanel = false;
            distance = 0f;
            if (UiHidden)
                return null;
            var plane = new Plane(root.forward, root.position);
            if (!plane.Raycast(ray, out distance))
                return null;

            Vector3 world = ray.GetPoint(distance);
            var dialPoint = compass.Background.rectTransform.InverseTransformPoint(world);
            if (dialPoint.x * dialPoint.x + dialPoint.y * dialPoint.y <= CompassTouchRadius * CompassTouchRadius)
            {
                overPanel = true;
                return compass;
            }

            if (Contains(timeChip.Background.rectTransform, world))
            {
                overPanel = true;
                return timeChip;
            }

            PanelMotion foreground = Foreground;
            if (foreground != null && InPanel(foreground, world))
            {
                overPanel = true;
                return ControlAt(foreground, world, gaze);
            }
            if (page == Page.TimeOptions && InPanel(timeMotion, world))
            {
                overPanel = true;
                return ControlAt(timeMotion, world, gaze);
            }
            if (HasToolbar(page) && InPanel(menuMotion, world))
            {
                overPanel = true;
                return ControlAt(menuMotion, world, gaze);
            }
            foreach (var motion in panels)
            {
                if (InPanel(motion, world))
                {
                    overPanel = true;
                    break;
                }
            }
            return null;
        }

        private Control ControlAt(PanelMotion foreground, Vector3 world, bool gaze)
        {
            if (!foreground.Interactive)
                return null;
            Vector2 local = foreground.Rect.InverseTransformPoint(world);
            Control nearest = null;
            float best = float.PositiveInfinity;
            foreach (var control in foreground.Buttons)
            {
                if (!control.Background.gameObject.activeInHierarchy)
                    continue;
                Rect bounds = control.HitArea;
                if (bounds.Contains(local))
                    return control;
                if (!gaze || control.ExactHitOnly)
                    continue;
                // Resolve narrow gaps inside this panel only. A direct hit always wins.
                Vector2 offset = local - bounds.center;
                float dx = Mathf.Max(0f, Mathf.Abs(offset.x) - bounds.width * 0.5f);
                float dy = Mathf.Max(0f, Mathf.Abs(offset.y) - bounds.height * 0.5f);
                float distanceSquared = dx * dx + dy * dy;
                if (distanceSquared > 36f)
                    continue;
                float score = distanceSquared + 0.001f * offset.sqrMagnitude;
                if (control == focused)
                    score -= 9f;
                if (score < best)
                {
                    nearest = control;
                    best = score;
                }
            }
            return nearest;
        }

        internal bool IsControlInteractive(Control control)
        {
            if (UiHidden || control == null || !control.Background.gameObject.activeInHierarchy)
                return false;
            if (control.Parent == utilityRoot)
                return true;
            foreach (var motion in panels)
                if (control.Parent == motion.Rect)
                    return motion.Interactive;
            return false;
        }

        internal bool IsNearControl(Control control, Ray ray)
        {
            if (control.ExactHitOnly)
                return false;
            var plane = new Plane(root.forward, root.position);
            if (!plane.Raycast(ray, out float distance))
                return false;
            var rect = control.Background.rectTransform;
            Vector3 point = rect.InverseTransformPoint(ray.GetPoint(distance));
            const float padding = 8f;
            if (control == compass)
                return point.x * point.x + point.y * point.y <=
                    (CompassTouchRadius + padding) * (CompassTouchRadius + padding);
            Rect bounds = rect.rect;
            return point.x >= bounds.xMin - padding && point.x <= bounds.xMax + padding &&
                point.y >= bounds.yMin - padding && point.y <= bounds.yMax + padding;
        }

        internal void RefreshStyles(Control control) => focused = control;

        internal void SetPressed(Control control) => pressed = control;

        internal void Activate(Control control)
        {
            control.Pulse = 1f;
            if (control.Press == null)
                return;
            control.Press.Invoke();
            if (control.IsOn != null && (control.Parent == skySettingsMotion.Rect || control.Parent == landscapeMotion.Rect ||
                control.Parent == displayMotion.Rect))
                SaveDisplay();
        }

        internal void SetRuntimeActive(bool active)
        {
            if (!active)
                SetSearchKeyboard(null);
            placed = false;
            root.gameObject.SetActive(active);
        }

        internal void Dispose()
        {
            SetSearchKeyboard(null);
            if (root) UnityEngine.Object.Destroy(root.gameObject);
            UnityEngine.Object.Destroy(compassSprite);
            UnityEngine.Object.Destroy(compassTexture);
            UnityEngine.Object.Destroy(daylightSprite);
            UnityEngine.Object.Destroy(daylightTexture);
            DisposeSprite(dialSprite);
            foreach (var icon in toolbarIcons)
                UnityEngine.Object.Destroy(icon);
            UnityEngine.Object.Destroy(iconAtlas);
            DisposeSprite(roundedFill);
            DisposeSprite(roundedEdge);
        }

        private void AnimateInterface(float deltaTime)
        {
            float motionDelta = ReducedMotion ? 1f : deltaTime;
            float opacity = UiHidden ? 0f : 1f;
            if (interfaceGroup.alpha != opacity)
                interfaceGroup.alpha = Mathf.MoveTowards(interfaceGroup.alpha, opacity, motionDelta / 0.17f);
            foreach (var motion in panels)
                motion.Update(motionDelta, HighContrast);

            // Both rows travel together only on open/close. Changing tabs just crossfades the pages.
            float shift = (ToolbarOpenY - ToolbarStartY) * menuMotion.Opacity;
            if (utilityRoot.anchoredPosition.y != shift)
            {
                utilityRoot.anchoredPosition = new Vector2(0f, shift);
                menuMotion.Rect.anchoredPosition = new Vector2(0f, ToolbarStartY + shift);
            }

            float focusBlend = 1f - Mathf.Exp(-23f * deltaTime);
            foreach (var motion in panels)
            {
                if (!motion.Rect.gameObject.activeInHierarchy)
                    continue;
                foreach (var control in motion.Buttons)
                    if (control.Background.gameObject.activeSelf)
                        AnimateControl(control, deltaTime, focusBlend);
            }

            AnimateUtility(compass, deltaTime, focusBlend);
            AnimateUtility(timeChip, deltaTime, focusBlend);
            compassDial.color = Color.Lerp(new Color32(231, 237, 241, 224), (Color32)Color.white,
                Mathf.Max(compass.Focus, HasToolbar(page) || HighContrast ? 1f : 0f));
            compassNeedle.color = Color.Lerp(Secondary, Accent, Mathf.Max(0.52f, compass.Focus));
            timeCaption.color = Color.Lerp(Secondary, Ink, timeChip.Focus);
            timeDigits.color = Color.Lerp(HighContrast ? Ink : new Color32(198, 213, 222, 232), Ink, timeChip.Focus);
            timeChip.Background.color = Color.Lerp(HighContrast ? new Color32(17, 26, 37, 246) : new Color32(12, 20, 28, 151), Hover,
                Mathf.Max(timeChip.Focus * 0.78f, TimelineVisible ? 0.19f : 0f));
        }

        private void AnimateUtility(Control control, float deltaTime, float blend)
        {
            control.Focus = Mathf.Lerp(control.Focus, focused == control ? 1f : 0f, blend);
            control.Down = Mathf.Lerp(control.Down, pressed == control ? 1f : 0f, blend);
            control.Pulse = Mathf.MoveTowards(control.Pulse, 0f, deltaTime * 5.5f);
            control.Content.localScale = Vector3.one * (ReducedMotion ? 1f : 1f + control.Focus * 0.055f - control.Down * 0.055f);
            control.Content.anchoredPosition = ReducedMotion ? Vector2.zero : Vector2.up * (control.Focus - control.Down + control.Pulse);
        }

        private void AnimateControl(Control control, float deltaTime, float blend)
        {
            control.Focus = Mathf.Lerp(control.Focus, focused == control ? 1f : 0f, blend);
            control.Down = Mathf.Lerp(control.Down, pressed == control ? 1f : 0f, blend);
            control.Toggle = Mathf.Lerp(control.Toggle, control.IsOn?.Invoke() == true ? 1f : 0f,
                1f - Mathf.Exp(-16f * deltaTime));
            control.Pulse = Mathf.MoveTowards(control.Pulse, 0f, deltaTime * 5.5f);

            float emphasis = Mathf.Max(control.Focus, control.Pulse * 0.75f);
            Color offFill = HighContrast ? new Color32(35, 48, 65, 255) : control.Quiet ? Color.clear : Surface;
            Color fill = Color.Lerp(offFill, Active, control.Toggle);
            control.Background.color = control.Destructive
                ? Color.Lerp(Color.Lerp(ExitFill, ExitHover, emphasis), ExitPressed, control.Down)
                : Color.Lerp(Color.Lerp(fill, Hover, emphasis), Active, control.Down * 0.6f);
            Color border = control.Quiet ? Color.clear : new Color32(158, 181, 194, 17);
            float ring = Mathf.Max(emphasis * 0.62f, control.Toggle * 0.26f);
            control.Border.color = Color.Lerp(border, control.Destructive ? ExitRim : Accent,
                HighContrast ? Mathf.Max(0.48f, ring) : ring);
            float lift = ReducedMotion ? 0f : 1.7f * control.Focus - 1.7f * control.Down + control.Pulse;
            control.Content.localPosition = new Vector3(0f, lift, 0f);
            control.Content.localScale = Vector3.one * (ReducedMotion ? 1f : 1f + 0.032f * control.Focus - 0.046f * control.Down);
            Color label = HighContrast || !control.Quiet ? Ink : Secondary;
            control.Label.color = Color.Lerp(label, Ink, Mathf.Max(emphasis, control.Toggle));
            if (control.Icon)
                control.Icon.color = Color.Lerp(Secondary, Accent, Mathf.Max(emphasis, control.Toggle));
            if (control.Mark)
                control.Mark.color = new Color(Accent.r / 255f, Accent.g / 255f, Accent.b / 255f, control.Toggle);
            if (control.Track)
            {
                control.Track.color = Color.Lerp(SwitchOff, Accent, control.Toggle);
                control.Thumb.color = Color.Lerp(Secondary, new Color32(10, 31, 39, 255), control.Toggle);
                control.Thumb.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-8f, 8f, control.Toggle), 0f);
            }
        }

        private PanelMotion MakePanel(string name, Vector2 position, Vector2 size)
        {
            var frame = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(root, false);
            frame.sizeDelta = size;
            frame.anchoredPosition = position;
            Rounded(frame, new Vector2(0, -2), size + new Vector2(3, 3), new Color32(5, 9, 15, 55), roundedFill)
                .pixelsPerUnitMultiplier = 0.69f;
            var background = Rounded(frame, Vector2.zero, size, Panel, roundedFill);
            background.pixelsPerUnitMultiplier = 0.72f;
            Rounded(frame, Vector2.zero, size, Edge, roundedEdge).pixelsPerUnitMultiplier = 0.72f;
            var motion = new PanelMotion(frame, background);
            panels.Add(motion);
            return motion;
        }

        private Control MakeControl(RectTransform parent, string text, Vector2 position, Vector2 size, int typeSize,
            Action press, Func<bool> isOn = null, bool round = true, bool showSwitch = true)
        {
            var image = round ? Rounded(parent, position, size, Surface, roundedFill) :
                WorldUi.Image(parent, position, size, Ink);
            image.name = text;
            var content = new GameObject("Button content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(image.rectTransform, false);
            content.sizeDelta = size;

            var control = new Control
            {
                Background = image,
                Content = content,
                Parent = parent,
                HitArea = new Rect(position - size * 0.5f, size),
                Press = press,
                IsOn = isOn,
                Toggle = isOn?.Invoke() == true ? 1f : 0f,
                Label = WorldUi.Text(content, font, text, Vector2.zero, size, typeSize, Ink)
            };
            if (round)
            {
                control.Border = Rounded(image.rectTransform, Vector2.zero, size, Edge, roundedEdge);
                control.Border.transform.SetAsFirstSibling();
                foreach (var motion in panels)
                {
                    if (motion.Rect != parent)
                        continue;
                    motion.Buttons.Add(control);
                    break;
                }
            }
            if (isOn != null && showSwitch &&
                (parent == skySettingsMotion?.Rect || parent == landscapeMotion?.Rect || parent == displayMotion?.Rect || parent == locationPage))
            {
                control.Label.alignment = TextAlignmentOptions.Left;
                control.Label.rectTransform.anchoredPosition = new Vector2(-18, 0);
                control.Label.rectTransform.sizeDelta = new Vector2(size.x - 60, size.y);
                control.Track = Rounded(content, new Vector2(size.x * 0.5f - 28f, 0),
                    new Vector2(36, 20), SwitchOff, roundedFill);
                control.Track.pixelsPerUnitMultiplier = 2f;
                control.Thumb = Rounded(control.Track.rectTransform, Vector2.zero,
                    new Vector2(13, 13), Ink, roundedFill);
            }
            return control;
        }

        private static Image Rounded(RectTransform parent, Vector2 position, Vector2 size, Color color, Sprite sprite)
        {
            var image = WorldUi.Image(parent, position, size, color);
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            return image;
        }

        private static bool InPanel(PanelMotion motion, Vector3 world) =>
            motion.Rect.gameObject.activeSelf && Contains(motion.Rect, world);

        private static void DisposeSprite(Sprite sprite)
        {
            UnityEngine.Object.Destroy(sprite.texture);
            UnityEngine.Object.Destroy(sprite);
        }

        private void ToggleMenu() => SetPage(HasToolbar(page) ? Page.Sky : Page.Menu);

        private void ToggleTimeline()
        {
            if (TimelineVisible)
            {
                SetPage(Page.Sky);
                return;
            }
            SetPage(Page.Time);
            TimelineOpened?.Invoke();
        }

        internal void BeginTimelineScrub()
        {
            if (page == Page.TimeOptions)
                SetPage(Page.Time);
        }

        internal bool DismissOverlay()
        {
            // Consume the first empty-sky click on return so it does not clear the target.
            if (!UiHidden && !BlocksSky)
                return false;
            SetPage(Page.Sky);
            return true;
        }

        private void OpenObject()
        {
            SetPage(Page.Object);
            ObjectOpened?.Invoke();
        }
        internal event Action ObjectOpened;

        private void CloseObject() => SetPage(Page.Sky);

        private void ShowMenu() => SetPage(Page.Menu);

        private void SetPage(Page next)
        {
            Page previous = page;
            if (next != Page.Search)
                referenceSlot = 0;
            if (next == Page.North)
            {
                if (previous != Page.Search)
                {
                    int target = currentTarget();
                    firstTargetId = canUseReference(target, -1) ? target : -1;
                    secondTargetId = -1;
                }
                SetReferenceMode(dualReference);
            }
            page = next;
            if (previous == Page.Search && next != Page.Search)
                SetSearchKeyboard(null);
            if (next == Page.Search)
                OpenSearch();
            searchMotion?.SetVisible(next == Page.Search);
            if (previous == Page.North && next != Page.North)
                NorthCalibrationCancelled?.Invoke();
            northMotion.SetVisible(next == Page.North && !northAim.gameObject.activeSelf);
            LayoutNavigation();
            guideMotion.SetVisible(next == Page.Guide);
            exitMotion.SetVisible(next == Page.Exit);
            skySettingsMotion.SetVisible(next == Page.SkySettings);
            landscapeMotion.SetVisible(next == Page.Landscape);
            cultureMotion.SetVisible(next == Page.Culture);
            locationMotion.SetVisible(next == Page.Location);
            timeMotion.SetVisible(TimelineVisible);
            timeOptionsMotion.SetVisible(next == Page.TimeOptions);
            musicMotion.SetVisible(next == Page.Music);
            dateMotion.SetVisible(next == Page.Date);
            displayMotion.SetVisible(next == Page.Display);
            creditsMotion.SetVisible(next == Page.Credits);
            catalogueMotion.SetVisible(next == Page.Catalogue);
            galleryMotion.SetVisible(next == Page.Gallery);
            UpdateTargetCardVisibility();
        }

        private void SetAutomatic()
        {
            Manual = false;
            draftChanged = false;
            UseAutomaticLocation?.Invoke();
            latitude = displayedLatitude.ToString("0.#####", Invariant);
            longitude = displayedLongitude.ToString("0.#####", Invariant);
            replaceOnNextKey = true;
            RefreshDraft();
        }

        private void EditFromCurrent()
        {
            draftChanged = false;
            latitude = displayedLatitude.ToString("0.#####", Invariant);
            longitude = displayedLongitude.ToString("0.#####", Invariant);
            SetPage(Page.Location);
            SelectField(false);
            RefreshDraft();
        }

        private void SelectField(bool useLongitude)
        {
            editingLongitude = useLongitude;
            replaceOnNextKey = true;
        }

        private void Edit(string key)
        {
            if (key == "应用")
            {
                if (double.TryParse(latitude, NumberStyles.Float, Invariant, out var lat) &&
                    double.TryParse(longitude, NumberStyles.Float, Invariant, out var lon) &&
                    PlanetariumPrototype.ValidCoordinates(lat, lon))
                {
                    Manual = true;
                    CoordinatesApplied?.Invoke(lat, lon);
                    ShowMenu();
                }
                else
                {
                    notice.text = "纬度须在 ±90° 内，经度须在 ±180° 内";
                    notice.color = Warning;
                }
                return;
            }

            draftChanged = true;
            ref string field = ref (editingLongitude ? ref longitude : ref latitude);
            if (key == "清空")
                field = "";
            else if (key == "退格")
                field = field.Length > 0 ? field.Substring(0, field.Length - 1) : "";
            else if (key == "±")
                field = field.StartsWith("-", StringComparison.Ordinal) ? field.Substring(1) : "-" + field;
            else
            {
                if (replaceOnNextKey)
                    field = "";
                if (field.Length < 12 && (key != "." || !field.Contains(".")))
                    field += key;
            }
            replaceOnNextKey = false;
            RefreshDraft();
        }

        private void RefreshDraft()
        {
            latitudeField.Label.text = "纬度  " + latitude;
            longitudeField.Label.text = "经度  " + longitude;
            notice.text = "纬度 ±90°   ·   经度 ±180°";
            notice.color = Secondary;
        }

        private static bool Contains(RectTransform rect, Vector3 point)
        {
            var local = rect.InverseTransformPoint(point);
            return rect.rect.Contains(new Vector2(local.x, local.y));
        }

        private sealed class PanelMotion
        {
            internal RectTransform Rect { get; }
            internal readonly List<Control> Buttons = new();
            internal bool Interactive => visible && progress >= 0.65f;
            internal float Opacity => group.alpha;

            private readonly CanvasGroup group;
            private readonly Image background;
            private bool visible;
            private float progress;

            internal PanelMotion(RectTransform rect, Image background)
            {
                Rect = rect;
                this.background = background;
                group = rect.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                group.blocksRaycasts = false;
                rect.gameObject.SetActive(false);
            }

            internal void SetVisible(bool active)
            {
                visible = active;
                if (active && !Rect.gameObject.activeSelf)
                    Rect.gameObject.SetActive(true);
            }

            internal void Place(Vector2 position, float scaleFactor)
            {
                Rect.anchoredPosition = position;
                Rect.localScale = Vector3.one * scaleFactor;
            }

            internal void Update(float deltaTime, bool highContrast)
            {
                if (!Rect.gameObject.activeSelf)
                    return;

                progress = Mathf.MoveTowards(progress, visible ? 1f : 0f, deltaTime / (visible ? 0.23f : 0.17f));
                float eased = progress * progress * (3f - 2f * progress);
                group.alpha = eased;
                background.color = highContrast ? new Color32(11, 18, 30, 255) : Panel;
                if (!visible && progress <= 0f)
                    Rect.gameObject.SetActive(false);
            }
        }

        private static Sprite MakeRoundedSprite(bool stroke)
        {
            const int size = 40;
            const float corner = 12f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - corner - 1f);
                    float dy = Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - corner - 1f);
                    float distance = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude +
                        Mathf.Min(Mathf.Max(dx, dy), 0f) - corner;
                    float coverage = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.7f, 0.7f, distance));
                    if (stroke)
                        coverage *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, -0.8f, distance));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, coverage);
                }
            }
            var texture = CreateTexture("Rounded UI surface", size, pixels);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f, 0,
                SpriteMeshType.FullRect, new Vector4(14, 14, 14, 14));
        }

        private static Texture2D MakeCompassTexture()
        {
            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f - size / 2f) / (size * 0.47f);
                    float py = (y + 0.5f - size / 2f) / (size * 0.47f);
                    float diamond = Mathf.Abs(px) + Mathf.Abs(py);
                    float outer = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.92f, 1.04f, diamond));
                    float stroke = Mathf.InverseLerp(0.69f, 0.91f, diamond);
                    float split = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.055f, 0.055f, py));
                    float alpha = outer * Mathf.Lerp(stroke * 0.72f, 1f, split);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return CreateTexture("Compass needle", size, pixels);
        }

        private static Texture2D CreateTexture(string name, int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }

    internal static class WorldUi
    {
        internal static RectTransform Canvas(string name, Transform parent, Vector2 size, float scale)
        {
            var canvas = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.Canvas)).GetComponent<UnityEngine.Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvas.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * scale;
            return rect;
        }

        internal static Image Image(RectTransform parent, Vector2 position, Vector2 size, Color color)
        {
            var image = new GameObject("Surface", typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            image.color = color;
            image.raycastTarget = false;
            Place(image.rectTransform, parent, position, size);
            return image;
        }

        internal static TextMeshProUGUI Text(RectTransform parent, TMP_FontAsset font, string value, Vector2 position, Vector2 size,
            int fontSize, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var label = new GameObject(value, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = value;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = alignment;
            label.richText = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            Place(label.rectTransform, parent, position, size);
            return label;
        }

        internal static TextMeshPro SkyText(string name, Transform parent, TMP_FontAsset font, Vector2 size,
            float fontSize, Color color, int sortingOrder, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var label = new GameObject(name, typeof(TextMeshPro)).GetComponent<TextMeshPro>();
            label.transform.SetParent(parent, false);
            // Perspective TMP scales glyphs to one tenth of the point units used by the Canvas.
            label.rectTransform.sizeDelta = size * 0.1f;
            label.isOrthographic = false;
            label.font = font;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.color = color;
            label.richText = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.text = "";
            var renderer = label.GetComponent<MeshRenderer>();
            renderer.sortingOrder = sortingOrder;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return label;
        }

        private static void Place(RectTransform rect, RectTransform parent, Vector2 position, Vector2 size)
        {
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}

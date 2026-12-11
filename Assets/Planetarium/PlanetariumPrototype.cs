using TMPro;
using System;
using System.Collections;
using System.Threading;
using CosineKitty;
using ByteDance.PICO.XR;
#if ENABLE_PICO_INTERACTION_PACK
using ByteDance.PICO.Interaction;
#endif
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace Planetarium
{
    [DefaultExecutionOrder(100)]
    public sealed partial class PlanetariumPrototype : MonoBehaviour
    {
        private const double BeijingLatitude = 39.9042;
        private const double BeijingLongitude = 116.4074;
        private const float NorthCountdown = 3f;
        private const float NorthSampleWindow = 0.55f;
        private static readonly int NorthProperty = Shader.PropertyToID("_ObservationNorth");
        private readonly NorthReferenceAnchor northAnchor = new();
        private const float DragThresholdMeters = 0.035f;
        private const float ZoomSensitivity = 5.5f;
        private const float FocusTransitionSeconds = 0.42f;
        private const float ControlFocusEnterSeconds = 0.09f;
        private const float ControlFocusSwitchSeconds = 0.14f;
        private const float ControlFocusExitSeconds = 0.20f;
        private const float MarkerDwellSeconds = 1.5f;
        private const float MarkerExitGraceSeconds = 0.11f;
        private const float CloseTargetSwitchSeconds = 0.09f;
        private static readonly int MarkerDirectionProperty = Shader.PropertyToID("_SelectedDirection");
        private static readonly int MarkerBasisProperty = Shader.PropertyToID("_StarMarkerBasis");
        private const float ControllerZoomPerSecond = 1.15f;
        private readonly SkyAimMotion freeAim = new();
        private readonly ObservatoryControllerInput controllers = new();
        private const float TimelineTravelMeters = 0.60f;
        private const float ScrubRefreshInterval = 1f / 30f;
        private readonly ObservationClock observation = new(TimeZoneInfo.Local);
        private ObservationZones observationZones;
        private int observedMrExposure = -1;
        private readonly EyeHandInput eyeHands = new();
        private readonly SkyLighting lighting = new();

        [SerializeField] private Camera observerCamera;
        [SerializeField] private Material skyMaterial;
        [SerializeField] private Material starMaterial;

        private SkyCatalogue catalogue;
        private SolarSystem solarSystem;
        private DeepSkyLayer deepSkyLayer;
        private HipsSurveyLayer hipsSurvey;
        private DeepSkyCatalogue deepSkyCatalogue;
        private ObservatoryMusic music;
        private SkyLabels labels;
        private HorizonGridLabels gridLabels;
        private HorizonDirections horizonDirections;
        private ObservatoryPanel panel;
        private LineRenderer controllerRay;
        private bool usingController;
        private bool picoRuntime;
        private bool northCalibrated;
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
        private bool picoNorthEvents;
#endif
        private bool northRecoveryNotice;
        internal const float MinimumReferenceSeparation = 30f;
        private const float MaximumNorthDifference = 3f;
        private int celestialReference = -1;
        private int nextReference = -1;
        private Quaternion? firstNorth;
        private bool awaitingReference;
        private float initialElevation;
        private SkyAtmosphere atmosphere;
        private float northCaptureUntil = -1f;
        private float northRelocationAt = -1f;
        private float nextNorthAnchorRead;
        private float northStableSince = -1f;
        private Vector3 northSamples;
        private Vector3 initialNorthSample;
        private float northSampleSince;
        private bool northSampleMoved;
        private Quaternion northReference;
        private Quaternion worldToHorizontal = Quaternion.identity;
        private XRInputSubsystem northInput;
        private int northOriginChanged;
        private bool lastAimWasController;
        private Transform skyRoot;
        private Transform equatorialRoot;
        private MeshRenderer groundRenderer;
        private MeshRenderer lineRenderer;
        private ChineseSkyCulture chineseSky;
        private MeshRenderer chinesePrimaryRenderer;
        private MeshRenderer chineseDetailRenderer;
        private MeshFilter chineseSelectionFilter;
        private Mesh chinesePrimaryMesh;
        private Mesh chineseDetailMesh;
        private Mesh chineseSelectionMesh;
        private Material chineseDetailLines;
        private int highlightedFigure = -1;
        private Mesh starMesh;
        private FaintStarLayer faintStars;
        private Mesh lineMesh;
        private LandscapeKind landscape;
        private LandscapePanorama panorama;
        private Material sky;
        private Material markerMaterial;
        private MeshRenderer markerRenderer;
        private Quaternion publishedSkyRotation;
        private bool? publishedGrid;
        private bool? publishedMilkyWay;
        private Material ground;
        private Material constellationLines;
        private ObservatoryPanel.Control hoveredControl;
        private ObservatoryPanel.Control candidateControl;
        private float candidateControlAt;
        private int hoveredObject = -1;
        private int competingObject = -1;
        private float competitorSince;
        private int selectedObject = -1;
        private float objectFocusedAt;
        private float objectLastSeen;
        private int hoverMarker = -1;
        private float hoverMarkerLastSeen = float.NegativeInfinity;
        private float hoverMarkerOpacity;
        private float zoom = 1f;
        private SkyProjection projection = new(Vector3.forward, 1f);
        private Vector3 zoomAxis = Vector3.forward;
        private Vector3 focusTransitionStartAxis = Vector3.forward;
        private float focusTransitionElapsed = FocusTransitionSeconds;
        private bool pinchActive;
        private bool dragging;
        private bool canZoom;
        private readonly DragAxis dragAxis = new();
        private float pinchAt;
        private float pinchStartZoom;
        private Vector3 pinchAxis;
        private int pressedObject = -1;
        private bool pressedEmptySky;
        private ObservatoryPanel.Control pressedControl;
        private bool passthrough;
        private float groundOpacity = 1f;
        private double latitude = BeijingLatitude;
        private double longitude = BeijingLongitude;
        private DeviceLocation deviceLocation;
        private bool locationReady;
        private float nextLocationReadout;
        private float refreshAt;
        private float nextScrubRefresh;
        private bool timeDirty;
        private bool timelineDragging;
        private float timelineStart;
        private Vector3 timelineAxis;
#if UNITY_EDITOR
        private bool desktopTimelineDragging;
#endif

        private void Start()
        {
            var stars = Resources.Load<TextAsset>("HygBrightStars");
            var lines = Resources.Load<TextAsset>("ModernIauLines");
            var deepCatalogue = Resources.Load<TextAsset>("DeepSky/OpenNgcCatalogue");
            var figureNames = Resources.Load<TextAsset>("ConstellationNames");
            var chineseData = Resources.Load<TextAsset>("ChineseSkyCulture");
            var font = Resources.Load<TMP_FontAsset>("ObservationFontSdf");
            var figureFont = Resources.Load<TMP_FontAsset>("ConstellationFontSdf");
            var objectFont = Resources.Load<TMP_FontAsset>("ObjectLabelFontSdf");
            var outline = Resources.Load<Material>("ObservationSkyOutline");
            if (!outline || !observerCamera || !skyMaterial || !starMaterial || !stars || !lines || !figureNames ||
                !chineseData || !font || !figureFont || !objectFont || !deepCatalogue)
            {
                Debug.LogError("The planetarium is missing a scene reference, catalog, or font.", this);
                enabled = false;
                return;
            }

            catalogue = new SkyCatalogue(stars, lines, figureNames);
            chineseSky = new ChineseSkyCulture(chineseData);
            deepSkyCatalogue = new DeepSkyCatalogue(deepCatalogue);
            skyRoot = new GameObject("Celestial sphere").transform;
            skyRoot.SetParent(transform, false);
            skyRoot.rotation = Quaternion.identity;
            equatorialRoot = new GameObject("J2000 star field").transform;
            equatorialRoot.SetParent(skyRoot, false);

            // Passthrough overlays the sky even across walls and ceilings.
            Shader.SetGlobalFloat("_PlanetariumUseEnvironmentDepth", 0f);
            sky = new Material(skyMaterial);
            var panoramaTexture = Resources.Load<Texture2D>("DeepSky/MilkyWay");
            sky.SetTexture("_MilkyWayPhoto", panoramaTexture);
            sky.SetVector("_GridSteps", new Vector4(HorizonGridLabels.AzimuthStep, HorizonGridLabels.AltitudeStep, 0f, 0f));
            var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "Sky backdrop";
            dome.transform.SetParent(skyRoot, false);
            dome.transform.localScale = Vector3.one * 112f;
            Destroy(dome.GetComponent<Collider>());
            var background = dome.GetComponent<MeshRenderer>();
            ConfigureRenderer(background, sky);

            markerMaterial = new Material(skyMaterial) { renderQueue = 2993 };
            markerMaterial.SetFloat("_MarkerLayer", 1f);
            markerMaterial.SetFloat("_CullMode", (float)UnityEngine.Rendering.CullMode.Off);
            var marker = GameObject.CreatePrimitive(PrimitiveType.Quad);
            marker.name = "Celestial target crosshair";
            marker.transform.SetParent(skyRoot, false);
            Destroy(marker.GetComponent<Collider>());
            markerRenderer = marker.GetComponent<MeshRenderer>();
            ConfigureRenderer(markerRenderer, markerMaterial);
            markerRenderer.enabled = false;

            ground = new Material(skyMaterial) { renderQueue = 2994 };
            ground.SetFloat("_GroundLayer", 1f);
            groundRenderer = AddMesh("Procedural terrain", skyRoot, dome.GetComponent<MeshFilter>().sharedMesh, ground);
            groundRenderer.transform.localScale = dome.transform.localScale;

            starMesh = catalogue.CreateStarMesh();
            AddMesh("HYG stars", equatorialRoot, starMesh, starMaterial);
            faintStars = new FaintStarLayer(equatorialRoot, starMaterial);
            lineMesh = catalogue.CreateConstellationMesh();
            constellationLines = new Material(starMaterial) { renderQueue = 2981 };
            constellationLines.SetFloat("_PointSprites", 0f);
            constellationLines.SetFloat("_FigureStrokeWidth", 0.0026f);
            lineRenderer = AddMesh("Constellation lines", equatorialRoot, lineMesh, constellationLines);
            lineRenderer.enabled = false;
            chinesePrimaryMesh = chineseSky.CreateBackgroundMesh(true);
            chineseDetailMesh = chineseSky.CreateBackgroundMesh(false);
            chineseDetailLines = new Material(constellationLines);
            chineseDetailLines.SetVector("_FigureDetailZoom", new Vector4(
                ChineseSkyCulture.DetailZoomStart, ChineseSkyCulture.DetailZoomFull, 0f, 0f));
            chinesePrimaryRenderer = AddMesh("Chinese sky overview", equatorialRoot, chinesePrimaryMesh, constellationLines);
            chineseDetailRenderer = AddMesh("Chinese sky details", equatorialRoot, chineseDetailMesh, chineseDetailLines);
            chineseSelectionFilter = AddMesh("Highlighted asterism", equatorialRoot, null, constellationLines).GetComponent<MeshFilter>();
            chinesePrimaryRenderer.enabled = false;
            chineseDetailRenderer.enabled = false;

            solarSystem = new SolarSystem(skyRoot, starMaterial);
            deepSkyLayer = new DeepSkyLayer(equatorialRoot);
            hipsSurvey = new HipsSurveyLayer(equatorialRoot, panoramaTexture);
            labels = new SkyLabels(skyRoot, observerCamera, figureFont, objectFont, catalogue, font, outline, deepSkyCatalogue, chineseSky);
            gridLabels = new HorizonGridLabels(skyRoot, observerCamera, font, outline);
            horizonDirections = new HorizonDirections(skyRoot, font, outline);
            if (!FindAnyObjectByType<AudioListener>())
                addedListener = observerCamera.gameObject.AddComponent<AudioListener>();
            music = new ObservatoryMusic(transform);
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            picoRuntime = XRGeneralSettings.Instance?.Manager?.activeLoader is PXR_Loader;
#endif
            panel = new ObservatoryPanel(transform, font, music, picoRuntime || Application.isEditor);
            atmosphere = new SkyAtmosphere();
            ApplyAtmosphere();
            panel.ConfigureSearch(new SkySearch(catalogue, solarSystem, deepSkyCatalogue, chineseSky),
                index => SkyCatalogue.HorizontalCoordinates(worldToHorizontal * projection.Apparent(ObjectDirection(index))).y,
                index => Activate(null, index));
            observationZones = new ObservationZones(Resources.Load<TextAsset>("ObservationZones"));
            panel.ZoneChanged += _ => ApplyObservationZone();
            panel.DateApplied += ApplyObservationDate;
            SetLandscape(panel.Landscape);
            deviceLocation = new DeviceLocation(this, panel.AllowIp);
            panel.IpPermissionChanged += enabled => deviceLocation.SetIpAllowed(enabled, locationReady && !panel.Manual);
            deviceLocation.Changed += OnDeviceLocationChanged;
            panel.UseAutomaticLocation += UseDeviceCoordinates;
            panel.RetryDeviceLocation += () =>
            {
                OnDeviceLocationChanged();
                RetryDeviceLocation(requestPrecise: true);
            };
            panel.CoordinatesApplied += (lat, lon) =>
            {
                deviceLocation.Cancel();
                SetCoordinates(lat, lon);
            };
            panel.SelectionCleared += ClearSelection;
            panel.DeepSkyRequested += code =>
            {
                if (!deepSkyCatalogue.TryFind(code, out int index))
                    return false;
                Activate(null, DeepSkyStart + index);
                return true;
            };
            panel.ObjectOpened += UpdateSelection;
            panel.NorthCalibrationStarted += BeginNorthCalibration;
            panel.ConfigureReferences(() => selectedObject, CanUseReference);
            panel.CelestialCalibrationStarted += BeginCelestialCalibration;
            panel.NorthCalibrationCancelled += CancelNorthCalibration;
            panel.NorthReset += ResetNorth;
            panel.TimelineOpened += () =>
            {
                observation.OpenWindow(DateTimeOffset.UtcNow);
                timeDirty = true;
            };
            panel.ShiftObservationDay += days =>
            {
                panel.ShowStepResult(observation.Shift(panel.ObservationStep, days, DateTimeOffset.UtcNow));
                timeDirty = true;
            };
            panel.ReturnToCurrentTime += () =>
            {
                observation.ReturnToNow(DateTimeOffset.UtcNow);
                timeDirty = true;
            };
            latitude = deviceLocation.LastFix?.Latitude ?? BeijingLatitude;
            longitude = deviceLocation.LastFix?.Longitude ?? BeijingLongitude;
            ApplyObservationZone();
            observation.OpenWindow(DateTimeOffset.UtcNow);
            initialized = true;
            if (!focused || paused)
            {
                panel.SetRuntimeActive(false);
                skyRoot.gameObject.SetActive(false);
                if (addedListener) addedListener.enabled = false;
            }
            SyncActivity();
        }

        private void LateUpdate()
        {
            if (!observing || !sky || panel == null)
                return;
#if UNITY_EDITOR
            UpdateDesktopPreview();
#endif
            float deltaTime = Time.unscaledDeltaTime;
            music.Update(deltaTime);
            Transform eye = observerCamera.transform;
            skyRoot.position = eye.position;
            UpdateNorthAlignment(eye);
            panel.UpdatePose(eye, worldToHorizontal, deltaTime);
            bool showReality = panel.Passthrough || (picoRuntime && celestialReference >= 0);
            if (showReality != passthrough)
                SetPassthrough(showReality);
            if (panel.MrExposure != observedMrExposure)
            {
                observedMrExposure = panel.MrExposure;
                lighting.Update(projection.Apparent(solarSystem.SunDirection), passthrough, observedMrExposure);
            }
            if (publishedGrid != panel.Grid)
            {
                publishedGrid = panel.Grid;
                sky.SetFloat("_Grid", panel.Grid ? 1f : 0f);
            }
            if (landscape != panel.Landscape)
                SetLandscape(panel.Landscape);

            float opacity = panel.GroundHidden || passthrough ? 0f
                : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.38f, -eye.forward.y));
            groundOpacity = passthrough ? 0f : Mathf.Lerp(groundOpacity, opacity, 1f - Mathf.Exp(-10f * deltaTime));
            ground.SetFloat("_GroundOpacity", groundOpacity);
            bool compressed = panel.LowHorizon && !panorama.NaturallyLow;
            float panoramaHeight = compressed ? 1f / LandscapePanorama.HorizonScale : 1f;
            ground.SetVector("_HorizonRemap", new Vector4(LandscapePanorama.HorizonKnee, panoramaHeight, 0f, 0f));
            groundRenderer.enabled = groundOpacity > 0.002f;
            var terrain = new HorizonOcclusion(groundOpacity >= 0.55f
                ? (compressed ? panorama.LowHorizon : panorama.Horizon) : null, worldToHorizontal);
            Vector3? skyAim = UpdateInteraction(eye, terrain);
            if (projection.HasAtmosphere != panel.SimulateAtmosphere)
            {
                ApplyAtmosphere();
                RefreshObservation();
            }
            atmosphere.Configure(panel.SimulateAtmosphere, panel.LightPollution);
            bool showChineseLines = panel.Lines && panel.TraditionalSky;
            if (!showChineseLines && selectedObject >= FigureStart)
                ClearSelection();
            float realtime = Time.unscaledTime;
            if ((timeDirty && realtime >= nextScrubRefresh) || (observation.IsLive && realtime >= refreshAt))
                RefreshObservation();
            if (realtime >= nextLocationReadout)
                UpdateLocationReadout(DateTimeOffset.UtcNow);

            UpdateProjectionFocus(deltaTime, skyAim);
            projection.SetShaderView(eye.position);
            UpdateCultureLayers(showChineseLines);
            faintStars.Update(projection.Unproject(zoomAxis), zoom, lighting.Starlight);
            Quaternion skyRotation = equatorialRoot.rotation;
            if (!publishedSkyRotation.Equals(skyRotation))
            {
                publishedSkyRotation = skyRotation;
                Shader.SetGlobalMatrix("_PlanetariumWorldToEquatorial", Matrix4x4.Rotate(Quaternion.Inverse(skyRotation)));
            }
            solarSystem.UpdateView(projection, observerCamera);
            deepSkyLayer.Update(observerCamera, projection, panel.BrightPhotos, lighting.Starlight);
            hipsSurvey.Update(observerCamera, projection, zoomAxis, zoom, lighting.Starlight,
                panel.HipsSurvey && !passthrough, panel.MilkyWay);
            if (publishedMilkyWay != panel.MilkyWay)
            {
                publishedMilkyWay = panel.MilkyWay;
                sky.SetFloat("_MilkyWayEnabled", panel.MilkyWay ? 1f : 0f);
            }
            horizonDirections.Update(eye, lighting.Daylight, true);
            gridLabels.Update(panel.Grid, projection.LensOnly, skyRoot.rotation, terrain);
            bool hasTarget = selectedObject >= 0;
            Vector3 selectedDirection = hasTarget ? ObjectDirection(selectedObject) : Vector3.forward;
            panel.UpdateTargetPlacement(observerCamera, projection.Project(selectedDirection), hasTarget, deltaTime,
                hasTarget ? CardRadius(selectedObject, selectedDirection) : 0f);
            labels.Update(solarSystem, equatorialRoot.rotation, projection, panel.ShowObjectLabels, panel.Lines,
                terrain, lighting.Starlight, panel.ShowDeepSkyLabels, selectedObject,
                panel.TraditionalSky, panel.TargetCardVisible);
            UpdateStarMarker(realtime, deltaTime);
        }

        private void UpdateCultureLayers(bool showChinese)
        {
            lineRenderer.enabled = panel.Lines && !panel.TraditionalSky;
            chinesePrimaryRenderer.enabled = showChinese;
            chineseDetailRenderer.enabled = showChinese && zoom > ChineseSkyCulture.DetailZoomStart;
            int figure = showChinese && selectedObject >= FigureStart ? selectedObject - FigureStart : -1;
            if (figure == highlightedFigure)
                return;
            highlightedFigure = figure;
            if (chineseSelectionMesh)
                Destroy(chineseSelectionMesh);
            chineseSelectionMesh = figure >= 0 ? chineseSky.CreateSelectionMesh(chineseSky.Figures[figure]) : null;
            chineseSelectionFilter.sharedMesh = chineseSelectionMesh;
        }

        private Vector3? UpdateInteraction(Transform head, HorizonOcclusion terrain)
        {
            float now = Time.unscaledTime;
            Ray pointer = default;
            EyeHandInput.Pinch pinch = default;
            bool valid = picoRuntime && eyeHands.TryRead(head, out pointer, out pinch);
            ObservatoryControllerInput.Sample controller = default;
            bool hasController = Application.isFocused && controllers.TryRead(head.parent, out controller);
            bool useController = controllers.ChooseController(hasController, controller, valid,
                eyeHands.ActiveDevice, pinch.Phase, pinchActive, usingController, now);
            if (useController != usingController)
            {
                if (pinchActive)
                    pinch = default;
                ResetGesture();
                ResetTargetFocus();
            }
            usingController = useController;
            if (usingController)
            {
                pointer = controller.Pointer;
                pinch = controller.Trigger;
                valid = true;
            }

#if UNITY_EDITOR
            var mouse = Mouse.current;
            bool desktop = !XRSettings.isDeviceActive && mouse != null && !usingController;
            if (desktop)
            {
                Vector2 position = mouse.position.ReadValue();
                pointer = observerCamera.ScreenPointToRay(position);
                valid = observerCamera.pixelRect.Contains(position);
            }
            bool gaze = !usingController && !desktop;
#else
            bool gaze = !usingController;
#endif
            panel.SetInputStatus(usingController ? "" : eyeHands.Status);

            ObservatoryPanel.Control control = null;
            int target = -1;
            bool overPanel = false;
            float panelDistance = 0f;
            if (valid)
                control = panel.Hit(pointer, out overPanel, out panelDistance, gaze);
            UpdateControllerRay(pointer, overPanel ? panelDistance : 2f);

            Vector3? skyAim = valid && !overPanel && !panel.BlocksSky ? pointer.direction : null;
            // Keep the zoom ray active while hidden, but reserve every tap for restoring the UI.
            if (skyAim.HasValue && !dragging && !panel.UiHidden)
            {
                bool figuresSelectable = panel.Lines && panel.TraditionalSky;
                if (panel.ShowObjectLabels || panel.ShowDeepSkyLabels || figuresSelectable)
                    target = labels.Hit(pointer);
                if (target >= FigureStart && !figuresSelectable)
                    target = -1;
                if (target >= 0)
                    competingObject = -1;
                else
                    target = FindObject(pointer.direction, terrain, gaze, now);
            }

            UpdateControlFocus(control, now, !gaze);
            UpdateObjectFocus(target, now);
            bool emptySky = valid && !overPanel && (panel.BlocksSky || target < 0);

#if UNITY_EDITOR
            if (desktop)
            {
                UpdateDesktopClick(mouse.leftButton.wasPressedThisFrame, mouse.leftButton.isPressed,
                    pointer, control, target, emptySky);
                float wheel = mouse.scroll.ReadValue().y;
                if (wheel != 0f && skyAim.HasValue)
                    zoom = Mathf.Clamp(zoom * Mathf.Exp(0.12f * Mathf.Sign(wheel)), 1f, SkyProjection.MaximumZoom);
                return skyAim;
            }
#endif

            if (usingController && skyAim.HasValue && !timelineDragging && Mathf.Abs(controller.ZoomAxis) > 0f)
                zoom = Mathf.Clamp(zoom * Mathf.Exp(controller.ZoomAxis * ControllerZoomPerSecond * Time.unscaledDeltaTime),
                    1f, SkyProjection.MaximumZoom);

            switch (pinch.Phase)
            {
                case EyeHandInput.PinchPhase.Began:
                    pinchActive = true;
                    pinchAt = now;
                    dragAxis.Reset();
                    pressedControl = usingController ? control : CaptureGazeControl(control, pointer, valid);
                    panel.SetPressed(pressedControl);
                    pressedObject = pressedControl == null && !overPanel ? target : -1;
                    pressedEmptySky = pressedControl == null && emptySky;
                    if (panel.IsTimeline(pressedControl) && panel.TryTimelineFraction(pointer, out float start))
                    {
                        panel.BeginTimelineScrub();
                        timelineDragging = true;
                        timelineAxis = panel.TimelineRight;
                        timelineStart = start;
                        SetObservationFraction(start);
                        UpdateTimelineDrag(pinch, pointer);
                        break;
                    }

                    canZoom = pressedControl == null && skyAim.HasValue && (!usingController || !controller.HasZoomAxis);
                    pinchAxis = head.forward;
                    pinchStartZoom = zoom;
                    UpdateDrag(pinch);
                    break;
                case EyeHandInput.PinchPhase.Held:
                    if (timelineDragging)
                        UpdateTimelineDrag(pinch, pointer);
                    else if (pinchActive)
                        UpdateDrag(pinch);
                    break;
                case EyeHandInput.PinchPhase.Released:
                    if (pinchActive && !timelineDragging && !dragging && valid)
                    {
                        if (CanReleaseControl(control, usingController))
                        {
                            Activate(pressedControl, -1);
                        }
                        else if (pressedControl == null && (usingController || now - pinchAt <= 0.85f) &&
                            ((pressedObject >= 0 && !overPanel && (pressedObject == target ||
                                (!usingController && !panel.BlocksSky && IsNearPressedObject(pointer.direction)))) ||
                                (pressedEmptySky && emptySky)))
                        {
                            Activate(null, pressedObject, pressedEmptySky);
                        }
                    }
                    ResetGesture();
                    break;
                default:
                    ResetGesture();
                    break;
            }
            return skyAim;
        }

        private void UpdateControlFocus(ObservatoryPanel.Control raw, float now, bool immediate)
        {
            if (raw != candidateControl)
            {
                candidateControl = raw;
                candidateControlAt = now;
            }

            var next = hoveredControl;
            if (!panel.IsControlInteractive(next))
                next = null;
            if (immediate)
                next = raw;
            else if (candidateControl != next)
            {
                float delay = candidateControl == null ? ControlFocusExitSeconds :
                    next == null ? ControlFocusEnterSeconds : ControlFocusSwitchSeconds;
                if (now - candidateControlAt >= delay)
                    next = candidateControl;
            }

            hoveredControl = next;
            panel.RefreshStyles(pinchActive && pressedControl != null && panel.IsControlInteractive(pressedControl)
                ? pressedControl : hoveredControl);
        }

        private ObservatoryPanel.Control CaptureGazeControl(ObservatoryPanel.Control raw, Ray pointer, bool valid)
        {
            if (!valid)
                return null;
            if (raw != hoveredControl && raw?.ExactHitOnly != true &&
                panel.IsControlInteractive(hoveredControl) && panel.IsNearControl(hoveredControl, pointer))
                return hoveredControl;
            return panel.IsControlInteractive(raw) ? raw : null;
        }

        private bool CanReleaseControl(ObservatoryPanel.Control raw, bool controller) =>
            panel.IsControlInteractive(pressedControl) &&
                ((!controller && !pressedControl.ExactHitOnly) || raw == pressedControl);

        private bool IsNearPressedObject(Vector3 direction) =>
            Vector3.Dot(direction, projection.Project(ObjectDirection(pressedObject))) >= Mathf.Cos(2.1f * Mathf.Deg2Rad);

        private void UpdateObjectFocus(int target, float now)
        {
            if (target < 0)
                competingObject = -1;
            if (target < 0 && now - objectLastSeen <= MarkerExitGraceSeconds)
                return;
            if (target != hoveredObject)
            {
                hoveredObject = target;
                objectFocusedAt = now;
            }
            if (target >= 0)
                objectLastSeen = now;
        }

        private void UpdateControllerRay(Ray pointer, float length)
        {
            if (usingController)
            {
                if (!controllerRay)
                {
                    var beam = new GameObject("Controller pointer", typeof(LineRenderer));
                    beam.transform.SetParent(transform, false);
                    controllerRay = beam.GetComponent<LineRenderer>();
                    controllerRay.sharedMaterial = UnityEngine.UI.Graphic.defaultGraphicMaterial;
                    controllerRay.startColor = new Color(0.56f, 0.83f, 0.91f, 0.34f);
                    controllerRay.endColor = new Color(0.56f, 0.83f, 0.91f, 0.24f);
                    controllerRay.startWidth = 0.0025f;
                    controllerRay.endWidth = 0.0012f;
                    controllerRay.positionCount = 2;
                    controllerRay.sortingOrder = 19;
                    controllerRay.shadowCastingMode = ShadowCastingMode.Off;
                    controllerRay.receiveShadows = false;
                }
                controllerRay.SetPosition(0, pointer.GetPoint(0.035f));
                controllerRay.SetPosition(1, pointer.GetPoint(Mathf.Max(length, 0.055f)));
            }
            if (controllerRay)
                controllerRay.enabled = usingController && !panel.UiHidden;
        }

        private void UpdateTimelineDrag(EyeHandInput.Pinch pinch, Ray pointer)
        {
            if (!panel.TimelineVisible)
                return;
            float position;
            if (usingController)
            {
                if (!panel.TryTimelineFraction(pointer, out float fraction))
                    return;
                position = fraction * TimelineTravelMeters;
            }
            else if (pinch.PositionValid)
                position = Vector3.Dot(pinch.Position, timelineAxis);
            else
            {
                dragAxis.Interrupt();
                return;
            }
            float movement = dragAxis.Read(position, Time.unscaledDeltaTime);
            float offset = usingController ? movement : DragAxis.Travel(movement, 0.003f, 0.012f);
            SetObservationFraction(Mathf.Clamp01(timelineStart + offset / TimelineTravelMeters));
        }

        private void SetObservationFraction(float fraction)
        {
            timeDirty |= observation.SetFraction(fraction);
        }

        private void UpdateDrag(EyeHandInput.Pinch pinch)
        {
            if (!canZoom)
                return;
            if (!pinch.PositionValid)
            {
                dragAxis.Interrupt();
                return;
            }

            float travel = -dragAxis.Read(Vector3.Dot(pinch.Position, pinchAxis), Time.unscaledDeltaTime);
            if (!dragging)
            {
                if (Mathf.Abs(travel) < DragThresholdMeters)
                    return;
                dragging = true;
            }
            float move = DragAxis.Travel(travel, DragThresholdMeters, 0.025f);
            zoom = Mathf.Clamp(pinchStartZoom * Mathf.Exp(move * ZoomSensitivity),
                1f, SkyProjection.MaximumZoom);
        }

        // Both the timeline and the lens use metres along an axis fixed at pinch-down.
        private sealed class DragAxis
        {
#if ENABLE_PICO_INTERACTION_PACK
            private readonly OneEuroFilter<float> filter = new(new FloatLowPassFilter(), new FloatLowPassFilter());
#endif
            private bool hasOrigin;
            private float origin;
            private float movement;

            internal void Reset()
            {
                movement = 0f;
                Interrupt();
            }

            internal void Interrupt() => hasOrigin = false;

            internal float Read(float position, float deltaTime)
            {
                if (!float.IsFinite(position))
                {
                    Interrupt();
                    return movement;
                }
                if (!hasOrigin || deltaTime > 0.12f)
                {
                    // Reacquiring a wrist must not jump to a new time or magnification.
                    origin = position - movement;
                    hasOrigin = true;
#if ENABLE_PICO_INTERACTION_PACK
                    filter.Reset();
                    filter.Step(movement, Mathf.Max(deltaTime, 0.001f));
#endif
                    return movement;
                }
                if (deltaTime <= 0f)
                    return movement;
                float distance = position - origin;
#if ENABLE_PICO_INTERACTION_PACK
                movement = filter.Step(distance, deltaTime);
#else
                movement = Mathf.Lerp(movement, distance, 1f - Mathf.Exp(-24f * deltaTime));
#endif
                return movement;
            }

            internal static float Travel(float distance, float deadZone, float ramp)
            {
                float travel = Mathf.Max(0f, Mathf.Abs(distance) - deadZone);
                float gain = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(travel / ramp));
                return Mathf.Sign(distance) * travel * gain;
            }
        }

        private void ResetGesture()
        {
            pinchActive = false;
            dragging = false;
            timelineDragging = false;
#if UNITY_EDITOR
            desktopTimelineDragging = false;
#endif
            pressedObject = -1;
            pressedEmptySky = false;
            pressedControl = null;
            panel?.SetPressed(null);
        }

        private void Activate(ObservatoryPanel.Control control, int target, bool emptySky = false)
        {
            if (usingController && (control != null || target >= 0))
                controllers.ConfirmClick();
            if (control != null)
            {
                panel.Activate(control);
                if (!panel.IsControlInteractive(control))
                {
                    hoveredControl = candidateControl = null;
                    panel.RefreshStyles(null);
                }
            }
            else if (target >= 0)
            {
                if (target != selectedObject)
                {
                    selectedObject = target;
                    BeginFocusTransition(projection.Apparent(ObjectDirection(target)));
                }
                ResetHoverMarker();
                UpdateSelection();
            }
            else if (emptySky && celestialReference >= 0)
            {
                if (awaitingReference)
                {
                    awaitingReference = false;
                    northCaptureUntil = Time.unscaledTime + NorthSampleWindow;
                    panel.ShowNorthGuide("保持头部稳定");
                }
            }
            else if (emptySky && !panel.DismissOverlay())
                ClearSelection();
        }

        private void BeginFocusTransition(Vector3 aim)
        {
            if (zoom <= 1f)
            {
                zoomAxis = aim;
                focusTransitionElapsed = FocusTransitionSeconds;
                return;
            }
            focusTransitionStartAxis = zoomAxis;
            focusTransitionElapsed = 0f;
        }

        private void UpdateProjectionFocus(float deltaTime, Vector3? skyAim)
        {
            if (selectedObject >= 0)
            {
                focusTransitionElapsed = Mathf.Min(focusTransitionElapsed + deltaTime, FocusTransitionSeconds);
                float progress = zoom > 1f ? focusTransitionElapsed / FocusTransitionSeconds : 1f;
                zoomAxis = Vector3.Slerp(focusTransitionStartAxis, projection.Apparent(ObjectDirection(selectedObject)),
                    Mathf.SmoothStep(0f, 1f, progress)).normalized;
            }
            else if (skyAim.HasValue)
            {
                Vector3 aim = skyAim.Value.normalized;
                if (!projection.IsMagnified || zoom <= 1f)
                {
                    zoomAxis = aim;
                    freeAim.Reset();
                }
                else
                {
                    if (lastAimWasController != usingController)
                        freeAim.Reset();
                    zoomAxis = freeAim.Update(zoomAxis, aim, deltaTime, zoom);
                }
            }
            if (selectedObject >= 0 || !skyAim.HasValue)
                freeAim.Reset();

            lastAimWasController = usingController;
            projection = new SkyProjection(zoomAxis, zoom, panel.SimulateAtmosphere ? atmosphere : null);
        }

        private int FindObject(Vector3 displayDirection, HorizonOcclusion terrain, bool gaze, float now)
        {
            if (terrain.Obscures(displayDirection))
                return -1;

            var pick = new SkyPick(gaze ? hoveredObject : -1);
            float bodyLimit = Mathf.Cos(1.05f * Mathf.Deg2Rad);
            for (int i = 0; i < solarSystem.Targets.Length; i++)
            {
                var target = solarSystem.Targets[i];
                if (lighting.Starlight < SkyLighting.LabelThreshold && !target.VisibleInDaylight)
                    continue;
                Vector3 source = target.Direction;
                Vector3 candidate = projection.Project(source);
                float alignment = Vector3.Dot(displayDirection, candidate);
                float limit = bodyLimit;
                if (target.VisibleInDaylight)
                {
                    float disc = target.AngularRadius * projection.Magnification(source);
                    limit = Mathf.Min(limit, Mathf.Cos(disc + 0.35f * Mathf.Deg2Rad));
                    if (alignment >= Mathf.Cos(disc) && !terrain.Obscures(candidate))
                    {
                        competingObject = -1;
                        return catalogue.Count + i;
                    }
                }
                if (alignment <= limit || terrain.Obscures(candidate))
                    continue;
                pick.Consider(catalogue.Count + i, 1.22f * Mathf.InverseLerp(limit, 1f, alignment));
            }
            if (lighting.Starlight < SkyLighting.LabelThreshold)
                return ResolveSkyPick(pick, now);

            Quaternion rotation = equatorialRoot.rotation;
            Vector3 sourceDirection = projection.Unproject(displayDirection);
            Vector3 equatorialAim = Quaternion.Inverse(rotation) * sourceDirection;
            catalogue.ScoreStars(equatorialAim, displayDirection, rotation, terrain, projection, ref pick);
            if (panel.ShowDeepSkyLabels)
                labels.ScoreDeepSkyCentres(displayDirection, projection, rotation, terrain, DeepSkyStart, FigureStart, ref pick);

            var photo = deepSkyLayer.Hit(sourceDirection, equatorialAim, displayDirection, projection);
            if (photo != null)
            {
                // One plate can contain several catalogue objects, e.g. M31, M32 and M110.
                foreach (string code in photo.Identifiers)
                {
                    if (!deepSkyCatalogue.TryFind(code, out int index))
                        continue;
                    var entry = deepSkyCatalogue[index];
                    Vector3 source = rotation * entry.Direction;
                    Vector3 centre = projection.Project(source);
                    if (terrain.Obscures(centre))
                        continue;
                    float alignment = Vector3.Dot(displayDirection, centre);
                    float magnification = projection.Magnification(source);
                    pick.ConsiderDeepSky(DeepSkyStart + index, alignment, magnification, entry.MarkerGap(magnification));
                    // Keep the outer photograph clickable where there is no point target.
                    pick.Consider(DeepSkyStart + index, 0.025f + 0.025f * alignment);
                }
            }
            return ResolveSkyPick(pick, now);
        }

        private int ResolveSkyPick(SkyPick pick, float now)
        {
            if (!pick.CloseCall)
            {
                competingObject = -1;
                return pick.Target;
            }
            if (competingObject != pick.Target)
            {
                competingObject = pick.Target;
                competitorSince = now;
            }
            if (now - competitorSince < CloseTargetSwitchSeconds)
                return hoveredObject;
            competingObject = -1;
            return pick.Target;
        }

        private int DeepSkyStart => catalogue.Count + solarSystem.Targets.Length;
        private int FigureStart => DeepSkyStart + deepSkyCatalogue.Count;

        private Vector3 ObjectDirection(int index)
        {
            if (index < catalogue.Count)
                return equatorialRoot.rotation * catalogue[index].Direction;
            if (index < DeepSkyStart)
                return solarSystem.Targets[index - catalogue.Count].Direction;
            if (index >= FigureStart)
                return equatorialRoot.rotation * chineseSky.Figures[index - FigureStart].Direction;
            return equatorialRoot.rotation * deepSkyCatalogue[index - DeepSkyStart].Direction;
        }

        private void UpdateStarMarker(float now, float deltaTime)
        {
            if (panel.UiHidden)
            {
                ResetHoverMarker();
                markerRenderer.enabled = false;
                return;
            }
            bool selected = selectedObject >= 0;
            if (!selected)
            {
                if (panel.BlocksSky || dragging || timelineDragging)
                    ResetHoverMarker();
                else
                    UpdateHoverMarker(now, deltaTime);
            }

            int marked = selected ? selectedObject : hoverMarker;
            markerRenderer.enabled = marked >= 0;
            if (!markerRenderer.enabled)
                return;

            bool deepSky = marked >= DeepSkyStart && marked < FigureStart;
            float intensity = selected ? 0.50f : hoverMarkerOpacity * (deepSky ? 1.22f : 1f);
            Vector3 source = ObjectDirection(marked);
            Vector3 direction = projection.Project(source);
            Vector3 right = Vector3.ProjectOnPlane(observerCamera.transform.right, direction);
            if (right.sqrMagnitude < 0.0001f)
                right = Vector3.ProjectOnPlane(observerCamera.transform.up, direction);
            right.Normalize();
            float gap = MarkerGap(marked, source);
            const float markerDepth = 44f;
            var marker = markerRenderer.transform;
            marker.SetPositionAndRotation(skyRoot.position + direction * markerDepth,
                Quaternion.LookRotation(direction, Vector3.Cross(direction, right)));
            marker.localScale = Vector3.one * (2f * markerDepth * (gap + 0.009f));
            markerMaterial.SetVector(MarkerDirectionProperty, new Vector4(direction.x, direction.y, direction.z, intensity));
            markerMaterial.SetVector(MarkerBasisProperty, new Vector4(right.x, right.y, right.z, gap));
        }

        private float CardRadius(int target, Vector3 source)
        {
            if (target < DeepSkyStart || target >= FigureStart)
                return MarkerGap(target, source);

            // A reticle is intentionally small. Keep the card outside the magnified image instead.
            var entry = deepSkyCatalogue[target - DeepSkyStart];
            float diameter = float.IsFinite(entry.MajorArcMinutes) ? entry.MajorArcMinutes / 60f : 0f;
            if (entry.Photo != null)
            {
                var footprint = entry.Photo.Footprint;
                diameter = Mathf.Max(diameter, Mathf.Max(footprint.x, footprint.y));
            }
            float radius = 0.5f * diameter * projection.Magnification(source);
            // Beyond this angle the lens enters its compressed shoulder.
            return Mathf.Tan(Mathf.Clamp(radius, 0f, 14f) * Mathf.Deg2Rad);
        }

        private float MarkerGap(int target, Vector3 source)
        {
            if (target >= catalogue.Count && target < DeepSkyStart)
                return solarSystem.Targets[target - catalogue.Count].MarkerGap(projection.Magnification(source));
            if (target >= DeepSkyStart && target < FigureStart)
                return deepSkyCatalogue[target - DeepSkyStart].MarkerGap(projection.Magnification(source));
            return SkyProjection.PointMarkerGap;
        }

        private void UpdateHoverMarker(float now, float deltaTime)
        {
            // Brief excursions keep the existing hint in place while the next
            // candidate must satisfy the full dwell on its own.
            if (hoveredObject >= 0 && hoverMarkerOpacity <= 0f && now - objectFocusedAt >= MarkerDwellSeconds)
                hoverMarker = hoveredObject;
            if (hoverMarker >= 0 && hoveredObject == hoverMarker && now - objectLastSeen <= 0.06f)
                hoverMarkerLastSeen = now;
            float hoverGoal = now - hoverMarkerLastSeen <= MarkerExitGraceSeconds ? 0.28f : 0f;
            hoverMarkerOpacity = Mathf.MoveTowards(hoverMarkerOpacity, hoverGoal, 2.8f * deltaTime);
            if (hoverMarkerOpacity <= 0f)
                hoverMarker = -1;
        }

        private void ResetHoverMarker()
        {
            hoverMarker = -1;
            hoverMarkerLastSeen = float.NegativeInfinity;
            hoverMarkerOpacity = 0f;
        }

        private void ClearSelection()
        {
            selectedObject = -1;
            panel.SetSelection("", "");
        }

        private void ApplyAtmosphere()
        {
            projection = new SkyProjection(zoomAxis, zoom, panel.SimulateAtmosphere ? atmosphere : null);
            atmosphere.Configure(panel.SimulateAtmosphere, panel.LightPollution);
        }

        private void RefreshObservation()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            if (panel.TimelineVisible)
                observation.KeepLiveWindowCurrent(now);
            var time = new AstroTime(observation.Instant(now).UtcDateTime);
            var observer = new Observer(latitude, longitude, 0);
            equatorialRoot.localRotation = SkyCatalogue.EquatorialToWorld(time, observer);
            solarSystem.Update(time, observer, equatorialRoot.localRotation);
            lighting.Update(projection.Apparent(solarSystem.SunDirection), passthrough, panel.MrExposure);
            panel.UpdateReadout(observation, now, latitude, longitude);
            UpdateLocationReadout(now);
            UpdateSelection();
            refreshAt = Time.unscaledTime + 1f;
            nextScrubRefresh = Time.unscaledTime + ScrubRefreshInterval;
            timeDirty = false;
        }

        private void UpdateSelection()
        {
            if (selectedObject < 0)
                return;

            var horizontal = SkyCatalogue.HorizontalCoordinates(worldToHorizontal * projection.Apparent(ObjectDirection(selectedObject)));
            float azimuth = Mathf.Repeat(Mathf.Round(horizontal.x * 10f) * 0.1f, 360f);
            string coordinates = FormattableString.Invariant($"方位 {azimuth:0.0}°   高度 {horizontal.y:+0.0;-0.0;0.0}°");
            if (selectedObject < catalogue.Count)
            {
                var star = catalogue[selectedObject];
                string traditionalName = panel.TraditionalSky ? chineseSky.StarName(star.Designation) : "";
                string label = traditionalName.Length == 0 ? star.DisplayName : traditionalName;
                string identifier = star.Name == label || star.Name == star.Designation
                    ? star.Designation : $"{star.Name}   {star.Designation}";
                string spectrum = star.Spectrum.Length == 0 ? "" : $"   光谱型 {star.Spectrum}";
                string distance = star.DistanceParsecs > 0
                    ? FormattableString.Invariant($"\n距离约 {star.DistanceParsecs * 3.26156:0.##} 光年") : "";
                string detail = FormattableString.Invariant(
                    $"{identifier}\n{coordinates}\n视星等 {star.Magnitude:0.00}{spectrum}\n赤经 {star.RightAscension:0.00}h   赤纬 {star.Declination:0.00}°  (J2000){distance}");
                panel.SetSelection(label, coordinates, detail, kind: "恒星",
                    summaryValue: FormattableString.Invariant($"{star.Magnitude:0.0} 等"));
                return;
            }

            if (selectedObject >= FigureStart)
            {
                var figure = chineseSky.Figures[selectedObject - FigureStart];
                string detail = coordinates;
                if (figure.Story.Length != 0)
                    detail += "\n" + figure.Story;
                panel.SetSelection(figure.Name, coordinates, detail, ChineseSkyCulture.Credit, kind: "中国传统星空");
                return;
            }

            if (selectedObject >= DeepSkyStart)
            {
                var deepSky = deepSkyCatalogue[selectedObject - DeepSkyStart];
                string id = deepSky.Code == deepSky.Id ? deepSky.Code : $"{deepSky.Code} · {deepSky.Id}";
                string details = FormattableString.Invariant(
                    $"{id}   {deepSky.Kind}\n{coordinates}\n赤经 {deepSky.Ra / 15f:0.00}h   赤纬 {deepSky.Declination:0.00}°");
                if (float.IsFinite(deepSky.MajorArcMinutes))
                    details += FormattableString.Invariant($"\n目录角直径 {deepSky.MajorArcMinutes:0.##}′");
                if (float.IsFinite(deepSky.Magnitude))
                    details += FormattableString.Invariant($"   视星等 {deepSky.Magnitude:0.0}");
                if (deepSky.Photo != null)
                    details += FormattableString.Invariant($"\n影像视场 {deepSky.Photo.Footprint.x * 60f:0.0}′   {deepSky.Photo.Kind}");
                panel.SetSelection(deepSky.Name, coordinates, details, deepSky.Photo?.Credit ?? "OpenNGC · CC BY-SA 4.0",
                    deepSky.Photo, deepSky.Kind);
                return;
            }

            var target = solarSystem.Targets[selectedObject - catalogue.Count];
            var eq = target.Equatorial;
            var brightness = target.Illumination;
            string bodyDistance = target.Body == Body.Moon
                ? FormattableString.Invariant($"{eq.dist * SolarSystem.KilometersPerAu:N0} 千米")
                : FormattableString.Invariant($"{eq.dist:0.000} AU");
            string phase = target.Body == Body.Sun ? ""
                : FormattableString.Invariant($"   照亮比例 {brightness.phase_fraction:P0}");
            string bodyDetail = FormattableString.Invariant(
                $"{coordinates}\n视星等 {brightness.mag:0.00}{phase}\n赤经 {eq.ra:0.00}h   赤纬 {eq.dec:0.00}°  (J2000)\n距观测点约 {bodyDistance}");
            bodyDetail += FormattableString.Invariant($"\n角直径 {2f * target.AngularRadius * Mathf.Rad2Deg * 60f:0.##}′");
            panel.SetSelection(target.Name, coordinates, bodyDetail, "表面影像 · Solar System Scope / CC BY 4.0",
                kind: target.Kind, summaryValue: FormattableString.Invariant($"{brightness.mag:0.0} 等"));
            if (panel.ObjectVisible)
                panel.SetBodyPortrait(solarSystem.DrawPortrait(target));
        }

        private bool IsReferenceBody(int target) =>
            target >= 0 && target < DeepSkyStart &&
            (target < catalogue.Count || solarSystem.Targets[target - catalogue.Count].Body != Body.Sun);

        private static bool InReferenceRange(float altitude) => altitude >= 4f && altitude <= 80f;

        private bool CanUseReference(int target, int other)
        {
            if (!IsReferenceBody(target) || target == other)
                return false;
            Vector2 reference = ReferenceCoordinates(target);
            return InReferenceRange(reference.y) && (other < 0 ||
                Mathf.Abs(Mathf.DeltaAngle(reference.x, ReferenceCoordinates(other).x)) >= MinimumReferenceSeparation);
        }

        private void BeginCelestialCalibration(int first, int second, bool dual)
        {
            if (!observation.IsLive)
            {
                panel.SetNorthStatus(null, "请先在时间栏回到当前时间。");
                return;
            }
            if (!IsReferenceBody(first) || (dual && !IsReferenceBody(second)))
            {
                panel.SetNorthStatus(null, dual ? "请先选择两颗参照天体。" : "请选择月球、行星或一颗可见的亮星。");
                return;
            }

            RefreshObservation();
            if (!CanUseReference(first, -1) || (dual && !CanUseReference(second, -1)))
            {
                panel.SetNorthStatus(null, "请选择高度在 4° 至 80° 的天体。");
                return;
            }
            if (dual && !CanUseReference(second, first))
            {
                panel.SetNorthStatus(null, $"请选择两颗方位相差至少 {MinimumReferenceSeparation:0}° 的天体。");
                return;
            }

            firstNorth = null;
            nextReference = dual ? second : -1;
            skyRoot.gameObject.SetActive(false);
            if (picoRuntime && !passthrough)
                SetPassthrough(true);
            AimAtReference(first);
        }

        private void AimAtReference(int target)
        {
            celestialReference = target;
            awaitingReference = true;
            ResetNorthSamples();
            northCaptureUntil = Time.unscaledTime + 45f;
            string step = firstNorth.HasValue ? "2/2  " : nextReference >= 0 ? "1/2  " : "";
            string name = target < catalogue.Count ? catalogue[target].DisplayName
                : solarSystem.Targets[target - catalogue.Count].Name;
            panel.ShowNorthGuide($"{step}对准 {name}   高度 {ReferenceCoordinates(target).y:0.0}°\n捏合或按扳机确认 · 点罗盘取消");
        }

        private Vector2 ReferenceCoordinates(int target)
        {
            // A physical reference is seen through the atmosphere even in geometric display mode.
            return SkyCatalogue.HorizontalCoordinates(worldToHorizontal * atmosphere.Bend(ObjectDirection(target), false));
        }

        private void BeginNorthCalibration()
        {
            ResetNorthSamples();
            northCaptureUntil = Time.unscaledTime + NorthCountdown;
            panel.ShowNorthCountdown(Mathf.CeilToInt(NorthCountdown));
        }

        private void ResetNorthSamples()
        {
            northSamples = Vector3.zero;
            initialNorthSample = Vector3.zero;
            northSampleMoved = false;
            northSampleSince = -1f;
        }

        private void CancelNorthCalibration()
        {
            if (northCaptureUntil < 0f)
                return;
            northCaptureUntil = -1f;
            if (celestialReference >= 0)
            {
                celestialReference = -1;
                nextReference = -1;
                firstNorth = null;
                awaitingReference = false;
                skyRoot.gameObject.SetActive(observing);
                if (observing && passthrough != panel.Passthrough)
                    SetPassthrough(panel.Passthrough);
            }
            panel.ShowNorthCountdown(0);
        }

        private void ResetNorth()
        {
            CancelNorthCalibration();
            northRelocationAt = -1f;
            northCalibrated = false;
            northAnchor.Clear();
            ApplyNorthRotation(Quaternion.identity);
            panel.SetNorthStatus("场景北", "当前使用场景北。");
        }

        private void UpdateNorthAlignment(Transform head)
        {
            float now = Time.unscaledTime;
            if (Interlocked.Exchange(ref northOriginChanged, 0) != 0)
            {
                CancelNorthCalibration();
                if (northCalibrated)
                {
                    northRelocationAt = now;
                    nextNorthAnchorRead = now + 0.22f;
                    northStableSince = -1f;
                    northRecoveryNotice = false;
                    panel.SetNorthStatus("重定位", "正在找回校准的北向。");
                }
            }

            if (northRelocationAt >= 0f && northCaptureUntil < 0f)
                RecoverNorth(head, now);

            if (northCaptureUntil < 0f)
                return;

            float remaining = northCaptureUntil - now;
            bool celestial = celestialReference >= 0;
            if (celestial && (!observation.IsLive || (awaitingReference && remaining <= 0f)))
            {
                CancelNorthCalibration();
                panel.SetNorthStatus(null, "天体校准已取消，请重新对准。");
                return;
            }
            if (awaitingReference)
                return;
            if (remaining > NorthSampleWindow)
            {
                panel.ShowNorthCountdown(Mathf.CeilToInt(remaining));
                return;
            }

            Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            var headset = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            bool trackingLost = XRSettings.isDeviceActive && (!headset.isValid ||
                (headset.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && !tracked));
            float elevation = Mathf.Asin(Mathf.Clamp(head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (flat.sqrMagnitude < (celestial ? 0.01f : 0.72f) || trackingLost)
            {
                northSampleMoved = true;
            }
            else
            {
                flat.Normalize();
                if (northSampleSince < 0f)
                {
                    northSampleSince = now;
                    initialNorthSample = flat;
                    initialElevation = elevation;
                }
                else if (Vector3.Dot(initialNorthSample, flat) < 0.99939f || Mathf.Abs(initialElevation - elevation) > 2f)
                    northSampleMoved = true;
                northSamples += flat;
            }

            if (remaining > 0f)
                return;

            Vector2 reference = celestial ? ReferenceCoordinates(celestialReference) : Vector2.zero;
            if (northSampleMoved || northSampleSince < 0f || now - northSampleSince < 0.25f)
            {
                CancelNorthCalibration();
                panel.SetNorthStatus(null, celestial ? "请对准天体并保持头部稳定，再试一次。" : "请平视北方并保持头部稳定，再试一次。");
                return;
            }

            if (celestial && (!InReferenceRange(reference.y) || Mathf.Abs(elevation - reference.y) > 4f))
            {
                CancelNorthCalibration();
                panel.SetNorthStatus(null, $"高度不符。目标 {reference.y:0.0}°，准星 {elevation:0.0}°。请核对地点和目标。");
                return;
            }
            var north = NorthFromReference(northSamples.normalized, reference.x);
            if (nextReference >= 0)
            {
                if (!CanUseReference(nextReference, celestialReference))
                {
                    CancelNorthCalibration();
                    panel.SetNorthStatus(null, "第二颗天体高度或方位不符，请重新选择。");
                    return;
                }
                // Keep the first solution private until both observations agree.
                firstNorth = north;
                int second = nextReference;
                nextReference = -1;
                AimAtReference(second);
                return;
            }

            string result = "已校准。本次观测使用地理北。";
            if (firstNorth.HasValue)
            {
                if (!TryCombineNorth(firstNorth.Value, north, out var combined, out float difference))
                {
                    CancelNorthCalibration();
                    panel.SetNorthStatus(null, $"两次北向相差 {difference:0.0}°，超过 {MaximumNorthDifference:0}°。请核对地点和目标后重试。");
                    return;
                }
                north = combined;
                result = $"双星校准完成。两次北向相差 {difference:0.0}°。";
            }
            CancelNorthCalibration();
            northRelocationAt = -1f;
            northCalibrated = true;
            ApplyNorthRotation(north);
            panel.SetNorthStatus("真北", result);
            if (picoRuntime)
            {
                // The PICO anchor API takes tracking-space poses, before the XR rig transform.
                Transform origin = head.parent;
                Vector3 point = head.position + north * Vector3.forward * 0.7f;
                northAnchor.Bind(origin ? origin.InverseTransformPoint(point) : point,
                    origin ? Quaternion.Inverse(origin.rotation) * north : north);
            }
        }

        internal static bool TryCombineNorth(Quaternion first, Quaternion second, out Quaternion combined, out float difference)
        {
            difference = Quaternion.Angle(first, second);
            // Slerp takes the short arc even when the two headings straddle north.
            combined = Quaternion.Slerp(first, second, 0.5f);
            return difference <= MaximumNorthDifference;
        }

        internal static Quaternion NorthFromReference(Vector3 flat, float azimuth) =>
            Quaternion.LookRotation(flat, Vector3.up) * Quaternion.AngleAxis(-azimuth, Vector3.up);

        private void RecoverNorth(Transform head, float now)
        {
            if (now < nextNorthAnchorRead)
                return;
            nextNorthAnchorRead = now + (northRecoveryNotice ? 0.40f : 0.10f);
            if (northAnchor.TryGetRotation(head.parent, out Quaternion anchorRotation))
            {
                if (ConfirmNorthReference(anchorRotation, now))
                    return;
            }
            else
            {
                northStableSince = -1f;
            }

            if (!northRecoveryNotice && now - northRelocationAt >= 2f)
            {
                northRecoveryNotice = true;
                panel.SetNorthStatus("北向待复核", "未能找回北向，请重新校准。");
            }

            if (now - northRelocationAt >= (picoRuntime ? 12f : 2f))
                northRelocationAt = -1f;
        }

        private bool ConfirmNorthReference(Quaternion anchorRotation, float now)
        {
            Vector3 flat = Vector3.ProjectOnPlane(anchorRotation * Vector3.forward, Vector3.up);
            if (flat.sqrMagnitude <= 0.7f)
            {
                northStableSince = -1f;
                return false;
            }

            Quaternion next = Quaternion.LookRotation(flat, Vector3.up);
            if (northStableSince < 0f || Quaternion.Angle(northReference, next) > 1f)
            {
                northReference = next;
                northStableSince = now;
                return false;
            }

            if (now - northStableSince < 0.18f)
                return false;

            ApplyNorthRotation(next);
            northRelocationAt = -1f;
            panel.SetNorthStatus("真北", "已找回校准的北向。");
            return true;
        }

        private void ApplyNorthRotation(Quaternion rotation)
        {
            Quaternion change = rotation * worldToHorizontal;
            skyRoot.rotation = rotation;
            worldToHorizontal = Quaternion.Inverse(rotation);
            Vector3 north = rotation * Vector3.forward;
            sky.SetVector(NorthProperty, north);
            ground.SetVector(NorthProperty, north);

            zoomAxis = change * zoomAxis;
            focusTransitionStartAxis = change * focusTransitionStartAxis;
            freeAim.Reset();
            projection = new SkyProjection(zoomAxis, zoom, panel.SimulateAtmosphere ? atmosphere : null);
            lighting.Update(projection.Apparent(solarSystem.SunDirection), passthrough, panel.MrExposure);
        }

        private void ConnectNorthEvents()
        {
            var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
            northInput = loader?.GetLoadedSubsystem<XRInputSubsystem>();
            if (northInput != null)
                northInput.trackingOriginUpdated += OnTrackingOriginUpdated;
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            if (picoRuntime)
            {
                PXR_Plugin.System.RecenterSuccess += FlagNorthRelocation;
                PXR_Plugin.System.UserPresenceChangedAction += OnHeadsetPresence;
                picoNorthEvents = true;
            }
#endif
        }

        private void DisconnectNorthEvents()
        {
            if (northInput != null)
            {
                northInput.trackingOriginUpdated -= OnTrackingOriginUpdated;
                northInput = null;
            }
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            if (picoNorthEvents)
            {
                PXR_Plugin.System.RecenterSuccess -= FlagNorthRelocation;
                PXR_Plugin.System.UserPresenceChangedAction -= OnHeadsetPresence;
                picoNorthEvents = false;
            }
#endif
        }

        private void OnTrackingOriginUpdated(XRInputSubsystem _) => FlagNorthRelocation();

        private void OnHeadsetPresence(bool present)
        {
            if (present)
                FlagNorthRelocation();
        }

        private void FlagNorthRelocation() => Interlocked.Exchange(ref northOriginChanged, 1);

        private void SetCoordinates(double lat, double lon)
        {
            if (celestialReference >= 0 && (lat != latitude || lon != longitude))
            {
                CancelNorthCalibration();
                panel.SetNorthStatus(null, "观测地已更新，请重新对准天体。");
            }
            latitude = lat;
            longitude = lon;
            ApplyObservationZone();
            RefreshObservation();
        }

        private void ApplyObservationZone()
        {
            var result = observationZones.Resolve(latitude, longitude, panel.ZoneMode);
            observation.SetZone(result.Zone, result.Label, DateTimeOffset.UtcNow);
            timeDirty = true;
            panel.UpdateReadout(observation, DateTimeOffset.UtcNow, latitude, longitude);
        }

        private string ApplyObservationDate(DateTime date, bool? later)
        {
            var realNow = DateTimeOffset.UtcNow;
            string result = observation.SetWallTime(date, later, realNow);
            if (result.Length == 0)
            {
                timeDirty = true;
                panel.UpdateReadout(observation, realNow, latitude, longitude);
            }
            return result;
        }

        internal static bool ValidCoordinates(double lat, double lon) =>
            lat >= -90 && lat <= 90 && lon >= -180 && lon <= 180;

        private IEnumerator InitializeAccess()
        {
            if (picoRuntime)
                yield return eyeHands.RequestPermissions();
            locationReady = true;
            RetryDeviceLocation();
        }

        private void RetryDeviceLocation(bool requestPrecise = false)
        {
            if (observing && locationReady && !panel.Manual)
                deviceLocation.Retry(requestPrecise);
        }

        private void UseDeviceCoordinates()
        {
            OnDeviceLocationChanged();
            if (deviceLocation.LastFix?.IsFresh(DateTimeOffset.UtcNow) != true)
                RetryDeviceLocation();
        }

        private void OnDeviceLocationChanged()
        {
            if (!panel.Manual)
            {
                double deviceLatitude = deviceLocation.LastFix?.Latitude ?? BeijingLatitude;
                double deviceLongitude = deviceLocation.LastFix?.Longitude ?? BeijingLongitude;
                if (latitude != deviceLatitude || longitude != deviceLongitude)
                {
                    SetCoordinates(deviceLatitude, deviceLongitude);
                    return;
                }
            }

            UpdateLocationReadout(DateTimeOffset.UtcNow);
        }

        private void UpdateLocationReadout(DateTimeOffset now)
        {
            var fix = deviceLocation.LastFix;
            bool currentFix = fix?.IsFresh(now) == true && deviceLocation.Status == DeviceLocationStatus.Located;
            panel.SetLocationStatus(deviceLocation.Status, fix, currentFix);
            nextLocationReadout = Time.unscaledTime + 1f;
        }

        private void SetPassthrough(bool value)
        {
            passthrough = value;
            observerCamera.clearFlags = CameraClearFlags.SolidColor;
            observerCamera.backgroundColor = value ? Color.clear : new Color(0.01f, 0.023f, 0.052f, 1f);
            sky.SetFloat("_Passthrough", value ? 1f : 0f);
            lighting.Update(projection.Apparent(solarSystem.SunDirection), value, panel.MrExposure);
            ApplyDevicePassthrough(observing && value);
        }

        private void SetLandscape(LandscapeKind kind)
        {
            var next = new LandscapePanorama(kind);
            ground.SetTexture("_Landscape", next.Texture);
            if (panorama != null && panorama.Texture != next.Texture)
                Resources.UnloadAsset(panorama.Texture);
            panorama = next;
            landscape = kind;
        }

        private void ApplyDevicePassthrough(bool enabled)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            if (picoRuntime)
                PXR_Manager.EnableVideoSeeThrough = enabled;
#endif
        }

        private void ResetPointer()
        {
            controllers.Reset();
            usingController = false;
            freeAim.Reset();
            ResetTargetFocus();
            UpdateControllerRay(default, 0f);
            ResetGesture();
        }

        private void ResetTargetFocus()
        {
            ResetHoverMarker();
            hoveredControl = candidateControl = null;
            panel?.RefreshStyles(null);
            hoveredObject = -1;
            competingObject = -1;
            objectLastSeen = float.NegativeInfinity;
        }

#if UNITY_EDITOR
        private void UpdateDesktopClick(bool pressedThisFrame, bool held, Ray pointer,
            ObservatoryPanel.Control control, int target, bool emptySky)
        {
            if (desktopTimelineDragging && (!held || !panel.TimelineVisible))
            {
                desktopTimelineDragging = false;
                panel.SetPressed(null);
            }

            if (pressedThisFrame)
            {
                desktopTimelineDragging = panel.IsTimeline(control);
                if (desktopTimelineDragging)
                {
                    panel.BeginTimelineScrub();
                    panel.SetPressed(control);
                }
                else
                    Activate(control, target, emptySky);
            }
            if (desktopTimelineDragging && panel.TryTimelineFraction(pointer, out float fraction))
                SetObservationFraction(fraction);
        }

        private void UpdateDesktopPreview()
        {
            if (XRSettings.isDeviceActive)
                return;

            var mouse = Mouse.current;
            if (mouse == null)
                return;
            if (!mouse.rightButton.isPressed)
                return;

            var view = observerCamera.transform;
            Vector2 delta = mouse.delta.ReadValue() * 0.13f;
            Vector3 angles = view.localEulerAngles;
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x) - delta.y, -85f, 85f);
            view.localRotation = Quaternion.Euler(pitch, angles.y + delta.x, 0f);
        }
#endif

        internal static MeshRenderer AddMesh(string name, Transform parent, Mesh mesh, Material material)
        {
            var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(parent, false);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.GetComponent<MeshRenderer>();
            ConfigureRenderer(renderer, material);
            return renderer;
        }

        private static void ConfigureRenderer(MeshRenderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}


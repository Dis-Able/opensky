using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Planetarium
{
    internal sealed partial class ObservatoryPanel
    {
        private static readonly Vector2 TargetSummarySize = new(358f, 116f);
        private static readonly Vector2 TargetDetailSize = new(476f, 328f);
        private enum CardSide { None, Right, Left, Above, Below }
        private PanelMotion summaryMotion;
        private PanelMotion detailsMotion;
        private RectTransform objectPage;
        private TextMeshProUGUI selectionName;
        private TextMeshProUGUI selectionDetail;
        private TextMeshProUGUI selectionKind;
        private TextMeshProUGUI objectName;
        private TextMeshProUGUI objectKind;
        private TextMeshProUGUI objectDetails;
        private TextMeshProUGUI objectCredit;
        private Control objectSource;
        private Image targetLeader;
        private bool targetInView;
        private PanelMotion placedCard;
        private Vector2 cardCenter;
        private CardSide cardSide;

        internal bool TargetCardVisible => hasSelection && targetInView && !UiHidden && !BlocksSky;

        private void BuildTargetCards()
        {
            targetLeader = WorldUi.Image(root, Vector2.zero, Vector2.zero, Accent);
            targetLeader.name = "Target card leader";
            targetLeader.enabled = false;

            summaryMotion = MakePanel("Selected object summary", Vector2.zero, TargetSummarySize);
            var summary = summaryMotion.Rect;
            var summaryButton = MakeControl(summary, "", new Vector2(-24, 0), new Vector2(294, 102), 20, OpenObject);
            summaryButton.Quiet = true;
            selectionKind = WorldUi.Text(summaryButton.Content, font, "", new Vector2(-8, 31),
                new Vector2(238, 22), 18, Accent, TextAlignmentOptions.Left);
            selectionName = WorldUi.Text(summaryButton.Content, font, "", new Vector2(-8, 2),
                new Vector2(238, 49), 27, Ink, TextAlignmentOptions.Left);
            selectionName.overflowMode = TextOverflowModes.Ellipsis;
            selectionDetail = WorldUi.Text(summaryButton.Content, font, "", new Vector2(0, -33),
                new Vector2(254, 32), 18, Secondary, TextAlignmentOptions.Left);
            selectionDetail.overflowMode = TextOverflowModes.Ellipsis;
            WorldUi.Text(summaryButton.Content, font, "›", new Vector2(118, 2),
                new Vector2(34, 38), 27, Accent);
            var clear = MakeControl(summary, "×", new Vector2(143, 25), new Vector2(46, 46), 27,
                () => SelectionCleared?.Invoke());
            clear.Quiet = true;
            clear.ExactHitOnly = true;

            detailsMotion = MakePanel("Celestial object details", Vector2.zero, TargetDetailSize);
            objectPage = detailsMotion.Rect;
            objectKind = WorldUi.Text(objectPage, font, "", new Vector2(-62, 129), new Vector2(300, 26),
                18, Accent, TextAlignmentOptions.Left);
            objectName = WorldUi.Text(objectPage, font, "", new Vector2(-59, 98), new Vector2(306, 53),
                29, Ink, TextAlignmentOptions.Left);
            objectName.overflowMode = TextOverflowModes.Ellipsis;
            MakeControl(objectPage, "收起", new Vector2(170, 113), new Vector2(88, 44), 20, CloseObject).Quiet = true;
            WorldUi.Image(objectPage, new Vector2(0, 68), new Vector2(428, 1f), Edge);
            objectDetails = WorldUi.Text(objectPage, font, "", new Vector2(0, -33), new Vector2(428, 182),
                21, Ink, TextAlignmentOptions.TopLeft);
            objectDetails.textWrappingMode = TextWrappingModes.Normal;
            objectDetails.overflowMode = TextOverflowModes.Ellipsis;
            objectDetails.enableAutoSizing = true;
            objectDetails.fontSizeMin = 18;
            objectDetails.fontSizeMax = 21;
            objectCredit = WorldUi.Text(objectPage, font, "", new Vector2(-54, -140), new Vector2(320, 42),
                17, Secondary, TextAlignmentOptions.Left);
            objectCredit.textWrappingMode = TextWrappingModes.Normal;
            objectCredit.overflowMode = TextOverflowModes.Ellipsis;
            objectSource = MakeControl(objectPage, "影像来源", new Vector2(171, -137), new Vector2(104, 43), 18,
                () =>
                {
                    creditReturn = Page.Object;
                    creditIndex = GalleryCreditStart + DeepSkyTargets.IndexOf(selectedPhoto.Code);
                    ShowCredits(0);
                    SetPage(Page.Credits);
                });
            objectSource.Background.gameObject.SetActive(false);
        }

        private void UpdateTargetCardVisibility()
        {
            summaryMotion.SetVisible(hasSelection && targetInView && page == Page.Sky);
            detailsMotion.SetVisible(hasSelection && targetInView && page == Page.Object);
        }

        internal void UpdateTargetPlacement(Camera eye, Vector3 direction, bool hasTarget, float deltaTime, float targetRadius)
        {
            bool available = hasTarget && hasSelection && !UiHidden && !BlocksSky;
            Vector3 viewport = available ? eye.WorldToViewportPoint(eye.transform.position + direction * 30f) : Vector3.zero;
            float enterMargin = targetInView ? 0.035f : 0.065f;
            targetInView = available && viewport.z > 0f && viewport.x >= enterMargin &&
                viewport.x <= 1f - enterMargin && viewport.y >= enterMargin && viewport.y <= 1f - enterMargin;
            var motion = page == Page.Object ? detailsMotion : summaryMotion;
            var plane = new Plane(root.forward, root.position);
            if (targetInView)
            {
                var ray = new Ray(eye.transform.position, direction);
                targetInView = plane.Raycast(ray, out float distance);
                if (targetInView)
                {
                    float frontal = Mathf.Max(0.5f, Vector3.Dot(direction, root.forward));
                    float unitsPerTangent = distance / (root.lossyScale.x * frontal);
                    float clearance = (targetRadius + Mathf.Tan(1.25f * Mathf.Deg2Rad)) * unitsPerTangent;
                    targetInView = TryPlaceTargetCard(eye, plane, root.InverseTransformPoint(ray.GetPoint(distance)),
                        motion, deltaTime, clearance);
                }
            }
            UpdateTargetCardVisibility();
            if (!targetInView)
            {
                placedCard = null;
                targetLeader.enabled = false;
                cardSide = CardSide.None;
            }
            UpdateReturnCue(eye, direction, available && !targetInView);
        }

        private bool TryPlaceTargetCard(Camera eye, Plane plane, Vector2 target, PanelMotion motion, float deltaTime,
            float clearance)
        {
            if (!ViewPoint(0.07f, 0.09f, out Vector2 min) || !ViewPoint(0.93f, 0.91f, out Vector2 max))
                return false;
            Rect safe = Rect.MinMaxRect(Mathf.Max(-710f, min.x), Mathf.Max(-210f, min.y + 12f),
                Mathf.Min(710f, max.x), Mathf.Min(400f, max.y));
            Vector2 size = motion.Rect.sizeDelta;
            const float minimumScale = 0.68f;
            float maxScale = Mathf.Min(1f, Mathf.Min(safe.width / size.x, safe.height / size.y));
            if (maxScale < minimumScale)
                return false;

            bool details = motion == detailsMotion;
            float lineStartGap = Mathf.Max(details ? 90f : 72f, clearance);
            float preferredGap = lineStartGap + (details ? 94f : 72f);
            float minGap = lineStartGap + (details ? 74f : 44f);
            float right = safe.xMax - target.x;
            float left = target.x - safe.xMin;
            float above = safe.yMax - target.y;
            float below = target.y - safe.yMin;

            // Keep a side through small head movements, even when the opposite side
            // would allow a slightly larger card. This prevents flipping at the centre.
            float fitRight = (right - minGap) / size.x;
            float fitLeft = (left - minGap) / size.x;
            float fitAbove = (above - minGap) / size.y;
            float fitBelow = (below - minGap) / size.y;
            float bestFit = Mathf.Max(Mathf.Max(fitRight, fitLeft), Mathf.Max(fitAbove, fitBelow));
            float keepFit = Mathf.Max(minimumScale, Mathf.Min(maxScale, bestFit) - 0.14f);
            CardSide side = cardSide switch
            {
                CardSide.Right when fitRight >= keepFit => CardSide.Right,
                CardSide.Left when fitLeft >= keepFit => CardSide.Left,
                CardSide.Above when fitAbove >= keepFit => CardSide.Above,
                CardSide.Below when fitBelow >= keepFit => CardSide.Below,
                _ when fitRight >= maxScale || fitRight == bestFit => CardSide.Right,
                _ when fitLeft >= maxScale || fitLeft == bestFit => CardSide.Left,
                _ when fitAbove >= maxScale || fitAbove == bestFit => CardSide.Above,
                _ => CardSide.Below
            };
            float room = side switch
            {
                CardSide.Right => right,
                CardSide.Left => left,
                CardSide.Above => above,
                _ => below
            };
            float span = side is CardSide.Right or CardSide.Left ? size.x : size.y;
            // Shorten the line before reducing text size. Hide it if the clear zone
            // consumes the remaining space in a narrow viewport.
            float gap = Mathf.Clamp(room - span * maxScale, minGap, preferredGap);
            gap = Mathf.Min(gap, room - span * minimumScale);
            if (gap < 60f)
                return false;
            float scale = Mathf.Clamp((room - gap) / span, minimumScale, maxScale);
            Vector2 half = size * (0.5f * scale);
            Vector2 offset = half + Vector2.one * gap;
            Vector2 desired = target + (side switch
            {
                CardSide.Right => Vector2.right * offset.x,
                CardSide.Left => Vector2.left * offset.x,
                CardSide.Above => Vector2.up * offset.y,
                _ => Vector2.down * offset.y
            });
            Vector2 low = safe.min + half;
            Vector2 high = safe.max - half;
            desired = Constrain(desired, low, high);
            if (placedCard != motion || cardSide != side || ReducedMotion)
                cardCenter = desired;
            else
            {
                Vector2 eased = Vector2.Lerp(cardCenter, desired, 1f - Mathf.Exp(-23f * deltaTime));
                cardCenter = Constrain(Vector2.MoveTowards(desired, eased, 18f), low, high);
            }
            cardSide = side;
            placedCard = motion;
            motion.Place(cardCenter, scale);
            DrawLeader(target, motion, lineStartGap);
            return true;

            bool ViewPoint(float x, float y, out Vector2 local)
            {
                var ray = eye.ViewportPointToRay(new Vector3(x, y, 0f));
                if (plane.Raycast(ray, out float distance))
                {
                    local = root.InverseTransformPoint(ray.GetPoint(distance));
                    return true;
                }
                local = Vector2.zero;
                return false;
            }
        }

        private static Vector2 Constrain(Vector2 point, Vector2 low, Vector2 high) =>
            new(Mathf.Clamp(point.x, low.x, high.x), Mathf.Clamp(point.y, low.y, high.y));

        private void DrawLeader(Vector2 target, PanelMotion motion, float startGap)
        {
            Vector2 center = motion.Rect.anchoredPosition;
            Vector2 half = motion.Rect.sizeDelta * (0.5f * motion.Rect.localScale.x);
            Vector2 edge = Constrain(target, center - half + Vector2.one * 2f, center + half - Vector2.one * 2f);
            Vector2 span = edge - target;
            float distance = span.magnitude;
            const float endGap = 14f;
            targetLeader.enabled = motion.Opacity > 0.25f && distance >= startGap + endGap + 6f;
            if (!targetLeader.enabled)
                return;
            Vector2 direction = span / distance;
            Vector2 start = target + direction * startGap;
            edge -= direction * endGap;
            span = edge - start;
            targetLeader.rectTransform.anchoredPosition = (edge + start) * 0.5f;
            targetLeader.rectTransform.sizeDelta = new Vector2(span.magnitude, 1.9f);
            targetLeader.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg);
            targetLeader.color = new Color(Accent.r / 255f, Accent.g / 255f, Accent.b / 255f, motion.Opacity * 0.36f);
        }
    }
}

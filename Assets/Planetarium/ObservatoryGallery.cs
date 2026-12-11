using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Planetarium
{
    internal sealed partial class ObservatoryPanel
    {
        private const int GalleryRows = 6;
        private static readonly string[] GalleryCategories = { "星系", "星云", "星团" };
        private readonly List<DeepSkyTargets.Target>[] galleryGroups = { new(), new(), new() };
        private readonly Control[] galleryRows = new Control[GalleryRows];
        private PanelMotion galleryMotion;
        private TextMeshProUGUI galleryStatus;
        private Control galleryPrevious;
        private Control galleryNext;
        private int galleryCategory;
        private int galleryPage;

        private void BuildGallery()
        {
            foreach (var target in DeepSkyTargets.Targets)
            {
                int group = target.Kind.Contains("星系") ? 0 : target.Kind.Contains("星团") ? 2 : 1;
                galleryGroups[group].Add(target);
            }

            galleryMotion = MakePanel("Deep sky gallery", Vector2.zero, new Vector2(560, 420));
            var gallery = galleryMotion.Rect;
            WorldUi.Text(gallery, font, "深空影像", new Vector2(-163, 173), new Vector2(181, 46), 30, Ink,
                TextAlignmentOptions.Left);
            MakeControl(gallery, "返回目录", new Vector2(183, 173), new Vector2(144, 46), 22,
                () => SetPage(Page.Catalogue));
            for (int i = 0; i < GalleryCategories.Length; i++)
            {
                int category = i;
                MakeControl(gallery, GalleryCategories[i], new Vector2(-168 + i * 168, 118), new Vector2(156, 42), 23,
                    () =>
                    {
                        galleryCategory = category;
                        galleryPage = 0;
                        UpdateGallery();
                    }, () => galleryCategory == category, showSwitch: false);
            }

            for (int i = 0; i < GalleryRows; i++)
            {
                int row = i;
                galleryRows[i] = MakeControl(gallery, "", new Vector2(0, 74 - i * 39),
                    new Vector2(492, 36), 25, () => SelectGalleryTarget(row));
            }
            galleryPrevious = MakeControl(gallery, "上一页", new Vector2(-157, -172), new Vector2(146, 41), 22,
                () => MoveGallery(-1));
            galleryNext = MakeControl(gallery, "下一页", new Vector2(157, -172), new Vector2(146, 41), 22,
                () => MoveGallery(1));
            galleryStatus = WorldUi.Text(gallery, font, "", new Vector2(0, -172), new Vector2(150, 41), 20, Secondary);
            UpdateGallery();
        }

        private void SelectGalleryTarget(int row)
        {
            var targets = galleryGroups[galleryCategory];
            int index = galleryPage * GalleryRows + row;
            if (index < targets.Count && DeepSkyRequested?.Invoke(targets[index].Identifiers[0]) == true)
                SetPage(Page.Sky);
        }

        private void MoveGallery(int direction)
        {
            galleryPage += direction;
            UpdateGallery();
        }

        private void UpdateGallery()
        {
            var targets = galleryGroups[galleryCategory];
            int pages = Mathf.Max(1, (targets.Count + GalleryRows - 1) / GalleryRows);
            galleryPage = Mathf.Clamp(galleryPage, 0, pages - 1);
            for (int row = 0; row < GalleryRows; row++)
            {
                int index = galleryPage * GalleryRows + row;
                var control = galleryRows[row];
                control.Background.gameObject.SetActive(index < targets.Count);
                if (index >= targets.Count)
                    continue;
                var target = targets[index];
                string label = target.Name + "  ·  " + target.Identifiers[0];
                control.Label.text = label;
                control.Background.name = label;
            }
            galleryPrevious.Background.gameObject.SetActive(galleryPage > 0);
            galleryNext.Background.gameObject.SetActive(galleryPage + 1 < pages);
            galleryStatus.text = $"{galleryPage + 1} / {pages}";
        }
    }
}

using System;
using TMPro;
using UnityEngine;

namespace Planetarium
{
    internal sealed partial class ObservatoryPanel
    {
        private static readonly string[] DeepSkyPrefixes = { "M", "NGC", "IC" };
        private PanelMotion catalogueMotion;
        private TextMeshProUGUI queryValue;
        private TextMeshProUGUI queryStatus;
        private string queryDigits = "";
        private int prefixIndex;

        internal bool ShowDeepSkyLabels { get; private set; } = true;
        internal event Func<string, bool> DeepSkyRequested;

        private void BuildCatalogue()
        {
            catalogueMotion = MakePanel("Deep sky catalogue", Vector2.zero, new Vector2(560, 420));
            var catalogue = catalogueMotion.Rect;
            WorldUi.Text(catalogue, font, "深空目录", new Vector2(-187, 173), new Vector2(140, 46), 29, Ink,
                TextAlignmentOptions.Left);
            MakeControl(catalogue, "有影像", new Vector2(-56, 173), new Vector2(110, 46), 22,
                () => SetPage(Page.Gallery));
            MakeControl(catalogue, "深空标记", new Vector2(75, 173), new Vector2(136, 46), 22,
                () =>
                {
                    ShowDeepSkyLabels = !ShowDeepSkyLabels;
                    SaveDisplay();
                },
                () => ShowDeepSkyLabels);
            MakeControl(catalogue, "返回", new Vector2(209, 173), new Vector2(92, 46), 22, () => SetPage(Page.SkySettings));
            for (int i = 0; i < DeepSkyPrefixes.Length; i++)
            {
                int index = i;
                MakeControl(catalogue, DeepSkyPrefixes[i], new Vector2(-172f + 172f * i, 115),
                    new Vector2(160, 45), 24, () =>
                    {
                        prefixIndex = index;
                        UpdateQuery();
                    }, () => prefixIndex == index, showSwitch: false);
            }

            queryValue = WorldUi.Text(catalogue, font, "", new Vector2(0, 64), new Vector2(500, 43), 31, Ink);
            string[] keys = { "7", "8", "9", "退格", "4", "5", "6", "清空", "1", "2", "3", "定位", "0" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                MakeControl(catalogue, key, new Vector2(-195 + i % 4 * 130, 16 - i / 4 * 44f),
                    new Vector2(117, 40), 24, () => EnterCatalogueKey(key));
            }
            queryStatus = WorldUi.Text(catalogue, font, "", new Vector2(0, -166), new Vector2(502, 33), 21, Secondary);
            UpdateQuery();
        }

        private void EnterCatalogueKey(string key)
        {
            if (key == "定位")
            {
                if (!int.TryParse(queryDigits, System.Globalization.NumberStyles.None, Invariant, out int number) || number <= 0)
                {
                    queryStatus.text = "请输入目录编号";
                    return;
                }
                string id = DeepSkyPrefixes[prefixIndex] + number.ToString(Invariant);
                if (DeepSkyRequested?.Invoke(id) == true)
                    SetPage(Page.Sky);
                else
                    queryStatus.text = "目录中未找到 " + id;
                return;
            }
            if (key == "退格" && queryDigits.Length > 0)
                queryDigits = queryDigits[..^1];
            else if (key == "清空")
                queryDigits = "";
            else if (key.Length == 1 && (key[0] is >= '0' and <= '9') && queryDigits.Length < 5)
                queryDigits += key;
            UpdateQuery();
        }

        private void UpdateQuery()
        {
            queryValue.text = DeepSkyPrefixes[prefixIndex] + " " + (queryDigits.Length == 0 ? "···" : queryDigits);
            queryStatus.text = "输入编号后定位天体";
        }
    }
}

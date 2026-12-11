using TMPro;
using UnityEngine;

namespace Planetarium
{
    internal sealed class HorizonDirections
    {
        private const float Depth = 39f;
        private static readonly string[] Names = { "北", "东", "南", "西" };
        private static readonly Vector3[] Bearings = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        private static readonly Color DayInk = new Color32(158, 66, 46, 248);
        private static readonly Color NightInk = new Color32(226, 160, 129, 229);
        private readonly Transform[] anchors = new Transform[4];
        private readonly TextMeshPro[] labels = new TextMeshPro[4];
        private readonly TextMeshPro[] dots = new TextMeshPro[4];

        internal HorizonDirections(Transform parent, TMP_FontAsset font, Material outlineMaterial)
        {
            for (int i = 0; i < Bearings.Length; i++)
            {
                var anchor = new GameObject($"Horizon direction {Names[i]}").transform;
                anchor.SetParent(parent, false);
                anchor.localScale = Vector3.one * 0.24f;
                var label = WorldUi.SkyText("Direction name", anchor, font, new Vector2(64, 46), 39, NightInk, 11);
                label.text = Names[i];
                label.transform.localPosition = new Vector3(0, -2f, 0);
                label.fontSharedMaterial = outlineMaterial;
                var dot = WorldUi.SkyText("Direction dot", anchor, font, new Vector2(32, 26), 22, NightInk, 11);
                dot.text = "•";
                dot.transform.localPosition = new Vector3(0, 0.3f, 0);
                anchors[i] = anchor;
                labels[i] = label;
                dots[i] = dot;
            }
        }

        internal void Update(Transform head, float daylight, bool show)
        {
            Color ink = Color.Lerp(NightInk, DayInk, daylight);
            for (int i = 0; i < Bearings.Length; i++)
            {
                Vector3 bearing = anchors[i].parent.TransformDirection(Bearings[i]);
                bool visible = show && Vector3.Dot(bearing, head.forward) > 0.30f;
                var anchor = anchors[i];
                if (anchor.gameObject.activeSelf != visible)
                    anchor.gameObject.SetActive(visible);
                if (!visible)
                    continue;
                anchor.SetPositionAndRotation(head.position + bearing * Depth, head.rotation);
                labels[i].color = ink;
                dots[i].color = ink;
            }
        }
    }
}


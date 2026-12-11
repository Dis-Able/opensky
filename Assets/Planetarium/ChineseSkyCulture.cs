using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Planetarium
{
    internal sealed class ChineseSkyCulture
    {
        internal const float DetailZoomStart = 1.45f;
        internal const float DetailZoomFull = 2.25f;
        internal const string Credit = "Stellarium · CC BY-SA 4.0";
        internal static readonly Color32 LabelInk = new(218, 185, 132, 244);
        private static readonly Color PrimaryLine = new(0.17f, 0.135f, 0.081f);
        private static readonly Color DetailLine = new(0.12f, 0.10f, 0.061f);
        private static readonly Color SelectedLine = new(0.24f, 0.185f, 0.10f);
        private readonly Dictionary<string, string> starNames = new(StringComparer.Ordinal);

        internal sealed class Figure
        {
            internal string Name;
            internal Vector3 Direction;
            internal bool Primary;
            internal bool DrawWideLabel;
            internal bool DrawInBackground;
            internal Vector3[][] Chains;
            internal string Story => Name switch
            {
                "参宿" => "参宿的三颗腰星是参宿一、二、三。杜甫借参宿和心宿的参商故事，写下「人生不相见，动如参与商」。",
                "心宿" => "心宿二位于三颗星的中央，古称大火，也是天蝎座的亮星 Antares。参商故事中的商指心宿。",
                "北斗" => "北斗七星分布在现代大熊座。沿斗口外侧两颗星的方向向外延伸，可以寻找北极星。",
                "紫微垣" => "三垣之一。左右两列星官围绕北天极附近，古人将这一带比作宫城。",
                "太微垣" => "三垣之一。左右两垣围出朝廷的区域，附近星官以官职和朝廷设施命名。",
                "天市垣" => "三垣之一。古人把市集和诸侯国名放进这一片天空，左右垣构成市集的围墙。",
                "织女" => "织女一是现代的 Vega。七夕故事中的织女与河鼓二隔着银河相望。",
                "河鼓" => "中间的河鼓二是 Altair，民间常称牛郎星。它和织女一、天津四组成夏季大三角。",
                "昴宿" => "昴宿的星点集中在现代金牛座的昴星团附近。放大后可以顺着标签寻找这个疏散星团。",
                _ => ""
            };
        }

        internal readonly List<Figure> Figures = new();

        internal ChineseSkyCulture(TextAsset data)
        {
            if (!data)
                return;
            using var rows = new StringReader(data.text);
            for (string line = rows.ReadLine(); line != null; line = rows.ReadLine())
            {
                var fields = line.Split('\t');
                if (fields[0] == "S")
                {
                    starNames.Add(fields[1], fields[2]);
                    continue;
                }

                var chains = new Vector3[fields.Length - 3][];
                var directions = new HashSet<Vector3>();
                for (int i = 0; i < chains.Length; i++)
                {
                    string[] points = fields[i + 3].Split(';');
                    chains[i] = new Vector3[points.Length];
                    for (int j = 0; j < points.Length; j++)
                    {
                        string[] coordinate = points[j].Split(',');
                        float ra = float.Parse(coordinate[0], CultureInfo.InvariantCulture);
                        float dec = float.Parse(coordinate[1], CultureInfo.InvariantCulture);
                        Vector3 direction = SkyCatalogue.EquatorialDirection(ra, dec);
                        chains[i][j] = direction;
                        directions.Add(direction);
                    }
                }

                Vector3 center = Vector3.zero;
                foreach (var direction in directions)
                    center += direction;
                if (center.sqrMagnitude < 0.001f)
                    center = chains[0][0];
                Figures.Add(new Figure
                {
                    Name = fields[1],
                    Direction = center.normalized,
                    Primary = fields[2].Contains("p"),
                    DrawWideLabel = fields[2].Contains("l"),
                    DrawInBackground = fields[2].Contains("d"),
                    Chains = chains
                });
            }
        }

        internal string StarName(string designation) => starNames.GetValueOrDefault(designation, "");

        internal Mesh CreateBackgroundMesh(bool primary)
        {
            var lines = new SkyCatalogue.FigureLines();
            foreach (var figure in Figures)
                if (figure.DrawInBackground && figure.Primary == primary)
                    AppendLines(lines, figure);
            return lines.CreateMesh(primary ? PrimaryLine : DetailLine,
                primary ? "Three Enclosures and principal asterisms" : "Additional Chinese asterisms");
        }

        internal Mesh CreateSelectionMesh(Figure figure)
        {
            var lines = new SkyCatalogue.FigureLines();
            AppendLines(lines, figure);
            return lines.CreateMesh(SelectedLine, "Selected Chinese asterism");
        }

        private static void AppendLines(SkyCatalogue.FigureLines lines, Figure figure)
        {
            foreach (var chain in figure.Chains)
            {
                for (int i = 1; i < chain.Length; i++)
                    lines.AddArc(chain[i - 1], chain[i]);
            }
        }
    }
}

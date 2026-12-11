using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Planetarium
{
    internal sealed class DeepSkyCatalogue
    {
        private const int Columns = 18;
        private const int Rows = 9;
        private readonly List<Entry> entries = new();
        private readonly Dictionary<string, int> codes = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<int>[] regions = new List<int>[Columns * Rows];
        private readonly Vector3[] regionCentres = new Vector3[Columns * Rows];
        private readonly Dictionary<string, string> names = new(StringComparer.Ordinal)
        {
            ["M11"] = "野鸭星团", ["M4"] = "天蝎座球状星团", ["M22"] = "人马座球状星团",
            ["M46"] = "船尾座星团 M46", ["M47"] = "船尾座星团 M47", ["M63"] = "向日葵星系",
            ["M74"] = "幻影星系", ["M78"] = "猎户座反射星云", ["M83"] = "南风车星系",
            ["M101"] = "风车星系", ["M32"] = "仙女座伴星系 M32", ["M110"] = "仙女座伴星系 M110",
            ["NGC3372"] = "船底座大星云", ["NGC3532"] = "许愿井星团", ["NGC4755"] = "珠宝盒星团",
            ["NGC7293"] = "螺旋星云", ["C14"] = "英仙座双星团",
            ["M1"] = "蟹状星云", ["M7"] = "天蝎座疏散星团", ["M8"] = "礁湖星云",
            ["M13"] = "武仙座球状星团", ["M16"] = "鹰状星云", ["M17"] = "欧米茄星云",
            ["M20"] = "三裂星云", ["M27"] = "哑铃星云", ["M31"] = "仙女座星系", ["M33"] = "三角座星系",
            ["M42"] = "猎户座大星云", ["M43"] = "德迈朗星云", ["M44"] = "蜂巢星团", ["M45"] = "昴宿星团",
            ["M51"] = "涡状星系", ["M57"] = "环状星云", ["M81"] = "波德星系", ["M82"] = "雪茄星系",
            ["M104"] = "草帽星系", ["NGC7000"] = "北美洲星云", ["NGC6992"] = "东面纱星云",
            ["NGC6960"] = "西面纱星云", ["NGC2237"] = "玫瑰星云", ["NGC869"] = "英仙座双星团 h",
            ["NGC884"] = "英仙座双星团 χ", ["NGC1499"] = "加利福尼亚星云", ["B33"] = "马头星云",
            ["NGC5139"] = "半人马座球状星团", ["NGC104"] = "杜鹃座球状星团",
            ["NGC6334"] = "猫爪星云", ["NGC6357"] = "龙虾星云",
            ["M35"] = "双子座星团 M35", ["NGC2158"] = "双子座星团 NGC 2158",
            ["M39"] = "天鹅座星团 M39", ["M36"] = "御夫座星团 M36", ["M37"] = "御夫座星团 M37",
            ["M38"] = "御夫座星团 M38", ["NGC1907"] = "御夫座星团 NGC 1907",
            ["NGC2264"] = "圣诞树星团与锥状星云", ["NGC2024"] = "火焰星云", ["IC2177"] = "海鸥星云",
            ["IC405"] = "火焰之星星云", ["IC410"] = "蝌蚪星云", ["IC1396"] = "象鼻星云所在的 IC 1396",
            ["IC1805"] = "心脏星云", ["IC1848"] = "灵魂星云", ["NGC281"] = "吃豆人星云",
            ["M6"] = "蝴蝶星团", ["M24"] = "人马座小星云",
            ["NGC6193"] = "天坛座星团 NGC 6193", ["NGC6188"] = "天坛座星云 NGC 6188",
            ["NGC6231"] = "北方珠宝盒星团", ["IC4628"] = "虾星云",
            ["IC2602"] = "南方昴宿星团", ["IC2391"] = "船帆座星团 IC 2391", ["NGC3293"] = "宝石星团",
            ["NGC2070"] = "蜘蛛星云", ["IC2944"] = "奔跑的鸡星云", ["NGC2516"] = "南方蜂巢星团",
            ["IC4604"] = "蛇夫座 ρ 星云", ["IC4603"] = "蛇夫座反射星云 IC 4603", ["IC5070"] = "鹈鹕星云",
            ["M41"] = "大犬座星团 M41", ["M34"] = "英仙座星团 M34", ["M48"] = "长蛇座星团 M48",
            ["M50"] = "麒麟座星团 M50", ["M93"] = "船尾座星团 M93", ["M23"] = "人马座星团 M23",
            ["M25"] = "人马座星团 M25", ["NGC2451"] = "船尾座星团 NGC 2451",
            ["NGC2547"] = "船帆座星团 NGC 2547", ["NGC2477"] = "船尾座星团 NGC 2477",
            ["NGC457"] = "猫头鹰星团", ["NGC663"] = "仙后座星团 NGC 663",
            ["NGC6633"] = "蛇夫座星团 NGC 6633", ["IC4756"] = "巨蛇座星团 IC 4756",
            ["M3"] = "猎犬座球状星团 M3", ["M5"] = "巨蛇座球状星团 M5",
            ["M15"] = "飞马座球状星团 M15", ["M55"] = "人马座球状星团 M55",
            ["NGC2362"] = "大犬座星团 NGC 2362", ["IC4665"] = "蛇夫座星团 IC 4665",
            ["IC1318"] = "天鹅座 γ 星云", ["NGC6910"] = "天鹅座星团 NGC 6910",
            ["C41"] = "毕宿星团", ["C99"] = "煤袋星云"
        };

        internal sealed class Entry
        {
            internal string Id, Code, Name, Kind, CommonName;
            internal Vector3 Direction;
            internal float Ra, Declination, MajorArcMinutes, Magnitude;
            internal bool Highlight;
            internal DeepSkyTargets.Target Photo;

            internal float MarkerGap(float magnification)
            {
                float diameter = Photo == null ? MajorArcMinutes / 60f : Mathf.Min(Photo.Footprint.x, Photo.Footprint.y);
                if (!float.IsFinite(diameter))
                    diameter = 0f;
                return Mathf.Clamp(diameter * magnification * 0.5f * Mathf.Deg2Rad + 0.004f, 0.0095f, 0.028f);
            }
        }

        internal int Count => entries.Count;
        internal Entry this[int i] => entries[i];

        internal DeepSkyCatalogue(TextAsset data)
        {
            for (int row = 0; row < Rows; row++)
                for (int column = 0; column < Columns; column++)
                    regionCentres[row * Columns + column] = SkyCatalogue.EquatorialDirection(column * 20f + 10f, row * 20f - 80f);

            using var reader = new StringReader(data.text);
            for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
            {
                if (line.Length == 0)
                    continue;
                var f = line.Split('\t');
                string code = f[1].Length == 0 ? f[0] : f[1];
                bool featured = names.TryGetValue(code, out string name);
                if (!featured)
                    name = f[7].Length == 0 ? code : f[7];
                float ra = Number(f[3]), dec = Number(f[4]);
                var entry = new Entry
                {
                    Id = f[0], Code = code, Name = name, CommonName = f[7], Kind = code switch
                    {
                        "NGC6334" => "发射星云",
                        "NGC2264" => "疏散星团与发射星云",
                        "M24" => "银河恒星云",
                        _ => TypeName(f[2][0])
                    },
                    Ra = ra, Declination = dec,
                    Direction = SkyCatalogue.EquatorialDirection(ra, dec), MajorArcMinutes = Number(f[5]),
                    Magnitude = Number(f[6]), Highlight = featured
                };
                int index = entries.Count;
                entries.Add(entry);
                codes[entry.Id] = index;
                if (f[1].Length > 0)
                    codes[f[1]] = index;
                int row = Mathf.Clamp((int)((dec + 90f) / 20f), 0, Rows - 1);
                int column = Mathf.Clamp((int)(ra / 20f), 0, Columns - 1);
                (regions[row * Columns + column] ??= new List<int>()).Add(index);
            }

            // Direct identifiers take precedence over aliases in the source.
            int aliasIndex = 0;
            using var aliases = new StringReader(data.text);
            for (string line = aliases.ReadLine(); line != null; line = aliases.ReadLine())
            {
                if (line.Length == 0)
                    continue;
                int field = line.LastIndexOf('\t');
                foreach (string alias in line[(field + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries))
                    codes.TryAdd(alias, aliasIndex);
                aliasIndex++;
            }

            foreach (var photo in DeepSkyTargets.Targets)
            {
                foreach (string code in photo.Identifiers)
                    if (codes.TryGetValue(code, out int index))
                        entries[index].Photo = photo;
            }
        }

        internal bool TryFind(string code, out int index) => codes.TryGetValue(code, out index);

        internal void Query(Vector3 direction, float angle, List<int> output)
        {
            output.Clear();
            float near = Mathf.Cos(Mathf.Min(179f, angle + 15f) * Mathf.Deg2Rad);
            float limit = Mathf.Cos(angle * Mathf.Deg2Rad);
            for (int i = 0; i < regions.Length; i++)
            {
                var region = regions[i];
                if (region == null || Vector3.Dot(regionCentres[i], direction) < near)
                    continue;
                foreach (int index in region)
                    if (Vector3.Dot(entries[index].Direction, direction) >= limit)
                        output.Add(index);
            }
        }

        private static float Number(string input) =>
            float.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : float.NaN;

        private static string TypeName(char kind) => kind switch
        {
            'G' => "星系", 'O' => "疏散星团", 'C' => "球状星团",
            'P' => "行星状星云", 'D' => "暗星云", 'R' => "超新星遗迹", _ => "星云"
        };
    }
}

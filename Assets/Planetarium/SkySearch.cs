using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Planetarium
{
    internal sealed class SkySearch
    {
        private readonly SkyCatalogue stars;
        private readonly SolarSystem solar;
        private readonly DeepSkyCatalogue deep;
        private readonly ChineseSkyCulture culture;
        private readonly int deepStart;
        private readonly List<int>[] matches = { new(), new(), new(), new(), new() };
        private readonly List<int> popular = new();
        private readonly List<int> results = new();
        private SearchKey[] keys;

        private struct SearchKey
        {
            internal string Code;
            internal string Alternate;
            internal string Names;
            internal bool Featured;
        }

        internal SkySearch(SkyCatalogue stars, SolarSystem solar, DeepSkyCatalogue deep, ChineseSkyCulture culture)
        {
            this.stars = stars;
            this.solar = solar;
            this.deep = deep;
            this.culture = culture;
            deepStart = stars.Count + solar.Targets.Length;
            BuildKeys();
        }

        internal int Count => results.Count;
        internal int this[int index] => results[index];

        private static string Normalize(string value) =>
            value.Trim().Replace(" ", "").Replace("　", "").Replace("-", "").ToUpperInvariant();

        private void BuildKeys()
        {
            var phonetics = new Dictionary<string, string>(StringComparer.Ordinal);
            var data = Resources.Load<TextAsset>("SkyPinyin");
            if (data)
            {
                using var reader = new StringReader(data.text);
                for (string row = reader.ReadLine(); row != null; row = reader.ReadLine())
                {
                    int separator = row.IndexOf('\t');
                    if (separator > 0)
                        phonetics[row[..separator]] = row[(separator + 1)..];
                }
            }

            string Names(string value)
            {
                if (string.IsNullOrEmpty(value))
                    return "";
                string key = Normalize(value);
                return phonetics.TryGetValue(value, out string pinyin) ? key + "|" + pinyin + "|" : key + "|";
            }

            keys = new SearchKey[deepStart + deep.Count];
            for (int i = 0; i < stars.Count; i++)
            {
                var star = stars[i];
                string traditional = culture.StarName(star.Designation);
                string proper = star.Name == star.Designation ? "" : Names(star.Name);
                keys[i] = new SearchKey
                {
                    Code = Normalize(star.Designation),
                    Names = proper + Names(star.Label) + Names(traditional),
                    Featured = star.Magnitude <= 2.75f
                };
                if (star.Designation is "HIP 32349" or "HIP 11767" or "HIP 62956" or "HIP 91262" or "HIP 97649")
                    popular.Add(i);
            }
            for (int i = 0; i < solar.Targets.Length; i++)
            {
                var body = solar.Targets[i];
                string aliases = body.Name switch
                {
                    "月球" => Names("月亮") + Names("月"),
                    "太阳" => Names("日"),
                    "金星" => Names("启明星") + Names("太白金星"),
                    _ => ""
                };
                keys[stars.Count + i] = new SearchKey
                {
                    Code = body.Body.ToString().ToUpperInvariant(),
                    Names = Names(body.Name) + aliases,
                    Featured = true
                };
                popular.Insert(i, stars.Count + i);
            }
            for (int i = 0; i < deep.Count; i++)
            {
                var entry = deep[i];
                string names = entry.Name == entry.Code ? "" : Names(entry.Name);
                if (entry.CommonName != entry.Name)
                    names += Names(entry.CommonName);
                keys[deepStart + i] = new SearchKey
                {
                    Code = entry.Code,
                    Alternate = entry.Id,
                    Names = names,
                    Featured = entry.Photo == null ? entry.Highlight : entry.Photo.Identifiers[0] == entry.Code
                };
            }
            foreach (string code in new[] { "M31", "M42", "M45", "M13", "M51", "NGC1499" })
                if (deep.TryFind(code, out int index))
                    popular.Add(deepStart + index);
        }

        internal string ReferenceName(int target) => target < stars.Count
            ? stars[target].DisplayName : solar.Targets[target - stars.Count].Name;

        internal void Find(string query, Predicate<int> referenceFilter = null)
        {
            results.Clear();
            string term = Normalize(query);
            if (term.Length == 0)
            {
                if (referenceFilter == null)
                    results.AddRange(popular);
                else
                {
                    for (int i = 0; i < deepStart; i++)
                        if (keys[i].Featured && referenceFilter(i))
                            results.Add(i);
                    results.Sort((a, b) => Magnitude(a).CompareTo(Magnitude(b)));
                }
                return;
            }

            // The former numeric directory also accepted zero-padded identifiers.
            int numberStart = 0;
            while (numberStart < term.Length && char.IsLetter(term[numberStart]))
                numberStart++;
            int firstDigit = numberStart;
            while (firstDigit + 1 < term.Length && term[firstDigit] == '0' && char.IsDigit(term[firstDigit + 1]))
                firstDigit++;
            if (numberStart > 0 && firstDigit > numberStart)
                term = term[..numberStart] + term[firstDigit..];

            // Catalogue aliases can resolve to an entry whose two primary codes are different.
            int exact = deep.TryFind(term, out int index) ? deepStart + index : -1;
            if (exact >= 0)
                results.Add(exact);
            foreach (var bucket in matches)
                bucket.Clear();
            string exactName = term + "|";
            string innerPrefix = "|" + term;
            string innerExact = innerPrefix + "|";
            for (int i = 0; i < keys.Length; i++)
            {
                if (i == exact)
                    continue;
                ref readonly var key = ref keys[i];
                if (key.Code == term || key.Alternate == term)
                    matches[0].Add(i);
                else if (key.Names.StartsWith(exactName, StringComparison.Ordinal) || key.Names.Contains(innerExact))
                    matches[key.Featured ? 0 : 1].Add(i);
                else if (key.Code.StartsWith(term, StringComparison.Ordinal) ||
                    key.Alternate?.StartsWith(term, StringComparison.Ordinal) == true ||
                    key.Names.StartsWith(term, StringComparison.Ordinal) || key.Names.Contains(innerPrefix))
                    matches[key.Featured ? 2 : 3].Add(i);
                else if (term.Length >= 2 && key.Names.Contains(term))
                    matches[4].Add(i);
            }
            foreach (var bucket in matches)
                results.AddRange(bucket);
            if (referenceFilter != null)
                results.RemoveAll(target => !referenceFilter(target));

            double Magnitude(int target) => target < stars.Count
                ? stars[target].Magnitude : solar.Targets[target - stars.Count].Illumination.mag;
        }

        internal (string name, string detail) Describe(int target)
        {
            if (target < stars.Count)
            {
                var star = stars[target];
                string alias = culture.StarName(star.Designation);
                string name = star.DisplayName;
                if (alias.Length > 0 && alias != name)
                    name = name == star.Designation ? alias : name + " · " + alias;
                return (name, name == star.Designation ? "恒星" : "恒星 · " + star.Designation);
            }
            if (target < deepStart)
            {
                var body = solar.Targets[target - stars.Count];
                return (body.Name, "太阳系 · " + body.Body);
            }
            var entry = deep[target - deepStart];
            string id = entry.Code == entry.Id ? entry.Code : entry.Code + " / " + entry.Id;
            return (entry.Name, entry.Name == id ? entry.Kind : entry.Kind + " · " + id);
        }
    }
}

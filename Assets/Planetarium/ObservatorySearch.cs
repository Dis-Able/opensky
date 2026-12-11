using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Planetarium
{
    internal sealed partial class ObservatoryPanel
    {
        private const int SearchRows = 4;
        private const int MaxQueryLength = 36;
        private readonly Control[] searchRows = new Control[SearchRows];
        private readonly TextMeshProUGUI[] searchDetails = new TextMeshProUGUI[SearchRows];
        private readonly TextMeshProUGUI[] searchAltitudes = new TextMeshProUGUI[SearchRows];
        private PanelMotion searchMotion;
        private TextMeshProUGUI searchText, searchCount, searchEmpty;
        private Control searchBack, searchNext;
        private Keyboard searchKeyboard;
        private SkySearch search;
        private Func<int, float> searchAltitude;
        private Action<int> selectSearchTarget;
        private string searchQuery = "";
        private string savedSearchQuery;
        private int savedSearchPage;
        private int searchPage;
        private float nextSearchAltitude;

        internal void ConfigureSearch(SkySearch catalogue, Func<int, float> altitude, Action<int> select)
        {
            search = catalogue;
            searchAltitude = altitude;
            selectSearchTarget = select;
            // Prepare the keyboard and the index with the other panels, outside gesture handling.
            BuildSearch();
            FindTargets();
        }

        private void OpenSearch()
        {
            SetSearchKeyboard(Keyboard.current);
            if (referenceSlot != 0)
            {
                if (savedSearchQuery == null)
                {
                    savedSearchQuery = searchQuery;
                    savedSearchPage = searchPage;
                }
                searchQuery = "";
                FindTargets();
            }
            else if (savedSearchQuery != null)
            {
                searchQuery = savedSearchQuery;
                savedSearchQuery = null;
                FindTargets();
                MoveSearchPage(savedSearchPage);
            }
            else
                RefreshSearchAltitudes();
        }

        private void BuildSearch()
        {
            searchMotion = MakePanel("Celestial search", Vector2.zero, new Vector2(608, 522));
            var content = searchMotion.Rect;
            WorldUi.Text(content, font, "天体查询", new Vector2(-197, 228), new Vector2(164, 40),
                27, Ink, TextAlignmentOptions.Left);
            WorldUi.Text(content, font, "拼音首字母 · 英文 · 编号", new Vector2(33, 228),
                new Vector2(264, 36), 18, Secondary);
            MakeControl(content, "收起", new Vector2(233, 228), new Vector2(92, 40), 20, () => SetPage(referenceSlot != 0 ? Page.North : Page.Menu));
            Rounded(content, new Vector2(0, 180), new Vector2(560, 44), Surface, roundedFill);
            searchText = WorldUi.Text(content, font, "", new Vector2(0, 180), new Vector2(532, 40),
                23, Ink, TextAlignmentOptions.Left);
            searchText.overflowMode = TextOverflowModes.Ellipsis;
            searchEmpty = WorldUi.Text(content, font, "没有找到天体", new Vector2(0, 63),
                new Vector2(548, 50), 22, Secondary);

            for (int i = 0; i < SearchRows; i++)
            {
                int row = i;
                var result = MakeControl(content, "", new Vector2(0, 130 - i * 45),
                    new Vector2(560, 41), 21, () => SelectSearchRow(row));
                result.Quiet = true;
                result.Label.rectTransform.anchoredPosition = new Vector2(-161, 0);
                result.Label.rectTransform.sizeDelta = new Vector2(210, 37);
                result.Label.alignment = TextAlignmentOptions.Left;
                result.Label.overflowMode = TextOverflowModes.Ellipsis;
                searchRows[i] = result;
                searchDetails[i] = WorldUi.Text(result.Content, font, "", new Vector2(48, 0),
                    new Vector2(200, 34), 17, Secondary, TextAlignmentOptions.Left);
                searchDetails[i].overflowMode = TextOverflowModes.Ellipsis;
                searchAltitudes[i] = WorldUi.Text(result.Content, font, "", new Vector2(211, 0),
                    new Vector2(112, 34), 18, Accent, TextAlignmentOptions.Right);
            }
            searchBack = MakeControl(content, "上一页", new Vector2(-218, -49), new Vector2(122, 38),
                19, () => MoveSearchPage(-1));
            searchNext = MakeControl(content, "下一页", new Vector2(218, -49), new Vector2(122, 38),
                19, () => MoveSearchPage(1));
            searchCount = WorldUi.Text(content, font, "", new Vector2(0, -49), new Vector2(296, 36), 18, Secondary);

            AddRow("1234567890", -95, -252f);
            AddRow("QWERTYUIOP", -139, -252f);
            AddRow("ASDFGHJKL", -183, -224f);
            AddRow("ZXCVBNM", -227, -252f);
            MakeControl(content, "退格", new Vector2(154, -227), new Vector2(78, 40), 19, SearchBackspace);
            MakeControl(content, "清空", new Vector2(240, -227), new Vector2(78, 40), 19, () =>
            {
                searchQuery = "";
                FindTargets();
            });

            void AddRow(string keys, float y, float x)
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    char key = keys[i];
                    MakeControl(content, key.ToString(), new Vector2(x + 56 * i, y),
                        new Vector2(51, 40), 21, () => AddSearchCharacter(key));
                }
            }
        }

        private void SetSearchKeyboard(Keyboard keyboard)
        {
            if (searchKeyboard == keyboard)
                return;
            if (searchKeyboard != null)
                searchKeyboard.onTextInput -= OnSearchText;
            searchKeyboard = keyboard;
            if (keyboard != null)
                keyboard.onTextInput += OnSearchText;
        }

        private void OnSearchText(char key)
        {
            if (page == Page.Search && Application.isFocused && pressed == null && char.IsLetterOrDigit(key))
                AddSearchCharacter(char.ToUpperInvariant(key));
        }

        private void UpdateSearchInput()
        {
            SetSearchKeyboard(Keyboard.current);
            if (Time.unscaledTime >= nextSearchAltitude)
                RefreshSearchAltitudes();
            if (searchKeyboard == null || pressed != null || !Application.isFocused)
                return;
            if (searchKeyboard.backspaceKey.wasPressedThisFrame)
                SearchBackspace();
            else if (searchKeyboard.escapeKey.wasPressedThisFrame)
                SetPage(referenceSlot != 0 ? Page.North : Page.Menu);
            else if (searchKeyboard.enterKey.wasPressedThisFrame || searchKeyboard.numpadEnterKey.wasPressedThisFrame)
                SelectSearchRow(0);
        }

        private void AddSearchCharacter(char key)
        {
            if (searchQuery.Length >= MaxQueryLength)
                return;
            searchQuery += key;
            FindTargets();
        }

        private void SearchBackspace()
        {
            if (searchQuery.Length == 0)
                return;
            searchQuery = searchQuery[..^1];
            FindTargets();
        }

        private void FindTargets()
        {
            int other = referenceSlot == 2 ? firstTargetId : -1;
            search.Find(searchQuery, referenceSlot == 0 ? null : target => canUseReference(target, other));
            string hint = referenceSlot switch
            {
                1 when dualReference => "选择第一颗 · 高度 4° 至 80°",
                2 => $"选择第二颗 · 方位相差至少 {PlanetariumPrototype.MinimumReferenceSeparation:0}°",
                1 => "选择参照天体 · 高度 4° 至 80°",
                _ => "天狼星 TLX      仙女座 XNZ      M31      HIP 32349"
            };
            searchText.text = searchQuery.Length == 0 ? hint : searchQuery;
            searchText.color = searchQuery.Length == 0 ? Secondary : Ink;
            searchPage = 0;
            MoveSearchPage(0);
        }

        private void MoveSearchPage(int delta)
        {
            int pages = Mathf.Max(1, (search.Count + SearchRows - 1) / SearchRows);
            searchPage = Mathf.Clamp(searchPage + delta, 0, pages - 1);
            for (int row = 0; row < SearchRows; row++)
            {
                int index = searchPage * SearchRows + row;
                searchRows[row].Background.gameObject.SetActive(index < search.Count);
                if (index >= search.Count)
                    continue;
                var result = search.Describe(search[index]);
                searchRows[row].Label.text = result.name;
                searchDetails[row].text = result.detail;
            }
            searchBack.Background.gameObject.SetActive(searchPage > 0);
            searchNext.Background.gameObject.SetActive(searchPage + 1 < pages);
            searchEmpty.gameObject.SetActive(search.Count == 0);
            string summary = referenceSlot != 0 ? "参照天体" : searchQuery.Length == 0 ? "常用天体" : $"{search.Count} 个天体";
            searchCount.text = search.Count == 0 ? "" : $"{summary}     {searchPage + 1} / {pages}";
            RefreshSearchAltitudes();
        }

        private void RefreshSearchAltitudes()
        {
            for (int row = 0; row < SearchRows; row++)
            {
                int index = searchPage * SearchRows + row;
                if (index >= search.Count)
                    break;
                float altitude = searchAltitude(search[index]);
                searchAltitudes[row].text = altitude < 0f ? $"地平下 {Mathf.Abs(altitude):0}°" : $"高度 +{altitude:0}°";
                searchAltitudes[row].color = altitude < 0f ? Secondary : Accent;
            }
            nextSearchAltitude = Time.unscaledTime + 1f;
        }

        private void SelectSearchRow(int row)
        {
            int index = searchPage * SearchRows + row;
            if (index >= search.Count)
                return;
            int target = search[index];
            if (referenceSlot != 0)
            {
                SelectReference(target);
                return;
            }
            SetPage(Page.Sky);
            selectSearchTarget(target);
        }
    }
}

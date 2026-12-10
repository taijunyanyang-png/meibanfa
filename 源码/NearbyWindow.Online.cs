using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RestaurantReviews
{
    internal sealed partial class NearbyWindow
    {
        private static readonly List<NearbyPlace> EmptyOnlineList = new List<NearbyPlace>();
        private static readonly Regex RestaurantSuffix = new Regex("(?:自助餐厅|自助餐|餐厅)$", RegexOptions.Compiled);
        private readonly BaiduPublicSearch publicSearch = new BaiduPublicSearch();
        private readonly QianfanStoreSearch qianfanSearch = new QianfanStoreSearch();
        private string qianfanKey = MapSettings.Read(true);
        private readonly StoreSearchHistory history;
        private readonly Button findOnline = ButtonFor("联网搜索", 100);
        private readonly Button historyButton = ButtonFor("搜索历史", 90);
        private readonly ContextMenuStrip historyMenu = new ContextMenuStrip();
        private readonly ThemeButton nearbyTab = ButtonFor("附近门店", 108);
        private readonly ThemeButton onlineTab = ButtonFor("联网结果", 124);
        private NearbyResults onlineResults;
        private string onlineKeyword = "";
        private string onlineSource = "百度千帆";
        private int onlineFilterIndex;
        private bool showOnline;
        private bool onlineBusy;

        private Control BuildResultTabs()
        {
            var tabs = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            nearbyTab.Margin = onlineTab.Margin = new Padding(0, 2, 6, 0);
            nearbyTab.Height = onlineTab.Height = 32;
            nearbyTab.Click += delegate
            {
                if (!showOnline) return;
                showOnline = false;
                ShowRows();
                if (campusMode) status.Text = CampusStatus();
            };
            onlineTab.Click += delegate
            {
                if (showOnline) return;
                showOnline = true;
                ShowRows();
                status.Text = "联网搜索不限距离 · 可输入完整店名或加上所在城市。";
            };
            tabs.Controls.Add(nearbyTab);
            tabs.Controls.Add(onlineTab);
            var browser = new LinkLabel { Text = "在百度地图打开", LinkColor = Accent, AutoSize = true, Enabled = false, Margin = new Padding(10, 9, 0, 0) };
            storeKeyword.TextChanged += delegate { browser.Enabled = !string.IsNullOrWhiteSpace(storeKeyword.Text); };
            browser.LinkClicked += delegate { OpenStoreSearchInBrowser(); };
            tabs.Controls.Add(browser);
            return tabs;
        }

        private void OpenStoreSearchInBrowser()
        {
            string keyword = storeKeyword.Text.Trim();
            if (keyword.Length == 0) return;
            string url = showOnline ? BaiduPublicSearch.CitySearchUrl(CitySearchKeyword(keyword)) : campusMode ? BaiduPublicSearch.CampusSearchUrl(keyword) :
                "https://api.map.baidu.com/place/search?query=" + Uri.EscapeDataString(keyword) + "&location=" + displayedCenter.Coordinates +
                "&radius=" + ((int)(displayedRadius * 1000)).ToString(CultureInfo.InvariantCulture) + "&output=html&src=webapp.restaurantassistant.nearby";
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { status.Text = "无法打开百度地图，请检查 Windows 的默认浏览器。"; }
        }

        private void UpdateResultTabs()
        {
            onlineTab.Text = onlineResults == null ? "联网结果" : "联网结果 " + onlineResults.Places.Count;
            nearbyTab.Tone = showOnline ? ButtonTone.Outline : ButtonTone.Primary;
            onlineTab.Tone = showOnline ? ButtonTone.Primary : ButtonTone.Outline;
        }

        private void ShowSearchHistory()
        {
            // Keep the popup alive until the window closes so WinForms can finish processing clicks outside it.
            var previousItems = historyMenu.Items.Cast<ToolStripItem>().ToArray();
            historyMenu.Items.Clear();
            foreach (var item in previousItems) item.Dispose();
            foreach (var entry in history.Entries)
            {
                var item = new ToolStripMenuItem((entry.Online ? "联网 · " : "列表 · ") + entry.Keyword.Replace("&", "&&"));
                item.Click += delegate
                {
                    // Run the search after the menu has finished closing, including when it opens the key dialog.
                    BeginInvoke(new Action(async delegate
                    {
                        if (IsDisposed || Disposing || operation != null) return;
                        storeKeyword.Text = entry.Keyword;
                        if (entry.Online) await SearchOnlineAsync();
                        else ApplyStoreSearch();
                    }));
                };
                historyMenu.Items.Add(item);
            }
            if (historyMenu.Items.Count == 0) historyMenu.Items.Add(new ToolStripMenuItem("暂无搜索历史") { Enabled = false });
            else
            {
                historyMenu.Items.Add(new ToolStripSeparator());
                historyMenu.Items.Add("清除搜索历史", null, delegate { history.Clear(); });
            }
            historyMenu.Show(historyButton, new Point(0, historyButton.Height));
        }

        private async Task SearchOnlineAsync()
        {
            if (operation != null)
            {
                if (onlineBusy) operation.Cancel();
                return;
            }
            string keyword = storeKeyword.Text.Trim();
            string[] terms = StoreSearchTerms(keyword);
            if (terms.Length == 0)
            {
                status.Text = "请输入门店名称或关键词。";
                storeKeyword.Focus();
                return;
            }

            if (qianfanKey.Length == 0 && !EditApiKey(true))
            {
                status.Text = "请在「联网设置」填写百度千帆 Key。";
                return;
            }

            IEnumerable<NearbyPlace> inventory = campusMode ? CampusStores.AllPlaces : displayed.Places;
            string mapQuery = CitySearchKeyword(keyword);
            string[] mapTerms = StoreSearchTerms(keyword.Replace('(', ' ').Replace(')', ' ').Replace('（', ' ').Replace('）', ' '));
            var request = new CancellationTokenSource();
            operation = request;
            onlineBusy = true;
            SetBusy(true);
            history.Record(keyword, true);
            status.Text = "正在搜索「" + keyword + "」的网页和地图门店…";
            try
            {
                var mapTask = publicSearch.SearchCityAsync(mapQuery, displayedCenter, request.Token);
                var referencesTask = qianfanSearch.SearchAsync(keyword, qianfanKey, request.Token);
                var mapMatches = (await mapTask).Where(place => MatchesMapStore(place, mapTerms)).ToList();
                var references = new List<StoreSearchReference>();
                var webMatches = new List<NearbyPlace>();
                bool qianfanAnswered = false;
                try
                {
                    references = await referencesTask;
                    qianfanAnswered = true;
                    webMatches = await ResolveStoreReferencesAsync(inventory, references, terms, request.Token);
                    if (mapMatches.Count == 0 && webMatches.Count == 0 && mapQuery != keyword)
                    {
                        var supplemental = await qianfanSearch.SearchAsync(mapQuery, qianfanKey, request.Token);
                        references = references.Concat(supplemental).GroupBy(reference => reference.Url.AbsoluteUri).Select(group => group.First()).ToList();
                        webMatches = await ResolveStoreReferencesAsync(inventory, references, terms, request.Token);
                    }
                }
                catch (Exception error)
                {
                    request.Token.ThrowIfCancellationRequested();
                    if (mapMatches.Count == 0 || !(error is HttpRequestException || error is OperationCanceledException ||
                        error is InvalidOperationException || error is ArgumentException)) throw;
                }
                var matches = new List<NearbyPlace>();
                foreach (var place in mapMatches.Concat(webMatches)) AddStoreMatch(matches, place);
                request.Token.ThrowIfCancellationRequested();
                if (IsDisposed || Disposing) return;
                var found = new NearbyResults(NearbyPlace.ByRating(matches), false);
                string source = mapMatches.Count == 0 ? "百度千帆搜索 · 公开门店资料" :
                    webMatches.Count == 0 ? "百度地图 · 公开门店资料" : "百度地图与千帆 · 公开门店资料";
                ShowOnlineResults(found, keyword, source);
                status.Text = "联网搜索不限距离 · " + (qianfanAnswered ? "千帆返回 " + references.Count + " 条网页线索" : "千帆暂未响应") +
                    " · 百度地图匹配 " + mapMatches.Count + " 家 · " + (found.Places.Count == 0 ? "暂未查到符合店名或地址的门店。" :
                    "共找到 " + found.Places.Count + " 家，可勾选对比或抽签。");
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) status.Text = request.IsCancellationRequested ? "已取消联网搜索。" : "与百度千帆的连接超时，可稍后重试。";
            }
            catch (HttpRequestException) { if (!IsDisposed) status.Text = "与百度千帆的连接中断，请检查网络后重试。"; }
            catch (InvalidOperationException error) { if (!IsDisposed) status.Text = error.Message; }
            catch (Exception) { if (!IsDisposed) status.Text = "暂未读到百度千帆的查询结果，可稍后重试。"; }
            finally
            {
                operation = null;
                onlineBusy = false;
                request.Dispose();
                if (!IsDisposed && !Disposing) SetBusy(false);
            }
        }

        private string CitySearchKeyword(string keyword)
        {
            string searchCity = city.Text.Trim().TrimEnd('市');
            if (searchCity.Length == 0) searchCity = (displayedCenter.City ?? "").TrimEnd('市');
            return searchCity.Length == 0 || keyword.StartsWith(searchCity, StringComparison.Ordinal) ? keyword : searchCity + " " + keyword;
        }

        private static bool MatchesMapStore(NearbyPlace place, string[] terms)
        {
            string name = NormalizeStoreText(place.Name);
            string brand = NormalizeStoreText(place.Name.Split('(', '（')[0]);
            string searchable = name + " " + NormalizeStoreText(place.Address);
            string cityName = NormalizeStoreText((place.City ?? "").TrimEnd('市'));
            var localTerms = terms.Where(term => cityName.Length == 0 || (term != cityName && term != cityName + "市"));
            return localTerms.Any() && localTerms.All(term =>
            {
                if (searchable.Contains(term)) return true;
                if (cityName.Length > 0 && term.StartsWith(cityName, StringComparison.Ordinal))
                {
                    term = term.Substring(cityName.Length);
                    if (term.StartsWith("市", StringComparison.Ordinal)) term = term.Substring(1);
                    if (term.Length > 0 && searchable.Contains(term)) return true;
                }
                string shortName = RestaurantSuffix.Replace(term, "");
                if (shortName.Length >= 3 && shortName == brand) return true;
                if (term.EndsWith("店", StringComparison.Ordinal) && term.Length >= 3 && name.StartsWith(brand, StringComparison.Ordinal))
                    return name.Substring(brand.Length).Contains(term.Substring(0, term.Length - 1));
                return false;
            });
        }

        private async Task<List<NearbyPlace>> ResolveStoreReferencesAsync(IEnumerable<NearbyPlace> inventory,
            List<StoreSearchReference> references, string[] terms, CancellationToken token)
        {
            var matches = inventory.Where(place => references.Any(reference =>
                QianfanStoreSearch.Confirms(place, reference, NormalizeStoreText) && MatchesSearchReference(place, reference, terms))).ToList();
            var unverified = references.Where(reference => !matches.Any(place => QianfanStoreSearch.Confirms(place, reference, NormalizeStoreText)))
                .Select(reference => new { Reference = reference, Place = QianfanStoreSearch.ReadPlaceSnippet(reference) })
                .Where(item => item.Place != null && MatchesSearchReference(item.Place, item.Reference, terms) &&
                    terms.Any(term => NormalizeStoreText(item.Place.Name).Contains(term)))
                .GroupBy(item => item.Place.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToList();
            var details = await Task.WhenAll(unverified.Where(item => !string.IsNullOrEmpty(item.Reference.BaiduUid)).Take(4)
                .Select(item => publicSearch.ReadPlaceDetailAsync(item.Reference.BaiduUid, displayedCenter, token)));
            foreach (var item in unverified)
            {
                var place = details.FirstOrDefault(detail => detail != null && string.Equals(detail.Id, item.Place.Id, StringComparison.OrdinalIgnoreCase)) ?? item.Place;
                AddStoreMatch(matches, place);
            }
            return matches;
        }

        private static void AddStoreMatch(List<NearbyPlace> matches, NearbyPlace place)
        {
            bool alreadyListed = matches.Any(existing => string.Equals(existing.Id, place.Id, StringComparison.OrdinalIgnoreCase) ||
                (NormalizeStoreText(existing.Name) == NormalizeStoreText(place.Name) &&
                    (existing.Address == "暂无地址" || place.Address == "暂无地址" ||
                        NormalizeStoreText(existing.Address).Contains(NormalizeStoreText(place.Address)) ||
                        NormalizeStoreText(place.Address).Contains(NormalizeStoreText(existing.Address)))));
            if (!alreadyListed) matches.Add(place);
        }

        private static bool MatchesSearchReference(NearbyPlace place, StoreSearchReference reference, string[] terms)
        {
            string searchable = NormalizeStoreText(place.Name + " " + place.Address + " " + place.CuisineText + " " + reference.Title + " " + reference.Snippet);
            return terms.All(searchable.Contains);
        }

        private void ShowOnlineResults(NearbyResults found, string keyword, string source)
        {
            onlineResults = found;
            onlineKeyword = keyword;
            onlineSource = source;
            onlineFilterIndex = 0;
            showOnline = true;
            ShowRows();
        }
    }
}

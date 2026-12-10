using System;
using System.Collections.Generic;
using System.Device.Location;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RestaurantReviews
{
    internal sealed partial class NearbyWindow : Form
    {
        private readonly TextBox city = new TextBox { Text = "杭州", MaxLength = 24, AccessibleName = "城市" };
        private readonly TextBox address = new TextBox { MaxLength = 96, AccessibleName = "地址或地标" };
        private readonly NumericUpDown radius = new NumericUpDown
        {
            Minimum = 0.1m, Maximum = 50, Value = 2, Increment = 0.1m, DecimalPlaces = 1, AccessibleName = "搜索半径（公里）"
        };
        private readonly Button search = ButtonFor("更新范围", 108);
        private readonly TextBox storeKeyword = new TextBox { MaxLength = 96, AccessibleName = "搜索门店名称或地址" };
        private readonly Button findStores = ButtonFor("搜索门店", 108, true);
        private readonly Button clearStoreSearch = ButtonFor("清除搜索", 90);
        private readonly Button locate = ButtonFor("使用当前位置", 126);
        private readonly Button campus = ButtonFor("返回校园", 102);
        private readonly Button settings = ButtonFor("联网设置", 100);
        private readonly Label locationLabel = LabelFor("", 16, FontStyle.Bold, Ink);
        private readonly Label resultLabel = LabelFor("", 10, FontStyle.Regular, Muted);
        private readonly Label status = LabelFor("", 9, FontStyle.Regular, Muted);
        private readonly Label noResults = LabelFor("", 11, FontStyle.Regular, Muted);
        private readonly DataGridView stores = new DataGridView();
        private readonly ThemeButton[] filters = new ThemeButton[FoodCategory.All.Length + 1];
        private readonly BaiduMaps maps = new BaiduMaps();
        private string mapKey = MapSettings.Read();
        private NearbyResults displayed;
        private MapCenter displayedCenter;
        private string locationTitle;
        private decimal displayedRadius;
        private bool campusMode;
        private int filterIndex;
        private string[] storeSearchTerms = new string[0];
        private CancellationTokenSource operation;

        public NearbyWindow() : this(new StoreSearchHistory()) { }

        internal NearbyWindow(StoreSearchHistory history)
        {
            this.history = history;
            Text = "今晚去哪吃？ · 附近找吃的";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ApplyWindowChrome(this);
            StartPosition = FormStartPosition.CenterScreen;
            Font = UiFont(10.5f);
            historyMenu.Font = Font;
            Disposed += delegate { historyMenu.Dispose(); };
            BackColor = Canvas;
            ForeColor = Ink;
            Size = new Size(1150, 800);
            MinimumSize = new Size(915, 670);

            var layout = Stack(119, 149, 0, 34);
            Controls.Add(layout);
            layout.Controls.Add(BuildHeader(), 0, 0);
            layout.Controls.Add(BuildSearch(), 0, 1);
            var results = BuildResults();
            layout.Controls.Add(results, 0, 2);
            EventHandler resizeLayout = delegate
            {
                bool compact = ClientSize.Height < ScaleUi(700);
                layout.RowStyles[0].Height = ScaleUi(compact ? 87 : 119);
                layout.RowStyles[1].Height = ScaleUi(compact ? 145 : 149);
                layout.RowStyles[3].Height = ScaleUi(compact ? 28 : 34);
                results.RowStyles[3].Height = ScaleUi(compact ? 67 : 82);
            };
            Load += delegate { ClientSizeChanged += resizeLayout; resizeLayout(this, EventArgs.Empty); };
            status.BackColor = Canvas;
            status.Padding = new Padding(23, 0, 12, 0);
            status.AutoEllipsis = true;
            layout.Controls.Add(status, 0, 3);

            search.Click += async delegate
            {
                if (operation != null) { operation.Cancel(); return; }
                await SearchNearbyAsync(false);
            };
            locate.Click += async delegate { await SearchNearbyAsync(true); };
            campus.Click += delegate { ReturnToCampus(); };
            settings.Click += delegate { EditApiKey(true); };
            city.TextChanged += delegate { UpdateRadiusLimit(); };
            address.TextChanged += delegate { UpdateRadiusLimit(); };
            radius.ValueChanged += delegate { if (campusMode && IsCampusAddress() && operation == null) ShowCampus(); };
            findStores.Click += delegate { ApplyStoreSearch(); };
            clearStoreSearch.Click += delegate { ClearStoreSearch(); };
            findOnline.Click += async delegate { await SearchOnlineAsync(); };
            historyButton.Click += delegate { ShowSearchHistory(); };
            foreach (Control field in new Control[] { city, address, radius })
                field.KeyDown += delegate(object sender, KeyEventArgs args)
                {
                    if (args.KeyCode != Keys.Enter) return;
                    args.SuppressKeyPress = true;
                    search.PerformClick();
                };
            AcceptButton = findStores;
            ReturnToCampus();
            ActiveControl = storeKeyword;
        }

        private Control BuildHeader()
        {
            var header = new ThemeCard(Surface, 19, HeroPink) { Dock = DockStyle.Fill, Margin = new Padding(21, 13, 21, 3) };
            var mark = Artwork(ThemeImage("PeppaIcon.png") ?? (Icon == null ? null : Icon.ToBitmap()));
            mark.Size = new Size(66, 66);
            mark.Location = new Point(18, 18);
            header.Controls.Add(mark);
            var title = LabelFor("今晚去哪吃？", 25, FontStyle.Bold, Ink);
            title.Dock = DockStyle.None;
            title.AutoSize = true;
            title.BackColor = Color.Transparent;
            title.Location = new Point(94, 15);
            header.Controls.Add(title);
            var tagline = LabelFor("校园周边餐厅 · 对比与抽签", 10, FontStyle.Regular, Muted);
            tagline.Dock = DockStyle.None;
            tagline.AutoSize = true;
            tagline.BackColor = Color.Transparent;
            tagline.Location = new Point(97, 66);
            header.Controls.Add(tagline);
            var art = Artwork(ThemeImage("PeppaBanner.png"));
            art.Width = 248;
            art.Dock = DockStyle.Right;
            header.Controls.Add(art);
            var tools = new Panel { Dock = DockStyle.Right, Width = 222, BackColor = Color.Transparent };
            campus.Location = new Point(4, 34);
            settings.Location = new Point(111, 34);
            tools.Controls.Add(campus);
            tools.Controls.Add(settings);
            header.Controls.Add(tools);
            EventHandler resizeHeader = delegate
            {
                bool compact = header.ClientSize.Height < ScaleUi(95);
                int markSize = ScaleUi(compact ? 54 : 66);
                mark.Size = new Size(markSize, markSize);
                mark.Top = (header.ClientSize.Height - mark.Height) / 2;
                title.Top = ScaleUi(compact ? 6 : 15);
                tagline.Top = ScaleUi(compact ? 48 : 66);
                campus.Top = settings.Top = (header.ClientSize.Height - settings.Height) / 2;
            };
            Load += delegate { header.Resize += resizeHeader; resizeHeader(header, EventArgs.Empty); };
            return header;
        }

        private Control BuildSearch()
        {
            var card = new ThemeCard(Surface, 16) { Dock = DockStyle.Fill, Margin = new Padding(21, 9, 21, 8), Padding = new Padding(16, 9, 16, 9) };
            var panel = Stack(55, 0);
            card.Controls.Add(panel);
            var storeSearch = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 2, Margin = Padding.Empty };
            storeSearch.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            storeSearch.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            storeSearch.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            storeSearch.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
            storeSearch.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
            storeSearch.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
            var historyColumn = new ColumnStyle(SizeType.Absolute, 95);
            storeSearch.ColumnStyles.Add(historyColumn);
            AddField(storeSearch, 0, "门店名称或地址", storeKeyword);
            findStores.Dock = clearStoreSearch.Dock = DockStyle.Fill;
            findStores.Margin = new Padding(0, 0, 6, 3);
            clearStoreSearch.Margin = new Padding(0, 0, 0, 3);
            storeSearch.Controls.Add(findStores, 1, 1);
            storeSearch.Controls.Add(clearStoreSearch, 2, 1);
            findOnline.Dock = historyButton.Dock = DockStyle.Fill;
            findOnline.Margin = new Padding(6, 0, 0, 3);
            historyButton.Margin = new Padding(6, 0, 0, 3);
            storeSearch.Controls.Add(findOnline, 3, 1);
            storeSearch.Controls.Add(historyButton, 4, 1);
            panel.Controls.Add(storeSearch, 0, 0);

            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 2,
                Margin = new Padding(0, 5, 0, 0), BackColor = Surface
            };
            row.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 97));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
            var locateColumn = new ColumnStyle(SizeType.Absolute, 132);
            row.ColumnStyles.Add(locateColumn);
            AddField(row, 0, "城市", city);
            AddField(row, 1, "距离起点（地址或地标）", address);
            AddField(row, 2, "搜索半径（公里）", radius);
            search.Dock = locate.Dock = DockStyle.Fill;
            search.Margin = new Padding(0, 0, 7, 2);
            locate.Margin = new Padding(0, 0, 0, 2);
            row.Controls.Add(search, 3, 1);
            row.Controls.Add(locate, 4, 1);
            panel.Controls.Add(row, 0, 1);
            Load += delegate
            {
                historyColumn.Width = ScaleUi(95);
                locateColumn.Width = ScaleUi(132);
            };
            return card;
        }

        private TableLayoutPanel BuildResults()
        {
            var result = Stack(34, 25, 38, 83, 0, 51);
            result.Margin = new Padding(22, 4, 22, 13);
            locationLabel.AutoEllipsis = true;
            resultLabel.AutoEllipsis = true;
            result.Controls.Add(locationLabel, 0, 0);
            result.Controls.Add(resultLabel, 0, 1);
            result.Controls.Add(BuildResultTabs(), 0, 2);

            const int filtersPerRow = 7;
            var categories = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = filtersPerRow, RowCount = 2,
                Margin = Padding.Empty, Padding = new Padding(0, 7, 0, 4)
            };
            categories.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            categories.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            for (int column = 0; column < filtersPerRow; column++)
                categories.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / filtersPerRow));
            for (int index = 0; index < filters.Length; index++)
            {
                int selection = index;
                var button = ButtonFor(CategoryName(index), 110, weight: FontStyle.Regular);
                button.Dock = DockStyle.Fill;
                button.Margin = new Padding(0, 0, 6, 5);
                button.Click += delegate
                {
                    if (showOnline) onlineFilterIndex = selection;
                    else filterIndex = selection;
                    ShowRows();
                };
                filters[index] = button;
                categories.Controls.Add(button, index % filtersPerRow, index / filtersPerRow);
            }
            result.Controls.Add(categories, 0, 3);

            stores.Dock = DockStyle.Fill;
            stores.Margin = Padding.Empty;
            stores.BackgroundColor = Surface;
            stores.BorderStyle = BorderStyle.None;
            stores.GridColor = Line;
            stores.RowHeadersVisible = false;
            stores.MultiSelect = false;
            stores.SelectionMode = DataGridViewSelectionMode.CellSelect;
            stores.AllowUserToAddRows = stores.AllowUserToDeleteRows = stores.AllowUserToResizeRows = false;
            stores.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            stores.EnableHeadersVisualStyles = false;
            stores.ColumnHeadersHeight = 33;
            stores.ColumnHeadersDefaultCellStyle.BackColor = Tint;
            stores.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
            stores.ColumnHeadersDefaultCellStyle.Font = UiFont(10, FontStyle.Bold);
            stores.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
            stores.DefaultCellStyle.BackColor = Surface;
            stores.DefaultCellStyle.ForeColor = Ink;
            stores.DefaultCellStyle.SelectionBackColor = Tint;
            stores.DefaultCellStyle.SelectionForeColor = Ink;
            stores.DefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
            stores.AlternatingRowsDefaultCellStyle.BackColor = RowStripe;
            stores.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            stores.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            stores.RowTemplate.Height = 35;
            var candidateColumn = new DataGridViewCheckBoxColumn
            {
                HeaderText = "选择", AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 61, MinimumWidth = 54, SortMode = DataGridViewColumnSortMode.NotSortable
            };
            candidateColumn.DefaultCellStyle.Padding = Padding.Empty;
            candidateColumn.HeaderCell.Style.Padding = Padding.Empty;
            candidateColumn.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            stores.Columns.Add(candidateColumn);
            AddColumn("门店", 32, 166);
            AddColumn("菜系 / 类型", 15, 96);
            AddColumn("地图评分", 10, 76);
            AddColumn("参考人均", 11, 88);
            AddColumn("直线距离", 11, 83);
            AddColumn("地址", 21, 117);
            stores.ClientSizeChanged += delegate { ResizeStoreColumns(); };
            Load += delegate
            {
                stores.ColumnHeadersHeight = ScaleUi(34);
                stores.RowTemplate.Height = ScaleUi(30);
                foreach (DataGridViewRow row in stores.Rows) row.Height = stores.RowTemplate.Height;
                candidateColumn.Width = ScaleUi(61);
                ResizeStoreColumns();
            };
            stores.Columns[3].DefaultCellStyle.ForeColor = Gold;
            stores.Columns[5].DefaultCellStyle.ForeColor = Muted;
            stores.Columns[6].DefaultCellStyle.ForeColor = Muted;
            stores.AccessibleName = "附近门店，按评分从高到低排列";
            stores.CurrentCellDirtyStateChanged += delegate
            {
                if (stores.IsCurrentCellDirty && stores.CurrentCell is DataGridViewCheckBoxCell)
                    stores.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            stores.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs args)
            {
                if (args.RowIndex >= 0 && args.ColumnIndex == 0) UpdateCandidate(stores.Rows[args.RowIndex]);
            };
            stores.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode != Keys.Enter || stores.CurrentCell == null || stores.CurrentCell.ColumnIndex != 0) return;
                args.SuppressKeyPress = true;
                stores.CurrentCell.Value = !Equals(stores.CurrentCell.Value, true);
            };
            var listArea = new ThemeCard(Surface, 17) { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(8) };
            noResults.TextAlign = ContentAlignment.MiddleCenter;
            listArea.Controls.Add(stores);
            listArea.Controls.Add(noResults);
            result.Controls.Add(listArea, 0, 4);
            result.Controls.Add(BuildLotteryBar(), 0, 5);
            return result;
        }

        private async Task SearchNearbyAsync(bool useDeviceLocation)
        {
            if (!useDeviceLocation && IsCampusAddress()) { ShowCampus(); return; }
            string cityName = city.Text.Trim();
            string addressText = address.Text.Trim();
            decimal kilometers = radius.Value;
            if (!useDeviceLocation && (cityName.Length == 0 || addressText.Length < 2))
            {
                status.Text = "请输入城市和具体地址，也可以填写附近的地标。";
                if (cityName.Length == 0) city.Focus(); else address.Focus();
                return;
            }
            if (mapKey.Length == 0 && !EditApiKey(false)) return;
            if (mapKey.Length == 0) return;

            var request = new CancellationTokenSource();
            operation = request;
            SetBusy(true);
            try
            {
                MapCenter center;
                if (useDeviceLocation)
                {
                    status.Text = "正在请求 Windows 定位…";
                    GeoCoordinate position = await Task.Run(() => ReadDevicePosition(request.Token), request.Token);
                    request.Token.ThrowIfCancellationRequested();
                    status.Text = "正在解析当前位置的地址…";
                    center = await maps.ResolveLocationAsync(position.Latitude, position.Longitude, mapKey, request.Token);
                }
                else
                {
                    status.Text = "正在解析地址…";
                    center = await maps.ResolveAddressAsync(cityName, addressText, mapKey, request.Token);
                }
                if (IsDisposed || Disposing) return;

                var progress = new Progress<string>(message =>
                {
                    if (operation == request && !request.IsCancellationRequested && !IsDisposed) status.Text = message;
                });
                NearbyResults results = await maps.SearchAsync(center, (int)(kilometers * 1000), mapKey, progress, request.Token);
                if (IsDisposed || Disposing) return;
                if (useDeviceLocation)
                {
                    if (center.City.Length > 0) city.Text = center.City;
                    address.Text = center.Address;
                }
                string centerText = center.Address.Length > 0 ? center.Address : "当前位置";
                ShowResults(results, centerText, kilometers, false, center);
                status.Text = "按门店名称或地址搜索。勾选至少两家即可对比或抽签。";
                if (center.Approximate) status.Text += " 地图匹配为近似位置，请核对地址。";
                if (results.ReachedLimit) status.Text += " 部分品类达到地图返回上限，可缩小半径查看更多细节。";
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) status.Text = request.IsCancellationRequested ? "已取消附近查询。" : "地图请求超时，请重试。";
            }
            catch (HttpRequestException) { if (!IsDisposed) status.Text = "未能连接百度地图，请检查网络。"; }
            catch (InvalidOperationException error) { if (!IsDisposed) status.Text = error.Message; }
            catch (Exception) { if (!IsDisposed) status.Text = "附近查询未完成，请检查地址或联网设置后再试。"; }
            finally
            {
                operation = null;
                request.Dispose();
                if (!IsDisposed && !Disposing) SetBusy(false);
            }
        }

        private static GeoCoordinate ReadDevicePosition(CancellationToken token)
        {
            using (var watcher = new GeoCoordinateWatcher(GeoPositionAccuracy.High))
            {
                watcher.TryStart(false, TimeSpan.FromSeconds(7));
                token.ThrowIfCancellationRequested();
                GeoCoordinate position = watcher.Position.Location;
                if (position.IsUnknown)
                    throw new InvalidOperationException("Windows 暂时无法定位。请在系统设置中允许定位，或手动填写地址。");
                return position;
            }
        }

        private void SetBusy(bool busy)
        {
            search.Text = busy && !onlineBusy ? "取消查询" : "更新范围";
            search.Enabled = !busy || !onlineBusy;
            findOnline.Text = onlineBusy ? "取消搜索" : "联网搜索";
            findOnline.Enabled = !busy || onlineBusy;
            city.Enabled = address.Enabled = radius.Enabled = locate.Enabled = settings.Enabled = historyButton.Enabled = !busy;
            UpdateCampusButton();
        }

        private bool IsCampusAddress() { return CampusStores.Matches(city.Text.Trim(), address.Text.Trim()); }

        private void UpdateRadiusLimit()
        {
            radius.Maximum = IsCampusAddress() ? CampusStores.MaxKilometers : 50;
            UpdateCampusButton();
        }

        private void UpdateCampusButton()
        {
            bool atCampus = campusMode && IsCampusAddress();
            campus.Text = atCampus ? "已在校园" : "返回校园";
            campus.Enabled = operation == null && !atCampus;
        }

        private void ReturnToCampus()
        {
            if (operation != null || (campusMode && IsCampusAddress())) return;
            if (campusMode) radius.Value = displayedRadius;
            city.Text = "杭州";
            address.Text = CampusStores.Address;
            if (!campusMode) ShowCampus();
        }

        private void ShowCampus()
        {
            if (!campusMode || displayedRadius != radius.Value)
                ShowResults(CampusStores.Within((int)(radius.Value * 1000)), CampusStores.Title, radius.Value, true, CampusStores.Center);
            if (!showOnline) status.Text = CampusStatus();
        }

        private string CampusStatus()
        {
            return "保俶北路 92 号为起点 · 当前筛选 " + displayedRadius.ToString("0.#") + " km · 勾选门店可对比或抽签";
        }

        private void ShowResults(NearbyResults results, string title, decimal kilometers, bool useCampusData, MapCenter center)
        {
            bool sameCenter = displayedCenter != null && displayedCenter.Coordinates == center.Coordinates;
            if (!sameCenter)
            {
                candidates.Clear();
                onlineCandidates.Clear();
                onlineResults = null;
                showOnline = false;
            }
            else foreach (var id in candidates.Values.Where(place => !onlineCandidates.Contains(place.Id) && place.Distance > kilometers * 1000).Select(place => place.Id).ToList())
                RemoveCandidate(id);
            displayed = results;
            displayedCenter = center;
            locationTitle = title;
            displayedRadius = kilometers;
            campusMode = useCampusData;
            UpdateCampusButton();
            ShowRows(true);
        }

        private void ShowRows(bool keepScroll = false)
        {
            List<NearbyPlace> all = showOnline ? (onlineResults == null ? EmptyOnlineList : onlineResults.Places) :
                (storeSearchTerms.Length == 0 ? displayed.Places : displayed.Places.Where(place => MatchesStoreSearch(place, storeSearchTerms)).ToList());
            var counts = all.GroupBy(place => place.Category).ToDictionary(group => group.Key, group => group.Count());
            int activeFilter = showOnline ? onlineFilterIndex : filterIndex;
            FoodCategory selected = activeFilter == 0 ? null : FoodCategory.All[activeFilter - 1];
            var visible = selected == null ? all : all.Where(place => place.Category == selected).ToList();
            for (int index = 0; index < filters.Length; index++)
            {
                int count = all.Count;
                if (index > 0) counts.TryGetValue(FoodCategory.All[index - 1], out count);
                var button = filters[index];
                button.Text = CategoryName(index) + "  " + count;
                button.Tone = index == activeFilter ? ButtonTone.Secondary : ButtonTone.Outline;
                button.AccessibleName = CategoryName(index) + "，" + count + " 家" + (index == activeFilter ? "，已选中" : "");
            }
            UpdateResultTabs();
            locationLabel.Text = locationTitle;
            resultLabel.Text = (showOnline && onlineResults != null ? "「" + onlineKeyword + "」 · " : !showOnline && storeSearchTerms.Length > 0 ? "搜索结果 · " : "") +
                (showOnline ? "不限距离" : "半径 " + displayedRadius.ToString("0.#") + " km") + " · " + visible.Count + " 家 · 评分从高到低 · " +
                (showOnline && onlineResults != null ? onlineSource : campusMode ? "百度地图公开数据 · " + CampusStores.Date + " 快照" : "百度地图");
            UpdateStoreRows(visible, keepScroll);
            noResults.Text = activeFilter == 0 ? "这个范围内暂无符合条件的门店。" : "这个范围内暂无「" + CategoryName(activeFilter) + "」门店。";
            if (showOnline && onlineResults == null)
                noResults.Text = "输入门店关键词，再点「联网搜索」。";
            else if (showOnline)
                noResults.Text = "暂无能确认的门店。可试试完整店名、分店名或城市。";
            else if (!showOnline && storeSearchTerms.Length > 0)
                noResults.Text = "当前范围内没有匹配的门店。可试试简称、扩大半径或切换分类。";
            stores.Visible = visible.Count > 0;
            noResults.Visible = visible.Count == 0;
            UpdateLotteryBar();
        }

        private void UpdateStoreRows(List<NearbyPlace> visible, bool keepScroll)
        {
            var previous = stores.Rows.Cast<DataGridViewRow>().ToList();
            if (previous.Count == visible.Count && previous.Zip(visible, (row, place) =>
                ReferenceEquals(row.Tag, place) && Equals(row.Cells[0].Value, candidates.ContainsKey(place.Id))).All(matches => matches)) return;

            int first = keepScroll ? stores.FirstDisplayedScrollingRowIndex : -1;
            int pageSize = first >= 0 ? stores.DisplayedRowCount(false) : 0;
            string anchor = first >= 0 ? ((NearbyPlace)previous[first].Tag).Id : null;

            stores.SuspendLayout();
            stores.Rows.Clear();
            foreach (NearbyPlace place in visible)
            {
                var row = stores.Rows[stores.Rows.Add(candidates.ContainsKey(place.Id), place.Name, place.CuisineText,
                    place.RatingText, place.SpendText, place.DistanceText, place.Address)];
                row.Tag = place;
                row.Cells[0].ToolTipText = "勾选「" + place.Name + "」进行对比或抽签";
                row.Cells[1].ToolTipText = place.Name;
                row.Cells[6].ToolTipText = place.Address;
            }
            stores.ResumeLayout();
            stores.ClearSelection();

            if (first < 0 || visible.Count <= Math.Max(1, pageSize)) return;
            int anchorIndex = visible.FindIndex(place => place.Id == anchor);
            stores.FirstDisplayedScrollingRowIndex = anchorIndex >= 0 ? anchorIndex : Math.Min(first, visible.Count - Math.Max(1, pageSize));
        }

        private void ResizeStoreColumns()
        {
            // Reserve scrollbar space so column boundaries stay put as results expand or shrink.
            var textColumns = stores.Columns.Cast<DataGridViewColumn>().Skip(1).ToList();
            int minimumWidth = textColumns.Sum(column => column.MinimumWidth);
            int spareWidth = Math.Max(0, stores.ClientSize.Width - stores.Columns[0].Width - SystemInformation.VerticalScrollBarWidth - minimumWidth);
            float weight = textColumns.Sum(column => column.FillWeight);
            foreach (DataGridViewColumn column in textColumns)
                column.Width = column.MinimumWidth + (int)(spareWidth * column.FillWeight / weight);
        }

        private void ClearStoreSearch()
        {
            storeKeyword.Clear();
            if (showOnline || storeSearchTerms.Length > 0)
            {
                showOnline = false;
                storeSearchTerms = new string[0];
                ShowRows(true);
                if (campusMode) status.Text = CampusStatus();
            }
            storeKeyword.Focus();
        }

        private void ApplyStoreSearch()
        {
            storeSearchTerms = StoreSearchTerms(storeKeyword.Text);
            filterIndex = 0;
            showOnline = false;
            if (storeSearchTerms.Length > 0) history.Record(storeKeyword.Text, false);
            ShowRows();
            if (campusMode) status.Text = CampusStatus();
        }

        private static string[] StoreSearchTerms(string value)
        {
            return Regex.Split(value.Normalize(NormalizationForm.FormKC), @"\s+")
                .Select(NormalizeStoreText).Where(term => term.Length > 0).ToArray();
        }

        private static bool MatchesStoreSearch(NearbyPlace place, string[] terms)
        {
            string searchable = NormalizeStoreText(place.Name) + " " + NormalizeStoreText(place.Address ?? "");
            return terms.All(searchable.Contains);
        }

        private static string NormalizeStoreText(string value)
        {
            return new string(value.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        private bool EditApiKey(bool qianfan)
        {
            using (var dialog = new Form
            {
                Text = "联网设置", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(560, 317),
                Icon = Icon, Font = Font, FormBorderStyle = FormBorderStyle.FixedDialog, ShowInTaskbar = false, MaximizeBox = false,
                MinimizeBox = false, BackColor = Surface
            })
            {
                ApplyWindowChrome(dialog);
                var layout = Stack(31, 27, 43, 31, 27, 43, 39, 0);
                layout.Padding = new Padding(22, 14, 22, 14);
                dialog.Controls.Add(layout);
                var qianfanField = AddKeyField(layout, 0, "百度千帆 API Key", "用于按门店或分店名称联网搜索。", qianfanKey);
                var mapField = AddKeyField(layout, 3, "百度地图服务端 AK", "用于定位及更新其他地址的附近范围。", mapKey);
                var help = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
                AddApiHelp(help, "千帆 Key 使用说明", "https://cloud.baidu.com/doc/qianfan/s/nmweljpt3");
                AddApiHelp(help, "百度地图 AK 申请说明", "https://lbsyun.baidu.com/docs/webapi?title=geocoding%2Fguide%2Fwebservice-geocoding%2Fprepare");
                layout.Controls.Add(help, 0, 6);
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
                var save = ButtonFor("保存", 94, true);
                var cancel = ButtonFor("取消", 84);
                cancel.DialogResult = DialogResult.Cancel;
                save.Click += delegate
                {
                    if (new[] { qianfanField.Text.Trim(), mapField.Text.Trim() }.Any(value => value.Any(char.IsWhiteSpace)))
                    {
                        MessageBox.Show(dialog, "密钥中有空格，请检查是否粘贴了完整的密钥。", "检查密钥");
                        return;
                    }
                    dialog.DialogResult = DialogResult.OK;
                };
                buttons.Controls.Add(save);
                buttons.Controls.Add(cancel);
                layout.Controls.Add(buttons, 0, 7);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                dialog.ActiveControl = qianfan ? qianfanField : mapField;
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                bool storedQianfan = SaveChangedKey(ref qianfanKey, qianfanField.Text.Trim(), true);
                bool storedMap = SaveChangedKey(ref mapKey, mapField.Text.Trim(), false);
                status.Text = storedQianfan && storedMap ? "联网设置已保存。" : "Windows 未能保存全部密钥，本次打开期间仍可使用新设置。";
                return (qianfan ? qianfanKey : mapKey).Length > 0;
            }
        }

        private static TextBox AddKeyField(TableLayoutPanel layout, int row, string label, string description, string current)
        {
            layout.Controls.Add(LabelFor(label + (current.Length > 0 ? " · 已配置" : " · 待配置"), 13, FontStyle.Bold, Ink), 0, row);
            layout.Controls.Add(LabelFor(description, 10, FontStyle.Regular, Muted), 0, row + 1);
            var field = new TextBox { Dock = DockStyle.Top, UseSystemPasswordChar = true, MaxLength = 200, Text = current, AccessibleName = label };
            layout.Controls.Add(field, 0, row + 2);
            return field;
        }

        private void AddApiHelp(FlowLayoutPanel panel, string text, string url)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, LinkColor = Accent, Margin = new Padding(0, 4, 20, 0) };
            link.LinkClicked += delegate
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception) { MessageBox.Show("无法打开网页，请检查 Windows 默认浏览器。", "打开使用说明"); }
            };
            panel.Controls.Add(link);
        }

        private static bool SaveChangedKey(ref string current, string value, bool qianfan)
        {
            if (current == value) return true;
            current = value;
            try { MapSettings.Save(value, qianfan); return true; }
            catch (Exception) { return false; }
        }

        private static string CategoryName(int index) { return index == 0 ? "全部" : FoodCategory.All[index - 1].Name; }

        private void AddColumn(string title, float weight, int minWidth)
        {
            stores.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = title, FillWeight = weight, MinimumWidth = minWidth, SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = true
            });
        }

        private void AddField(TableLayoutPanel row, int column, string label, Control field)
        {
            row.Controls.Add(LabelFor(label, 9.5f, FontStyle.Bold, Ink), column, 0);
            var box = new ThemeCard(Surface, 8) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 9, 3) };
            if (field is TextBox) ((TextBox)field).BorderStyle = BorderStyle.None;
            if (field is NumericUpDown) ((NumericUpDown)field).BorderStyle = BorderStyle.None;
            field.BackColor = Surface;
            field.ForeColor = Ink;
            box.Controls.Add(field);
            EventHandler sizeField = delegate
            {
                int inset = Math.Max(9, field.Font.Height / 2);
                field.SetBounds(inset, Math.Max(2, (box.ClientSize.Height - field.Height) / 2), Math.Max(1, box.ClientSize.Width - inset * 2), field.Height);
            };
            box.Resize += sizeField;
            Load += sizeField;
            field.Enter += delegate { box.Highlighted = true; box.Invalidate(); };
            field.Leave += delegate { box.Highlighted = false; box.Invalidate(); };
            box.Click += delegate { field.Focus(); };
            row.Controls.Add(box, column, 1);
        }

        private static TableLayoutPanel Stack(params int[] heights)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = heights.Length, Margin = Padding.Empty };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in heights)
                panel.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            return panel;
        }

        private static ThemeButton ButtonFor(string text, int width, bool primary = false, FontStyle weight = FontStyle.Bold)
        {
            return new ThemeButton
            {
                Text = text, Width = width, Height = 34, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = UiFont(10, weight), Tone = primary ? ButtonTone.Primary : ButtonTone.Secondary,
                UseVisualStyleBackColor = false
            };
        }

        private static Label LabelFor(string text, float size, FontStyle style, Color color)
        {
            return new Label
            {
                Text = text, Font = UiFont(size, style), ForeColor = color, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
            };
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (operation != null) operation.Cancel();
            maps.Dispose();
            publicSearch.Dispose();
            qianfanSearch.Dispose();
            base.OnFormClosed(e);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace RestaurantReviews
{
    internal sealed partial class NearbyWindow
    {
        private readonly Dictionary<string, NearbyPlace> candidates = new Dictionary<string, NearbyPlace>(StringComparer.Ordinal);
        private readonly HashSet<string> onlineCandidates = new HashSet<string>(StringComparer.Ordinal);
        private readonly Random random = new Random();
        private readonly Label lotteryStatus = LabelFor("", 10, FontStyle.Regular, Muted);
        private readonly Button draw = ButtonFor("抽一家", 114, true);
        private readonly Button compare = ButtonFor("对比门店", 114);
        private readonly Button clearCandidates = ButtonFor("清空", 75);
        private readonly Button showCandidates = ButtonFor("已选门店", 116);

        private Control BuildLotteryBar()
        {
            var card = new ThemeCard(Surface, 17) { Dock = DockStyle.Fill, Margin = new Padding(0, 7, 0, 0) };
            var bar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = Padding.Empty,
                Padding = new Padding(13, 4, 7, 4), BackColor = Color.Transparent
            };
            card.Controls.Add(bar);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            var drawColumn = new ColumnStyle(SizeType.Absolute, 120);
            bar.ColumnStyles.Add(drawColumn);
            Load += delegate { drawColumn.Width = ScaleUi(120); };
            bar.Controls.Add(lotteryStatus, 0, 0);
            bar.Controls.Add(showCandidates, 1, 0);
            bar.Controls.Add(clearCandidates, 2, 0);
            bar.Controls.Add(compare, 3, 0);
            bar.Controls.Add(draw, 4, 0);
            showCandidates.Anchor = clearCandidates.Anchor = compare.Anchor = draw.Anchor = AnchorStyles.None;
            showCandidates.Click += delegate { ShowCandidateList(); };
            clearCandidates.Click += delegate
            {
                candidates.Clear();
                onlineCandidates.Clear();
                SyncCandidateChecks();
            };
            draw.Click += delegate { DrawCandidate(); };
            compare.Click += delegate { CompareCandidates(); };
            return card;
        }

        private void UpdateCandidate(DataGridViewRow row)
        {
            var place = row.Tag as NearbyPlace;
            if (place == null) return;
            if (Equals(row.Cells[0].Value, true))
            {
                candidates[place.Id] = place;
                if (showOnline) onlineCandidates.Add(place.Id);
            }
            else RemoveCandidate(place.Id);
            UpdateLotteryBar();
        }

        private void UpdateLotteryBar()
        {
            showCandidates.Text = "已选门店 " + candidates.Count;
            draw.Enabled = compare.Enabled = candidates.Count >= 2;
            clearCandidates.Enabled = candidates.Count > 0;
            lotteryStatus.Text = draw.Enabled ? "附近门店和联网结果共用此候选列表" : "勾选至少 2 家即可对比或抽签";
        }

        private List<NearbyPlace> SelectedPlaces()
        {
            return NearbyPlace.ByRating(candidates.Values);
        }

        private void RemoveCandidate(string id)
        {
            candidates.Remove(id);
            onlineCandidates.Remove(id);
        }

        private void SyncCandidateChecks()
        {
            foreach (DataGridViewRow row in stores.Rows)
            {
                var place = row.Tag as NearbyPlace;
                if (place == null) continue;
                bool chosen = candidates.ContainsKey(place.Id);
                if (!Equals(row.Cells[0].Value, chosen)) row.Cells[0].Value = chosen;
            }
            UpdateLotteryBar();
        }

        private void ShowCandidateList()
        {
            using (var dialog = new Form
            {
                Text = "已选门店", ClientSize = new Size(740, 390), MinimumSize = new Size(590, 295),
                Font = Font, BackColor = Canvas, Icon = Icon, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent
            })
            {
                ApplyWindowChrome(dialog);
                var layout = Stack(42, 0, 47);
                layout.Padding = new Padding(16, 10, 16, 10);
                dialog.Controls.Add(layout);
                var heading = LabelFor("", 14, FontStyle.Bold, Ink);
                layout.Controls.Add(heading, 0, 0);
                var grid = new DataGridView
                {
                    Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToResizeRows = false,
                    RowHeadersVisible = false, BackgroundColor = Surface, BorderStyle = BorderStyle.None,
                    AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, GridColor = Line, ColumnHeadersHeight = 32,
                    EnableHeadersVisualStyles = false, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                    ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None
                };
                grid.ColumnHeadersDefaultCellStyle.BackColor = Tint;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
                grid.DefaultCellStyle.BackColor = Surface;
                grid.DefaultCellStyle.ForeColor = Ink;
                grid.DefaultCellStyle.SelectionBackColor = Tint;
                grid.DefaultCellStyle.SelectionForeColor = Ink;
                grid.AlternatingRowsDefaultCellStyle.BackColor = RowStripe;
                grid.RowTemplate.Height = 34;
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "门店", FillWeight = 38 });
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "地图评分", FillWeight = 14 });
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "参考人均", FillWeight = 16 });
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "直线距离", FillWeight = 16 });
                grid.Columns.Add(new DataGridViewButtonColumn { HeaderText = "操作", Text = "移除", UseColumnTextForButtonValue = true, FillWeight = 16 });
                var card = new ThemeCard(Surface, 17) { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(8) };
                card.Controls.Add(grid);
                layout.Controls.Add(card, 0, 1);
                var close = ButtonFor("完成", 102, true);
                close.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
                close.DialogResult = DialogResult.OK;
                dialog.CancelButton = close;
                layout.Controls.Add(close, 0, 2);

                Action refresh = delegate
                {
                    heading.Text = candidates.Count == 0 ? "暂无已选门店" : "已选 " + candidates.Count + " 家";
                    grid.Rows.Clear();
                    foreach (var place in SelectedPlaces())
                        grid.Rows[grid.Rows.Add(place.Name, place.RatingText, place.SpendText, place.DistanceText)].Tag = place.Id;
                    grid.ClearSelection();
                };
                grid.CellContentClick += delegate(object sender, DataGridViewCellEventArgs args)
                {
                    if (args.RowIndex < 0 || args.ColumnIndex != 4) return;
                    RemoveCandidate((string)grid.Rows[args.RowIndex].Tag);
                    SyncCandidateChecks();
                    refresh();
                };
                refresh();
                dialog.ShowDialog(this);
            }
        }

        private void DrawCandidate()
        {
            if (displayed == null) return;
            var pool = SelectedPlaces();
            if (pool.Count < 2) return;

            using (var dialog = new Form
            {
                Text = "今晚吃这家？", ClientSize = new Size(547, 260), Font = Font, BackColor = Canvas, Icon = Icon,
                StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.Dpi
            })
            {
                ApplyWindowChrome(dialog);
                var layout = Stack(100, 29, 0, 40);
                layout.Padding = new Padding(20, 12, 20, 13);
                dialog.Controls.Add(layout);
                var card = new ThemeCard(Surface, 18, HeroPink) { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(13, 6, 10, 7) };
                var caption = Stack(27, 0);
                caption.BackColor = Color.Transparent;
                var label = LabelFor("从 " + pool.Count + " 家候选中抽到", 10, FontStyle.Bold, Accent);
                label.BackColor = Color.Transparent;
                caption.Controls.Add(label, 0, 0);
                var name = LabelFor("", 17, FontStyle.Bold, Ink);
                name.BackColor = Color.Transparent;
                caption.Controls.Add(name, 0, 1);
                card.Controls.Add(caption);
                var art = Artwork(ThemeImage("PeppaIcon.png"));
                art.Dock = DockStyle.Right;
                art.Width = 78;
                card.Controls.Add(art);
                layout.Controls.Add(card, 0, 0);
                var facts = LabelFor("", 10, FontStyle.Bold, Muted);
                var address = LabelFor("", 10, FontStyle.Regular, Muted);
                layout.Controls.Add(facts, 0, 1);
                layout.Controls.Add(address, 0, 2);

                Action pick = delegate
                {
                    NearbyPlace winner = pool[random.Next(pool.Count)];
                    name.Text = winner.Name;
                    facts.Text = winner.CuisineText + " · " + winner.RatingText + " · " + winner.SpendText + " · " + winner.DistanceText;
                    address.Text = winner.Address;
                };
                var actions = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill, Margin = Padding.Empty, FlowDirection = FlowDirection.RightToLeft, WrapContents = false
                };
                var close = ButtonFor("关闭", 88);
                var again = ButtonFor("再抽一次", 108, true);
                close.DialogResult = DialogResult.Cancel;
                again.Click += delegate { pick(); };
                actions.Controls.Add(close);
                actions.Controls.Add(again);
                layout.Controls.Add(actions, 0, 3);
                dialog.AcceptButton = again;
                dialog.CancelButton = close;
                pick();
                dialog.ShowDialog(this);
            }
        }
    }
}

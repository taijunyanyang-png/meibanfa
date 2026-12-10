using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace RestaurantReviews
{
    internal sealed partial class NearbyWindow
    {
        internal static double? ValueScore(NearbyPlace place, decimal budget)
        {
            if (!place.Rating.HasValue || !place.AverageSpend.HasValue) return null;
            double pricePoints = 100 * (double)budget / ((double)budget + (double)place.AverageSpend.Value);
            return 0.6 * (place.Rating.Value * 20) + 0.4 * pricePoints;
        }

        private void CompareCandidates()
        {
            var places = SelectedPlaces();
            if (places.Count < 2) return;

            using (var dialog = new Form
            {
                Text = "对比门店", StartPosition = FormStartPosition.CenterParent, Icon = Icon,
                ClientSize = new Size(1000, 550), MinimumSize = new Size(850, 430),
                Font = Font, BackColor = Canvas, ShowInTaskbar = false
            })
            {
                ApplyWindowChrome(dialog);
                var layout = Stack(48, 48, 0, 67);
                layout.Padding = new Padding(20, 11, 20, 10);
                dialog.Controls.Add(layout);
                layout.Controls.Add(LabelFor("对比已选的 " + places.Count + " 家门店", 17, FontStyle.Bold, Ink), 0, 0);

                var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
                var budget = new NumericUpDown { Minimum = 1, Maximum = 10000, Value = 35, Increment = 5, Width = 85, AccessibleName = "人均预算（元）" };
                var order = new ComboBox { Width = 136, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "对比排序" };
                order.Items.AddRange(new object[] { "性价比参考分", "地图评分", "人均消费", "直线距离" });
                order.SelectedIndex = 0;
                var budgetLabel = LabelFor("人均预算（元）", 10, FontStyle.Bold, Ink);
                budgetLabel.Dock = DockStyle.None;
                budgetLabel.AutoSize = true;
                budgetLabel.Margin = new Padding(0, 6, 8, 0);
                budget.Margin = new Padding(0, 2, 22, 0);
                var orderLabel = LabelFor("排序", 10, FontStyle.Regular, Muted);
                orderLabel.Dock = DockStyle.None;
                orderLabel.AutoSize = true;
                orderLabel.Margin = new Padding(0, 6, 8, 0);
                order.Margin = new Padding(0, 2, 0, 0);
                tools.Controls.AddRange(new Control[] { budgetLabel, budget, orderLabel, order });
                layout.Controls.Add(tools, 0, 1);

                var grid = BuildComparisonGrid();
                var card = new ThemeCard(Surface, 17) { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(8) };
                card.Controls.Add(grid);
                layout.Controls.Add(card, 0, 2);
                var explanation = LabelFor("性价比参考分 = 评分折百 × 60% + 价格分 × 40%。价格分 = 100 × 预算 ÷（预算 + 人均消费）。\r\n" +
                    "缺少评分或人均价的店仍可对比其他项目。跨菜系对比时，请结合这餐的用途。\r\n" +
                    "评分及参考人均来自百度地图。人均消费会随点单、套餐和时段变化。", 9, FontStyle.Regular, Muted);
                layout.Controls.Add(explanation, 0, 3);

                Action refresh = delegate { ShowComparisonRows(grid, places, budget.Value, order.SelectedIndex); };
                budget.ValueChanged += delegate { refresh(); };
                order.SelectedIndexChanged += delegate { refresh(); };
                refresh();
                dialog.ShowDialog(this);
            }
        }

        private static DataGridView BuildComparisonGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, BackgroundColor = Surface, BorderStyle = BorderStyle.None,
                RowHeadersVisible = false, ReadOnly = true, MultiSelect = false, AllowUserToAddRows = false,
                AllowUserToDeleteRows = false, AllowUserToResizeRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false, ColumnHeadersHeight = 38, GridColor = Line,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = Tint;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
            grid.DefaultCellStyle.ForeColor = Ink;
            grid.DefaultCellStyle.SelectionBackColor = Tint;
            grid.DefaultCellStyle.SelectionForeColor = Ink;
            grid.DefaultCellStyle.Padding = new Padding(5, 0, 0, 0);
            grid.AlternatingRowsDefaultCellStyle.BackColor = RowStripe;
            grid.RowTemplate.Height = 42;
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "门店", MinimumWidth = 175, FillWeight = 28, SortMode = DataGridViewColumnSortMode.NotSortable
            });
            string[] labels = { "菜系 / 类型", "地图评分", "参考人均", "预算对照", "直线距离", "性价比参考分" };
            for (int i = 0; i < labels.Length; i++)
            {
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = labels[i], MinimumWidth = i == 0 || i == labels.Length - 1 ? 109 : 79,
                    FillWeight = i == 0 ? 16 : 11, SortMode = DataGridViewColumnSortMode.NotSortable
                });
            }
            return grid;
        }

        private static void ShowComparisonRows(DataGridView grid, List<NearbyPlace> places, decimal budget, int order)
        {
            var entries = places.Select(place => new { Place = place, Score = ValueScore(place, budget) });
            switch (order)
            {
                case 1: entries = entries.OrderByDescending(item => item.Place.Rating).ThenBy(item => item.Place.Distance ?? int.MaxValue); break;
                case 2: entries = entries.OrderBy(item => item.Place.AverageSpend ?? decimal.MaxValue).ThenBy(item => item.Place.Distance ?? int.MaxValue); break;
                case 3: entries = entries.OrderBy(item => item.Place.Distance ?? int.MaxValue); break;
                default: entries = entries.OrderByDescending(item => item.Score).ThenBy(item => item.Place.Distance ?? int.MaxValue); break;
            }

            grid.Rows.Clear();
            foreach (var item in entries)
            {
                NearbyPlace place = item.Place;
                string budgetText = place.AverageSpend.HasValue ? (place.AverageSpend <= budget ? "预算内" : "高于预算") : "—";
                string score = item.Score.HasValue ? item.Score.Value.ToString("0.0", CultureInfo.InvariantCulture) : "资料不足";
                var row = grid.Rows[grid.Rows.Add(place.Name, place.CuisineText, place.RatingText, place.SpendText, budgetText, place.DistanceText, score)];
                row.Tag = place;
                row.Cells[0].ToolTipText = place.Name + " · " + place.Address;
                row.Cells[4].Style.ForeColor = budgetText == "高于预算" ? Gold : Accent;
                row.Cells[6].Style.ForeColor = item.Score.HasValue ? Accent : Muted;
            }
            grid.ClearSelection();
        }
    }
}

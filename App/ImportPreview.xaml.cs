using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace DangUy;

public partial class ImportPreview : Window
{
    private sealed record Line(string Source, string Title, string Note, int Order);

    internal ImportPreview(IReadOnlyList<WorkItem> incoming, HashSet<string> existing, HashSet<string> related, Func<WorkItem, string> key, DateOnly today)
    {
        InitializeComponent();
        var rows = incoming.Select(item =>
        {
            var source = $"{WorkItem.ScopeLabel(item.Scope)}, dòng {item.SourceRow}";
            if (existing.Contains(item.SourceKey)) return new Line(source, item.Title, "Đã có trong ứng dụng", 3);
            if (item.NeedsReview(today)) return new Line(source, item.Title, "Rà lại hạn hoặc ngày hoàn thành", 0);
            if (related.Contains(key(item))) return new Line(source, item.Title, "Có dòng cùng văn bản và nội dung", 1);
            return new Line(source, item.Title, "Dòng mới", 2);
        }).OrderBy(row => row.Order).ToArray();
        PreviewGrid.ItemsSource = rows;
        var newRows = rows.Count(row => row.Order < 3);
        ImportSummary.Text = $"{rows.Length} dòng đọc được. {newRows} dòng mới và {rows.Length - newRows} dòng đã có.";
        ConfirmImport.Content = $"Nhập {newRows} dòng mới";
        ConfirmImport.IsEnabled = newRows > 0;
    }

    private void Import(object sender, RoutedEventArgs e) => DialogResult = true;
}

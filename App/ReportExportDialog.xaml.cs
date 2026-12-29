using Microsoft.Win32;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

internal enum ReportKind { Work, Petitions, Submissions }

public partial class ReportExportDialog : Window
{
    private readonly Func<ReportKind, DateFilter?, StatisticsReport> createReport;
    private readonly DateFilter?[] dates = new DateFilter?[3];

    internal StatisticsReport? Report { get; private set; }
    internal bool IsWord => FileFormat.SelectedIndex == 1;
    internal string FilePath { get; private set; } = "";

    internal ReportExportDialog(Func<ReportKind, DateFilter?, StatisticsReport> createReport, ReportKind? list)
    {
        this.createReport = createReport;
        InitializeComponent();
        if (list is { } kind)
        {
            Title = ReportHeading.Text = kind switch
            {
                ReportKind.Petitions => "Xuất báo cáo đơn thư",
                ReportKind.Submissions => "Xuất báo cáo nội dung trình",
                _ => "Xuất báo cáo nhiệm vụ"
            };
            ReportTypePanel.Visibility = DataScopePanel.Visibility = Visibility.Collapsed;
            Grid.SetColumn(FileFormatPanel, 0);
            Grid.SetColumnSpan(FileFormatPanel, 3);
        }
        ReportType.SelectedIndex = (int)(list ?? ReportKind.Work);
        DataScope.SelectedIndex = 0;
    }

    private void OptionsChanged(object sender, SelectionChangedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (SaveButton is null || ReportType.SelectedIndex < 0 || DataScope.SelectedIndex < 0) return;
        var isDateScope = DataScope.SelectedIndex == 1;
        DatesButton.Visibility = isDateScope ? Visibility.Visible : Visibility.Collapsed;
        var date = isDateScope ? dates[ReportType.SelectedIndex] : null;
        Report = isDateScope && date is null ? null : createReport((ReportKind)ReportType.SelectedIndex, date);
        PreviewCount.Text = Report is { } report ? $"{report.Entries.Length} {report.ItemLabel} trong báo cáo" : "Chọn kỳ báo cáo";
        PreviewScope.Text = Report?.Selection ?? "Có thể chọn ngày, tháng, năm hoặc khoảng ngày.";
        SaveButton.IsEnabled = Report is not null;
    }

    private void ChooseDates(object sender, RoutedEventArgs e)
    {
        var type = ReportType.SelectedIndex;
        var dialog = new DateFilterDialog(type == (int)ReportKind.Petitions, dates[type], issuedOnly: type == (int)ReportKind.Submissions) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        dates[type] = dialog.Result;
        UpdatePreview();
    }

    private void ChooseFile(object sender, RoutedEventArgs e)
    {
        if (Report is not { } report) return;
        var extension = IsWord ? ".docx" : ".pdf";
        var dialog = new SaveFileDialog
        {
            Title = "Lưu báo cáo thống kê",
            Filter = IsWord ? "Tài liệu Word (*.docx)|*.docx" : "Tài liệu PDF (*.pdf)|*.pdf",
            DefaultExt = extension,
            FileName = $"{report.FileName}-{report.Date:yyyy-MM-dd}{extension}"
        };
        dialog.FileOk += (_, args) =>
        {
            if (string.Equals(Path.GetExtension(dialog.FileName), extension, StringComparison.OrdinalIgnoreCase)) return;
            args.Cancel = true;
            MessageBox.Show(this, $"Tên tệp cần có đuôi {extension}.", dialog.Title, MessageBoxButton.OK, MessageBoxImage.Information);
        };
        if (dialog.ShowDialog(this) != true) return;
        FilePath = dialog.FileName;
        DialogResult = true;
    }
}

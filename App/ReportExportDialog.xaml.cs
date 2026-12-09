using Microsoft.Win32;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

public partial class ReportExportDialog : Window
{
    private readonly Func<bool, DateFilter?, StatisticsReport> createReport;
    private readonly DateFilter?[] dates = new DateFilter?[2];

    internal StatisticsReport? Report { get; private set; }
    internal bool IsWord => FileFormat.SelectedIndex == 1;
    internal string FilePath { get; private set; } = "";

    internal ReportExportDialog(Func<bool, DateFilter?, StatisticsReport> createReport, bool? listIsPetitions)
    {
        this.createReport = createReport;
        InitializeComponent();
        if (listIsPetitions is { } petitions)
        {
            Title = ReportHeading.Text = petitions ? "Xuất báo cáo đơn thư" : "Xuất báo cáo nhiệm vụ";
            ReportTypePanel.Visibility = DataScopePanel.Visibility = Visibility.Collapsed;
            Grid.SetColumn(FileFormatPanel, 0);
            Grid.SetColumnSpan(FileFormatPanel, 3);
        }
        ReportType.SelectedIndex = listIsPetitions == true ? 1 : 0;
        DataScope.SelectedIndex = 0;
    }

    private void OptionsChanged(object sender, SelectionChangedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (SaveButton is null || ReportType.SelectedIndex < 0 || DataScope.SelectedIndex < 0) return;
        var isDateScope = DataScope.SelectedIndex == 1;
        DatesButton.Visibility = isDateScope ? Visibility.Visible : Visibility.Collapsed;
        var date = isDateScope ? dates[ReportType.SelectedIndex] : null;
        Report = isDateScope && date is null ? null : createReport(ReportType.SelectedIndex == 1, date);
        PreviewCount.Text = Report is { } report ? $"{report.Entries.Length} {report.ItemLabel} trong báo cáo" : "Chọn kỳ báo cáo";
        PreviewScope.Text = Report?.Selection ?? "Có thể chọn ngày, tháng, năm hoặc khoảng ngày.";
        SaveButton.IsEnabled = Report is not null;
    }

    private void ChooseDates(object sender, RoutedEventArgs e)
    {
        var type = ReportType.SelectedIndex;
        var dialog = new DateFilterDialog(type == 1, dates[type]) { Owner = this };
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

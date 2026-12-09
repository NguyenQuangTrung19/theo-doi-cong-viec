using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace DangUy;

public partial class MainWindow
{
    private async void OpenStatisticsReport(object sender, RoutedEventArgs e)
    {
        if (today != WorkItem.Today) Refresh();
        bool? listIsPetitions = PetitionsPage.Visibility == Visibility.Visible ? true :
            TasksPage.Visibility == Visibility.Visible ? false : null;
        var dialog = new ReportExportDialog(CreateStatisticsReport, listIsPetitions) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Report is not { } report) return;
        var path = dialog.FilePath;
        var isWord = dialog.IsWord;
        var footer = listIsPetitions == true ? PetitionFooter : FooterText;
        ReportButton.IsEnabled = false;
        footer.Text = "Đang tạo báo cáo…";
        try
        {
            await Task.Run(() => StatisticsReportExport.Save(path, report, isWord));
            footer.Text = $"Đã lưu báo cáo {report.Entries.Length} {report.ItemLabel} trong tệp {Path.GetFileName(path)}.";
        }
        catch (Exception error)
        {
            footer.Text = "Chưa lưu được báo cáo.";
            ReportFailure("Xuất báo cáo thống kê", error);
        }
        finally { ReportButton.IsEnabled = true; }
    }

    internal StatisticsReport CreateStatisticsReport(bool forPetitions, DateFilter? reportDates) =>
        forPetitions ? CreatePetitionReport(reportDates) : CreateWorkReport(reportDates);

    private StatisticsReport CreateWorkReport(DateFilter? reportDates)
    {
        var rows = reportDates is null
            ? WorkGrid.Items.Cast<TaskLine>().Select(row => row.Item).ToArray()
            : SortByDeadline(items.Where(item => MatchesWorkDates(item, reportDates))).ToArray();
        var states = rows.Select(item => item.Deadline(today)).ToArray();
        var completed = states.Count(state => state == DeadlineState.Completed);
        var completionRate = rows.Length == 0 ? 0 : (double)completed / rows.Length;
        var metrics = new ReportMetric[]
        {
            new("Tổng nhiệm vụ", rows.Length),
            new("Hoàn thành", completed),
            new("Đang thực hiện", states.Count(IsInProgress)),
            new("Quá hạn", states.Count(state => state == DeadlineState.Overdue)),
            new("Tạm hoãn", states.Count(state => state == DeadlineState.Paused)),
            new("Đã hủy", states.Count(state => state == DeadlineState.Cancelled))
        };
        var note = $"Tỷ lệ hoàn thành {completionRate.ToString("0.#%", vietnamese)}. Có {states.Count(IsSoon)} nhiệm vụ đến hạn trong 7 ngày, tính cả hôm nay.";
        var entries = rows.Select(item => new ReportEntry(
            item.Title,
            Fields(item.ProgressLabel(today), Labeled("Ban hành", WorkItem.Format(item.Issued)),
                item.Due is null && item.DueNote.Length == 0 ? item.DueLabel : $"Hạn hoàn thành {item.DueLabel}",
                Labeled("Hoàn thành ngày", WorkItem.Format(item.Completed))),
            Lines(Fields(Labeled("Số văn bản", item.Code), Labeled("Phạm vi", item.ScopeDisplay), Labeled("Nhiệm vụ từ", item.OriginLabel),
                    Labeled("Nhóm", item.Category), item.Owners.Length == 0 ? item.Party : $"Phụ trách {item.Party}"),
                Labeled("Kết quả", item.Result), Labeled("Ghi chú", item.Description), Labeled("Ghi chú hoàn thành", item.CompletionNote)))).ToArray();
        return new("Báo cáo thống kê nhiệm vụ", "Danh sách nhiệm vụ", "Bao-cao-nhiem-vu", "nhiệm vụ",
            today, DescribeSelection(reportDates ?? workDates, false, reportDates is null), metrics, note, entries);
    }

    private StatisticsReport CreatePetitionReport(DateFilter? reportDates)
    {
        var rows = reportDates is null
            ? PetitionGrid.Items.Cast<PetitionLine>().ToArray()
            : SortPetitionRows(PetitionRowsForDates(reportDates)).ToArray();
        var metrics = PetitionFilters.Select(choice => new ReportMetric(
            choice.Value == PetitionFilter.All ? "Tổng hồ sơ" : choice.Label,
            rows.Count(row => Petition.Matches(choice.Value, row.Completed, row.Deadline, today)))).ToArray();
        const string note = "Số hồ sơ đang xử lý bao gồm hồ sơ sắp đến hạn và quá hạn. Mốc sắp đến hạn tính trong 7 ngày, kể cả hôm nay.";
        var entries = rows.Select(row => new ReportEntry(
            row.Item.Content,
            Fields(row.Status, Labeled("Ngày nhận", row.Received), Labeled("Hạn giải quyết", row.Due),
                Labeled("Hoàn thành ngày", row.Completion)),
            Lines(Fields(Labeled("Số hồ sơ", row.Item.Number), Labeled("Phân loại", row.Item.Category), Labeled("Người gửi", row.Item.Sender)))
                .Concat(row.Item.Steps.Where(step => step.HasDetails).Select((step, index) =>
                    $"Bước {index + 1}. " + Fields(Labeled("Thụ lý", step.Accepted), Labeled("Trả lại", step.Returned),
                        Labeled("Chuyển đơn", step.Referred), Labeled("Hạn", step.DeadlineText),
                        Labeled("Hoàn thành ngày", WorkItem.Format(step.CompletedOn)),
                        step.CompletedOn.HasValue ? PetitionStep.CompletionLabel(step.CompletionDelay()) : "",
                        Labeled("Tiến độ", step.Progress), Labeled("Ghi chú", step.Note)))).ToArray())).ToArray();
        return new("Báo cáo thống kê đơn thư", "Danh sách hồ sơ đơn thư", "Bao-cao-don-thu", "hồ sơ",
            today, DescribeSelection(reportDates ?? petitionDates, true, reportDates is null), metrics, note, entries);
    }

    private string DescribeSelection(DateFilter? dates, bool forPetitions, bool useCurrent)
    {
        var filters = new List<string>();
        if (dates is not null) filters.Add(dates.Label(forPetitions).Replace(" · ", " ").Replace(" – ", " đến "));
        if (useCurrent && forPetitions)
        {
            if (SelectedPetitionCategory is { } category) filters.Add($"Phân loại {category}");
            if (PetitionStatusBox.SelectedItem is Choice<PetitionFilter> { Value: not PetitionFilter.All } status)
                filters.Add($"Trạng thái {status.Label}");
            if (!string.IsNullOrWhiteSpace(PetitionSearch.Text)) filters.Add($"Từ khóa “{PetitionSearch.Text.Trim()}”");
        }
        if (useCurrent && !forPetitions)
        {
            if (SelectedScope is { } scope) filters.Add($"Phạm vi {scope}");
            if (SelectedOrigin is { } origin) filters.Add($"Nhiệm vụ từ {origin}");
            if (OwnerBox.SelectedItem is string owner && owner != "Tất cả phụ trách") filters.Add($"Phụ trách {owner}");
            if (SelectedWorkCategory is { } category) filters.Add($"Nhóm {category}");
            if (StatusBox.SelectedItem is Choice<TaskFilter> { Value: not TaskFilter.All } status) filters.Add($"Trạng thái {status.Label}");
            if (!string.IsNullOrWhiteSpace(SearchBox.Text)) filters.Add($"Từ khóa “{SearchBox.Text.Trim()}”");
        }
        return filters.Count == 0 ? "Toàn bộ dữ liệu" : Fields(filters.ToArray());
    }

    private static string Labeled(string label, string value) => string.IsNullOrWhiteSpace(value) ? "" : $"{label}: {value.Trim()}";
    private static string[] Lines(params string[] values) => values.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
    private static string Fields(params string[] values) => string.Join(", ", Lines(values));
}

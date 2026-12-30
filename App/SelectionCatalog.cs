using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

internal enum SelectionList
{
    WorkCategory, UnitOwner, OfficeOwner, PetitionCategory, PetitionProgress, WorkScope, WorkOrigin, WorkStatus,
    SubmissionAgency, SubmissionStatus
}

internal sealed class SelectionCatalog(IWorkStore store)
{
    private sealed record Changes(string[] Added, string[] Hidden, Dictionary<string, string>? Renamed = null);
    internal static readonly StringComparer Equality = StringComparer.OrdinalIgnoreCase;
    private static readonly StringComparer Alphabetical = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), true);

    private static string[] Defaults(SelectionList list) => list switch
    {
        SelectionList.WorkCategory => new[] { "Kinh tế", "Đất đai", "Đầu tư công", "Tài sản công", "Văn hóa - Xã hội", "Khoa học - Công nghệ", "Hành chính tổng hợp", "Tổ chức Đảng và đảng viên", "Tuyên giáo", "MTTQ và các đoàn thể", "Tổ chức cán bộ", "Kiểm tra giám sát", "Khác" },
        SelectionList.UnitOwner => new[] { "HĐND xã", "UBND xã", "VPĐU", "Ban Xây dựng Đảng", "UBKTr", "MTTQ và các đoàn thể", "Công an xã", "Quân sự xã" },
        SelectionList.WorkScope => Enum.GetValues<WorkScope>().Select(WorkItem.ScopeName).ToArray(),
        SelectionList.WorkOrigin => Enum.GetValues<WorkOrigin>().Select(WorkItem.OriginName).ToArray(),
        SelectionList.WorkStatus => Enum.GetValues<WorkState>().Select(WorkItem.StateName).ToArray(),
        SelectionList.PetitionProgress => new[] { "Đang xử lý", "Hoàn thành" },
        _ => Array.Empty<string>()
    };

    private static string Key(SelectionList list) => $"selection:{list}";
    internal static readonly string[] SharedKeys = Enum.GetValues<SelectionList>().Select(Key).ToArray();

    internal static void Validate(string value)
    {
        if (JsonSerializer.Deserialize<Changes>(value, SharedProtocol.Json) is not { } changes ||
            changes.Added.Any(string.IsNullOrWhiteSpace) || changes.Hidden.Any(string.IsNullOrWhiteSpace) ||
            changes.Renamed?.Any(entry => string.IsNullOrWhiteSpace(entry.Key) || string.IsNullOrWhiteSpace(entry.Value)) == true)
            throw new JsonException();
    }

    private Changes Load(SelectionList list)
    {
        var saved = store.GetSetting(Key(list));
        return saved is null ? new Changes(Array.Empty<string>(), Array.Empty<string>()) : JsonSerializer.Deserialize<Changes>(saved)!;
    }

    public string[] Options(SelectionList list, IEnumerable<string> suggestions)
    {
        var changes = Load(list);
        return changes.Added.Concat(Defaults(list)).Concat(suggestions).Select(value => value.Trim())
            .Where(value => value.Length > 0).Except(changes.Hidden, Equality).OrderBy(value => value, Alphabetical).ToArray();
    }

    public void Apply(SelectionList list, IReadOnlyCollection<string> before, IReadOnlyCollection<string> after,
        IReadOnlyDictionary<string, string>? renames = null)
    {
        var changes = Load(list);
        var removed = before.Except(after, StringComparer.Ordinal).ToArray();
        var added = after.Except(before, StringComparer.Ordinal).ToArray();
        if (removed.Length + added.Length == 0) return;
        var previousNames = new Dictionary<string, string>(changes.Renamed ?? [], Equality);
        var originalNames = new Dictionary<string, string>(previousNames, Equality);
        foreach (var name in removed) originalNames.Remove(name);
        if (renames is not null)
            foreach (var (name, previous) in renames)
                originalNames[name] = previousNames.GetValueOrDefault(previous, previous);
        var result = new Changes(changes.Added.Except(removed, Equality).Union(added, Equality).ToArray(),
            changes.Hidden.Union(removed, Equality).Except(added, Equality).ToArray(), originalNames.Count == 0 ? null : originalNames);
        store.SetSetting(Key(list), JsonSerializer.Serialize(result));
    }

    public string OriginalName(SelectionList list, string name) => Load(list).Renamed?.GetValueOrDefault(name) ?? name;

    public void Populate(SelectionList list, ComboBox combo, IEnumerable<string> suggestions, string current)
    {
        var options = Options(list, suggestions);
        if (combo.IsEditable)
        {
            combo.ItemsSource = options;
            combo.Text = current;
            return;
        }
        var selected = options.FirstOrDefault(option => Equality.Equals(option, current));
        combo.ItemsSource = selected is null && current.Length > 0 ? options.Append(current).ToArray() : options;
        combo.SelectedItem = selected ?? current;
    }

    public void Edit(Window owner, string title, SelectionList list, ComboBox combo, IEnumerable<string> suggestions)
    {
        var before = Options(list, suggestions);
        var dialog = new SelectionOptionsDialog(title, before, list is SelectionList.UnitOwner or SelectionList.OfficeOwner) { Owner = owner };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var current = combo.IsEditable ? combo.Text : combo.SelectedItem as string ?? "";
            Apply(list, before, dialog.Result, dialog.Renames);
            var renamed = dialog.Renames.FirstOrDefault(entry => Equality.Equals(entry.Value, current)).Key;
            Populate(list, combo, suggestions, renamed ?? current);
        }
        catch (Exception error)
        {
            MessageBox.Show(owner, error.Message, "Lưu lựa chọn", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

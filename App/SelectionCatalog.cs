using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

internal enum SelectionList { WorkCategory, UnitOwner, OfficeOwner, PetitionCategory, PetitionProgress }

internal sealed class SelectionCatalog(IWorkStore store)
{
    private sealed record Changes(string[] Added, string[] Hidden);
    internal static readonly StringComparer Equality = StringComparer.OrdinalIgnoreCase;
    private static readonly StringComparer Alphabetical = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), true);

    private static string[] Defaults(SelectionList list) => list switch
    {
        SelectionList.WorkCategory => new[] { "Kinh tế", "Đất đai", "Đầu tư công", "Tài sản công", "Văn hóa - Xã hội", "Khoa học - Công nghệ", "Hành chính tổng hợp", "Tổ chức Đảng và đảng viên", "Tuyên giáo", "MTTQ và các đoàn thể", "Tổ chức cán bộ", "Kiểm tra giám sát", "Khác" },
        SelectionList.UnitOwner => new[] { "HĐND xã", "UBND xã", "VPĐU", "Ban Xây dựng Đảng", "UBKTr", "MTTQ và các đoàn thể", "Công an xã", "Quân sự xã" },
        SelectionList.PetitionProgress => new[] { "Đang xử lý", "Hoàn thành" },
        _ => Array.Empty<string>()
    };

    private static string Key(SelectionList list) => $"selection:{list}";
    internal static readonly string[] SharedKeys = Enum.GetValues<SelectionList>().Select(Key).ToArray();

    internal static void Validate(string value)
    {
        if (JsonSerializer.Deserialize<Changes>(value, SharedProtocol.Json) is not { } changes ||
            changes.Added.Any(string.IsNullOrWhiteSpace) || changes.Hidden.Any(string.IsNullOrWhiteSpace))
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
        return Defaults(list).Concat(suggestions).Concat(changes.Added).Select(value => value.Trim())
            .Where(value => value.Length > 0).Except(changes.Hidden, Equality).OrderBy(value => value, Alphabetical).ToArray();
    }

    public void Apply(SelectionList list, IReadOnlyCollection<string> before, IReadOnlyCollection<string> after)
    {
        var changes = Load(list);
        var removed = before.Except(after, Equality).ToArray();
        var added = after.Except(before, Equality).ToArray();
        if (removed.Length + added.Length == 0) return;
        var result = new Changes(changes.Added.Union(added, Equality).Except(removed, Equality).ToArray(),
            changes.Hidden.Union(removed, Equality).Except(added, Equality).ToArray());
        store.SetSetting(Key(list), JsonSerializer.Serialize(result));
    }

    public void Populate(SelectionList list, ComboBox combo, IEnumerable<string> suggestions, string current)
    {
        combo.ItemsSource = Options(list, suggestions);
        combo.Text = current;
    }

    public void Edit(Window owner, string title, SelectionList list, ComboBox combo, IEnumerable<string> suggestions)
    {
        var before = Options(list, suggestions);
        var dialog = new SelectionOptionsDialog(title, before, list is SelectionList.UnitOwner or SelectionList.OfficeOwner) { Owner = owner };
        if (dialog.ShowDialog() != true) return;
        try
        {
            Apply(list, before, dialog.Result);
            Populate(list, combo, suggestions, combo.Text);
        }
        catch (Exception error)
        {
            MessageBox.Show(owner, error.Message, "Lưu lựa chọn", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

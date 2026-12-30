using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DangUy;

public partial class SelectionOptionsDialog : Window
{
    private readonly ObservableCollection<string> options;
    private readonly bool ownerNames;
    internal Dictionary<string, string> Renames { get; } = new(SelectionCatalog.Equality);

    internal string[] Result => options.ToArray();

    internal SelectionOptionsDialog(string title, IEnumerable<string> values, bool ownerNames)
    {
        this.ownerNames = ownerNames;
        options = new ObservableCollection<string>(values);
        InitializeComponent();
        Title = Heading.Text = title;
        Choices.ItemsSource = options;
        Loaded += (_, _) => NewOption.Focus();
    }

    private void NewOptionKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Add(sender, e);
    }

    private string? ReadOption(string? previous = null)
    {
        var value = NewOption.Text.Trim();
        if (value.Length == 0) Message.Text = "Nhập nội dung lựa chọn.";
        else if (ownerNames && value.Contains('+')) Message.Text = "Thêm từng người hoặc đơn vị riêng.";
        else if (options.Any(option => option != previous && SelectionCatalog.Equality.Equals(option, value))) Message.Text = "Lựa chọn này đã có.";
        else return value;
        return null;
    }

    private void Add(object sender, RoutedEventArgs e)
    {
        if (ReadOption() is not { } value) return;
        options.Add(value);
        Choices.SelectedItem = null;
        Choices.ScrollIntoView(value);
        Message.Text = "";
        NewOption.Clear();
        NewOption.Focus();
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Message.Text = "";
        RenameButton.IsEnabled = RemoveButton.IsEnabled = Choices.SelectedItem is string;
        if (Choices.SelectedItem is string value) NewOption.Text = value;
    }

    private void Rename(object sender, RoutedEventArgs e)
    {
        if (Choices.SelectedItem is not string oldName || ReadOption(oldName) is not { } value || oldName == value) return;
        var source = Renames.Remove(oldName, out var original) ? original : oldName;
        Renames[value] = source;
        options[Choices.SelectedIndex] = value;
        Choices.SelectedItem = value;
        Message.Text = "";
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        if (Choices.SelectedItem is string value)
        {
            options.Remove(value);
            Renames.Remove(value);
            NewOption.Clear();
        }
        Message.Text = "";
    }

    private void Save(object sender, RoutedEventArgs e) => DialogResult = true;
}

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

    private void Add(object sender, RoutedEventArgs e)
    {
        var value = NewOption.Text.Trim();
        if (value.Length == 0) { Message.Text = "Nhập nội dung lựa chọn."; return; }
        if (ownerNames && value.Contains('+')) { Message.Text = "Thêm từng người hoặc đơn vị riêng."; return; }
        if (options.Contains(value, SelectionCatalog.Equality)) { Message.Text = "Lựa chọn này đã có."; return; }
        options.Add(value);
        Choices.SelectedItem = value;
        Choices.ScrollIntoView(value);
        Message.Text = "";
        NewOption.Clear();
        NewOption.Focus();
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) => RemoveButton.IsEnabled = Choices.SelectedItem is string;

    private void Remove(object sender, RoutedEventArgs e)
    {
        if (Choices.SelectedItem is string value) options.Remove(value);
        Message.Text = "";
    }

    private void Save(object sender, RoutedEventArgs e) => DialogResult = true;
}

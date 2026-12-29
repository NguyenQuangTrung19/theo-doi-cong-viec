using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace DangUy;

public partial class WorkEditor
{
    private bool readingDocument;
    private bool defaultIssueDate;

    internal static string? ChooseDocument(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Chọn văn bản giao nhiệm vụ",
            Filter = "Văn bản PDF hoặc Word (*.pdf;*.docx)|*.pdf;*.docx|PDF (*.pdf)|*.pdf|Word (*.docx)|*.docx"
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    private async void ReadDocument(object sender, RoutedEventArgs e)
    {
        if (ChooseDocument(this) is { } path) await ReadDocumentAsync(path);
    }

    internal async Task ReadDocumentAsync(string path)
    {
        if (readingDocument || saving || ReadDocumentButton.Visibility != Visibility.Visible) return;
        readingDocument = true;
        var previousSource = SourceText.Text;
        EditorScroll.IsEnabled = ReadDocumentButton.IsEnabled = SaveButton.IsEnabled = DeleteButton.IsEnabled = false;
        SourceText.Text = "Đang đọc văn bản trên máy… Nhận dạng bản quét có thể mất vài giây.";
        ValidationText.Text = "";
        try
        {
            var fields = await Task.Run(() => TaskDocument.Read(path));
            if (!IsVisible) return;
            SourceText.Text = previousSource;
            if (WouldReplace(fields) && MessageBox.Show(this,
                "Thay các ô đã có dữ liệu bằng thông tin đọc được từ văn bản? Các ô không nhận dạng được sẽ giữ nguyên.",
                "Nhập PDF / Word", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            var missing = new List<string>();
            if (fields.Title.Length > 0) TitleBox.Text = fields.Title;
            else missing.Add("nội dung công việc");
            if (fields.Code.Length > 0) CodeBox.Text = fields.Code;
            else missing.Add("số văn bản");
            if (fields.Issued.HasValue) IssuedBox.Text = WorkItem.Format(fields.Issued);
            else
            {
                if (defaultIssueDate) IssuedBox.Clear();
                missing.Add("ngày ban hành");
            }
            defaultIssueDate = false;
            var source = fields.UsedOcr ? "Nhận dạng bản quét" : "Đã đọc";
            var message = missing.Count == 0 ? "Kiểm tra ba ô trước khi lưu." : $"Chưa đọc được {string.Join(", ", missing)}. Hãy kiểm tra trước khi lưu.";
            SourceText.Text = $"{source} · {Path.GetFileName(path)} · {message}";
            EditorScroll.ScrollToTop();
        }
        catch (Exception error)
        {
            SourceText.Text = previousSource;
            ValidationText.Text = error switch
            {
                InvalidDataException => error.Message,
                IOException or UnauthorizedAccessException => "Không mở được tệp. Hãy kiểm tra quyền đọc hoặc đóng tệp rồi thử lại.",
                _ => "Không đọc được văn bản. Hãy chọn PDF hoặc DOCX hợp lệ, không có mật khẩu."
            };
        }
        finally
        {
            EditorScroll.IsEnabled = ReadDocumentButton.IsEnabled = SaveButton.IsEnabled = DeleteButton.IsEnabled = true;
            readingDocument = false;
        }
    }

    private bool WouldReplace(TaskDocument fields)
    {
        static bool Changes(string text, string value) =>
            value.Length > 0 && !string.IsNullOrWhiteSpace(text) && text.Trim() != value;

        return Changes(TitleBox.Text, fields.Title) || Changes(CodeBox.Text, fields.Code) ||
            (!defaultIssueDate && Changes(IssuedBox.Text, WorkItem.Format(fields.Issued)));
    }
}

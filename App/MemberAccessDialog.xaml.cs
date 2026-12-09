using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

public partial class MemberAccessDialog : Window
{
    private readonly SharingSession session;
    private bool busy;

    internal MemberAccessDialog(SharingSession session)
    {
        this.session = session;
        InitializeComponent();
        ServerAddress.Text = session.MemberEndpoint.Encode();
        Loaded += async (_, _) => await RunAsync(LoadMembersAsync);
    }

    private async Task LoadMembersAsync() => MemberList.ItemsSource = await session.ListMembersAsync();

    private async void AddUser(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var username = SharedAccounts.NormalizeUsername(MemberUsername.Text);
        await session.AddUserAsync(MemberName.Text, username, MemberPassword.Password);
        MemberName.Clear();
        MemberUsername.Clear();
        MemberPassword.Clear();
        MemberStatus.Text = $"Đã thêm {username} với quyền Chuyên viên.";
        await LoadMembersAsync();
    });

    private void CopyAddress(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(ServerAddress.Text);
            MemberStatus.Text = "Đã sao chép địa chỉ kết nối.";
        }
        catch (Exception error) { MemberStatus.Text = error.Message; }
    }

    private async void Promote(object sender, RoutedEventArgs e)
    {
        if (MemberList.SelectedItem is not ShareMember { Role: ShareRole.Specialist } member) return;
        if (MessageBox.Show(this, $"Cấp quyền Admin cho {member.Name}?", Title, MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunAsync(async () =>
        {
            await session.PromoteMemberAsync(member.Id);
            MemberStatus.Text = $"Đã cấp quyền Admin cho {member.Name}.";
            await LoadMembersAsync();
        });
    }

    private void MemberSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void UpdateButtons()
    {
        NewUserFields.IsEnabled = CloseButton.IsEnabled = !busy;
        PromoteButton.IsEnabled = !busy && MemberList.SelectedItem is ShareMember { Role: ShareRole.Specialist };
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        MemberStatus.Text = "Đang xử lý…";
        UpdateButtons();
        try
        {
            await action();
            if (MemberStatus.Text == "Đang xử lý…") MemberStatus.Text = "Chọn chuyên viên để cấp quyền Admin.";
        }
        catch (Exception error) { MemberStatus.Text = error.Message; }
        finally { busy = false; UpdateButtons(); }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (busy) e.Cancel = true;
        base.OnClosing(e);
    }
}

using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

public partial class SharingDialog : Window
{
    private readonly SharingSession session;
    private bool applying;

    internal SharingDialog(SharingSession session, bool preferSignIn = false)
    {
        this.session = session;
        InitializeComponent();
        var addresses = ShareInvite.AvailableAddresses();
        AddressBox.ItemsSource = addresses;
        AddressBox.SelectedItem = addresses.FirstOrDefault(item => item.Address.ToString() == session.Host?.Invite.Address)
            ?? addresses.FirstOrDefault();
        PortBox.Text = (session.Host?.Invite.Port ?? ShareInvite.DefaultPort).ToString(CultureInfo.InvariantCulture);
        if (session.Client?.IsCloud == true && session.Username is null) InviteBox.Password = session.Client.Encode();
        ServerBox.Text = session.LastServer?.Encode() ?? "";
        UsernameBox.Text = session.Username ?? "";
        ModeBox.SelectedIndex = preferSignIn ? (session.LastServer?.IsCloud == false ? 2 : 3) :
            session.Client?.IsCloud == true ? 3 : session.Client is not null ? 2 : session.Host is not null ? 1 : 0;
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HostPanel is null) return;
        var mode = ModeBox.SelectedIndex;
        HostPanel.Visibility = mode == 1 ? Visibility.Visible : Visibility.Collapsed;
        ClientPanel.Visibility = mode is 2 or 3 ? Visibility.Visible : Visibility.Collapsed;
        ModeHelp.Text = mode switch
        {
            1 => "Máy này giữ dữ liệu và cần mở ứng dụng khi máy khác sử dụng. Với hai nơi khác nhau, hãy chọn địa chỉ VPN của máy này.",
            2 => "Kết nối vào cùng mạng riêng (VPN), sau đó nhập địa chỉ kết nối và tài khoản do Admin cấp.",
            3 => "Đăng nhập bằng địa chỉ kết nối và tài khoản do Admin cấp.",
            _ => "Mở bộ dữ liệu lưu trên máy này."
        };
        UpdateAccountPanel();
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void BootstrapChanged(object sender, RoutedEventArgs e) => UpdateAccountPanel();

    private void UpdateAccountPanel()
    {
        if (BootstrapPanel is null || ApplyButton is null) return;
        var mode = ModeBox.SelectedIndex;
        var bootstrap = mode == 3 && BootstrapBox.IsChecked == true;
        BootstrapBox.Visibility = mode == 3 ? Visibility.Visible : Visibility.Collapsed;
        BootstrapPanel.Visibility = bootstrap ? Visibility.Visible : Visibility.Collapsed;
        AccountPanel.Visibility = bootstrap ? Visibility.Collapsed : Visibility.Visible;
        ApplyButton.Content = mode is 2 or 3 && !bootstrap ? "Đăng nhập" : "Áp dụng";
    }

    private async void Apply(object sender, RoutedEventArgs e)
    {
        var mode = ModeBox.SelectedIndex;
        applying = true;
        ApplyButton.IsEnabled = CancelButton.IsEnabled = ModeBox.IsEnabled = ClientPanel.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        try
        {
            if (mode == 1)
            {
                if (AddressBox.SelectedItem is not SharedAddress address)
                    throw new InvalidOperationException("Hãy kết nối VPN rồi mở lại hộp thoại để chọn địa chỉ mạng riêng.");
                if (!int.TryParse(PortBox.Text, out var port) || port is < 1024 or > 65535)
                    throw new InvalidOperationException("Nhập số cổng từ 1024 đến 65535.");
                await session.HostAsync(address.Address, port);
            }
            else if (mode == 3 && BootstrapBox.IsChecked == true)
            {
                var invite = ShareInvite.Parse(InviteBox.Password);
                if (!invite.IsCloud) throw new InvalidOperationException("Hãy nhập mã Admin Cloudflare để thiết lập.");
                await session.JoinAsync(invite);
            }
            else if (mode is 2 or 3)
            {
                var endpoint = ShareEndpoint.Parse(ServerBox.Text);
                if (endpoint.IsCloud != (mode == 3)) throw new InvalidOperationException(endpoint.IsCloud ?
                    "Hãy chọn Kết nối qua Cloudflare cho địa chỉ này." : "Hãy chọn Kết nối đến máy chủ cho địa chỉ này.");
                await session.SignInAsync(endpoint, UsernameBox.Text, PasswordField.Password);
                PasswordField.Clear();
            }
            else await session.UseLocalAsync();
            applying = false;
            DialogResult = true;
        }
        catch (Exception error)
        {
            ErrorText.Text = error.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
        finally
        {
            applying = false;
            ApplyButton.IsEnabled = CancelButton.IsEnabled = ModeBox.IsEnabled = ClientPanel.IsEnabled = true;
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (applying) e.Cancel = true;
        base.OnClosing(e);
    }
}

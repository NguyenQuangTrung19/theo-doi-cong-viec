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

    internal SharingDialog(SharingSession session)
    {
        this.session = session;
        InitializeComponent();
        var addresses = ShareInvite.AvailableAddresses();
        AddressBox.ItemsSource = addresses;
        AddressBox.SelectedItem = addresses.FirstOrDefault(item => item.Address.ToString() == session.Host?.Invite.Address)
            ?? addresses.FirstOrDefault();
        PortBox.Text = (session.Host?.Invite.Port ?? ShareInvite.DefaultPort).ToString(CultureInfo.InvariantCulture);
        InviteBox.Password = session.Client?.Encode() ?? "";
        ModeBox.SelectedIndex = session.Client?.IsCloud == true ? 3 : session.Client is not null ? 2 : session.Host is not null ? 1 : 0;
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
            2 => "Kết nối hai máy vào cùng mạng riêng (VPN), rồi nhập mã do máy chủ cung cấp.",
            3 => "Dán mã Cloudflare được cấp cho bộ dữ liệu dùng chung. Hai máy chỉ cần kết nối Internet.",
            _ => "Mở bộ dữ liệu lưu trên máy này."
        };
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private async void Apply(object sender, RoutedEventArgs e)
    {
        var mode = ModeBox.SelectedIndex;
        applying = true;
        ApplyButton.IsEnabled = CancelButton.IsEnabled = ModeBox.IsEnabled = false;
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
            else if (mode is 2 or 3)
            {
                var invite = ShareInvite.Parse(InviteBox.Password);
                if (invite.IsCloud != (mode == 3))
                    throw new InvalidOperationException(invite.IsCloud ? "Hãy chọn Kết nối qua Cloudflare cho mã này." :
                        "Hãy chọn Kết nối đến máy chủ cho mã này.");
                await session.JoinAsync(invite);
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
            ApplyButton.IsEnabled = CancelButton.IsEnabled = ModeBox.IsEnabled = true;
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (applying) e.Cancel = true;
        base.OnClosing(e);
    }
}

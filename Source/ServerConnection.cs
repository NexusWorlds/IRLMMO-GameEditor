using System.Diagnostics;
using System.Net.Http;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private string editorPortalAddress = ServerSnapshotClient.DefaultPortal;

    private void ConnectToServerClick(object sender, RoutedEventArgs e)
    {
        var fields = new StackPanel { Margin = new Thickness(20) };
        var address = new TextBox { Text = editorPortalAddress };
        var key = new PasswordBox { Padding = new Thickness(6, 4, 6, 4), MaxLength = 80 };
        AutomationProperties.SetName(key, "Connection key");
        var notice = Hint("");
        notice.Margin = new Thickness(0, 8, 0, 0);
        var connect = new Button { Content = "Pull current content", IsDefault = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var dialog = new Window
        {
            Title = "Connect to the IRLMMO Staff Portal", Owner = this, Width = 530,
            SizeToContent = SizeToContent.Height, Content = fields,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            FontFamily = FontFamily, Foreground = Foreground
        };
        dialog.Resources.MergedDictionaries.Add(Resources);
        fields.Children.Add(Hint("Open the Staff Portal and create a one-time key, then paste it here."));
        fields.Children.Add(Labeled("Staff Portal address", address));
        var open = Button("Open Staff Portal", () =>
        {
            try
            {
                var portal = ServerSnapshotClient.PortalAddress(address.Text);
                editorPortalAddress = portal.AbsoluteUri;
                Process.Start(new ProcessStartInfo(new Uri(portal, "EditorSnapshot").AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception error) when (error is ArgumentException or System.ComponentModel.Win32Exception)
            {
                notice.Text = error.Message;
            }
        });
        open.Margin = new Thickness(0, 8, 0, 0);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        fields.Children.Add(open);
        fields.Children.Add(Labeled("Connection key", key));
        var maps = new CheckBox {Content="Review dungeon maps after sync (separate dungeon code)", Margin=new Thickness(0,10,0,4)};
        fields.Children.Add(maps);
        fields.Children.Add(Hint("Catalogue sync alone keeps local maps. You can also use Pull maps in the Dungeon Editor."));
        fields.Children.Add(notice);
        ContentSnapshot? snapshot = null;
        var useCache = Button("Open cached content", () =>
        {
            try
            {
                snapshot = ContentFiles.OpenSnapshot(storage.SnapshotPath);
                dialog.DialogResult = true;
            }
            catch (Exception error) when (IsFileError(error))
            {
                notice.Text = error.Message;
            }
        });
        useCache.IsEnabled = File.Exists(storage.SnapshotPath);
        fields.Children.Add(Buttons(connect, useCache, cancel));

        var busy = false;
        dialog.Closing += (_, args) => args.Cancel = busy;
        connect.Click += async (_, _) =>
        {
            var code = key.Password.Trim();
            if (!ServerSnapshotClient.IsConnectionKey(code))
            {
                notice.Text = "Paste the 64-character connection key from the portal.";
                return;
            }

            busy = true;
            address.IsEnabled = key.IsEnabled = connect.IsEnabled = open.IsEnabled = cancel.IsEnabled = useCache.IsEnabled = false;
            notice.Text = "Pulling the server snapshot…";
            try
            {
                var portal = ServerSnapshotClient.PortalAddress(address.Text);
                editorPortalAddress = portal.AbsoluteUri;
                var download = await ServerSnapshotClient.DownloadAsync(portal, code);
                lastSync = storage.CacheSnapshot(download.Payload);
                snapshot = download.Snapshot;
                cachedRevision = snapshot.Revision;
                RefreshFooter();
            }
            catch (Exception error) when (IsFileError(error) || error is HttpRequestException or OperationCanceledException)
            {
                notice.Text = error is OperationCanceledException ? "The Staff Portal did not respond in time." : error.Message;
            }
            finally
            {
                key.Clear();
                busy = false;
                address.IsEnabled = key.IsEnabled = connect.IsEnabled = open.IsEnabled = cancel.IsEnabled = true;
                useCache.IsEnabled = File.Exists(storage.SnapshotPath);
            }

            if (snapshot is not null)
                dialog.DialogResult = true;
        };

        if (dialog.ShowDialog() == true && snapshot is not null && PersistBeforeSwitch())
        {
            UseServerSnapshot(snapshot);
            if(maps.IsChecked==true)PullDungeonMaps();
        }
    }
}
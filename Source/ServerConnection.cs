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
        if(EditorHost.Content is SeasonWorkspace {Pending:true} screen&&!screen.CanLeave())return;
        if(!ResolveRecordEdit() || !PersistBeforeSwitch())return;
        if(EditorHost.Content is FurnitureWorkshop furniture&&!furniture.CanLeave())return;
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
        fields.Children.Add(Hint("Pulls world content, all map stages, arena layouts and seasonal settings. Requires Workspace 768 and Manage dungeon releases. Cancel to keep working offline."));
        fields.Children.Add(notice);
        fields.Children.Add(Buttons(connect,cancel));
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
            address.IsEnabled = key.IsEnabled = connect.IsEnabled = open.IsEnabled = cancel.IsEnabled = false;
            notice.Text = "Pulling the server snapshot…";
            try
            {
                var portal = ServerSnapshotClient.PortalAddress(address.Text);
                var download=await ServerSnapshotClient.DownloadAsync(portal,code);
                var grant=WorkspaceSync.TakeGrant(download.Snapshot);
                var progress=new Progress<string>(message=>notice.Text=message);
                var result=await Task.Run(()=>WorkspaceSync.Download(portal,grant,download.Snapshot,dungeonProject,
                    AppContext.BaseDirectory,progress));
                if(!PersistBeforeSwitch())throw new InvalidDataException("Save the current changes before syncing.");
                verifiedSession=true;
                UseServerSnapshot(result.Baseline,project:result.Project);
                Status.Text+=$" {State.Seasons.Count} seasonal events verified.";
                busy=false;
                dialog.DialogResult=true;
            }
            catch(Exception error)
            {
                verifiedSession=false;
                RefreshFooter();
                notice.Text=error is OperationCanceledException?"The Staff Portal timed out. Retry with a new key.":error.Message;
            }
            finally
            {
                key.Clear();
                busy=false;
                address.IsEnabled=key.IsEnabled=connect.IsEnabled=open.IsEnabled=cancel.IsEnabled=true;
            }
        };
        dialog.ShowDialog();
    }
}

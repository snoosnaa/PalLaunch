using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PalLaunch;

public sealed class UpdateWindow : Window
{
    private readonly string serverRoot;
    private readonly LauncherConfig config;
    private readonly TextBox steamCmdBox = new(), workshopBox = new(), output = new();
    private readonly TextBlock gameStatus = new(), modStatus = new();
    private readonly Button updateGameButton, updateModsButton, finishButton, cancelButton;
    private List<ModUpdate> pendingMods = [];
    public bool LaunchMode { get; set; }

    public UpdateWindow(string serverRoot, LauncherConfig config)
    {
        this.serverRoot = serverRoot; this.config = config; Title = "Update Center — PalLaunch"; Width = 880; Height = 760; MinWidth = 760; MinHeight = 620; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = B("#0D1720"); Foreground = Brushes.White;
        var root = new Grid { Margin = new Thickness(22) }; root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Content = root;
        var header = new StackPanel(); header.Children.Add(new TextBlock { Text = "Update Center", FontSize = 28, FontWeight = FontWeights.SemiBold }); header.Children.Add(new TextBlock { Text = "Updates are reviewed and applied here—never silently.", Foreground = B("#9CB0B8"), Margin = new Thickness(0,2,0,12) }); root.Children.Add(header);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetRow(scroll, 1); root.Children.Add(scroll); var content = new StackPanel(); scroll.Content = content;
        content.Children.Add(Note("PalServer must be stopped. Game updates create a timestamped backup of Pal\\Saved and Mods before SteamCMD changes files. Mod updates preserve the previous server copy in the same backup area."));
        content.Children.Add(Heading("Dedicated server")); content.Children.Add(new TextBlock { Text = "SteamCMD path", Foreground = B("#B8C9CD") });
        var steamRow = Row(steamCmdBox, "Choose…", ChooseSteamCmd); content.Children.Add(steamRow); steamCmdBox.Text = FindSteamCmd(config.SteamCmdPath);
        gameStatus.Text = File.Exists(steamCmdBox.Text) ? "SteamCMD detected. Update/validate will use anonymous app 2394010." : "SteamCMD not found. Choose steamcmd.exe before updating."; gameStatus.Foreground = B("#9CB0B8"); gameStatus.TextWrapping = TextWrapping.Wrap; content.Children.Add(gameStatus);
        updateGameButton = Btn("Back up + update/validate server", UpdateGame_Click); updateGameButton.HorizontalAlignment = HorizontalAlignment.Left; content.Children.Add(updateGameButton);
        content.Children.Add(Heading("Steam Workshop mods")); content.Children.Add(new TextBlock { Text = "Steam's local Palworld Workshop folder", Foreground = B("#B8C9CD") });
        var workshopRow = Row(workshopBox, "Choose…", ChooseWorkshop); content.Children.Add(workshopRow); workshopBox.Text = FindWorkshop(config.WorkshopSourcePath); workshopBox.TextChanged += (_,_) => ScanMods();
        modStatus.Foreground = B("#9CB0B8"); modStatus.TextWrapping = TextWrapping.Wrap; content.Children.Add(modStatus); updateModsButton = Btn("Back up + apply detected mod updates", UpdateMods_Click); updateModsButton.HorizontalAlignment = HorizontalAlignment.Left; content.Children.Add(updateModsButton);
        output.Height = 145; output.IsReadOnly = true; output.AcceptsReturn = true; output.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; output.TextWrapping = TextWrapping.Wrap; output.Background = B("#152631"); output.Foreground = B("#D6E5DF"); output.Margin = new Thickness(0,12,0,0); content.Children.Add(output);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,14,0,0) }; cancelButton = Btn("Cancel launch", (_,_) => { DialogResult = false; }, "#36515C"); finishButton = Btn("Continue to launch", (_,_) => { SavePaths(); DialogResult = true; }); footer.Children.Add(cancelButton); footer.Children.Add(finishButton); Grid.SetRow(footer, 2); root.Children.Add(footer);
        Loaded += (_,_) => { cancelButton.Content = LaunchMode ? "Cancel launch" : "Close"; finishButton.Content = LaunchMode ? "Continue to launch" : "Done"; ScanMods(); };
    }

    private static Brush B(string value) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,18,0,8) };
    private static Border Note(string text) => new() { Background = B("#203640"), CornerRadius = new CornerRadius(7), Padding = new Thickness(12), Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } };
    private static Button Btn(string text, RoutedEventHandler click, string color="#2A8F78") { var b=new Button { Content=text, Padding=new Thickness(14,9,14,9), Margin=new Thickness(4), Background=B(color), Foreground=Brushes.White, BorderThickness=new Thickness(0) }; b.Click+=click; return b; }
    private static Grid Row(TextBox box, string buttonText, RoutedEventHandler click) { var g=new Grid { Margin=new Thickness(0,5,0,8) };g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });box.Padding=new Thickness(8,6,8,6);box.Background=B("#203640");box.Foreground=Brushes.White;box.BorderBrush=B("#36515C");g.Children.Add(box);var b=Btn(buttonText,click);Grid.SetColumn(b,1);g.Children.Add(b);return g; }

    private string FindSteamCmd(string configured)
    {
        var candidates = new[] { configured, Path.Combine(serverRoot,"steamcmd.exe"), Path.Combine(Directory.GetParent(serverRoot)?.FullName ?? serverRoot,"steamcmd.exe"), @"C:\steamcmd\steamcmd.exe", @"C:\SteamCMD\steamcmd.exe" }; return candidates.FirstOrDefault(File.Exists) ?? configured;
    }
    private static string FindWorkshop(string configured) { var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam","steamapps","workshop","content","1623730"); return Directory.Exists(configured) ? configured : Directory.Exists(standard) ? standard : configured; }
    private void ChooseSteamCmd(object sender,RoutedEventArgs e) { var d=new Microsoft.Win32.OpenFileDialog { Filter="SteamCMD|steamcmd.exe",Title="Choose steamcmd.exe" };if(d.ShowDialog()==true){steamCmdBox.Text=d.FileName;gameStatus.Text="SteamCMD selected.";} }
    private void ChooseWorkshop(object sender,RoutedEventArgs e) { using var d=new System.Windows.Forms.FolderBrowserDialog { Description="Choose Steam\\steamapps\\workshop\\content\\1623730",UseDescriptionForTitle=true };if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK)workshopBox.Text=d.SelectedPath; }
    private void SavePaths() { config.SteamCmdPath=steamCmdBox.Text.Trim();config.WorkshopSourcePath=workshopBox.Text.Trim(); }

    private async void UpdateGame_Click(object sender,RoutedEventArgs e)
    {
        if(!File.Exists(steamCmdBox.Text)){MessageBox.Show("Choose a valid steamcmd.exe first.","SteamCMD needed");return;}if(Process.GetProcessesByName("PalServer").Any()){MessageBox.Show("Stop PalServer before updating.","Server is running");return;}
        if(MessageBox.Show("PalLaunch will back up Pal\\Saved and Mods, then SteamCMD will validate and update app 2394010 in this server folder. This can take several minutes. Continue?","Update dedicated server",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        SetBusy(true); try { var backup=CreateBackup("Game Update"); Append("Backup created: "+backup); var psi=new ProcessStartInfo { FileName=steamCmdBox.Text,Arguments=$"+force_install_dir \"{serverRoot}\" +login anonymous +app_update 2394010 validate +quit",WorkingDirectory=Path.GetDirectoryName(steamCmdBox.Text)!,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };using var p=Process.Start(psi);if(p is null)throw new InvalidOperationException("Windows could not start SteamCMD.");var stdoutTask=p.StandardOutput.ReadToEndAsync();var stderrTask=p.StandardError.ReadToEndAsync();await p.WaitForExitAsync();var text=(await stdoutTask)+Environment.NewLine+(await stderrTask);Append(Tail(text,25));if(p.ExitCode==0&&text.Contains("fully installed",StringComparison.OrdinalIgnoreCase)){gameStatus.Text="Server update/validation completed successfully.";MessageBox.Show("SteamCMD reports that Palworld Dedicated Server is fully installed and validated.","Update complete");}else throw new InvalidOperationException($"SteamCMD did not report a successful installation (exit code {p.ExitCode}). Review the output and keep the backup.");SavePaths(); }
        catch(Exception ex){Append("ERROR: "+ex.Message);MessageBox.Show(ex.Message,"Update did not complete",MessageBoxButton.OK,MessageBoxImage.Error);}finally{SetBusy(false);}
    }

    private void ScanMods()
    {
        pendingMods=[];var serverMods=Path.Combine(serverRoot,"Mods","Workshop");if(!Directory.Exists(serverMods)){modStatus.Text="No server Workshop mods are installed.";updateModsButton.IsEnabled=false;return;}if(!Directory.Exists(workshopBox.Text)){modStatus.Text="Choose Steam's Palworld Workshop content folder to check copied mods.";updateModsButton.IsEnabled=false;return;}
        var sources=Directory.EnumerateFiles(workshopBox.Text,"Info.json",SearchOption.AllDirectories).Select(ReadMod).Where(x=>x is not null).Cast<ModInfo>().ToList();foreach(var targetInfo in Directory.EnumerateFiles(serverMods,"Info.json",SearchOption.AllDirectories)){var target=ReadMod(targetInfo);if(target is null)continue;var source=sources.FirstOrDefault(x=>x.Package.Equals(target.Package,StringComparison.OrdinalIgnoreCase));if(source is not null&&!source.Version.Equals(target.Version,StringComparison.OrdinalIgnoreCase))pendingMods.Add(new(target,source));}
        modStatus.Text=pendingMods.Count==0?"No copied Workshop mod updates detected.":$"{pendingMods.Count} update(s) detected: "+string.Join(", ",pendingMods.Select(x=>$"{x.Target.Package} {x.Target.Version} → {x.Source.Version}"));updateModsButton.IsEnabled=pendingMods.Count>0;
    }
    private void UpdateMods_Click(object sender,RoutedEventArgs e)
    {
        if(pendingMods.Count==0)return;if(Process.GetProcessesByName("PalServer").Any()){MessageBox.Show("Stop PalServer before updating mods.","Server is running");return;}if(MessageBox.Show($"Back up and replace {pendingMods.Count} copied Workshop mod(s)? Restart PalServer afterward so Palworld can redeploy them.","Apply mod updates",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        SetBusy(true);try{var backupRoot=CreateBackup("Mod Update");foreach(var update in pendingMods){var targetDir=Path.GetDirectoryName(update.Target.InfoPath)!;var backupTarget=Path.Combine(backupRoot,"Replaced Workshop Mods",Path.GetFileName(targetDir));Directory.CreateDirectory(Path.GetDirectoryName(backupTarget)!);Directory.Move(targetDir,backupTarget);CopyTree(Path.GetDirectoryName(update.Source.InfoPath)!,targetDir);Append($"Updated {update.Target.Package}: {update.Target.Version} → {update.Source.Version}");}MessageBox.Show("Workshop copies updated. Restart PalServer so Palworld can redeploy the changed versions.","Mod updates complete");ScanMods();}catch(Exception ex){Append("ERROR: "+ex.Message);MessageBox.Show("A mod update failed. Previous copies are retained in the backup folder.\n\n"+ex.Message,"Mod update failed");}finally{SetBusy(false);}
    }
    private static ModInfo? ReadMod(string path){try{using var d=JsonDocument.Parse(File.ReadAllText(path));var r=d.RootElement;if(!r.TryGetProperty("PackageName",out var p)||string.IsNullOrWhiteSpace(p.GetString()))return null;return new(p.GetString()!,r.TryGetProperty("Version",out var v)?v.ToString():"unknown",path);}catch{return null;}}
    private string CreateBackup(string reason){var root=Path.Combine(serverRoot,"PalLaunch Backups",$"{DateTime.Now:yyyyMMdd-HHmmss} {reason}");Directory.CreateDirectory(root);var saved=Path.Combine(serverRoot,"Pal","Saved");if(Directory.Exists(saved))CopyTree(saved,Path.Combine(root,"Saved"));var mods=Path.Combine(serverRoot,"Mods");if(Directory.Exists(mods))CopyTree(mods,Path.Combine(root,"Mods"));return root;}
    private static void CopyTree(string source,string target){Directory.CreateDirectory(target);foreach(var f in Directory.GetFiles(source))File.Copy(f,Path.Combine(target,Path.GetFileName(f)),false);foreach(var d in Directory.GetDirectories(source))CopyTree(d,Path.Combine(target,Path.GetFileName(d)));}
    private void SetBusy(bool busy){updateGameButton.IsEnabled=!busy;updateModsButton.IsEnabled=!busy&&pendingMods.Count>0;finishButton.IsEnabled=!busy;cancelButton.IsEnabled=!busy;}
    private void Append(string text){output.AppendText(text+Environment.NewLine);output.ScrollToEnd();}
    private static string Tail(string value,int lines)=>string.Join(Environment.NewLine,value.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).TakeLast(lines));
    private sealed record ModInfo(string Package,string Version,string InfoPath);private sealed record ModUpdate(ModInfo Target,ModInfo Source);
}

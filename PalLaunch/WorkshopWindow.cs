using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PalLaunch;

public sealed class WorkshopWindow : Window
{
    private readonly string workshopDir, iniPath;
    private readonly StackPanel modList = new();
    private readonly TextBlock summary = new();
    private readonly Dictionary<string, System.Windows.Controls.CheckBox> checks = new(StringComparer.OrdinalIgnoreCase);

    public WorkshopWindow(string serverRoot)
    {
        workshopDir = Path.Combine(serverRoot, "Mods", "Workshop"); iniPath = Path.Combine(serverRoot, "Mods", "PalModSettings.ini");
        Title = "Steam Workshop mods — PalLaunch"; Width = 820; Height = 680; MinWidth = 700; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = B("#0D1720"); Foreground = B("#EEF7F3");
        var dock = new DockPanel { Margin = new Thickness(22) }; Content = dock;
        var header = new StackPanel(); header.Children.Add(new TextBlock { Text = "Steam Workshop mods", FontSize = 28, FontWeight = FontWeights.SemiBold }); header.Children.Add(new TextBlock { Text = "Official Palworld 1.0 dedicated-server mod workflow", Foreground = B("#9CB0B8") }); header.Children.Add(summary); DockPanel.SetDock(header, Dock.Top); dock.Children.Add(header);
        var tools = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) }; tools.Children.Add(Button("Import a subscribed mod…", Import_Click)); tools.Children.Add(Button("Open server mod folder", Open_Click)); tools.Children.Add(Button("Refresh", (_, _) => Refresh(), "#36515C")); DockPanel.SetDock(tools, Dock.Top); dock.Children.Add(tools);
        var help = new Border { Background = B("#203640"), CornerRadius = new CornerRadius(7), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10), Child = new TextBlock { Text = "Beginner steps: subscribe to a mod in Steam Workshop on a computer with Palworld installed → choose Import above → select its numbered folder → enable it below → save → restart the server. Only mods marked for dedicated servers will work. Back up your world first: mods can cause crashes or save corruption.", TextWrapping = TextWrapping.Wrap } }; DockPanel.SetDock(help, Dock.Top); dock.Children.Add(help);
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; bottom.Children.Add(Button("Cancel", (_, _) => Close(), "#36515C")); bottom.Children.Add(Button("Save enabled mods", Save_Click)); DockPanel.SetDock(bottom, Dock.Bottom); dock.Children.Add(bottom);
        dock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = modList }); Refresh();
    }

    private static System.Windows.Media.Brush B(string value) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
    private static System.Windows.Controls.Button Button(string text, RoutedEventHandler click, string color = "#2A8F78") { var b = new System.Windows.Controls.Button { Content = text, Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(4), Background = B(color), Foreground = Brushes.White, BorderThickness = new Thickness(0) }; b.Click += click; return b; }
    private HashSet<string> Active() => !File.Exists(iniPath) ? new(StringComparer.OrdinalIgnoreCase) : File.ReadLines(iniPath).Where(x => x.TrimStart().StartsWith("ActiveModList=", StringComparison.OrdinalIgnoreCase)).Select(x => x[(x.IndexOf('=') + 1)..].Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private void Refresh()
    {
        modList.Children.Clear(); checks.Clear(); var active = Active(); Directory.CreateDirectory(workshopDir); var mods = new List<WorkshopMod>();
        foreach (var info in Directory.EnumerateFiles(workshopDir, "Info.json", SearchOption.AllDirectories))
        {
            try { using var doc = JsonDocument.Parse(File.ReadAllText(info)); var r = doc.RootElement; if (!r.TryGetProperty("PackageName", out var p) || string.IsNullOrWhiteSpace(p.GetString())) continue; var raw = File.ReadAllText(info); mods.Add(new(p.GetString()!, Path.GetFileName(Path.GetDirectoryName(info)!) ?? "Unknown", r.TryGetProperty("Version", out var v) ? v.ToString() : "unknown", raw.Contains("\"IsServer\"", StringComparison.OrdinalIgnoreCase) && raw.Contains("true", StringComparison.OrdinalIgnoreCase))); } catch { }
        }
        foreach (var m in mods.OrderBy(x => x.Package))
        {
            var card = new Border { Background = B("#152631"), CornerRadius = new CornerRadius(7), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 8) }; var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel(); text.Children.Add(new TextBlock { Text = m.Package, FontSize = 15, FontWeight = FontWeights.SemiBold }); text.Children.Add(new TextBlock { Text = $"Folder: {m.Folder} • Version: {m.Version} • Server support: {(m.Server ? "declared" : "not confirmed—check the mod page")}", Foreground = m.Server ? B("#9CB0B8") : B("#F0C987") }); grid.Children.Add(text);
            var check = new System.Windows.Controls.CheckBox { Content = "Enabled", IsChecked = active.Contains(m.Package), VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White }; Grid.SetColumn(check, 1); grid.Children.Add(check); card.Child = grid; modList.Children.Add(card); checks[m.Package] = check;
        }
        if (mods.Count == 0) modList.Children.Add(new TextBlock { Text = "No Workshop mods found yet. Click “Import a subscribed mod” and select the folder that directly contains Info.json.", Foreground = B("#9CB0B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 15, 4, 4) }); summary.Text = $"{mods.Count} mod(s) detected • {active.Count} enabled";
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Select one subscribed Workshop item folder (it must contain Info.json)", UseDescriptionForTitle = true };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return; if (!File.Exists(Path.Combine(dialog.SelectedPath, "Info.json"))) { MessageBox.Show("Info.json was not found directly in that folder. In Steam's workshop content folder, open the numbered mod folder and select it.", "Choose the mod folder"); return; }
        var target = Path.Combine(workshopDir, Path.GetFileName(dialog.SelectedPath)); if (Directory.Exists(target)) { MessageBox.Show("That mod is already present. PalLaunch did not overwrite it. To update it safely, remove the old server copy after making a backup, then import again.", "Already imported"); return; }
        try { CopyTree(dialog.SelectedPath, target); Refresh(); MessageBox.Show("The mod was copied to the server. Check “Enabled,” save the list, and restart the server.", "Import complete"); } catch (Exception ex) { MessageBox.Show(ex.Message, "Import failed"); }
    }
    private static void CopyTree(string source, string target) { Directory.CreateDirectory(target); foreach (var f in Directory.GetFiles(source)) File.Copy(f, Path.Combine(target, Path.GetFileName(f))); foreach (var d in Directory.GetDirectories(source)) CopyTree(d, Path.Combine(target, Path.GetFileName(d))); }
    private void Open_Click(object sender, RoutedEventArgs e) { Directory.CreateDirectory(workshopDir); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{workshopDir}\"") { UseShellExecute = true }); }
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(iniPath)!); if (File.Exists(iniPath)) File.Copy(iniPath, iniPath + $".{DateTime.Now:yyyyMMdd-HHmmss}.bak");
            var retained = File.Exists(iniPath) ? File.ReadAllLines(iniPath).Where(x => !x.TrimStart().StartsWith("ActiveModList=", StringComparison.OrdinalIgnoreCase) && !x.TrimStart().StartsWith("bGlobalEnableMod=", StringComparison.OrdinalIgnoreCase) && !x.Trim().Equals("[PalModSettings]", StringComparison.OrdinalIgnoreCase)) : [];
            var lines = new List<string> { "[PalModSettings]", "bGlobalEnableMod=true" }; lines.AddRange(checks.Where(x => x.Value.IsChecked == true).Select(x => "ActiveModList=" + x.Key)); lines.AddRange(retained); var temp = iniPath + ".pallaunch.tmp"; File.WriteAllLines(temp, lines, new UTF8Encoding(false)); File.Move(temp, iniPath, true); MessageBox.Show("The enabled-mod list was saved safely. Restart the Palworld server to apply it.", "Workshop settings saved"); Close();
        } catch (Exception ex) { MessageBox.Show(ex.Message, "Save failed"); }
    }
    private sealed record WorkshopMod(string Package, string Folder, string Version, bool Server);
}

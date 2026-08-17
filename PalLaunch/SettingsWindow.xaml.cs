using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace PalLaunch;

public partial class SettingsWindow : Window
{
    private readonly string settingsPath, defaultPath;
    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FrameworkElement> editors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> originalValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> originallyPresent = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SettingDef> definitions = [.. SettingCatalog.Items];
    private string original = "";
    private bool loading = true;

    public SettingsWindow(string settingsPath, string defaultPath)
    {
        InitializeComponent(); this.settingsPath = settingsPath; this.defaultPath = defaultPath; FilePathText.Text = settingsPath;
        LoadFile(); CategoryBox.ItemsSource = new[] { "All categories" }.Concat(definitions.Select(x => x.Category).Distinct().OrderBy(x => x)).ToArray(); CategoryBox.SelectedIndex = 0;
        BuildEditors(); loading = false; UpdateChanged();
    }

    private void LoadFile()
    {
        try
        {
            if (!File.Exists(settingsPath))
            {
                if (!File.Exists(defaultPath)) { MessageBox.Show("PalWorldSettings.ini does not exist yet, and DefaultPalWorldSettings.ini was not found. Start the server once, then copy the default file into Pal\\Saved\\Config\\WindowsServer.", "Settings file not ready", MessageBoxButton.OK, MessageBoxImage.Information); SaveButton.IsEnabled = false; return; }
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!); File.Copy(defaultPath, settingsPath);
            }
            original = File.ReadAllText(settingsPath); foreach (var pair in PalIni.Parse(original)) { values[pair.Key] = pair.Value; originalValues[pair.Key] = pair.Value; originallyPresent.Add(pair.Key); }
            var discovered = File.Exists(defaultPath) ? PalIni.Parse(File.ReadAllText(defaultPath)) : new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in originalValues) discovered.TryAdd(pair.Key, pair.Value);
            for (var i = 0; i < definitions.Count; i++) if (discovered.TryGetValue(definitions[i].Name, out var installedDefault)) definitions[i] = definitions[i] with { Default = installedDefault };
            foreach (var pair in discovered.Where(x => definitions.All(d => !d.Name.Equals(x.Key, StringComparison.OrdinalIgnoreCase)))) definitions.Add(InferDefinition(pair.Key, pair.Value));
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not read settings", MessageBoxButton.OK, MessageBoxImage.Error); SaveButton.IsEnabled = false; }
    }

    private void BuildEditors()
    {
        SettingsPanel.Children.Clear(); editors.Clear();
        var search = SearchBox.Text.Trim(); var category = CategoryBox.SelectedItem?.ToString() ?? "All categories";
        foreach (var def in definitions.Where(x => (category == "All categories" || x.Category == category) && (search.Length == 0 || (x.Name + " " + x.Label + " " + x.Description).Contains(search, StringComparison.OrdinalIgnoreCase))).OrderBy(x => x.Label))
        {
            var card = new Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(21,38,49)), CornerRadius = new CornerRadius(7), Padding = new Thickness(14), Margin = new Thickness(0,0,0,9) };
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel(); text.Children.Add(new TextBlock { Text = def.Label, FontSize = 15, FontWeight = FontWeights.SemiBold }); text.Children.Add(new TextBlock { Text = def.Description, Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(156,176,184)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,20,0), MaxWidth = 610 }); grid.Children.Add(text);
            FrameworkElement editor;
            var current = values.TryGetValue(def.Name, out var v) ? v : def.Default;
            if (def.Type == SettingType.Boolean)
            {
                var cb = new CheckBox { IsChecked = current.Equals("True", StringComparison.OrdinalIgnoreCase), VerticalAlignment = VerticalAlignment.Center, ToolTip = def.Name }; cb.Checked += Edited; cb.Unchecked += Edited; editor = cb;
            }
            else if (def.Options is not null)
            {
                var combo = new ComboBox { ItemsSource = def.Options, SelectedItem = current, VerticalAlignment = VerticalAlignment.Center, ToolTip = def.Name }; if (combo.SelectedIndex < 0) combo.Text = current; combo.SelectionChanged += Edited; editor = combo;
            }
            else
            {
                var box = new TextBox { Text = PalIni.Unquote(current), VerticalAlignment = VerticalAlignment.Center, ToolTip = def.Name + (def.Range is null ? "" : " — " + def.Range) }; box.TextChanged += Edited; editor = box;
            }
            Grid.SetColumn(editor, 1); grid.Children.Add(editor); card.Child = grid; SettingsPanel.Children.Add(card); editors[def.Name] = editor;
        }
    }

    private void CaptureVisible()
    {
        foreach (var pair in editors)
        {
            var def = definitions.First(x => x.Name == pair.Key);
            var captured = pair.Value switch { CheckBox c => c.IsChecked == true ? "True" : "False", ComboBox c => c.SelectedItem?.ToString() ?? c.Text, TextBox t when def.Type == SettingType.String => PalIni.Quote(t.Text), TextBox t => t.Text.Trim(), _ => def.Default };
            if (!originallyPresent.Contains(pair.Key) && string.Equals(captured, def.Default, StringComparison.Ordinal)) values.Remove(pair.Key); else values[pair.Key] = captured;
        }
    }

    private void Edited(object sender, RoutedEventArgs e) { if (loading) return; CaptureVisible(); UpdateChanged(); }
    private void Search_Changed(object sender, TextChangedEventArgs e) { if (loading) return; CaptureVisible(); BuildEditors(); }
    private void Category_Changed(object sender, SelectionChangedEventArgs e) { if (loading) return; CaptureVisible(); BuildEditors(); }
    private void UpdateChanged() { if (string.IsNullOrEmpty(original)) return; var count = definitions.Count(x => values.TryGetValue(x.Name, out var v) ? !originalValues.TryGetValue(x.Name, out var old) || !string.Equals(v, old, StringComparison.Ordinal) : originallyPresent.Contains(x.Name)); ChangeText.Text = count == 0 ? "No unsaved changes" : $"{count} setting(s) changed"; }

    private static SettingDef InferDefinition(string name, string value)
    {
        var label = System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", " ").Replace("_", " ");
        var type = value.Equals("True", StringComparison.OrdinalIgnoreCase) || value.Equals("False", StringComparison.OrdinalIgnoreCase) ? SettingType.Boolean : value.Length >= 2 && value[0] == '\"' && value[^1] == '\"' ? SettingType.String : double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? SettingType.Number : SettingType.Raw;
        var category = name.StartsWith("bEnablePlayer", StringComparison.OrdinalIgnoreCase) || name.Contains("PvP", StringComparison.OrdinalIgnoreCase) || name.Contains("DeathPenalty", StringComparison.OrdinalIgnoreCase) ? "PvP and penalties" :
            name.StartsWith("Server", StringComparison.OrdinalIgnoreCase) || name.StartsWith("RCON", StringComparison.OrdinalIgnoreCase) || name.StartsWith("REST", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Public", StringComparison.OrdinalIgnoreCase) || name.Contains("Password", StringComparison.OrdinalIgnoreCase) || name.Contains("Crossplay", StringComparison.OrdinalIgnoreCase) || name.Contains("Chat", StringComparison.OrdinalIgnoreCase) || name.Contains("Backup", StringComparison.OrdinalIgnoreCase) ? "Server — advanced" :
            name.Contains("Max", StringComparison.OrdinalIgnoreCase) || name.Contains("Interval", StringComparison.OrdinalIgnoreCase) || name.Contains("Cache", StringComparison.OrdinalIgnoreCase) || name.Contains("Cull", StringComparison.OrdinalIgnoreCase) ? "Performance — advanced" : "Gameplay — advanced";
        var shown = value.Length > 50 ? value[..47] + "…" : value; return new(name, label, category, SettingCatalog.Describe(name, shown), type, value);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        CaptureVisible();
        var invalid = SettingCatalog.Validate(values); if (invalid is not null) { MessageBox.Show(invalid, "Check setting", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        try
        {
            var updated = PalIni.Update(original, values); var directory = Path.GetDirectoryName(settingsPath)!; var backupDir = Path.Combine(directory, "PalLaunch Backups"); Directory.CreateDirectory(backupDir);
            var backup = Path.Combine(backupDir, $"PalWorldSettings.{DateTime.Now:yyyyMMdd-HHmmss}.ini"); File.Copy(settingsPath, backup, false);
            var temp = settingsPath + ".pallaunch.tmp"; File.WriteAllText(temp, updated, new UTF8Encoding(false)); File.Move(temp, settingsPath, true); original = updated; UpdateChanged();
            MessageBox.Show("Settings saved.\n\nBackup: " + backup + "\n\nStart the server when you are ready.", "Saved safely", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show("Nothing was intentionally overwritten after the error.\n\n" + ex.Message, "Save failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OpenBackups_Click(object sender, RoutedEventArgs e) { var path = Path.Combine(Path.GetDirectoryName(settingsPath)!, "PalLaunch Backups"); Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}

internal enum SettingType { Boolean, Number, String, Choice, Raw }
internal sealed record SettingDef(string Name, string Label, string Category, string Description, SettingType Type, string Default, string? Range = null, string[]? Options = null);

internal static class SettingCatalog
{
    private static readonly Dictionary<string,string> ExtraDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AutoSaveSpan"]="Seconds between automatic world saves.",
        ["bAllowClientMod"]="Allows players who have client-side mods enabled to connect.",
        ["bEnableBuildingPlayerUIdDisplay"]="Displays the creator's player ID on structures.",
        ["bEnableVoiceChat"]="Enables in-game voice chat.",
        ["bIsUseBackupSaveData"]="Enables Palworld's rotating world backups. This increases disk activity.",
        ["ChatPostLimitPerMinute"]="Maximum chat messages one player may send per minute.",
        ["CrossplayPlatforms"]="Platforms permitted to connect. The installed default is normally Steam, Xbox, PS5, and Mac.",
        ["LogFormatType"]="Server log format: Text or Json.",
        ["RESTAPIEnabled"]="Enables Palworld's REST management API. Keep disabled unless you have secured and configured it.",
        ["RESTAPIPort"]="TCP listening port for the REST management API.",
        ["bAllowEnhanceStat_Attack"]="Allows players to spend stat points on Attack.",
        ["bAllowEnhanceStat_Health"]="Allows players to spend stat points on Health.",
        ["bAllowEnhanceStat_Stamina"]="Allows players to spend stat points on Stamina.",
        ["bAllowEnhanceStat_Weight"]="Allows players to spend stat points on Carry Weight.",
        ["bAllowEnhanceStat_WorkSpeed"]="Allows players to spend stat points on Work Speed.",
        ["bAllowGlobalPalboxExport"]="Allows Pals to be exported to the Global Palbox.",
        ["bAllowGlobalPalboxImport"]="Allows Pals to be imported from the Global Palbox.",
        ["bEnableFastTravelOnlyBaseCamp"]="Restricts fast travel to base camps.",
        ["BuildingNameDisplayCacheTTLSeconds"]="How long building-name display data stays cached, in seconds.",
        ["EquipmentDurabilityDamageRate"]="Multiplier for durability lost by equipment.",
        ["GuildRejoinCooldownMinutes"]="Minutes a player must wait before rejoining a guild.",
        ["ItemContainerForceMarkDirtyInterval"]="Seconds between forced container synchronization while a container screen is open.",
        ["ItemCorruptionMultiplier"]="Multiplier controlling item corruption or decay.",
        ["MaxBuildingLimitNum"]="Per-player building limit. Zero means unlimited.",
        ["PhysicsActiveDropItemMaxNum"]="Maximum dropped items allowed to use active physics simulation.",
        ["ServerReplicatePawnCullDistance"]="Distance from players at which Pal synchronization is retained, in centimeters. Official range: 5000–15000.",
        ["SupplyDropSpan"]="Interval between meteor or supply-drop events, in minutes.",
        ["VoiceChatMaxVolumeDistance"]="Distance at which proximity voice chat begins reaching maximum attenuation.",
        ["VoiceChatZeroVolumeDistance"]="Distance at which proximity voice chat becomes inaudible.",
        ["RandomizerSeed"]="Seed used by randomized Pal appearance modes.",
        ["RandomizerType"]="Pal appearance randomization mode: None, Region, or All.",
        ["bIsRandomizerPalLevelRandom"]="Randomizes Pal levels when Pal randomization is active.",
        ["bHardcore"]="Enables hardcore world rules.",
        ["bCharacterRecreateInHardcore"]="Controls whether a character can be recreated under hardcore rules.",
        ["bPalLost"]="Controls Pal loss under the selected death or hardcore rules."
    };

    public static string Describe(string name, string installedDefault)
        => ExtraDescriptions.TryGetValue(name, out var description)
            ? description + $" Installed default: {installedDefault}."
            : $"Advanced option discovered from this server's installed Palworld configuration. Installed default: {installedDefault}. The exact value is preserved unless you change it.";

    public static readonly SettingDef[] Items = [
        new("Difficulty","Difficulty","General","Overall preset. Custom keeps the individual values below.",SettingType.Choice,"None",Options:["None","Normal","Hard"]),
        new("DayTimeSpeedRate","Day length","World pace","Higher values make daytime pass faster.",SettingType.Number,"1.000000","Positive number"),
        new("NightTimeSpeedRate","Night length","World pace","Higher values make nighttime pass faster.",SettingType.Number,"1.000000","Positive number"),
        new("ExpRate","Experience rate","Progression","Multiplier for earned experience.",SettingType.Number,"1.000000","Positive number"),
        new("PalCaptureRate","Pal capture rate","Progression","Multiplier for capture probability.",SettingType.Number,"1.000000","Positive number"),
        new("PalSpawnNumRate","Pal spawn rate","World pace","Higher values spawn more Pals and increase server load.",SettingType.Number,"1.000000","Positive number"),
        new("CollectionDropRate","Resource drop rate","Progression","Multiplier for resources obtained from gathering.",SettingType.Number,"1.000000","Positive number"),
        new("EnemyDropItemRate","Enemy drop rate","Progression","Multiplier for items dropped by enemies.",SettingType.Number,"1.000000","Positive number"),
        new("WorkSpeedRate","Work speed","Progression","Multiplier for work performed at bases.",SettingType.Number,"1.000000","Positive number"),
        new("PalEggDefaultHatchingTime","Huge egg hatch time","Progression","Hours required to incubate a huge egg at normal temperature.",SettingType.Number,"72.000000","0 or greater"),
        new("DeathPenalty","Death penalty","Players","What a player drops on death.",SettingType.Choice,"All",Options:["None","Item","ItemAndEquipment","All"]),
        new("bEnablePlayerToPlayerDamage","Player versus player damage","Players","Allows players to damage other players.",SettingType.Boolean,"False"),
        new("bEnableFriendlyFire","Friendly fire","Players","Allows damage between allies.",SettingType.Boolean,"False"),
        new("bIsMultiplay","Multiplayer enabled","Server","Keep enabled for a dedicated multiplayer server.",SettingType.Boolean,"True"),
        new("bIsPvP","PvP mode","Players","Enables PvP rules. Review current Palworld PvP guidance before enabling.",SettingType.Boolean,"False"),
        new("bCanPickupOtherGuildDeathPenaltyDrop","Loot other guild death drops","Players","Lets players pick up death-penalty drops belonging to another guild.",SettingType.Boolean,"False"),
        new("bEnableInvaderEnemy","Raids","World pace","Allows enemy raid events at bases.",SettingType.Boolean,"True"),
        new("bEnableNonLoginPenalty","Offline guild penalty","Server","Applies configured penalties to guilds while members are offline.",SettingType.Boolean,"True"),
        new("bEnableFastTravel","Fast travel","Players","Allows use of fast-travel points.",SettingType.Boolean,"True"),
        new("bIsStartLocationSelectByMap","Choose starting location","Players","Lets new players select a starting point on the map.",SettingType.Boolean,"True"),
        new("bExistPlayerAfterLogout","Keep player body after logout","Players","Leaves the player's character in the world after disconnecting.",SettingType.Boolean,"False"),
        new("bAutoResetGuildNoOnlinePlayers","Delete inactive guilds","Server","Automatically removes guilds after the configured offline period.",SettingType.Boolean,"False"),
        new("AutoResetGuildTimeNoOnlinePlayers","Inactive guild timeout","Server","Hours without online members before an eligible guild resets.",SettingType.Number,"72.000000","0 or greater"),
        new("GuildPlayerMaxNum","Players per guild","Server","Maximum number of players in one guild.",SettingType.Number,"20","Whole number, 1 or greater"),
        new("BaseCampMaxNumInGuild","Bases per guild","Performance","Maximum bases owned by one guild. Official maximum is 10.",SettingType.Number,"4","Whole number, 1–10"),
        new("BaseCampWorkerMaxNum","Workers per base","Performance","Maximum Pals working at each base. Higher values increase load; official maximum is 50.",SettingType.Number,"15","Whole number, 1–50"),
        new("DropItemMaxNum","World item limit","Performance","Maximum dropped item objects retained in the world.",SettingType.Number,"3000","Whole number, 0 or greater"),
        new("DropItemAliveMaxHours","Dropped item lifetime","Performance","Hours before dropped items disappear.",SettingType.Number,"1.000000","0 or greater"),
        new("BuildObjectDeteriorationDamageRate","Building decay rate","World pace","Multiplier for deterioration damage to structures.",SettingType.Number,"1.000000","0 or greater"),
        new("ServerDescription","Server description","Identity","Description shown for the server.",SettingType.String,"\"\""),
        new("ServerName","Server name","Identity","Name players see in the server browser.",SettingType.String,"\"Default Palworld Server\""),
        new("ServerPassword","Join password","Identity","Optional password players must enter to join.",SettingType.String,"\"\""),
        new("AdminPassword","Admin password","Identity","Password used to obtain administrator privileges in game.",SettingType.String,"\"\""),
        new("RCONEnabled","RCON enabled","Remote admin","Enables remote console access. Use a strong admin password and restrict the port with a firewall.",SettingType.Boolean,"False"),
        new("RCONPort","RCON port","Remote admin","TCP port used for remote administration.",SettingType.Number,"25575","Whole number, 1–65535"),
        new("bIsShowJoinLeftMessage","Show join/leave messages","Server","Shows an in-game message when players connect or disconnect.",SettingType.Boolean,"True"),
        new("bEnableAimAssistPad","Controller aim assist","Players","Enables aim assist for gamepad users.",SettingType.Boolean,"True"),
        new("bEnableAimAssistKeyboard","Keyboard aim assist","Players","Enables aim assist for keyboard users.",SettingType.Boolean,"False")
    ];

    public static string? Validate(Dictionary<string,string> values)
    {
        foreach (var d in Items.Where(x => x.Type == SettingType.Number))
        {
            if (!values.TryGetValue(d.Name, out var raw) || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return $"{d.Label} must be a number ({d.Range}).";
            if ((d.Range?.Contains("Positive") == true && n <= 0) || (d.Range?.Contains("0 or greater") == true && n < 0)) return $"{d.Label} must be {d.Range?.ToLowerInvariant()}.";
            if (d.Name == "BaseCampMaxNumInGuild" && (n < 1 || n > 10) || d.Name == "BaseCampWorkerMaxNum" && (n < 1 || n > 50) || d.Name == "RCONPort" && (n < 1 || n > 65535)) return $"{d.Label} must be {d.Range}.";
        }
        return null;
    }
}

internal static class PalIni
{
    public static Dictionary<string,string> Parse(string content)
    {
        var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase); var marker = "OptionSettings=("; var start = content.IndexOf(marker, StringComparison.OrdinalIgnoreCase); if (start < 0) return result;
        start += marker.Length; var end = FindClosingParen(content, start); if (end < 0) return result; var body = content[start..end];
        foreach (var token in Split(body)) { var eq = token.IndexOf('='); if (eq > 0) result[token[..eq].Trim()] = token[(eq + 1)..].Trim(); }
        return result;
    }

    public static string Update(string content, Dictionary<string,string> values)
    {
        var marker = "OptionSettings=("; var start = content.IndexOf(marker, StringComparison.OrdinalIgnoreCase); if (start < 0) throw new InvalidDataException("OptionSettings was not found in PalWorldSettings.ini.");
        var bodyStart = start + marker.Length; var end = FindClosingParen(content, bodyStart); if (end < 0) throw new InvalidDataException("OptionSettings is incomplete.");
        var tokens = Split(content[bodyStart..end]); var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i=0;i<tokens.Count;i++) { var eq=tokens[i].IndexOf('='); if(eq<=0) continue; var key=tokens[i][..eq].Trim(); if(values.TryGetValue(key,out var value)){tokens[i]=key+"="+value;used.Add(key);} }
        foreach(var p in values.Where(x=>!used.Contains(x.Key))) tokens.Add(p.Key+"="+p.Value);
        return content[..bodyStart] + string.Join(',', tokens) + content[end..];
    }

    private static int FindClosingParen(string s, int start) { var quoted=false;var depth=1;for(var i=start;i<s.Length;i++){if(s[i]=='\"'&&(i==0||s[i-1]!='\\'))quoted=!quoted;else if(!quoted&&s[i]=='(')depth++;else if(!quoted&&s[i]==')'&&--depth==0)return i;}return -1; }
    private static List<string> Split(string body) { var list=new List<string>();var sb=new StringBuilder();var quoted=false;var depth=0;for(var i=0;i<body.Length;i++){var c=body[i];if(c=='\"'&&(i==0||body[i-1]!='\\'))quoted=!quoted;if(!quoted&&c=='(')depth++;else if(!quoted&&c==')')depth=Math.Max(0,depth-1);if(c==','&&!quoted&&depth==0){list.Add(sb.ToString());sb.Clear();}else sb.Append(c);}if(sb.Length>0)list.Add(sb.ToString());return list; }
    public static string Quote(string s) => "\"" + s.Replace("\\","\\\\").Replace("\"","\\\"") + "\"";
    public static string Unquote(string s) => s.Length>=2 && s[0]=='\"' && s[^1]=='\"' ? s[1..^1].Replace("\\\"","\"").Replace("\\\\","\\") : s;
}

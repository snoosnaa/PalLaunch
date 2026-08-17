using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace PalLaunch;

public partial class MainWindow : Window
{
    private readonly string configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PalLaunch", "launcher.json");
    private LauncherConfig config = new();
    private Process? serverProcess;
    private bool loading = true;
    private bool manualStop, appClosing;
    private System.Threading.CancellationTokenSource? restartCancellation;
    private string? detectedPublicIp;
    private bool playerRefreshRunning;
    private int? currentPlayerCount, maximumPlayerCount;
    private static readonly HttpClient LocalApiClient = new() { Timeout = TimeSpan.FromSeconds(5) };

    public MainWindow()
    {
        InitializeComponent();
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        LoadConfig();
        ApplyConfig();
        ImportExistingIdentity();
        loading = false;
        RefreshServerState();
        UpdatePreview();
    }

    private void LoadConfig()
    {
        try { if (File.Exists(configPath)) config = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(configPath)) ?? new(); }
        catch { config = new(); }
    }

    private void ApplyConfig()
    {
        ServerPathBox.Text = config.ServerPath; ServerNameBox.Text = config.ServerName;
        SetPassword(config.Password); SetAdminPassword(config.AdminPassword); GamePortBox.Text = config.GamePort.ToString(); QueryPortBox.Text = config.QueryPort.ToString();
        PlayersBox.Text = config.Players.ToString(); PublicLobbyCheck.IsChecked = config.PublicLobby; PerfCheck.IsChecked = config.LegacyPerf;
        JsonLogCheck.IsChecked = config.JsonLogs; ManualIpCheck.IsChecked = config.ManualIp; PublicIpBox.Text = config.PublicIp; ExtraArgsBox.Text = config.ExtraArgs;
        AutoRestartCheck.IsChecked = config.AutoRestart;
        RestartDelayBox.Text = config.RestartDelaySeconds.ToString();
        CheckUpdatesCheck.IsChecked = config.CheckUpdatesBeforeLaunch;
        ShowServerConsoleCheck.IsChecked = config.ShowServerConsole;
    }

    private void SaveConfig()
    {
        if (loading) return;
        config.ServerPath = ServerPathBox.Text; config.ServerName = ServerNameBox.Text.Trim(); config.Password = GetPassword(); config.AdminPassword = GetAdminPassword();
        config.GamePort = ParsePort(GamePortBox.Text, 8211); config.QueryPort = ParsePort(QueryPortBox.Text, 27015);
        config.Players = int.TryParse(PlayersBox.Text, out var players) && players is >= 1 and <= 32 ? players : 32;
        config.PublicLobby = PublicLobbyCheck.IsChecked == true; config.LegacyPerf = PerfCheck.IsChecked == true; config.JsonLogs = JsonLogCheck.IsChecked == true;
        config.ManualIp = ManualIpCheck.IsChecked == true; config.PublicIp = PublicIpBox.Text.Trim(); config.ExtraArgs = ExtraArgsBox.Text.Trim();
        config.AutoRestart = AutoRestartCheck.IsChecked == true;
        config.RestartDelaySeconds = int.TryParse(RestartDelayBox.Text, out var delay) ? Math.Clamp(delay, 10, 600) : 30;
        config.CheckUpdatesBeforeLaunch = CheckUpdatesCheck.IsChecked == true;
        config.ShowServerConsole = ShowServerConsoleCheck.IsChecked == true;
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        File.WriteAllText(configPath, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static int ParsePort(string value, int fallback) => int.TryParse(value, out var p) && p is >= 1 and <= 65535 ? p : fallback;

    private void ChooseServer_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog { Description = "Choose the Palworld dedicated server folder (contains PalServer.exe)", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
        var exe = FindServerExe(dialog.SelectedPath);
        if (exe is null) { MessageBox.Show("PalServer.exe was not found in that folder or its immediate subfolders. Choose the PalServer installation folder.", "Server not found", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        ServerPathBox.Text = Path.GetDirectoryName(exe)!; ImportExistingIdentity(); ImportBatchDefaults(); SaveConfig(); RefreshServerState(); UpdatePreview();
    }

    private void ImportExistingIdentity()
    {
        if (!File.Exists(SettingsPath)) return;
        try
        {
            var existing = PalIni.Parse(File.ReadAllText(SettingsPath)); var wasLoading = loading; loading = true;
            if (existing.TryGetValue("ServerName", out var name)) ServerNameBox.Text = PalIni.Unquote(name);
            if (existing.TryGetValue("ServerPassword", out var password)) SetPassword(PalIni.Unquote(password));
            if (existing.TryGetValue("AdminPassword", out var adminPassword)) SetAdminPassword(PalIni.Unquote(adminPassword));
            if (existing.TryGetValue("ServerPlayerMaxNum", out var players)) PlayersBox.Text = players;
            loading = wasLoading;
        }
        catch { }
    }

    private void ImportBatchDefaults()
    {
        try
        {
            var batch = Directory.EnumerateFiles(ServerPathBox.Text, "*.bat", SearchOption.TopDirectoryOnly).FirstOrDefault(); if (batch is null) return; var text = File.ReadAllText(batch);
            var game = System.Text.RegularExpressions.Regex.Match(text, @"(?i)-port=(\d+)"); var query = System.Text.RegularExpressions.Regex.Match(text, @"(?i)-queryport=(\d+)");
            if (game.Success) GamePortBox.Text = game.Groups[1].Value; if (query.Success) QueryPortBox.Text = query.Groups[1].Value;
            if (text.Contains("goto", StringComparison.OrdinalIgnoreCase) || text.Contains("start /wait", StringComparison.OrdinalIgnoreCase)) AutoRestartCheck.IsChecked = true;
            PathHint.Text = $"Imported startup defaults from {Path.GetFileName(batch)}. Review them before starting.";
        }
        catch { }
    }

    private static string? FindServerExe(string root)
    {
        var direct = Path.Combine(root, "PalServer.exe"); if (File.Exists(direct)) return direct;
        try { return Directory.EnumerateFiles(root, "PalServer.exe", SearchOption.AllDirectories).FirstOrDefault(); } catch { return null; }
    }

    private string ExePath => Path.Combine(ServerPathBox.Text, "PalServer.exe");
    private string SettingsPath => Path.Combine(ServerPathBox.Text, "Pal", "Saved", "Config", "WindowsServer", "PalWorldSettings.ini");
    private string PaksPath => Path.Combine(ServerPathBox.Text, "Pal", "Content", "Paks");
    private string BinariesPath => Path.Combine(ServerPathBox.Text, "Pal", "Binaries", "Win64");
    private string Ue4ssModsPath => Path.Combine(BinariesPath, "Mods");

    private List<string> BuildArguments()
    {
        var args = new List<string> { $"-port={ParsePort(GamePortBox.Text, 8211)}", $"-queryport={ParsePort(QueryPortBox.Text, 27015)}", $"-players={Math.Clamp(int.TryParse(PlayersBox.Text, out var p) ? p : 32, 1, 32)}" };
        if (PublicLobbyCheck.IsChecked == true) args.Add("-publiclobby");
        if (ManualIpCheck.IsChecked == true && !string.IsNullOrWhiteSpace(PublicIpBox.Text)) args.Add($"-publicip={PublicIpBox.Text.Trim()}");
        if (PublicLobbyCheck.IsChecked == true) args.Add($"-publicport={ParsePort(GamePortBox.Text, 8211)}");
        if (PerfCheck.IsChecked == true) args.AddRange(["-useperfthreads", "-NoAsyncLoadingThread", "-UseMultithreadForDS"]);
        args.Add(JsonLogCheck.IsChecked == true ? "-logformat=json" : "-logformat=text");
        if (!string.IsNullOrWhiteSpace(ExtraArgsBox.Text)) args.Add(ExtraArgsBox.Text.Trim());
        return args;
    }

    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ExePath)) { MessageBox.Show("Choose a valid server folder first.", "PalServer.exe not found", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (CheckUpdatesCheck.IsChecked == true && restartCancellation is null)
        {
            var updates = new UpdateWindow(ServerPathBox.Text, config) { Owner = this, LaunchMode = true }; var proceed = updates.ShowDialog() == true; SaveConfig(); if (!proceed) return;
        }
        if (!ValidateInputs()) return;
        if (!PortsAreAvailable()) return;
        SaveConfig();
        if (!SaveIdentitySettings()) return;
        restartCancellation?.Cancel(); restartCancellation = null; CancelRestartButton.Visibility = Visibility.Collapsed; manualStop = false;
        try
        {
            serverProcess = Process.Start(new ProcessStartInfo { FileName = ExePath, Arguments = string.Join(' ', BuildArguments()), WorkingDirectory = ServerPathBox.Text, UseShellExecute = false, CreateNoWindow = ShowServerConsoleCheck.IsChecked != true, WindowStyle = ShowServerConsoleCheck.IsChecked == true ? ProcessWindowStyle.Normal : ProcessWindowStyle.Hidden });
            if (serverProcess is null) throw new InvalidOperationException("Windows did not start the server process.");
            serverProcess.EnableRaisingEvents = true; serverProcess.Exited += ServerProcess_Exited;
            RefreshServerState();
            _ = UpdatePublicEndpointAsync();
        }
        catch (Exception ex) { MessageBox.Show("The server could not start.\n\n" + ex.Message, "Start failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private bool PortsAreAvailable()
    {
        try
        {
            var used = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Select(x => x.Port).ToHashSet(); var game = int.Parse(GamePortBox.Text); var query = int.Parse(QueryPortBox.Text);
            var conflicts = new List<int>(); if (used.Contains(game)) conflicts.Add(game); if (used.Contains(query)) conflicts.Add(query);
            if (conflicts.Count == 0) return true;
            MessageBox.Show($"UDP port {string.Join(" and ", conflicts)} {(conflicts.Count == 1 ? "is" : "are")} already in use. Another game server or service may own the port.\n\nPalLaunch did not start PalServer. Change the conflicting port, or stop the other service first.", "Port already in use", MessageBoxButton.OK, MessageBoxImage.Warning); return false;
        }
        catch { return true; }
    }

    private async void ServerProcess_Exited(object? sender, EventArgs e)
    {
        var exited = sender as Process; var crashed = false; try { crashed = exited?.ExitCode != 0; } catch { }
        await Dispatcher.InvokeAsync(RefreshServerState); var shouldRestart = await Dispatcher.InvokeAsync(() => AutoRestartCheck.IsChecked == true); if (manualStop || appClosing || !shouldRestart || !crashed) return;
        var delay = await Dispatcher.InvokeAsync(() => int.TryParse(RestartDelayBox.Text, out var seconds) ? Math.Clamp(seconds, 10, 600) : 30); restartCancellation = new();
        await Dispatcher.InvokeAsync(() => { StatusText.Text = $"● Server crashed — restart in {delay}s"; CancelRestartButton.Visibility = Visibility.Visible; ServerInputsPanel.IsEnabled = false; StartupInputsPanel.IsEnabled = false; });
        try { await Task.Delay(TimeSpan.FromSeconds(delay), restartCancellation.Token); } catch (TaskCanceledException) { return; }
        if (manualStop || appClosing) return; await Dispatcher.InvokeAsync(() => { CancelRestartButton.Visibility = Visibility.Collapsed; StatusText.Text = "● Restarting server…"; Start_Click(this, new RoutedEventArgs()); });
    }

    private bool SaveIdentitySettings()
    {
        if (!File.Exists(SettingsPath)) { MessageBox.Show("PalWorldSettings.ini is not ready. Start PalServer.exe once, stop it, then copy DefaultPalWorldSettings.ini into Pal\\Saved\\Config\\WindowsServer. PalLaunch will then set the name and password safely.", "One-time server setup", MessageBoxButton.OK, MessageBoxImage.Information); return false; }
        try
        {
            var current = File.ReadAllText(SettingsPath); var changes = new Dictionary<string, string> { ["ServerName"] = PalIni.Quote(ServerNameBox.Text.Trim()), ["ServerPassword"] = PalIni.Quote(GetPassword()), ["AdminPassword"] = PalIni.Quote(GetAdminPassword()), ["ServerPlayerMaxNum"] = Math.Clamp(int.TryParse(PlayersBox.Text, out var p) ? p : 32, 1, 32).ToString() };
            var updated = PalIni.Update(current, changes); if (updated == current) return true;
            var backups = Path.Combine(Path.GetDirectoryName(SettingsPath)!, "PalLaunch Backups"); Directory.CreateDirectory(backups); File.Copy(SettingsPath, Path.Combine(backups, $"PalWorldSettings.before-launch.{DateTime.Now:yyyyMMdd-HHmmss}.ini"));
            var temp = SettingsPath + ".pallaunch.tmp"; File.WriteAllText(temp, updated); File.Move(temp, SettingsPath, true); return true;
        }
        catch (Exception ex) { MessageBox.Show("The server was not started because its name/password could not be saved safely.\n\n" + ex.Message, "Settings save failed", MessageBoxButton.OK, MessageBoxImage.Error); return false; }
    }

    private bool ValidateInputs()
    {
        if (!int.TryParse(GamePortBox.Text, out var gp) || gp is < 1 or > 65535 || !int.TryParse(QueryPortBox.Text, out var qp) || qp is < 1 or > 65535)
        { MessageBox.Show("Ports must be whole numbers from 1 to 65535.", "Check ports", MessageBoxButton.OK, MessageBoxImage.Information); return false; }
        if (gp == qp) { MessageBox.Show("The game port and Steam query port must be different.", "Check ports", MessageBoxButton.OK, MessageBoxImage.Information); return false; }
        if (!int.TryParse(PlayersBox.Text, out var players) || players is < 1 or > 32) { MessageBox.Show("Maximum players must be from 1 to 32.", "Check players", MessageBoxButton.OK, MessageBoxImage.Information); return false; }
        try { if (File.Exists(SettingsPath) && PalIni.Parse(File.ReadAllText(SettingsPath)).TryGetValue("RESTAPIEnabled", out var rest) && rest.Equals("True", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(GetAdminPassword())) { MessageBox.Show("The REST API is enabled, but the administrator password is empty. Enter a strong administrator password so Save world, player monitoring, and Stop safely can authenticate after this launch.", "Administrator password required", MessageBoxButton.OK, MessageBoxImage.Warning); return false; } } catch { }
        return true;
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (serverProcess is null || serverProcess.HasExited) return;
        await RefreshPlayerStatusAsync(); var playerWarning = currentPlayerCount is > 0 ? $"\n\nWARNING: {currentPlayerCount} player(s) are currently connected." : currentPlayerCount == 0 ? "\n\nNo players are currently connected." : "\n\nPlayer count could not be confirmed.";
        var answer = MessageBox.Show("PalLaunch will save the world, notify players, and ask Palworld to shut down in 10 seconds." + playerWarning + "\n\nContinue?", "Stop server safely", MessageBoxButton.YesNo, currentPlayerCount is > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        StopButton.IsEnabled = false; SaveWorldButton.IsEnabled = false; StatusText.Text = "● Saving world…";
        var save = await CallServerApiAsync("save");
        if (!save.Success) { manualStop = false; OfferEmergencyStop(save.Error!); RefreshServerState(); return; }
        manualStop = true; StatusText.Text = "● Safe shutdown in 10 seconds…";
        var shutdown = await CallServerApiAsync("shutdown", new { waittime = 10, message = "Server shutting down safely in 10 seconds." });
        if (!shutdown.Success) { manualStop = false; MessageBox.Show("The world was saved, but Palworld rejected the shutdown request.\n\n" + shutdown.Error, "Shutdown not scheduled", MessageBoxButton.OK, MessageBoxImage.Warning); RefreshServerState(); return; }
    }

    private async void SaveWorld_Click(object sender, RoutedEventArgs e)
    {
        SaveWorldButton.IsEnabled = false; StatusText.Text = "● Saving world…"; var result = await CallServerApiAsync("save");
        if (result.Success) { StatusText.Text = "● World saved"; MessageBox.Show("Palworld confirmed that the world was saved.", "World saved", MessageBoxButton.OK, MessageBoxImage.Information); }
        else ShowManagementSetup(result.Error!); RefreshServerState();
    }

    private async Task<(bool Success, string? Error)> CallServerApiAsync(string action, object? body = null)
    {
        try
        {
            if (!File.Exists(SettingsPath)) return (false, "PalWorldSettings.ini was not found."); var settings = PalIni.Parse(File.ReadAllText(SettingsPath));
            if (!settings.TryGetValue("RESTAPIEnabled", out var enabled) || !enabled.Equals("True", StringComparison.OrdinalIgnoreCase)) return (false, "The Palworld REST API is disabled.");
            if (!settings.TryGetValue("AdminPassword", out var rawPassword) || string.IsNullOrWhiteSpace(PalIni.Unquote(rawPassword))) return (false, "AdminPassword is empty.");
            var port = settings.TryGetValue("RESTAPIPort", out var rawPort) && int.TryParse(rawPort, out var parsed) ? parsed : 8212; var password = PalIni.Unquote(rawPassword);
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/v1/api/"), Timeout = TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("admin:" + password)));
            HttpContent? content = body is null ? null : new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json"); var response = await client.PostAsync(action, content);
            if (response.IsSuccessStatusCode) return (true, null); return (false, $"Palworld returned {(int)response.StatusCode} {response.ReasonPhrase}.");
        }
        catch (HttpRequestException) { return (false, "PalLaunch could not reach Palworld's local management API."); }
        catch (TaskCanceledException) { return (false, "Palworld's management API did not respond in time."); }
        catch (Exception ex) { return (false, ex.Message); }
    }

    private (Uri? Uri, string? Password, string? Error) GetApiConnection(string action)
    {
        if (!File.Exists(SettingsPath)) return (null, null, "PalWorldSettings.ini was not found");
        var settings = PalIni.Parse(File.ReadAllText(SettingsPath));
        if (!settings.TryGetValue("RESTAPIEnabled", out var enabled) || !enabled.Equals("True", StringComparison.OrdinalIgnoreCase)) return (null, null, "REST API is disabled");
        if (!settings.TryGetValue("AdminPassword", out var raw) || string.IsNullOrWhiteSpace(PalIni.Unquote(raw))) return (null, null, "AdminPassword is empty");
        var port = settings.TryGetValue("RESTAPIPort", out var rawPort) && int.TryParse(rawPort, out var parsed) ? parsed : 8212;
        return (new Uri($"http://127.0.0.1:{port}/v1/api/{action}"), PalIni.Unquote(raw), null);
    }

    private async Task<(bool Success, string? Json, string? Error)> GetServerApiAsync(string action)
    {
        try
        {
            var connection = GetApiConnection(action); if (connection.Uri is null) return (false, null, connection.Error);
            using var request = new HttpRequestMessage(HttpMethod.Get, connection.Uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("admin:" + connection.Password)));
            using var response = await LocalApiClient.SendAsync(request); if (!response.IsSuccessStatusCode) return (false, null, $"HTTP {(int)response.StatusCode}");
            return (true, await response.Content.ReadAsStringAsync(), null);
        }
        catch (HttpRequestException) { return (false, null, "API unavailable"); }
        catch (TaskCanceledException) { return (false, null, "API timeout"); }
        catch (Exception ex) { return (false, null, ex.Message); }
    }

    private async Task RefreshPlayerStatusAsync()
    {
        if (playerRefreshRunning || !Process.GetProcessesByName("PalServer").Any()) return; playerRefreshRunning = true;
        try
        {
            var result = await GetServerApiAsync("metrics");
            if (!result.Success) { currentPlayerCount = null; maximumPlayerCount = null; PlayerStatusText.Text = "Players: unavailable"; PlayerStatusText.ToolTip = result.Error + ". Enable the local REST API for player status."; return; }
            using var doc = JsonDocument.Parse(result.Json!); var root = doc.RootElement;
            currentPlayerCount = root.TryGetProperty("currentplayernum", out var current) ? current.GetInt32() : null;
            maximumPlayerCount = root.TryGetProperty("maxplayernum", out var max) ? max.GetInt32() : null;
            var fps = root.TryGetProperty("serverfps", out var f) ? f.GetInt32() : 0;
            PlayerStatusText.Text = $"Players: {currentPlayerCount?.ToString() ?? "?"}/{maximumPlayerCount?.ToString() ?? "?"}" + (fps > 0 ? $" • {fps} FPS" : "");
            PlayerStatusText.ToolTip = "Updated " + DateTime.Now.ToShortTimeString() + ". Player status refreshes only when requested.";
        }
        finally { playerRefreshRunning = false; }
    }

    private async void RefreshPlayers_Click(object sender, RoutedEventArgs e) { PlayerStatusText.Text = "Players: checking…"; await RefreshPlayerStatusAsync(); }

    private async void ViewPlayers_Click(object sender, RoutedEventArgs e)
    {
        var result = await GetServerApiAsync("players");
        if (!result.Success) { MessageBox.Show("Player details are unavailable. " + result.Error + "\n\nEnable RESTAPIEnabled and configure AdminPassword in World settings.", "Players unavailable"); return; }
        try
        {
            using var doc = JsonDocument.Parse(result.Json!); var players = doc.RootElement.GetProperty("players");
            if (players.GetArrayLength() == 0) { MessageBox.Show("No players are currently connected.", "Connected players"); return; }
            var lines = players.EnumerateArray().Select(p => { var name = p.TryGetProperty("name", out var n) ? n.GetString() : "Unknown"; var level = p.TryGetProperty("level", out var l) ? l.GetInt32() : 0; var ping = p.TryGetProperty("ping", out var g) ? g.GetDouble() : 0; return $"• {name} — level {level}, {ping:0} ms"; });
            MessageBox.Show($"{players.GetArrayLength()} connected player(s):\n\n" + string.Join("\n", lines), "Connected players", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show("Palworld returned player data in an unexpected format.\n\n" + ex.Message, "Player list error"); }
    }

    private void ShowManagementSetup(string detail)
    {
        MessageBox.Show("Safe server controls are not ready yet. No shutdown or forced close was attempted.\n\n" + detail + "\n\nStop this session from inside Palworld by using /Save and then /Shutdown 10 Server shutting down. Before the next launch, open World settings and set:\n\n• AdminPassword: a strong private password\n• RESTAPIEnabled: True\n• RESTAPIPort: 8212 (or another unused local port)\n\nSave the settings and restart PalServer. Do not forward the REST API port through your router; it is intended for local/LAN administration.", "Enable safe controls", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OfferEmergencyStop(string detail)
    {
        var answer = MessageBox.Show("Palworld did not accept the safe save/shutdown request.\n\n" + detail + "\n\nThe running server may have started before the administrator password was configured. Password and REST changes require a PalServer restart.\n\nChoose Yes ONLY to force-stop PalServer without a confirmed save. Choose No to leave it running. If possible, wait for an automatic world save before forcing it closed.", "Safe shutdown unavailable — force stop?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes || serverProcess is null || serverProcess.HasExited) return;
        try { manualStop = true; serverProcess.Kill(entireProcessTree: true); serverProcess.WaitForExit(10000); StatusText.Text = "● Server force-stopped — save was not confirmed"; }
        catch (Exception ex) { manualStop = false; MessageBox.Show("PalLaunch could not force-stop the process.\n\n" + ex.Message + "\n\nClose the PalServer console window or end PalServer.exe in Task Manager.", "Force stop failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void RefreshServerState()
    {
        var detected = Process.GetProcessesByName("PalServer");
        if (serverProcess is null || serverProcess.HasExited)
        {
            serverProcess = detected.FirstOrDefault(p => { try { return string.Equals(p.MainModule?.FileName, ExePath, StringComparison.OrdinalIgnoreCase); } catch { return detected.Length == 1; } });
            if (serverProcess is not null) { try { serverProcess.EnableRaisingEvents = true; serverProcess.Exited -= ServerProcess_Exited; serverProcess.Exited += ServerProcess_Exited; } catch { } }
        }
        var running = serverProcess is { HasExited: false } || detected.Any();
        StatusText.Text = running ? "● Server running" : "● Server stopped"; StatusText.Foreground = running ? System.Windows.Media.Brushes.LightGreen : System.Windows.Media.Brushes.LightGray;
        StartButton.IsEnabled = !running && File.Exists(ExePath); StopButton.IsEnabled = serverProcess is { HasExited: false }; SaveWorldButton.IsEnabled = serverProcess is { HasExited: false };
        if (restartCancellation is null) { ServerInputsPanel.IsEnabled = !running; StartupInputsPanel.IsEnabled = !running; }
        PublicEndpointPanel.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        if (running && currentPlayerCount is null) PlayerStatusText.Text = "Players: click Refresh";
        else if (!running) { currentPlayerCount = null; maximumPlayerCount = null; PlayerStatusText.Text = "Players: —"; }
        PathHint.Text = File.Exists(ExePath) ? (File.Exists(SettingsPath) ? "Existing server detected. Your world and settings will be used in place." : "Server found. Start it once if the WindowsServer settings folder has not been created yet.") : "Choose the folder that contains PalServer.exe. Existing worlds stay exactly where they are.";
        if (File.Exists(ExePath) && !running)
        {
            var pakCount = Directory.Exists(PaksPath) ? Directory.EnumerateFiles(PaksPath, "*.pak").Count() : 0;
            var workshopCount = Directory.Exists(Path.Combine(ServerPathBox.Text, "Mods", "Workshop")) ? Directory.EnumerateFiles(Path.Combine(ServerPathBox.Text, "Mods", "Workshop"), "Info.json", SearchOption.AllDirectories).Count() : 0;
            var ue4ss = File.Exists(Path.Combine(BinariesPath, "UE4SS.dll")) || File.Exists(Path.Combine(BinariesPath, "xinput1_3.dll")) || File.Exists(Path.Combine(BinariesPath, "dwmapi.dll"));
            ModsStatusText.Text = $"Workshop mods: {workshopCount}  •  Legacy Paks: {pakCount}  •  UE4SS: {(ue4ss ? "detected" : "not detected")}";
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ExePath)) { MessageBox.Show("Choose your server folder first.", "Server needed"); return; }
        var window = new SettingsWindow(SettingsPath, Path.Combine(ServerPathBox.Text, "DefaultPalWorldSettings.ini")) { Owner = this }; window.ShowDialog();
    }

    private void Workshop_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ExePath)) { MessageBox.Show("Choose your server folder first.", "Server needed"); return; }
        new WorkshopWindow(ServerPathBox.Text) { Owner = this }.ShowDialog(); RefreshServerState();
    }

    private void OpenUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ExePath)) { MessageBox.Show("Choose your server folder first.", "Server needed"); return; }
        if (Process.GetProcessesByName("PalServer").Any()) { MessageBox.Show("Stop PalServer before checking or applying updates.", "Server is running", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        new UpdateWindow(ServerPathBox.Text, config) { Owner = this }.ShowDialog(); SaveConfig();
    }

    private void OpenPaks_Click(object sender, RoutedEventArgs e) => OpenFolder(PaksPath, true);
    private void OpenUe4ss_Click(object sender, RoutedEventArgs e) => OpenFolder(Ue4ssModsPath, false);
    private void OpenFolder(string path, bool create)
    {
        if (!File.Exists(ExePath)) { MessageBox.Show("Choose your server folder first.", "Server needed"); return; }
        if (!Directory.Exists(path)) { if (!create) { MessageBox.Show("The UE4SS Mods folder does not exist. Install a Palworld-compatible UE4SS build first, then PalLaunch can manage its mod folder.", "UE4SS not installed"); return; } Directory.CreateDirectory(path); }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private void InstallMods_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ExePath)) { MessageBox.Show("Choose your server folder first.", "Server needed"); return; }
        var dialog = new OpenFileDialog { Title = "Choose mod files (.pak, .utoc, .ucas)", Filter = "Palworld mod files|*.pak;*.utoc;*.ucas|All files|*.*", Multiselect = true };
        if (dialog.ShowDialog() != true) return;
        Directory.CreateDirectory(PaksPath);
        try { foreach (var file in dialog.FileNames) File.Copy(file, Path.Combine(PaksPath, Path.GetFileName(file)), false); MessageBox.Show($"Installed {dialog.FileNames.Length} file(s). A backup was not needed because existing files are never overwritten.", "Mods installed"); RefreshServerState(); }
        catch (IOException) { MessageBox.Show("A file with the same name already exists. PalLaunch did not overwrite it. Remove or rename it manually if you intend to replace that mod.", "File already exists"); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Install failed"); }
    }

    private void Ue4ssHelp_Click(object sender, RoutedEventArgs e) => MessageBox.Show("UE4SS support is detection-first for safety.\n\n1. Download a UE4SS build explicitly marked compatible with your current Palworld server version by the mod author.\n2. Back up the server.\n3. Follow that build's installation instructions for Pal\\Binaries\\Win64.\n4. Restart PalLaunch; it will detect UE4SS and enable the Mods-folder shortcut.\n\nPalLaunch deliberately does not auto-download UE4SS: Palworld updates can break injectors, and different mods may require different forks or versions.", "UE4SS setup & safety", MessageBoxButton.OK, MessageBoxImage.Information);

    private void ManualIp_Changed(object sender, RoutedEventArgs e) { if (PublicIpBox is null) return; PublicIpBox.IsEnabled = ManualIpCheck.IsChecked == true; Input_Changed(sender, e); }
    private void Password_Changed(object sender, RoutedEventArgs e) => Input_Changed(sender, e);
    private string GetPassword() => ShowPasswordCheck.IsChecked == true ? VisiblePasswordBox.Text : PasswordBox.Password;
    private void SetPassword(string value) { PasswordBox.Password = value; VisiblePasswordBox.Text = value; }
    private void ShowPassword_Changed(object sender, RoutedEventArgs e)
    {
        if (VisiblePasswordBox is null || PasswordBox is null) return;
        if (ShowPasswordCheck.IsChecked == true) { VisiblePasswordBox.Text = PasswordBox.Password; VisiblePasswordBox.Visibility = Visibility.Visible; PasswordBox.Visibility = Visibility.Collapsed; VisiblePasswordBox.Focus(); VisiblePasswordBox.CaretIndex = VisiblePasswordBox.Text.Length; }
        else { PasswordBox.Password = VisiblePasswordBox.Text; PasswordBox.Visibility = Visibility.Visible; VisiblePasswordBox.Visibility = Visibility.Collapsed; PasswordBox.Focus(); }
    }
    private void VisiblePassword_Changed(object sender, TextChangedEventArgs e) { if (loading || ShowPasswordCheck.IsChecked != true) return; config.Password = VisiblePasswordBox.Text; Input_Changed(sender, e); }
    private string GetAdminPassword() => ShowAdminPasswordCheck.IsChecked == true ? VisibleAdminPasswordBox.Text : AdminPasswordBox.Password;
    private void SetAdminPassword(string value) { AdminPasswordBox.Password = value; VisibleAdminPasswordBox.Text = value; }
    private void AdminPassword_Changed(object sender, RoutedEventArgs e) => Input_Changed(sender, e);
    private void ShowAdminPassword_Changed(object sender, RoutedEventArgs e)
    {
        if (VisibleAdminPasswordBox is null || AdminPasswordBox is null) return;
        if (ShowAdminPasswordCheck.IsChecked == true) { VisibleAdminPasswordBox.Text = AdminPasswordBox.Password; VisibleAdminPasswordBox.Visibility = Visibility.Visible; AdminPasswordBox.Visibility = Visibility.Collapsed; VisibleAdminPasswordBox.Focus(); VisibleAdminPasswordBox.CaretIndex = VisibleAdminPasswordBox.Text.Length; }
        else { AdminPasswordBox.Password = VisibleAdminPasswordBox.Text; AdminPasswordBox.Visibility = Visibility.Visible; VisibleAdminPasswordBox.Visibility = Visibility.Collapsed; AdminPasswordBox.Focus(); }
    }
    private void VisibleAdminPassword_Changed(object sender, TextChangedEventArgs e) { if (loading || ShowAdminPasswordCheck.IsChecked != true) return; config.AdminPassword = VisibleAdminPasswordBox.Text; Input_Changed(sender, e); }
    private void Input_Changed(object sender, RoutedEventArgs e) { if (loading || CommandPreview is null) return; if (restartCancellation is not null) CancelPendingRestart("Restart canceled because startup settings changed."); SaveConfig(); UpdatePreview(); }
    private void CancelRestart_Click(object sender, RoutedEventArgs e) => CancelPendingRestart("Automatic restart canceled.");
    private void CancelPendingRestart(string status) { restartCancellation?.Cancel(); restartCancellation?.Dispose(); restartCancellation = null; CancelRestartButton.Visibility = Visibility.Collapsed; StatusText.Text = "● " + status; ServerInputsPanel.IsEnabled = true; StartupInputsPanel.IsEnabled = true; StartButton.IsEnabled = File.Exists(ExePath); }
    private async Task UpdatePublicEndpointAsync()
    {
        PublicEndpointText.Text = "Finding public address…";
        try { if (ManualIpCheck.IsChecked == true && !string.IsNullOrWhiteSpace(PublicIpBox.Text)) detectedPublicIp = PublicIpBox.Text.Trim(); else { using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) }; detectedPublicIp = (await client.GetStringAsync("https://api.ipify.org")).Trim(); } PublicEndpointText.Text = $"Public: {detectedPublicIp}:{ParsePort(GamePortBox.Text, 8211)}"; }
        catch { PublicEndpointText.Text = $"Public IP unavailable • Game port {ParsePort(GamePortBox.Text, 8211)}"; }
    }
    private void CopyEndpoint_Click(object sender, RoutedEventArgs e) { if (string.IsNullOrWhiteSpace(detectedPublicIp)) { MessageBox.Show("The public IP could not be detected. You can enter it manually under startup options.", "Address unavailable"); return; } Clipboard.SetText($"{detectedPublicIp}:{ParsePort(GamePortBox.Text, 8211)}"); StatusText.Text = "● Address copied"; }
    private void UpdatePreview() { if (CommandPreview is null) return; var text = File.Exists(ExePath) ? "PalServer.exe " + string.Join(' ', BuildArguments()) + "  |  Name/password saved to PalWorldSettings.ini" : "Choose a server folder to begin."; CommandPreview.Text = text; CommandPreview.ToolTip = text; }
    protected override void OnClosed(EventArgs e) { appClosing = true; base.OnClosed(e); }
}

public sealed class LauncherConfig
{
    public string ServerPath { get; set; } = ""; public string ServerName { get; set; } = "My Palworld Server"; public string Password { get; set; } = "";
    public int GamePort { get; set; } = 8211; public int QueryPort { get; set; } = 27015; public int Players { get; set; } = 32;
    public bool PublicLobby { get; set; } public bool LegacyPerf { get; set; } public bool JsonLogs { get; set; } public bool ManualIp { get; set; }
    public bool AutoRestart { get; set; }
    public int RestartDelaySeconds { get; set; } = 30;
    public bool CheckUpdatesBeforeLaunch { get; set; }
    public string SteamCmdPath { get; set; } = "";
    public string WorkshopSourcePath { get; set; } = "";
    public string PublicIp { get; set; } = ""; public string ExtraArgs { get; set; } = "";
    public string AdminPassword { get; set; } = "";
    public bool ShowServerConsole { get; set; }
}

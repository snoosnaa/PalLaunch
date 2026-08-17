using System.Reflection;
using System.Text.Json;
using PalLaunch;

var failures = new List<string>();
void Check(bool condition, string name) { if (!condition) failures.Add(name); else Console.WriteLine("PASS " + name); }

var assembly = typeof(LauncherConfig).Assembly;
var iniType = assembly.GetType("PalLaunch.PalIni", throwOnError: true)!;
var parse = iniType.GetMethod("Parse", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
var update = iniType.GetMethod("Update", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
var quote = iniType.GetMethod("Quote", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
var unquote = iniType.GetMethod("Unquote", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

const string source = "[/Script/Pal.PalGameWorldSettings]\r\nOptionSettings=(ServerName=\"Alpha, Beta\",ServerPassword=\"p,ass\",CrossplayPlatforms=(Steam,Xbox,PS5,Mac),DenyTechnologyList=(\"PALBOX\",\"RepairBench\"),RESTAPIEnabled=True,RESTAPIPort=8212,AdminPassword=\"secret\",FutureSetting=(Nested=(1,2),Enabled=True))\r\n;tail=preserve";
var parsed = (Dictionary<string,string>)parse.Invoke(null, [source])!;
Check(parsed.Count == 8, "parse all top-level settings");
Check(parsed["ServerName"] == "\"Alpha, Beta\"", "preserve comma in quoted name");
Check(parsed["CrossplayPlatforms"] == "(Steam,Xbox,PS5,Mac)", "preserve tuple value");
Check(parsed["FutureSetting"] == "(Nested=(1,2),Enabled=True)", "preserve nested tuple");

var changes = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) { ["RESTAPIPort"]="8312", ["NewSetting"]="False" };
var updated = (string)update.Invoke(null, [source, changes])!;
var reparsed = (Dictionary<string,string>)parse.Invoke(null, [updated])!;
Check(reparsed["RESTAPIPort"] == "8312", "update existing setting");
Check(reparsed["NewSetting"] == "False", "append new setting");
Check(reparsed["CrossplayPlatforms"] == parsed["CrossplayPlatforms"], "retain untouched tuple");
Check(updated.EndsWith(";tail=preserve"), "retain content outside OptionSettings");

var tricky = "a\\b\"c";
var quoted = (string)quote.Invoke(null, [tricky])!;
var unquoted = (string)unquote.Invoke(null, [quoted])!;
Check(unquoted == tricky, "quote/unquote round trip");

var config = new LauncherConfig { ServerPath="D:\\GameServers\\Palworld", GamePort=8211, QueryPort=27016, AdminPassword="test-only-password", ShowServerConsole=false, AutoRestart=true, RestartDelaySeconds=30, CheckUpdatesBeforeLaunch=true };
var roundTrip = JsonSerializer.Deserialize<LauncherConfig>(JsonSerializer.Serialize(config))!;
Check(roundTrip.QueryPort == 27016 && roundTrip.AdminPassword == "test-only-password", "launcher config round trip");
Check(!roundTrip.ShowServerConsole && roundTrip.AutoRestart, "performance/restart flags round trip");

var sourceText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "PalLaunch", "MainWindow.xaml.cs"));
Check(!sourceText.Contains("DispatcherTimer"), "no automatic player polling timer");
Check(sourceText.Contains("CreateNoWindow = ShowServerConsoleCheck.IsChecked != true"), "hidden console launch path present");
Check(sourceText.Contains("RefreshPlayerStatusAsync(); var playerWarning"), "shutdown performs player check");
Check(sourceText.Contains("CallServerApiAsync(\"save\")"), "save endpoint retained");
Check(sourceText.Contains("CallServerApiAsync(\"shutdown\""), "shutdown endpoint retained");

if (failures.Count > 0) { Console.Error.WriteLine("FAILED: " + string.Join(", ", failures)); return 1; }
Console.WriteLine("All regression checks passed.");
return 0;

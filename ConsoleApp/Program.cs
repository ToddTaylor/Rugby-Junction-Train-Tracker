using Services;
using Services.ConsoleClient;
using Services.Models;
using System.Reflection;
using System.Text.Json;

ConsoleOptions options;
try
{
    options = ConsoleOptions.Parse(args);
}
catch (ArgumentException ex)
{
    WriteError(ex.Message);
    return 2;
}

var appVersion = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);
switch (options.Mode)
{
    case ConsoleMode.Help:
        Console.WriteLine(ConsoleOptions.HelpText);
        return 0;
    case ConsoleMode.Version:
        Console.WriteLine(appVersion.ToString(3));
        return 0;
}

// The published program is one exe, which updates itself from the assets site at startup. A build run from
// Visual Studio has its dll beside the exe and never updates.
if (options.Mode == ConsoleMode.Run && !options.NoUpdate && Environment.ProcessPath is { } exePath &&
    !File.Exists(Path.Combine(AppContext.BaseDirectory, "RugbyJunctionTrainTracker.dll")))
{
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd($"RugbyJunctionTrainTracker/{appVersion.ToString(3)}");
    var exitCode = await new SelfUpdater(http, SelfUpdater.DefaultBaseUrl, Console.Out)
        .UpdateAndRelaunchAsync(exePath, appVersion, args);
    if (exitCode.HasValue)
    {
        return exitCode.Value;
    }
}

var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";

// Settings are kept per account, so updates of the program keep them. --settings-dir lets an administrator
// set up the account that runs the program.
var appDataPath = options.SettingsDirectory ?? Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "RugbyJunctionTrainTracker");

// Ensure the directory exists
Directory.CreateDirectory(appDataPath);

string configPath = Path.Combine(appDataPath, $"appsettings.{environment}.json");
string firstRunFlagPath = Path.Combine(appDataPath, "firstrun.flag");

// If firstRunFlagPath is missing, delete all files in appDataPath before loading config
if (!File.Exists(firstRunFlagPath))
{
    try
    {
        var filesToDelete = Directory.GetFiles(appDataPath);
        foreach (var file in filesToDelete)
        {
            try { File.Delete(file); } catch { /* Ignore errors */ }
        }
    }
    catch { /* Ignore errors */ }
}

// The default settings. A build run from Visual Studio has them beside the exe; the published exe has the
// production settings built in.
string ReadBundledSettings()
{
    var bundledConfigPath = Path.Combine(AppContext.BaseDirectory, $"appsettings.{environment}.json");
    if (File.Exists(bundledConfigPath))
    {
        return File.ReadAllText(bundledConfigPath);
    }
    using var stream = Assembly.GetEntryAssembly()?.GetManifestResourceStream($"appsettings.{environment}.json")
        ?? throw new FileNotFoundException($"There are no default settings for the {environment} environment.");
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
}

void WriteError(string message)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.Error.WriteLine(message);
    Console.ResetColor();
}

void SaveSettings(AppSettings appSettings)
{
    var updatedJson = JsonSerializer.Serialize(appSettings, new JsonSerializerOptions { WriteIndented = true });
    File.WriteAllText(configPath, updatedJson);
    File.WriteAllText(firstRunFlagPath, "initialized");
}

void ShowSettingsSummary(AppSettings? appSettings, bool running = true)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("\nCurrent configuration settings:");
    if (appSettings != null)
    {
        Console.WriteLine($"  Log Directory Path: {appSettings.LogDirectoryPath}");
        if (appSettings.Subscribers != null && appSettings.Subscribers.Count > 0)
        {
            foreach (var subscriber in appSettings.Subscribers)
            {
                var keyState = string.IsNullOrWhiteSpace(subscriber.Beacon.DeviceKey) ? "not set" : "set";
                Console.WriteLine($"  Subscriber {subscriber.ID} Beacon ID: {subscriber.Beacon.BeaconID} (device key {keyState})");
            }
        }
        Console.WriteLine($"  Remote restart from the Server Health page: {(appSettings.AllowRemoteCommands ? "allowed" : "off")}");
        if (!string.IsNullOrWhiteSpace(appSettings.RestartAppsCommand))
        {
            Console.WriteLine($"  Restart apps command: {appSettings.RestartAppsCommand}");
        }
    }
    Console.ResetColor();
    if (running)
    {
        Console.WriteLine("\nPress Ctrl+U to update these settings at any time while the application is running.");
        Console.WriteLine("\nPress Ctrl+C to quit.\n");
    }
}

void PromptAndUpdateSettings(AppSettings? appSettings)
{
    if (appSettings != null)
    {
        // Validate LogDirectoryPath
        string logDirInput = string.Empty;
        while (true)
        {
            Console.Write($"Enter Log Directory Path [{appSettings.LogDirectoryPath}]: ");
            logDirInput = Console.ReadLine() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(logDirInput))
            {
                // Use existing value if nothing entered
                logDirInput = appSettings.LogDirectoryPath;
            }
            if (Directory.Exists(logDirInput))
            {
                appSettings.LogDirectoryPath = logDirInput;
                break;
            }
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Invalid directory path. Please enter a valid, existing directory.");
            Console.ResetColor();
        }

        if (appSettings.Subscribers != null && appSettings.Subscribers.Count > 0)
        {
            foreach (var subscriber in appSettings.Subscribers)
            {
                Console.Write($"Enter Beacon ID for Subscriber {subscriber.ID} [{subscriber.Beacon.BeaconID}]: ");
                var beaconIdInput = Console.ReadLine();
                if (!string.IsNullOrWhiteSpace(beaconIdInput))
                {
                    subscriber.Beacon.BeaconID = beaconIdInput;
                }

                // The device key comes from the Server Health page of the site this subscriber sends to.
                var keyState = string.IsNullOrWhiteSpace(subscriber.Beacon.DeviceKey) ? "not set" : "set";
                Console.Write($"Enter device key for Subscriber {subscriber.ID} ({subscriber.ApiSettings.Url}) [{keyState}; Enter keeps it, - clears it]: ");
                var deviceKeyInput = Console.ReadLine()?.Trim();
                if (deviceKeyInput == "-")
                {
                    subscriber.Beacon.DeviceKey = null;
                }
                else if (!string.IsNullOrWhiteSpace(deviceKeyInput))
                {
                    subscriber.Beacon.DeviceKey = deviceKeyInput;
                }
            }
        }

        Console.Write($"Allow reboot and restart apps from the Server Health page? (y/n) [{(appSettings.AllowRemoteCommands ? "y" : "n")}]: ");
        var allowInput = Console.ReadLine()?.Trim();
        if (string.Equals(allowInput, "y", StringComparison.OrdinalIgnoreCase) || string.Equals(allowInput, "yes", StringComparison.OrdinalIgnoreCase))
        {
            appSettings.AllowRemoteCommands = true;
        }
        else if (string.Equals(allowInput, "n", StringComparison.OrdinalIgnoreCase) || string.Equals(allowInput, "no", StringComparison.OrdinalIgnoreCase))
        {
            appSettings.AllowRemoteCommands = false;
        }

        Console.Write($"Restart apps command (full path of the AutoIt exe) [{(string.IsNullOrWhiteSpace(appSettings.RestartAppsCommand) ? "none" : appSettings.RestartAppsCommand)}; Enter keeps it, - clears it]: ");
        var restartAppsInput = Console.ReadLine()?.Trim().Trim('"');
        if (restartAppsInput == "-")
        {
            appSettings.RestartAppsCommand = null;
        }
        else if (!string.IsNullOrWhiteSpace(restartAppsInput))
        {
            if (File.Exists(restartAppsInput))
            {
                appSettings.RestartAppsCommand = restartAppsInput;
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("That file does not exist. The restart apps command was not changed.");
                Console.ResetColor();
            }
        }
    }

    SaveSettings(appSettings!);

    // Show summary after update
    ShowSettingsSummary(appSettings);
}

// Load configuration - prefer user config, fallback to bundled config
AppSettings? appSettings;
if (File.Exists(configPath))
{
    // User has previously configured the app
    var json = File.ReadAllText(configPath);
    var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    appSettings = JsonSerializer.Deserialize<AppSettings>(json, jsonOptions);
}
else
{
    // First time or bundled config
    var json = ReadBundledSettings();
    var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    appSettings = JsonSerializer.Deserialize<AppSettings>(json, jsonOptions);
}

// Load additional Subscriber configs from C:\\TrainTracker\\Subscribers
try
{
    string? optionalSubscribersPath = null;
    if (appSettings != null)
    {
        var type = appSettings.GetType();
        var prop = type.GetProperty("OptionalSubscribersPath");
        if (prop != null)
        {
            optionalSubscribersPath = prop.GetValue(appSettings) as string;
        }
        else
        {
            // Try to get from JSON if not mapped in class
            var json = JsonSerializer.Serialize(appSettings);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("OptionalSubscribersPath", out var pathElement))
            {
                optionalSubscribersPath = pathElement.GetString();
            }
        }
    }

    if (!string.IsNullOrWhiteSpace(optionalSubscribersPath) && Directory.Exists(optionalSubscribersPath))
    {
        var subscriberFiles = Directory.GetFiles(optionalSubscribersPath, "*.json");
        foreach (var file in subscriberFiles)
        {
            try
            {
                var extJson = File.ReadAllText(file);
                using var doc = JsonDocument.Parse(extJson);
                if (doc.RootElement.TryGetProperty("Subscriber", out var subscriberElement))
                {
                    var subscriber = subscriberElement.Deserialize<Services.Models.Subscriber>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (subscriber != null && appSettings != null)
                    {
                        // Avoid duplicate IDs
                        if (!appSettings.Subscribers.Any(s => s.ID == subscriber.ID))
                        {
                            appSettings.Subscribers.Add(subscriber);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"Warning: Failed to load subscriber from {file}: {ex.Message}");
                Console.ResetColor();
            }
        }
    }
}
catch { /* Ignore errors, continue if path doesn't exist or files are invalid */ }

if (appSettings == null)
{
    WriteError("Failed to load application settings.");
    return 1;
}

// Settings saved by an older version list only the programs monitored then.
appSettings.UpdateMonitoredProcesses();

if (options.Mode == ConsoleMode.Configure)
{
    var problems = SettingsConfigurator.Apply(appSettings, options, Console.In, Directory.Exists, File.Exists);
    if (problems.Count > 0)
    {
        foreach (var problem in problems)
        {
            WriteError(problem);
        }
        WriteError("The settings were not changed.");
        return 2;
    }
    SaveSettings(appSettings);
    Console.WriteLine($"Saved the settings in {configPath}.");
    ShowSettingsSummary(appSettings, running: false);
    return 0;
}

// Only prompt and update config on first run
if (!File.Exists(firstRunFlagPath))
{
    // Delete all files in the appDataPath directory (including previous appsettings files)
    try
    {
        var filesToDelete = Directory.GetFiles(appDataPath);
        foreach (var file in filesToDelete)
        {
            try { File.Delete(file); } catch { /* Ignore errors */ }
        }
    }
    catch { /* Ignore errors */ }

    PromptAndUpdateSettings(appSettings);
}
else
{
    // Show summary and instructions even if not first run
    ShowSettingsSummary(appSettings);
}

// Start processing telemetry logs on a background task. It runs for as long as the app does, so if it ever
// ends, say so: otherwise the window stays open while no telemetry is read and no health checks are sent.
_ = Task.Run(() => SoftEOTLogService.ProcessLogs(appSettings)).ContinueWith(task =>
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine(task.IsFaulted
        ? $"[ERROR] Telemetry processing stopped: {task.Exception?.GetBaseException()}"
        : "[ERROR] Telemetry processing stopped.");
    Console.WriteLine("Restart the app. If this happens again, check the settings (Ctrl+U).");
    Console.ResetColor();
}, TaskScheduler.Default);

// Listen for Ctrl+U in the main thread
while (true)
{
    var keyInfo = Console.ReadKey(true);
    if (keyInfo.Key == ConsoleKey.U && keyInfo.Modifiers.HasFlag(ConsoleModifiers.Control))
    {
        Console.WriteLine("\nCtrl+U detected. Update configuration:");
        PromptAndUpdateSettings(appSettings);
    }
}
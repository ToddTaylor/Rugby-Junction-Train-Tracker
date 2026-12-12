using Services.Models;

namespace Services.ConsoleClient
{
    /// <summary>
    /// Applies the settings given with --configure to the ConsoleApp settings.
    /// </summary>
    public static class SettingsConfigurator
    {
        /// <summary>
        /// Changes the settings as the options say and returns a message for each problem. Nothing is changed when
        /// there is a problem. Device keys given without a value are read, one line each, from <paramref name="input"/>.
        /// </summary>
        public static IReadOnlyList<string> Apply(
            AppSettings settings,
            ConsoleOptions options,
            TextReader input,
            Func<string, bool> directoryExists,
            Func<string, bool> fileExists)
        {
            var problems = new List<string>();
            var subscribers = settings.Subscribers ?? new List<Subscriber>();
            var known = string.Join(", ", subscribers.Select(s => s.ID));

            Subscriber? Find(string id)
            {
                var subscriber = subscribers.FirstOrDefault(s => string.Equals(s.ID, id, StringComparison.OrdinalIgnoreCase));
                if (subscriber == null)
                {
                    problems.Add($"There is no subscriber {id}. The subscribers are: {known}.");
                }
                return subscriber;
            }

            if (options.LogDirectory != null && !directoryExists(options.LogDirectory))
            {
                problems.Add($"The log folder {options.LogDirectory} does not exist.");
            }
            if (!string.IsNullOrEmpty(options.RestartAppsCommand) && !fileExists(options.RestartAppsCommand))
            {
                problems.Add($"The restart apps command {options.RestartAppsCommand} does not exist.");
            }

            var beaconIds = new List<(Subscriber Subscriber, string Id)>();
            foreach (var (id, beaconId) in options.BeaconIds)
            {
                var subscriber = Find(id);
                if (subscriber != null)
                {
                    beaconIds.Add((subscriber, beaconId));
                }
            }

            var deviceKeys = new List<(Subscriber Subscriber, string? Key)>();
            foreach (var (id, given) in options.DeviceKeys)
            {
                var key = given;
                if (key == null)
                {
                    var line = input.ReadLine();
                    if (line == null)
                    {
                        problems.Add($"The device key for {id} was to be read from standard input, but there was none.");
                        continue;
                    }
                    key = line.Trim() == "-" ? string.Empty : line.Trim();
                }
                var subscriber = Find(id);
                if (subscriber != null)
                {
                    deviceKeys.Add((subscriber, key.Length == 0 ? null : key));
                }
            }

            if (problems.Count > 0)
            {
                return problems;
            }

            if (options.LogDirectory != null)
            {
                settings.LogDirectoryPath = options.LogDirectory;
            }
            foreach (var (subscriber, beaconId) in beaconIds)
            {
                subscriber.Beacon.BeaconID = beaconId;
            }
            foreach (var (subscriber, key) in deviceKeys)
            {
                subscriber.Beacon.DeviceKey = key;
            }
            if (options.AllowRemoteCommands.HasValue)
            {
                settings.AllowRemoteCommands = options.AllowRemoteCommands.Value;
            }
            if (options.RestartAppsCommand != null)
            {
                settings.RestartAppsCommand = options.RestartAppsCommand.Length == 0 ? null : options.RestartAppsCommand;
            }
            return problems;
        }
    }
}

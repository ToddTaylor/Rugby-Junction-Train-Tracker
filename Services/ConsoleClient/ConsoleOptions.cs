namespace Services.ConsoleClient
{
    /// <summary>
    /// What the ConsoleApp was asked to do on its command line.
    /// </summary>
    public enum ConsoleMode
    {
        /// <summary>Read the telemetry logs, the normal run.</summary>
        Run,

        /// <summary>Save the settings given on the command line and exit, without prompts.</summary>
        Configure,

        /// <summary>Print the version and exit.</summary>
        Version,

        /// <summary>Print the command-line help and exit.</summary>
        Help,
    }

    /// <summary>
    /// The ConsoleApp command line. With no options the app runs as before. --configure saves settings without
    /// prompts, so a build script can set up a beacon PC in one call; the Ctrl+U prompts stay for later changes.
    /// </summary>
    public class ConsoleOptions
    {
        public const string HelpText = """
            Usage:
              RugbyJunctionTrainTracker.exe [--no-update]
              RugbyJunctionTrainTracker.exe --configure [options]
              RugbyJunctionTrainTracker.exe --version

            With no options, checks for an update, then reads the Train SDR and SoftEOT logs and sends
            telemetry. Press Ctrl+U while it runs to change the settings.

            --no-update                     Does not check for an update at startup.
            --configure                     Saves the settings given by the options below and exits.
                                            Settings not given keep their saved values, or the defaults.
              --settings-dir <folder>       Folder that holds the settings. Default: this account's
                                            %LOCALAPPDATA%\RugbyJunctionTrainTracker. An administrator
                                            sets up another account by giving that account's folder.
              --log-dir <folder>            Folder of the Train SDR and SoftEOT logs. It must exist.
              --beacon-id <subscriber>=<id> Beacon ID for the subscriber, for example RugbyJunctionAPI=12.
              --device-key <subscriber>[=<key>]
                                            Device key for the subscriber, from the Server Health page.
                                            Without =<key>, the key is read from the next line of
                                            standard input, so it is not on the command line. - clears it.
              --allow-remote-commands <true|false>
                                            Lets the Server Health page reboot the PC and restart apps.
              --restart-apps-command <path> Program the Restart apps command runs. It must exist. - clears it.
            --version                       Prints the version and exits.
            """;

        public ConsoleMode Mode { get; private set; } = ConsoleMode.Run;
        public bool NoUpdate { get; private set; }
        public string? SettingsDirectory { get; private set; }
        public string? LogDirectory { get; private set; }
        public Dictionary<string, string> BeaconIds { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Device keys by subscriber ID. A null value means the key is read from standard input;
        /// an empty value clears the key.
        /// </summary>
        public Dictionary<string, string?> DeviceKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool? AllowRemoteCommands { get; private set; }

        /// <summary>The restart apps command; an empty value clears it.</summary>
        public string? RestartAppsCommand { get; private set; }

        /// <summary>
        /// Reads the command line. Throws <see cref="ArgumentException"/> with a message for the user when it is not valid.
        /// </summary>
        public static ConsoleOptions Parse(IReadOnlyList<string> args)
        {
            var options = new ConsoleOptions();
            var settingOptionUsed = false;

            for (var i = 0; i < args.Count; i++)
            {
                var name = args[i];
                string Value()
                {
                    if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new ArgumentException($"{name} needs a value.");
                    }
                    return args[++i];
                }

                switch (name.ToLowerInvariant())
                {
                    case "--configure":
                        options.SetMode(ConsoleMode.Configure);
                        break;
                    case "--version":
                        options.SetMode(ConsoleMode.Version);
                        break;
                    case "--help":
                    case "-h":
                    case "/?":
                        options.SetMode(ConsoleMode.Help);
                        break;
                    case "--no-update":
                        options.NoUpdate = true;
                        break;
                    case "--settings-dir":
                        options.SettingsDirectory = Value();
                        settingOptionUsed = true;
                        break;
                    case "--log-dir":
                        options.LogDirectory = Value();
                        settingOptionUsed = true;
                        break;
                    case "--beacon-id":
                        {
                            var (subscriber, id) = SplitPair(name, Value());
                            if (string.IsNullOrWhiteSpace(id))
                            {
                                throw new ArgumentException($"{name} {subscriber} needs a beacon ID, for example {subscriber}=12.");
                            }
                            options.BeaconIds[subscriber] = id.Trim();
                            settingOptionUsed = true;
                            break;
                        }
                    case "--device-key":
                        {
                            var (subscriber, key) = SplitPair(name, Value(), valueRequired: false);
                            options.DeviceKeys[subscriber] = key == null ? null : key.Trim() == "-" ? string.Empty : key.Trim();
                            settingOptionUsed = true;
                            break;
                        }
                    case "--allow-remote-commands":
                        {
                            var value = Value();
                            options.AllowRemoteCommands = value.ToLowerInvariant() switch
                            {
                                "true" or "yes" or "y" => true,
                                "false" or "no" or "n" => false,
                                _ => throw new ArgumentException($"{name} must be true or false, not {value}."),
                            };
                            settingOptionUsed = true;
                            break;
                        }
                    case "--restart-apps-command":
                        {
                            var value = Value().Trim().Trim('"');
                            options.RestartAppsCommand = value == "-" ? string.Empty : value;
                            settingOptionUsed = true;
                            break;
                        }
                    default:
                        throw new ArgumentException($"Unknown option {name}. Run with --help for the options.");
                }
            }

            if (settingOptionUsed && options.Mode != ConsoleMode.Configure)
            {
                throw new ArgumentException("Settings options need --configure.");
            }
            return options;
        }

        private void SetMode(ConsoleMode mode)
        {
            if (Mode != ConsoleMode.Run && Mode != mode)
            {
                throw new ArgumentException("Use only one of --configure, --version, and --help.");
            }
            Mode = mode;
        }

        private static (string Subscriber, string? Value) SplitPair(string name, string text, bool valueRequired = true)
        {
            var index = text.IndexOf('=');
            var subscriber = (index < 0 ? text : text[..index]).Trim();
            if (subscriber.Length == 0)
            {
                throw new ArgumentException($"{name} needs a subscriber ID, for example {name} RugbyJunctionAPI=...");
            }
            if (index < 0 && valueRequired)
            {
                throw new ArgumentException($"{name} {subscriber} needs =<value>.");
            }
            return (subscriber, index < 0 ? null : text[(index + 1)..]);
        }
    }
}

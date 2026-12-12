using System.Diagnostics;
using System.Security.Cryptography;

namespace Services.ConsoleClient
{
    /// <summary>
    /// Startup self-update, as Train SDR does it. The update location holds version.txt and the exe it describes.
    /// When version.txt names a newer version, the exe is downloaded and checked against its SHA-256, the running
    /// exe is renamed to .old and replaced, and the new exe is run with the same command line. The caller exits
    /// with its exit code. Any failure is reported and the installed version carries on.
    /// </summary>
    public class SelfUpdater
    {
        public const string DefaultBaseUrl = "https://assets.rugbyjunction.us/software/consoleapp/";

        /// <summary>Set for the relaunched exe, so it does not check again.</summary>
        public const string RelaunchVariable = "RJTT_RELAUNCHED";

        private const long MaxDownloadBytes = 256L << 20;

        private readonly HttpClient _http;
        private readonly string _baseUrl;
        private readonly TextWriter _output;

        public SelfUpdater(HttpClient http, string baseUrl, TextWriter output)
        {
            _http = http;
            _baseUrl = baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
            _output = output;
        }

        /// <summary>
        /// Updates the exe at <paramref name="exePath"/> if a newer version is published, runs the new exe with
        /// <paramref name="args"/>, and returns its exit code. Returns null when no update was applied.
        /// </summary>
        public async Task<int?> UpdateAndRelaunchAsync(string exePath, Version installed, IReadOnlyList<string> args)
        {
            if (Environment.GetEnvironmentVariable(RelaunchVariable) != null)
            {
                Environment.SetEnvironmentVariable(RelaunchVariable, null);
                return null;
            }

            var newPath = exePath + ".new";
            var oldPath = exePath + ".old";
            ReleaseManifest? release;
            try
            {
                release = ReleaseManifest.Parse(await _http.GetStringAsync(_baseUrl + "version.txt"));
                if (release == null)
                {
                    _output.WriteLine($"{_baseUrl}version.txt has no version or SHA-256. Carrying on with version {installed.ToString(3)}.");
                    return null;
                }
                if (!release.IsNewerThan(installed))
                {
                    _output.WriteLine($"Version {installed.ToString(3)} is current.");
                    return null;
                }

                _output.WriteLine($"Updating from version {installed.ToString(3)} to {release.Version.ToString(3)}.");
                var bytes = await DownloadAsync(_baseUrl + Path.GetFileName(exePath));
                if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != release.Sha256)
                {
                    _output.WriteLine($"The download does not match the SHA-256 in version.txt. Carrying on with version {installed.ToString(3)}.");
                    return null;
                }
                await File.WriteAllBytesAsync(newPath, bytes);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
            {
                _output.WriteLine($"The update check failed ({ex.Message}). Carrying on with version {installed.ToString(3)}.");
                TryDelete(newPath);
                return null;
            }

            // Windows lets a running exe be renamed, but not replaced.
            try
            {
                File.Move(exePath, oldPath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _output.WriteLine($"The running program could not be renamed ({ex.Message}). Carrying on with version {installed.ToString(3)}.");
                TryDelete(newPath);
                return null;
            }
            try
            {
                File.Move(newPath, exePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _output.WriteLine($"The update could not be installed ({ex.Message}). Carrying on with version {installed.ToString(3)}.");
                File.Move(oldPath, exePath, overwrite: true);
                TryDelete(newPath);
                return null;
            }
            _output.WriteLine($"Installed version {release.Version.ToString(3)}. The previous version is saved as {oldPath}.");

            return Relaunch(exePath, args);
        }

        private async Task<byte[]> DownloadAsync(string url)
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxDownloadBytes)
            {
                throw new IOException($"{url} is too large.");
            }
            return await response.Content.ReadAsByteArrayAsync();
        }

        private int? Relaunch(string exePath, IReadOnlyList<string> args)
        {
            var start = new ProcessStartInfo(exePath) { UseShellExecute = false };
            foreach (var arg in args)
            {
                start.ArgumentList.Add(arg);
            }
            start.Environment[RelaunchVariable] = "1";

            // The new process shares this console and handles Ctrl+C itself; this process only waits for it.
            ConsoleCancelEventHandler ignore = (_, e) => e.Cancel = true;
            Console.CancelKeyPress += ignore;
            try
            {
                using var process = Process.Start(start);
                if (process == null)
                {
                    _output.WriteLine("The updated program could not be started.");
                    return 1;
                }
                process.WaitForExit();
                return process.ExitCode;
            }
            catch (Exception ex)
            {
                _output.WriteLine($"The updated program could not be started ({ex.Message}).");
                return 1;
            }
            finally
            {
                Console.CancelKeyPress -= ignore;
            }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch { /* Left for the next update to replace. */ }
        }
    }
}

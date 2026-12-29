using System.Text;

namespace Services
{
    /// <summary>
    /// Reads the lines added to log files that another program is still writing. A line is handed over once its line
    /// ending has been written. A line without one is held until the next read, and handed over then if the file has
    /// not grown, so the last line of a program that writes no final line ending is not lost.
    /// </summary>
    internal sealed class LogTailReader
    {
        private sealed class FileState
        {
            /// <summary>The start of the first line not handed over yet.</summary>
            public long Position;

            /// <summary>The length of the file when an unfinished line was last held back.</summary>
            public long? HeldAtLength;
        }

        private readonly Dictionary<string, FileState> _files = new();

        /// <summary>Forgets every file, so each is read from its start again.</summary>
        public void Reset() => _files.Clear();

        /// <summary>Passes each line added to the file since the last call to <paramref name="onLine"/>.</summary>
        public void ReadNewLines(string path, Action<string> onLine)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

            if (!_files.TryGetValue(path, out var state))
            {
                _files[path] = state = new FileState();
            }

            stream.Seek(state.Position, SeekOrigin.Begin);

            var line = new List<byte>();
            int next;
            while ((next = stream.ReadByte()) != -1)
            {
                if (next != '\n')
                {
                    line.Add((byte)next);
                    continue;
                }

                HandOver(state, line, stream.Position, onLine);
            }

            if (line.Count == 0)
            {
                state.HeldAtLength = null;
                return;
            }

            var length = state.Position + line.Count;
            if (state.HeldAtLength == length)
            {
                HandOver(state, line, length, onLine);
                state.HeldAtLength = null;
            }
            else
            {
                state.HeldAtLength = length;
            }
        }

        private static void HandOver(FileState state, List<byte> line, long nextPosition, Action<string> onLine)
        {
            var text = Encoding.UTF8.GetString(line.ToArray()).TrimStart('\uFEFF').TrimEnd('\r');
            line.Clear();
            state.Position = nextPosition;
            onLine(text);
        }
    }
}

using System.IO.Pipes;
using System.Text;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Startup;

/// <summary>
/// How a second copy of the program talks to the first one: a named pipe that only the same Windows user can open. The message is one short line holding one of
/// the desk's own command words. Nothing in it is run, opened or looked up; a line that is not exactly that is ignored.
/// </summary>
public static class CommandPipe
{
    private const string Prefix = "WALNUTDESK 1 ";
    private const int MaxLine = 64;

    /// <summary>The pipe's name for this product and this Windows session.</summary>
    public static string NameFor(string instanceName) => "WalnutDesk-" + new string(instanceName.Where(char.IsLetterOrDigit).ToArray());

    public static string Encode(DeskCommand command) => Prefix + DeskCommands.ToSwitch(command);

    /// <summary>The command in a line, or None for anything that is not a well-formed message.</summary>
    public static DeskCommand Decode(string? line)
    {
        if (line is null || line.Length > MaxLine || !line.StartsWith(Prefix, StringComparison.Ordinal)) return DeskCommand.None;
        var word = line[Prefix.Length..];
        if (word.Length == 0 || word.Any(c => !(char.IsAsciiLetterLower(c) || c == '-'))) return DeskCommand.None;
        return DeskCommands.FromSwitch(word);
    }

    /// <summary>Sends a command to the desk that is running. Returns false when there is none to hear it.</summary>
    public static bool TrySend(string pipeName, DeskCommand command, TimeSpan timeout)
    {
        if (command == DeskCommand.None) return false;
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect((int)timeout.TotalMilliseconds);
            var bytes = Encoding.UTF8.GetBytes(Encode(command) + "\n");
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Listens for commands from other copies. <paramref name="onCommand"/> is called on a pool thread.</summary>
    public sealed class Server : IDisposable
    {
        private readonly string _pipeName;
        private readonly Action<DeskCommand> _onCommand;
        private readonly ILog _log;
        private readonly CancellationTokenSource _stop = new();
        private Task? _loop;

        public Server(string pipeName, Action<DeskCommand> onCommand, ILog? log = null)
        {
            _pipeName = pipeName;
            _onCommand = onCommand;
            _log = log ?? NullLog.Instance;
        }

        public void Start() => _loop ??= Task.Run(Listen);

        /// <summary>At most this many clients are served at once; the pipe never holds more instances, so a flood of connections cannot use up memory.</summary>
        private const int MaxClients = 8;

        private async Task Listen()
        {
            while (!_stop.IsCancellationRequested)
            {
                NamedPipeServerStream? pipe = null;
                try
                {
                    pipe = new NamedPipeServerStream(_pipeName, PipeDirection.In, MaxClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                    // the client is read on its own, so that the next instance is listening at once and a second client never finds the pipe closed
                    var connected = pipe;
                    pipe = null;
                    _ = Task.Run(() => Serve(connected));
                }
                catch (OperationCanceledException)
                {
                    pipe?.Dispose();
                    break;
                }
                catch (Exception ex)
                {
                    pipe?.Dispose();
                    _log.Warn("pipe", "listen-failed", ("error", ex.Message));
                    try { await Task.Delay(300, _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
                }
            }
        }

        private async Task Serve(NamedPipeServerStream pipe)
        {
            await using (pipe)
            {
                try
                {
                    var line = await ReadLine(pipe, _stop.Token).ConfigureAwait(false);
                    var command = Decode(line);
                    if (command != DeskCommand.None) _onCommand(command);
                    else _log.Debug("pipe", "ignored-line");
                }
                catch (OperationCanceledException) { /* ending */ }
                catch (Exception ex) { _log.Warn("pipe", "read-failed", ("error", ex.Message)); }
            }
        }

        private static async Task<string?> ReadLine(Stream stream, CancellationToken token)
        {
            var buffer = new byte[MaxLine + 8];
            var n = 0;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));    // a client that connects and says nothing must not hold the pipe
            try
            {
                while (n < buffer.Length)
                {
                    var read = await stream.ReadAsync(buffer.AsMemory(n), timeout.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    n += read;
                    if (Array.IndexOf(buffer, (byte)'\n', 0, n) >= 0) break;
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
            var text = Encoding.UTF8.GetString(buffer, 0, n);
            var end = text.IndexOf('\n');
            return (end >= 0 ? text[..end] : text).TrimEnd('\r');
        }

        public void Dispose()
        {
            _stop.Cancel();
            try { _loop?.Wait(1000); } catch (Exception) { /* ending */ }
            _stop.Dispose();
        }
    }
}

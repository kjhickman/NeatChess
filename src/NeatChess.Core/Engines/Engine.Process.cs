using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Threading.Channels;
using ChessLite.Uci;

sealed partial class Engine
{
    sealed class EngineProcess
    {
        static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

        readonly Process _process;
        readonly EngineLog? _log;
        Action<UciMessage>? _heardOnReadingThread;
        readonly Channel<UciMessage> _messages = Channel.CreateUnbounded<UciMessage>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        readonly TaskCompletionSource<ProcessEnd> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly CancellationTokenSource _closing = new();
        int _requested;

        EngineProcess(Process process, EngineTimeouts timeouts, EngineLog? log)
        {
            _process = process;
            _log = log;
            Timeouts = timeouts;
        }

        public EngineTimeouts Timeouts { get; }

        public Task<ProcessEnd> Ended => _ended.Task;

        public bool HasEnded => _ended.Task.IsCompleted;

        public int? ExitCode => HasEnded ? _ended.Task.Result.ExitCode : null;

        public static EngineProcess Start(EngineLaunch launch, EngineTimeouts timeouts, EngineLog? log)
        {
            var info = new ProcessStartInfo(launch.Command, launch.Arguments)
            {
                WorkingDirectory = launch.WorkingDirectory is "" ? Path.GetDirectoryName(launch.Command) ?? "" : launch.WorkingDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = Utf8,
                StandardOutputEncoding = Utf8,
                StandardErrorEncoding = Utf8,
            };
            Process process;
            try
            {
                process = Process.Start(info) ?? throw new EngineException(EngineFailure.CouldNotStart);
            }
            catch (Exception failure) when (failure is Win32Exception or IOException or InvalidOperationException)
            {
                throw new EngineException(EngineFailure.CouldNotStart, inner: failure);
            }

            process.StandardInput.NewLine = "\n";
            return new EngineProcess(process, timeouts, log);
        }

        public void BeginReading(Action<UciMessage>? heardOnReadingThread)
        {
            _heardOnReadingThread = heardOnReadingThread;
            _process.OutputDataReceived += (_, output) => Hear(output.Data);
            _process.ErrorDataReceived += (_, error) => Complain(error.Data);
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
        }

        public void Send(string line)
        {
            Debug.Assert(!line.AsSpan().ContainsAny('\n', '\r'));
            _log?.Append(LineDirection.ToEngine, line);
            try
            {
                _process.StandardInput.WriteLine(line);
            }
            catch (IOException)
            {
            }
        }

        public EngineWait Wait(TimeSpan limit, EngineFailure onTimeout, CancellationToken cancel = default) => new(this, limit, onTimeout, cancel);

        public void Close() => _closing.Cancel();

        public async Task EndAsync(bool quit)
        {
            Volatile.Write(ref _requested, 1);
            if (quit && !HasEnded)
            {
                Send(Uci.Quit);
                await WithinAsync(_ended.Task, Timeouts.Quit).ConfigureAwait(false);
            }

            if (!HasEnded)
            {
                await KillAsync().ConfigureAwait(false);
            }

            if (HasEnded)
            {
                _process.Dispose();
            }
            else
            {
                _ended.TrySetResult(new ProcessEnd(null, Requested: true));
            }
        }

        void Hear(string? line)
        {
            if (line is not null)
            {
                _log?.Append(LineDirection.FromEngine, line);
                if (UciMessage.TryParse(line, out var message))
                {
                    _heardOnReadingThread?.Invoke(message);
                    _messages.Writer.TryWrite(message);
                }

                return;
            }

            _messages.Writer.Complete();
            _ = RecordEndAsync();
        }

        void Complain(string? line)
        {
            if (line is not null)
            {
                _log?.Append(LineDirection.ErrorFromEngine, line);
            }
        }

        async Task RecordEndAsync()
        {
            if (!await WithinAsync(_process.WaitForExitAsync(), Timeouts.Quit).ConfigureAwait(false))
            {
                Kill();
                await WithinAsync(_process.WaitForExitAsync(), Timeouts.Quit).ConfigureAwait(false);
            }

            _ended.TrySetResult(new ProcessEnd(_process.HasExited ? _process.ExitCode : null, Volatile.Read(ref _requested) == 1));
        }

        async Task KillAsync()
        {
            Volatile.Write(ref _requested, 1);
            Kill();
            await WithinAsync(_ended.Task, Timeouts.Quit).ConfigureAwait(false);
        }

        void Kill()
        {
            try
            {
                _process.Kill(entireProcessTree: true);
            }
            catch (Exception failure) when (failure is Win32Exception or AggregateException)
            {
            }
        }

        static async Task<bool> WithinAsync(Task task, TimeSpan limit)
        {
            try
            {
                await task.WaitAsync(limit).ConfigureAwait(false);
                return true;
            }
            catch (TimeoutException)
            {
                return false;
            }
        }

        public sealed class EngineWait : IDisposable
        {
            readonly EngineProcess _owner;
            readonly EngineFailure _onTimeout;
            readonly CancellationToken _cancel;
            readonly CancellationTokenSource _deadline;
            readonly CancellationTokenSource _any;

            public EngineWait(EngineProcess owner, TimeSpan limit, EngineFailure onTimeout, CancellationToken cancel)
            {
                _owner = owner;
                _onTimeout = onTimeout;
                _cancel = cancel;
                _deadline = new CancellationTokenSource(limit);
                _any = CancellationTokenSource.CreateLinkedTokenSource(cancel, owner._closing.Token, _deadline.Token);
            }

            public async Task<UciMessage> ReadAsync()
            {
                if (await TryReadAsync().ConfigureAwait(false) is { } message)
                {
                    return message;
                }

                await _owner.KillAsync().ConfigureAwait(false);
                throw new EngineException(_onTimeout);
            }

            public async Task<UciMessage?> TryReadAsync()
            {
                try
                {
                    return await _owner._messages.Reader.ReadAsync(_any.Token).ConfigureAwait(false);
                }
                catch (ChannelClosedException)
                {
                    var end = await _owner.Ended.ConfigureAwait(false);
                    throw new EngineException(EngineFailure.Exited, end.ExitCode);
                }
                catch (OperationCanceledException) when (_owner._closing.IsCancellationRequested)
                {
                    throw new ObjectDisposedException(nameof(Engine));
                }
                catch (OperationCanceledException) when (_cancel.IsCancellationRequested)
                {
                    throw new OperationCanceledException(_cancel);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
            }

            public bool TryTake([NotNullWhen(true)] out UciMessage? message) => _owner._messages.Reader.TryRead(out message);

            public void Dispose()
            {
                _any.Dispose();
                _deadline.Dispose();
            }
        }
    }

    readonly record struct ProcessEnd(int? ExitCode, bool Requested);
}

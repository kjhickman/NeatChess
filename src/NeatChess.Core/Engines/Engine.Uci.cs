using System.Collections.Immutable;
using System.Globalization;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Uci;

sealed partial class Engine
{
    sealed class UciConversation
    {
        readonly bool _ponders;
        UciOption.Check? _chess960Option;
        bool _chess960;
        Ponder? _ponder;
        volatile Watched? _watched;

        public UciConversation(EngineProcess process, bool ponders, EngineFeed? feed)
        {
            Process = process;
            _ponders = ponders;
            if (feed is not null)
            {
                HeardOnReadingThread = message =>
                {
                    if (_watched is { } watched && message is UciMessage.Info info && watched.HeardOnReadingThread(info) is { } thinking)
                    {
                        feed.Report(thinking);
                    }
                };
            }
        }

        public Action<UciMessage>? HeardOnReadingThread { get; }

        public int MultiPv { get; private set; } = 1;

        EngineProcess Process { get; }

        public async Task<EngineIdentity> HandshakeAsync(CancellationToken cancel)
        {
            using var wait = Process.Wait(Process.Timeouts.Handshake, EngineFailure.NoHandshake, cancel);
            Process.Send(new UciCommand.Uci());
            string? name = null;
            var options = new List<UciOption>();
            while (true)
            {
                switch (await wait.ReadAsync().ConfigureAwait(false))
                {
                    case UciMessage.IdName id:
                        name = id.Name;
                        break;
                    case UciOption option:
                        options.Add(option);
                        break;
                    case UciMessage.UciOk:
                        return new EngineIdentity(name ?? "", options);
                }
            }
        }

        public Task ConfigureAsync(
            IReadOnlyList<UciOption> declared,
            IReadOnlyDictionary<string, string>? values,
            int? lines,
            CancellationToken cancel)
        {
            var multiPv = declared.OfType<UciOption.Spin>().FirstOrDefault(option => option.Matches(UciOptionNames.MultiPv));
            _chess960Option = declared.OfType<UciOption.Check>().FirstOrDefault(option => option.Matches(UciOptionNames.Chess960));
            _chess960 = _chess960Option?.Default ?? false;
            var owned = OwnOptions(values, lines, multiPv);
            var reported = multiPv?.Default ?? 1;
            foreach (var option in declared)
            {
                var text = owned.GetValueOrDefault(option.Name);
                if (text is not null && option.TryAccept(text, out var value))
                {
                    Process.Send(new UciCommand.SetOption(option.Name, value));
                    if (ReferenceEquals(option, multiPv))
                    {
                        reported = long.Parse(value, CultureInfo.InvariantCulture);
                    }
                }
            }

            MultiPv = (int)Math.Clamp(reported, 1, int.MaxValue);
            return BarrierAsync(cancel);
        }

        Dictionary<string, string> OwnOptions(IReadOnlyDictionary<string, string>? values, int? lines, UciOption.Spin? multiPv)
        {
            var owned = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, value) in values ?? ImmutableDictionary<string, string>.Empty)
            {
                owned.TryAdd(name, value);
            }

            owned.Remove(UciOptionNames.Ponder);
            owned.Remove(UciOptionNames.Chess960);
            if (_ponders)
            {
                owned[UciOptionNames.Ponder] = "true";
            }

            if (lines is { } wanted)
            {
                owned.Remove(UciOptionNames.MultiPv);
                owned[UciOptionNames.AnalyseMode] = "true";
                if (multiPv is not null)
                {
                    owned[multiPv.Name] = multiPv.Clamp(wanted).ToString(CultureInfo.InvariantCulture);
                }
            }

            return owned;
        }

        public async Task<EngineMove> SearchAsync(SearchRequest request, CancellationToken stop)
        {
            if (_ponder is Pondering { Line: var pondered } && pondered.Matches(request.Line))
            {
                _ponder = null;
                Process.Send(new UciCommand.PonderHit());
            }
            else
            {
                await StopPonderingAsync().ConfigureAwait(false);
                SendPosition(request.Line);
                await BarrierAsync().ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                _watched = new Watched(request.Line, expectedReply: null, MultiPv);
                Process.Send(request.Limit.ToGo(request.Line.SideToMove));
            }

            var (best, final) = await BestMoveAsync(request.Limit, stop).ConfigureAwait(false);
            if (!request.Searched.Position.TryParseUciMove(best.Move, request.Line.Is960, out var move))
            {
                throw new EngineException(EngineFailure.IllegalMove, engineText: best.Move);
            }

            _ponder = _ponders ? Guess(request, move, best.Ponder) : null;
            return new EngineMove(move, Thinking.From(final));
        }

        public async Task AnalyzeAsync(Line line, CancellationToken stop)
        {
            await StopPonderingAsync().ConfigureAwait(false);
            SendPosition(line);
            await BarrierAsync().ConfigureAwait(false);
            if (stop.IsCancellationRequested)
            {
                return;
            }

            _watched = new Watched(line, expectedReply: null, MultiPv);
            Process.Send(new UciCommand.Go { Infinite = true });
            if (!await MovedOnItsOwnAsync(stop).ConfigureAwait(false))
            {
                await StopAsync().ConfigureAwait(false);
            }
        }

        public async Task PonderAsync(SearchLimit limit)
        {
            if (_ponder is not Guessed { Line: var guessed })
            {
                return;
            }

            _ponder = null;
            SendPosition(guessed);
            await BarrierAsync().ConfigureAwait(false);
            _watched = new Watched(guessed.WithoutLast, Uci.Format(guessed.Moves[^1], guessed.Is960), MultiPv);
            Process.Send(limit.ToGo(guessed.SideToMove, ponder: true));
            _ponder = new Pondering(guessed);
        }

        public async Task StopPonderingAsync()
        {
            var pondering = _ponder is Pondering;
            _ponder = null;
            if (pondering)
            {
                await StopAsync().ConfigureAwait(false);
            }
        }

        static Guessed? Guess(SearchRequest request, Move move, string? reply)
        {
            var after = request.After(move);
            if (reply is null || after.GetOutcome() is not null || !after.Position.TryParseUciMove(reply, request.Line.Is960, out var guess))
            {
                return null;
            }

            after.MakeMove(guess);
            return after.GetOutcome() is null ? new Guessed(request.Line.Then(move, guess)) : null;
        }

        void SendPosition(Line line)
        {
            if (_chess960Option is { } option && line.Is960 != _chess960)
            {
                _chess960 = line.Is960;
                Process.Send(new UciCommand.SetOption(option.Name, _chess960 ? "true" : "false"));
            }

            Process.Send(new UciCommand.Position(line.Start, line.Moves, line.Is960));
        }

        async Task<(UciMessage.BestMove Best, UciMessage.Info? Final)> BestMoveAsync(SearchLimit limit, CancellationToken stop)
        {
            UciMessage.Info? final = null;
            try
            {
                using var thinking = Process.Wait(limit.Budget + Process.Timeouts.SearchGrace, EngineFailure.DidNotStop, stop);
                while (await thinking.TryReadAsync().ConfigureAwait(false) is { } message)
                {
                    if (Note(message, ref final) is { } best)
                    {
                        return (best, final);
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                await StopAsync().ConfigureAwait(false);
                throw;
            }

            return await StopAsync(final).ConfigureAwait(false);
        }

        async Task<bool> MovedOnItsOwnAsync(CancellationToken stop)
        {
            using var thinking = Process.Wait(Timeout.InfiniteTimeSpan, EngineFailure.DidNotStop, stop);
            var moved = false;
            try
            {
                while (await thinking.TryReadAsync().ConfigureAwait(false) is { } message)
                {
                    moved |= message is UciMessage.BestMove;
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                while (thinking.TryTake(out var message))
                {
                    moved |= message is UciMessage.BestMove;
                }
            }

            return moved;
        }

        async Task BarrierAsync(CancellationToken cancel = default)
        {
            using var wait = Process.Wait(Process.Timeouts.Ready, EngineFailure.NotReady, cancel);
            Process.Send(new UciCommand.IsReady());
            while (await wait.ReadAsync().ConfigureAwait(false) is not UciMessage.ReadyOk)
            {
            }
        }

        async Task<(UciMessage.BestMove Best, UciMessage.Info? Final)> StopAsync(UciMessage.Info? final = null)
        {
            using var wait = Process.Wait(Process.Timeouts.Stop, EngineFailure.DidNotStop);
            Process.Send(new UciCommand.Stop());
            while (true)
            {
                if (Note(await wait.ReadAsync().ConfigureAwait(false), ref final) is { } best)
                {
                    return (best, final);
                }
            }
        }

        static UciMessage.BestMove? Note(UciMessage message, ref UciMessage.Info? final)
        {
            final = message is UciMessage.Info { MultiPv: null or 1 } info && Thinking.IsIn(info) ? info : final;
            return message as UciMessage.BestMove;
        }

        sealed class Watched(Line line, string? expectedReply, int mostRanks)
        {
            readonly List<Thinking?> _ranks = [];

            public LiveThinking? HeardOnReadingThread(UciMessage.Info info)
            {
                var rank = info.MultiPv ?? 1;
                if (rank < 1 || rank > mostRanks || Thinking.From(info) is not { } thinking)
                {
                    return null;
                }

                while (_ranks.Count < rank)
                {
                    _ranks.Add(null);
                }

                _ranks[rank - 1] = expectedReply is null ? thinking : thinking with { Pv = [expectedReply, .. thinking.Pv] };
                var ranked = ImmutableArray.CreateBuilder<Thinking>(_ranks.Count);
                foreach (var known in _ranks)
                {
                    if (known is null)
                    {
                        break;
                    }

                    ranked.Add(known);
                }

                return ranked.Count == 0 ? null : line.Thinking(ranked.DrainToImmutable());
            }
        }

        abstract record Ponder(Line Line);

        sealed record Guessed(Line Line) : Ponder(Line);

        sealed record Pondering(Line Line) : Ponder(Line);
    }
}

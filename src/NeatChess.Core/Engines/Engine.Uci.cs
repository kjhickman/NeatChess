using ChessLite.Movement;

sealed partial class Engine
{
    sealed class UciDialect(EngineProcess process, bool ponders) : Dialect(process)
    {
        Ponder? _ponder;

        public override string Quit => Uci.Quit;

        public override async Task<EngineIdentity> HandshakeAsync(CancellationToken cancel)
        {
            using var wait = Process.Wait(Process.Timeouts.Handshake, EngineFailure.NoHandshake, cancel);
            Process.Send(Uci.Hello);
            string? name = null;
            string? author = null;
            var options = new List<EngineOption>();
            while (true)
            {
                switch (Uci.Parse(await wait.ReadLineAsync().ConfigureAwait(false)))
                {
                    case UciMessage.IdName id:
                        name = id.Name;
                        break;
                    case UciMessage.IdAuthor id:
                        author = id.Author;
                        break;
                    case UciMessage.Option option:
                        options.Add(option.Declared);
                        break;
                    case UciMessage.UciOk:
                        return new EngineIdentity(name ?? "", author, options);
                }
            }
        }

        public override IReadOnlyDictionary<string, string> OwnOptions(IReadOnlyDictionary<string, string>? values)
        {
            var owned = values?.Where(pair => !string.Equals(pair.Key, Uci.PonderOption, StringComparison.OrdinalIgnoreCase)).ToDictionary()
                ?? new Dictionary<string, string>();
            if (ponders)
            {
                owned[Uci.PonderOption] = "true";
            }

            return owned;
        }

        public override Task ConfigureAsync(IReadOnlyList<(EngineOption Option, string Value)> values, CancellationToken cancel)
        {
            foreach (var (option, value) in values)
            {
                Process.Send(Uci.SetOption(option, value));
            }

            return BarrierAsync(cancel);
        }

        public override Task NewGameAsync()
        {
            Process.Send(Uci.NewGame);
            return BarrierAsync();
        }

        public override async Task<EngineReply> SearchAsync(SearchRequest request, CancellationToken stop)
        {
            if (_ponder is Pondering { Line: var pondered } && pondered.Matches(request.Line))
            {
                _ponder = null;
                Process.Send(Uci.PonderHit);
            }
            else
            {
                await StopPonderingAsync().ConfigureAwait(false);
                Process.Send(Uci.Position(request.Line.Start, request.Line.Moves));
                await BarrierAsync().ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                Process.Send(Uci.Go(request.Limit, request.Line.SideToMove));
            }

            var (best, final) = await BestMoveAsync(request.Limit, stop).ConfigureAwait(false);
            if (!request.Searched.TryParseUciMove(best.Move, out var move))
            {
                throw new EngineException(EngineFailure.IllegalMove, engineText: best.Move);
            }

            _ponder = ponders ? Guess(request, move, best.Ponder) : null;
            return new EngineMove(move, final);
        }

        public override async Task PonderAsync(SearchLimit limit)
        {
            if (_ponder is not Guessed { Line: var guessed })
            {
                return;
            }

            _ponder = null;
            Process.Send(Uci.Position(guessed.Start, guessed.Moves));
            await BarrierAsync().ConfigureAwait(false);
            Process.Send(Uci.GoPonder(limit, guessed.SideToMove));
            _ponder = new Pondering(guessed);
        }

        public override async Task StopPonderingAsync()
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
            if (reply is null || after.GetOutcome() is not null || !after.TryParseUciMove(reply, out var guess))
            {
                return null;
            }

            after.MakeMove(guess);
            return after.GetOutcome() is null ? new Guessed(request.Line.Then(move, guess)) : null;
        }

        async Task<(UciMessage.BestMove Best, Thinking? Final)> BestMoveAsync(SearchLimit limit, CancellationToken stop)
        {
            Thinking? final = null;
            try
            {
                using var thinking = Process.Wait(limit.Budget + Process.Timeouts.SearchGrace, EngineFailure.DidNotStop, stop);
                while (await thinking.TryReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    switch (Uci.Parse(line))
                    {
                        case UciMessage.Info { MultiPv: 1 } info:
                            final = info.Thinking;
                            break;
                        case UciMessage.BestMove best:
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

        async Task BarrierAsync(CancellationToken cancel = default)
        {
            using var wait = Process.Wait(Process.Timeouts.Ready, EngineFailure.NotReady, cancel);
            Process.Send(Uci.IsReady);
            while (Uci.Parse(await wait.ReadLineAsync().ConfigureAwait(false)) is not UciMessage.ReadyOk)
            {
            }
        }

        async Task<(UciMessage.BestMove Best, Thinking? Final)> StopAsync(Thinking? final = null)
        {
            using var wait = Process.Wait(Process.Timeouts.Stop, EngineFailure.DidNotStop);
            Process.Send(Uci.Stop);
            while (true)
            {
                switch (Uci.Parse(await wait.ReadLineAsync().ConfigureAwait(false)))
                {
                    case UciMessage.Info { MultiPv: 1 } info:
                        final = info.Thinking;
                        break;
                    case UciMessage.BestMove best:
                        return (best, final);
                }
            }
        }

        abstract record Ponder(Line Line);

        sealed record Guessed(Line Line) : Ponder(Line);

        sealed record Pondering(Line Line) : Ponder(Line);
    }
}

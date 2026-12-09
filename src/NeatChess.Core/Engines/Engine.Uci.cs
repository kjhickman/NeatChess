sealed partial class Engine
{
    sealed class UciDialect(EngineProcess process) : Dialect(process)
    {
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

        public override Task PrepareAsync(SearchRequest request)
        {
            Process.Send(Uci.Position(request.Start, request.Moves));
            return BarrierAsync();
        }

        public override async Task<EngineReply> ThinkAsync(SearchRequest request, CancellationToken stop)
        {
            Process.Send(Uci.Go(request.Limit));
            string? best;
            try
            {
                using var thinking = Process.Wait(request.Limit.MoveTime + Process.Timeouts.SearchGrace, EngineFailure.DidNotStop, stop);
                best = await BestMoveAsync(thinking).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                await StopAsync().ConfigureAwait(false);
                throw;
            }

            best ??= await StopAsync().ConfigureAwait(false);
            return request.Searched.TryParseUciMove(best, out var move)
                ? new EngineMove(move)
                : throw new EngineException(EngineFailure.IllegalMove, engineText: best);
        }

        async Task BarrierAsync(CancellationToken cancel = default)
        {
            using var wait = Process.Wait(Process.Timeouts.Ready, EngineFailure.NotReady, cancel);
            Process.Send(Uci.IsReady);
            while (Uci.Parse(await wait.ReadLineAsync().ConfigureAwait(false)) is not UciMessage.ReadyOk)
            {
            }
        }

        async Task<string> StopAsync()
        {
            using var wait = Process.Wait(Process.Timeouts.Stop, EngineFailure.DidNotStop);
            Process.Send(Uci.Stop);
            while (true)
            {
                if (Uci.Parse(await wait.ReadLineAsync().ConfigureAwait(false)) is UciMessage.BestMove best)
                {
                    return best.Move;
                }
            }
        }

        static async Task<string?> BestMoveAsync(EngineProcess.EngineWait thinking)
        {
            while (await thinking.TryReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (Uci.Parse(line) is UciMessage.BestMove best)
                {
                    return best.Move;
                }
            }

            return null;
        }
    }
}

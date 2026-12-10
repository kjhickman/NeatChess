using ChessLite;
using ChessLite.Movement;

sealed partial class Engine
{
    sealed class XboardDialect(EngineProcess process, bool ponders, EngineFeed? feed) : Dialect(process, feed)
    {
        XboardFeatures _features = XboardFeatures.Defaults;
        int _pings;
        Continuation? _continuation;
        volatile Line? _watched;
        (Line Search, string Move)? _moveSeenOnReadingThread;

        public override string Quit => Xboard.Quit;

        public override async Task<EngineIdentity> HandshakeAsync(CancellationToken cancel)
        {
            using var handshake = Process.Wait(Process.Timeouts.Handshake, EngineFailure.NoHandshake, cancel);
            Process.Send(Xboard.Mode);
            Process.Send(Xboard.Version);
            await HearFeaturesAsync(handshake, cancel).ConfigureAwait(false);
            Process.Send(ponders ? Xboard.Pondering : Xboard.NoPondering);
            Process.Send(Xboard.Post);
            await BarrierAsync(Process.Timeouts.Ready, EngineFailure.NotReady, cancel).ConfigureAwait(false);
            return new EngineIdentity(_features.MyName ?? "", Author: null, _features.Options);
        }

        public override Task ConfigureAsync(IReadOnlyList<(EngineOption Option, string Value)> values, CancellationToken cancel)
        {
            foreach (var (option, value) in values)
            {
                Process.Send(Xboard.Option(option, value));
            }

            return BarrierAsync(Process.Timeouts.Ready, EngineFailure.NotReady, cancel);
        }

        public override Task NewGameAsync()
        {
            Process.Send(Xboard.New);
            Process.Send(Xboard.Force);
            return BarrierAsync(Process.Timeouts.Ready, EngineFailure.NotReady);
        }

        public override async Task<EngineReply> SearchAsync(SearchRequest request, CancellationToken stop)
        {
            var controls = Xboard.Controls(request.Limit);
            var continuation = _continuation;
            _continuation = null;
            PonderHit? ponderHit = null;
            if (continuation?.OpponentMoveIn(request) is { } opponent)
            {
                ponderHit = PonderHit.On(request, opponent);
                if (!controls.SequenceEqual(continuation.Controls))
                {
                    SendAll(controls);
                }

                SendTimes(request.Limit);
                _watched = request.Line;
                Process.Send(Xboard.UserMove(opponent, _features.UserMove));
            }
            else
            {
                if (continuation is not null)
                {
                    Process.Send(Xboard.Force);
                }

                await PrepareAsync(request, controls).ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                SendTimes(request.Limit);
                _watched = request.Line;
                Process.Send(Xboard.Go);
            }

            var reply = await ReadReplyAsync(request, ponderHit, stop).ConfigureAwait(false);
            if (ponders)
            {
                Continue(request, reply, controls);
            }

            return reply;
        }

        public override Task PonderAsync(SearchLimit limit) => Task.CompletedTask;

        public override async Task StopPonderingAsync()
        {
            if (_continuation is null)
            {
                return;
            }

            _continuation = null;
            Process.Send(Xboard.Force);
            await BarrierAsync(Process.Timeouts.Stop, EngineFailure.DidNotStop).ConfigureAwait(false);
        }

        protected override LiveThinking? ThinkingHeardOnReadingThread(string line)
        {
            if (_watched is not { } watched)
            {
                return null;
            }

            switch (Xboard.Parse(line))
            {
                case XboardMessage.Move move:
                    _moveSeenOnReadingThread = (watched, move.Text);
                    return null;
                case XboardMessage.ThinkingLine { Guess: null } searched:
                    return watched.Thinking(searched.Thinking);
                case XboardMessage.ThinkingLine { Guess: { } guess } pondered
                    when _moveSeenOnReadingThread is var (search, played) && search == watched:
                    return watched.ThinkingAfter(pondered.Thinking, played, guess);
                default:
                    return null;
            }
        }

        async Task PrepareAsync(SearchRequest request, string[] controls)
        {
            var standardStart = EngineNotation.IsStandardStart(request.Line.Start);
            if (!standardStart && !_features.SetBoard)
            {
                throw new EngineException(EngineFailure.Unsupported);
            }

            Process.Send(Xboard.New);
            Process.Send(Xboard.Force);
            if (!standardStart)
            {
                Process.Send(Xboard.SetBoard(request.Line.Start));
            }

            foreach (var move in request.Line.Moves)
            {
                Process.Send(Xboard.UserMove(move, _features.UserMove));
            }

            SendAll(controls);
            if (await BarrierAsync(Process.Timeouts.Ready, EngineFailure.NotReady).ConfigureAwait(false) is { } refusal)
            {
                throw new EngineException(EngineFailure.Unsupported, engineText: refusal);
            }
        }

        void SendTimes(SearchLimit limit)
        {
            if (_features.Time)
            {
                SendAll(Xboard.Times(limit));
            }
        }

        void SendAll(string[] lines)
        {
            foreach (var line in lines)
            {
                Process.Send(line);
            }
        }

        void Continue(SearchRequest request, EngineReply reply, string[] controls)
        {
            if (reply is EngineMove { Move: var move } && request.After(move).GetOutcome() is null)
            {
                _continuation = new Continuation(request.Line.Then(move), controls);
            }
            else
            {
                Process.Send(Xboard.Force);
            }
        }

        async Task<EngineReply> ReadReplyAsync(SearchRequest request, PonderHit? ponderHit, CancellationToken stop)
        {
            Thinking? final = null;
            try
            {
                using var thinking = Process.Wait(request.Limit.Budget + Process.Timeouts.SearchGrace, EngineFailure.DidNotStop, stop);
                while (await thinking.TryReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    switch (Xboard.Parse(line))
                    {
                        case XboardMessage.ThinkingLine searched when Counts(searched, ponderHit):
                            final = searched.Thinking;
                            break;
                        case var message when Reply(request, message, final) is { } reply:
                            return reply;
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                Process.Send(Xboard.Force);
                await BarrierAsync(Process.Timeouts.Stop, EngineFailure.DidNotStop).ConfigureAwait(false);
                throw;
            }

            return await MoveNowAsync(request, ponderHit, final).ConfigureAwait(false);
        }

        async Task HearFeaturesAsync(EngineProcess.EngineWait handshake, CancellationToken cancel)
        {
            Answer(await NextFeaturesAsync(handshake).ConfigureAwait(false));
            using var quiet = Process.Wait(Process.Timeouts.Features, EngineFailure.NoHandshake, cancel);
            while (_features.Done is null && await quiet.TryReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (Xboard.Parse(line) is XboardMessage.Features named)
                {
                    Answer(named);
                }
            }

            while (_features.Done is false)
            {
                Answer(await NextFeaturesAsync(handshake).ConfigureAwait(false));
            }
        }

        static async Task<XboardMessage.Features> NextFeaturesAsync(EngineProcess.EngineWait wait)
        {
            while (true)
            {
                if (Xboard.Parse(await wait.ReadLineAsync().ConfigureAwait(false)) is XboardMessage.Features named)
                {
                    return named;
                }
            }
        }

        void Answer(XboardMessage.Features named)
        {
            foreach (var pair in named.Pairs)
            {
                (_features, var accepted) = _features.With(pair);
                Process.Send(accepted ? Xboard.Accepted(pair.Key) : Xboard.Rejected(pair.Key));
            }
        }

        async Task<string?> BarrierAsync(TimeSpan limit, EngineFailure onTimeout, CancellationToken cancel = default)
        {
            if (!_features.Ping)
            {
                return null;
            }

            using var wait = Process.Wait(limit, onTimeout, cancel);
            var number = ++_pings;
            Process.Send(Xboard.Ping(number));
            string? refusal = null;
            while (true)
            {
                switch (Xboard.Parse(await wait.ReadLineAsync().ConfigureAwait(false)))
                {
                    case XboardMessage.Refused refused:
                        refusal ??= refused.Line;
                        break;
                    case XboardMessage.Pong pong when pong.Number == number:
                        return refusal;
                }
            }
        }

        async Task<EngineReply> MoveNowAsync(SearchRequest request, PonderHit? ponderHit, Thinking? final)
        {
            using var wait = Process.Wait(Process.Timeouts.Stop, EngineFailure.DidNotStop);
            Process.Send(Xboard.MoveNow);
            while (true)
            {
                switch (Xboard.Parse(await wait.ReadLineAsync().ConfigureAwait(false)))
                {
                    case XboardMessage.ThinkingLine searched when Counts(searched, ponderHit):
                        final = searched.Thinking;
                        break;
                    case var message when Reply(request, message, final) is { } reply:
                        return reply;
                }
            }
        }

        static EngineReply? Reply(SearchRequest request, XboardMessage message, Thinking? final) => message switch
        {
            XboardMessage.Resign => new EngineResignation(),
            XboardMessage.Move move when EngineNotation.TryParseMove(request.Searched, move.Text, out var legal) => new EngineMove(legal, final),
            XboardMessage.Move move => throw new EngineException(EngineFailure.IllegalMove, engineText: move.Text),
            _ => null,
        };

        static bool Counts(XboardMessage.ThinkingLine line, PonderHit? ponderHit) =>
            line.Guess is not { } guess
            || ponderHit is { } hit && EngineNotation.TryParseMove(hit.BeforeTheOpponentMoved, guess, out var guessed) && guessed == hit.OpponentMove;

        sealed record PonderHit(Game BeforeTheOpponentMoved, Move OpponentMove)
        {
            public static PonderHit On(SearchRequest request, Move opponentMove)
            {
                var before = request.Searched.Clone();
                before.UndoMove();
                return new PonderHit(before, opponentMove);
            }
        }

        sealed record Continuation(Line Line, string[] Controls)
        {
            public Move? OpponentMoveIn(SearchRequest next) =>
                next.Line.Moves is [.., var opponent] && Line.Then(opponent).Matches(next.Line) ? opponent : null;
        }
    }
}

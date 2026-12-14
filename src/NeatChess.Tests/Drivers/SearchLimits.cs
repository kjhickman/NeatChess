namespace NeatChess.Tests;

static class SearchLimits
{
    extension(SearchLimit)
    {
        public static SearchLimit Time(TimeSpan moveTime) => new(new TimeControl.PerMove(moveTime), new ClockTime(moveTime, TimeSpan.Zero));
    }
}

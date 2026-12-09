sealed record SearchLimit
{
    SearchLimit(TimeSpan moveTime) => MoveTime = moveTime;

    public TimeSpan MoveTime { get; }

    public static SearchLimit Time(TimeSpan moveTime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(moveTime, TimeSpan.Zero);
        return new(moveTime);
    }
}

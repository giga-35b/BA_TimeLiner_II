namespace BATL2.Core.Domain;

public readonly record struct TimeTick(int Value) : IComparable<TimeTick>
{
    public const int TicksPerSecond = 30;

    public static TimeTick Zero { get; } = new(0);

    public static TimeTick FromSeconds(double seconds)
    {
        if (seconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Time cannot be negative.");
        }

        return new TimeTick((int)Math.Round(seconds * TicksPerSecond, MidpointRounding.AwayFromZero));
    }

    public double TotalSeconds => Value / (double)TicksPerSecond;

    public int CompareTo(TimeTick other) => Value.CompareTo(other.Value);

    public static TimeTick operator +(TimeTick left, TimeTick right) => new(left.Value + right.Value);

    public static TimeTick operator -(TimeTick left, TimeTick right) => new(left.Value - right.Value);

    public override string ToString() => $"{TotalSeconds:0.###}s";
}

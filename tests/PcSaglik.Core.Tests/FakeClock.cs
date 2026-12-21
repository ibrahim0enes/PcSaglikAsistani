using PcSaglik.Core.Abstractions;

namespace PcSaglik.Core.Tests;

public sealed class FakeClock(DateTime start) : IClock
{
    public DateTime Now { get; set; } = start;
    public void Advance(TimeSpan t) => Now += t;
}

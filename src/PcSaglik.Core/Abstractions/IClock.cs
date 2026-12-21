namespace PcSaglik.Core.Abstractions;

/// <summary>Zaman kaynağı. Testlerde sahte saat kullanılabilmesi için soyutlanmıştır.</summary>
public interface IClock
{
    /// <summary>Yerel saat.</summary>
    DateTime Now { get; }
}

public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();
    public DateTime Now => DateTime.Now;
}

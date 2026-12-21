using PcSaglik.Core.Models;

namespace PcSaglik.Core.Health;

public static class StatusEvaluator
{
    /// <summary>Değeri eşiklerle karşılaştırır. null → Unknown (veri yok).</summary>
    public static StatusLevel Evaluate(double? value, double warning, double critical)
    {
        if (value is not { } v || double.IsNaN(v)) return StatusLevel.Unknown;
        if (v >= critical) return StatusLevel.Critical;
        if (v >= warning) return StatusLevel.Warning;
        return StatusLevel.Good;
    }
}

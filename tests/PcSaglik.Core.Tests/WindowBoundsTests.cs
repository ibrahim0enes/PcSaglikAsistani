using PcSaglik.Core.Layout;

namespace PcSaglik.Core.Tests;

public class WindowBoundsTests
{
    [Theory]
    [InlineData(561, 458, 0, 1019, 561)]   // sığıyor: yeri değişmez
    [InlineData(761, 373, 0, 1019, 646)]   // 1.0.0 hatası: pencere sonradan uzadı, 115 birim taşıyordu
    [InlineData(-40, 300, 0, 672, 0)]      // üstten taşma
    [InlineData(100, 800, 0, 672, 0)]      // hiç sığmıyor: üst kenar (başlık, X) görünür kalır
    [InlineData(-900, 300, -1040, -40, -900)] // ana ekranın üstündeki ekran (eksi koordinat)
    public void KeepInside_KeepsWindowInWorkArea(double start, double size, double from, double to, double expected) =>
        Assert.Equal(expected, WindowBounds.KeepInside(start, size, from, to));

    [Theory]
    [InlineData(800, 672, 672)]
    [InlineData(800, 1019, 800)]
    [InlineData(800, -5, 0)]
    public void Fit_NeverExceedsAvailableSpace(double desired, double available, double expected) =>
        Assert.Equal(expected, WindowBounds.Fit(desired, available));

    [Fact]
    public void Center_CentersOrAlignsToStart()
    {
        Assert.Equal(110, WindowBounds.Center(780, 0, 1000));
        Assert.Equal(48, WindowBounds.Center(780, 48, 720));
    }
}

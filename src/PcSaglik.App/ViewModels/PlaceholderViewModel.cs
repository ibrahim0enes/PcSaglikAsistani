namespace PcSaglik.App.ViewModels;

/// <summary>Henüz geliştirilmemiş ekranlar için bilgilendirme sayfası.</summary>
public sealed class PlaceholderViewModel(string title, string phase, string description) : PageViewModel
{
    public string Title { get; } = title;
    public string Phase { get; } = phase;
    public string Description { get; } = description;
}

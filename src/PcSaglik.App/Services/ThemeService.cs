using Microsoft.Win32;
using PcSaglik.Core.Settings;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace PcSaglik.App.Services;

/// <summary>Açık/koyu tema. "Sistem" seçiliyse Windows uygulama temasını izler.</summary>
public sealed class ThemeService
{
    private AppTheme _mode = AppTheme.System;

    public ThemeService()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _mode == AppTheme.System)
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Apply(_mode));
        };
    }

    public void Apply(AppTheme mode)
    {
        _mode = mode;
        var dark = mode switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => IsSystemDark(),
        };
        ApplicationThemeManager.Apply(dark ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.Mica, true);
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }
}

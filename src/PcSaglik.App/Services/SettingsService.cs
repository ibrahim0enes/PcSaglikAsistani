using System.Text.Json;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Settings;

namespace PcSaglik.App.Services;

/// <summary>
/// Ayarları JSON dosyasından okur/yazar. Dosya bozuksa yedeklenir ve varsayılanlarla devam edilir (uygulama çökmez).
/// Yazma işlemi önce geçici dosyaya yapılır, sonra atomik olarak taşınır.
/// </summary>
public sealed class SettingsService
{
    private readonly string _path;
    private readonly ILogger _log;
    private readonly object _gate = new();

    public AppSettings Current { get; private set; }

    /// <summary>Ayarlar değişti (yeni kopya). Arayüz iş parçacığında olmayabilir.</summary>
    public event Action<AppSettings>? Changed;

    public SettingsService(string path, ILogger<SettingsService> log)
    {
        _path = path;
        _log = log;
        Current = Load();
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                var defaults = new AppSettings().Normalize();
                Save(defaults);
                _log.LogInformation("Varsayılan ayarlar oluşturuldu: {Path}", _path);
                return defaults;
            }
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), AppSettings.JsonOptions)
                    ?? throw new JsonException("Boş ayar dosyası");
            return s.Normalize();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ayar dosyası okunamadı; varsayılanlar kullanılıyor");
            try
            {
                if (File.Exists(_path))
                    File.Copy(_path, _path + $".bozuk-{DateTime.Now:yyyyMMdd-HHmmss}.json", overwrite: true);
            }
            catch { /* yedekleme başarısız olsa da devam */ }
            return new AppSettings().Normalize();
        }
    }

    /// <summary>Ayarların bir kopyasını değiştirir, doğrular, kaydeder ve <see cref="Changed"/> olayını yayınlar.</summary>
    public void Update(Action<AppSettings> mutate)
    {
        AppSettings next;
        lock (_gate)
        {
            next = Current.Clone();
            mutate(next);
            next.Normalize();
            Current = next;
            Save(next);
        }
        Changed?.Invoke(next);
    }

    /// <summary>Tüm ayarları değiştirir (yedekten geri yükleme). Öncekiler "settings.json.onceki.json" olarak saklanır.</summary>
    public void Replace(AppSettings settings)
    {
        lock (_gate)
        {
            // Kopya alınamazsa geri yükleme de yapılmaz: kullanıcı eski ayarlarını kaybetmesin.
            if (File.Exists(_path)) File.Copy(_path, _path + ".onceki.json", overwrite: true);
            Current = settings.Clone().Normalize();
            Save(Current);
        }
        Changed?.Invoke(Current);
    }

    private void Save(AppSettings s)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, AppSettings.JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ayarlar kaydedilemedi");
        }
    }
}

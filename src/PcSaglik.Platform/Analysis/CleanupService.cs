using PcSaglik.Core.Localization;

using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Analysis;

namespace PcSaglik.Platform.Analysis;

/// <summary>Temizlik sonucu: kaç dosya silindi, ne kadar yer açıldı, kaçı kullanımda olduğu için atlandı.</summary>
public sealed record CleanupResult(int DeletedFiles, long FreedBytes, int SkippedFiles, int DeletedFolders, string? Error = null);

/// <summary>
/// Güvenli temizlik işlemleri. Yalnızca iki yere dokunur:
/// 1) Kullanıcının geçici klasörü (%LOCALAPPDATA%\Temp): yalnızca belirli günden ESKİ dosyalar; kullanımdakiler,
///    salt okunur/sistem dosyaları ve bağlantı noktaları (junction/symlink) atlanır, bağlantıların içine girilmez.
/// 2) Geri Dönüşüm Kutusu (Windows API'si ile).
/// Kayıt defteri, Windows klasörleri, program dosyaları ve belgelere asla dokunulmaz. Her işlem kullanıcı onayından sonra çağrılır.
/// </summary>
public sealed class CleanupService(ILogger<CleanupService> log)
{
    private const int MaxDepth = 64;

    /// <summary>
    /// Temizlenecek geçici klasör. Yalnızca beklenen konumdaysa (%LOCALAPPDATA%\Temp) döner; TEMP değişkeni
    /// başka bir yeri (ör. C:\ veya belgeler) gösteriyorsa güvenlik için null döner.
    /// </summary>
    public static string? SafeTempRoot(out string? reason)
    {
        reason = null;
        try
        {
            var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var expected = Path.GetFullPath(Path.Combine(local, "Temp")).TrimEnd(Path.DirectorySeparatorChar);
            if (string.IsNullOrEmpty(local) || !string.Equals(temp, expected, StringComparison.OrdinalIgnoreCase))
            {
                reason = L.F($"Geçici klasör beklenmeyen bir konumda ({temp}); güvenlik için temizlik yapılmaz.");
                return null;
            }
            var info = new DirectoryInfo(temp);
            if (!info.Exists) { reason = L.T("Geçici klasör bulunamadı."); return null; }
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { reason = L.T("Geçici klasör bir bağlantı noktası; güvenlik için temizlik yapılmaz."); return null; }
            return temp;
        }
        catch (Exception ex)
        {
            reason = L.T("Geçici klasör belirlenemedi: ") + ex.Message;
            return null;
        }
    }

    public CleanupEstimate Estimate(int minAgeDays, CancellationToken ct = default)
    {
        long tempBytes = 0;
        var tempFiles = 0;
        var root = SafeTempRoot(out var reason);
        if (root is not null)
        {
            var r = Walk(root, DateTime.UtcNow.AddDays(-minAgeDays), delete: false, ct);
            tempBytes = r.FreedBytes;
            tempFiles = r.DeletedFiles;
        }
        var (rbBytes, rbItems) = QueryRecycleBin();
        return new CleanupEstimate(tempBytes, tempFiles, rbBytes, rbItems, minAgeDays, reason);
    }

    public CleanupResult CleanTemp(int minAgeDays, CancellationToken ct = default)
    {
        var root = SafeTempRoot(out var reason);
        if (root is null) return new CleanupResult(0, 0, 0, 0, reason);
        var result = Walk(root, DateTime.UtcNow.AddDays(-minAgeDays), delete: true, ct);
        log.LogInformation("Geçici dosya temizliği: {Files} dosya, {Bytes} bayt silindi; {Skipped} atlandı; {Dirs} boş klasör silindi",
            result.DeletedFiles, result.FreedBytes, result.SkippedFiles, result.DeletedFolders);
        return result;
    }

    /// <summary>
    /// Klasörü bağlantı noktalarını izlemeden dolaşır. delete=false ise yalnızca sayar.
    /// Bir dosya, hem oluşturulma hem değiştirilme zamanı eşikten eskiyse adaydır (yeni çıkarılmış eski tarihli dosyalar korunur).
    /// </summary>
    public static CleanupResult Walk(string root, DateTime cutoffUtc, bool delete, CancellationToken ct)
    {
        int files = 0, skipped = 0, folders = 0;
        long bytes = 0;
        var subdirs = new List<(string Path, int Depth)>();
        var stack = new Stack<(string Path, int Depth)>();
        stack.Push((root, 0));
        var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false, AttributesToSkip = 0 };
        var cutoff = new DateTimeOffset(cutoffUtc, TimeSpan.Zero);

        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (dir, depth) = stack.Pop();
            if (depth > 0) subdirs.Add((dir, depth));
            // FileSystemEntry yapısı ile dolaş: on binlerce dosya için FileInfo nesnesi oluşturmaz (düşük bellek).
            var deleteList = delete ? new List<(string Path, long Length)>() : null;
            try
            {
                var entries = new System.IO.Enumeration.FileSystemEnumerable<int>(dir, (ref System.IO.Enumeration.FileSystemEntry e) =>
                {
                    var attrs = e.Attributes;
                    if ((attrs & FileAttributes.ReparsePoint) != 0) return 0; // bağlantının hedefine asla girme / silme
                    if (e.IsDirectory)
                    {
                        if (depth < MaxDepth) stack.Push((e.ToFullPath(), depth + 1));
                        return 0;
                    }
                    if ((attrs & (FileAttributes.System | FileAttributes.ReadOnly)) != 0) { skipped++; return 0; }
                    var newest = e.LastWriteTimeUtc > e.CreationTimeUtc ? e.LastWriteTimeUtc : e.CreationTimeUtc;
                    if (newest > cutoff) return 0;
                    if (deleteList is null) { files++; bytes += e.Length; }
                    else deleteList.Add((e.ToFullPath(), e.Length));
                    return 0;
                }, options);
                foreach (var _ in entries) { }
            }
            catch (Exception) when (!ct.IsCancellationRequested) { skipped++; continue; }

            if (deleteList is null) continue;
            foreach (var (path, length) in deleteList)
            {
                try
                {
                    File.Delete(path);
                    files++;
                    bytes += length;
                }
                catch { skipped++; } // kullanımda veya erişim yok: dokunma
            }
        }

        if (delete)
        {
            // Boşalan alt klasörleri en derinden başlayarak sil (kök klasör asla silinmez).
            foreach (var (path, _) in subdirs.OrderByDescending(v => v.Depth))
            {
                try
                {
                    var di = new DirectoryInfo(path);
                    if (di.CreationTimeUtc > cutoffUtc || di.EnumerateFileSystemInfos().Any()) continue;
                    di.Delete(recursive: false);
                    folders++;
                }
                catch { }
            }
        }
        return new CleanupResult(files, bytes, skipped, folders);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? rootPath, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? rootPath, uint flags);

    private const uint SHERB_NOCONFIRMATION = 0x1, SHERB_NOPROGRESSUI = 0x2, SHERB_NOSOUND = 0x4;

    public (long Bytes, long Items) QueryRecycleBin()
    {
        try
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            return SHQueryRecycleBinW(null, ref info) == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "Geri Dönüşüm Kutusu sorgulanamadı");
            return (0, 0);
        }
    }

    /// <summary>Geri Dönüşüm Kutusu'nu boşaltır. Onay uygulamanın kendi penceresinde alınmış olmalıdır.</summary>
    public CleanupResult EmptyRecycleBin()
    {
        var (bytes, items) = QueryRecycleBin();
        if (items == 0) return new CleanupResult(0, 0, 0, 0);
        var hr = SHEmptyRecycleBinW(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
        if (hr != 0)
        {
            log.LogWarning("Geri Dönüşüm Kutusu boşaltılamadı: 0x{Hr:X8}", hr);
            return new CleanupResult(0, 0, 0, 0, L.F($"Geri Dönüşüm Kutusu boşaltılamadı (hata 0x{hr:X8})."));
        }
        var (after, afterItems) = QueryRecycleBin();
        log.LogInformation("Geri Dönüşüm Kutusu boşaltıldı: {Items} öğe, {Bytes} bayt", items - afterItems, bytes - after);
        return new CleanupResult((int)Math.Min(int.MaxValue, items - afterItems), Math.Max(0, bytes - after), 0, 0);
    }
}

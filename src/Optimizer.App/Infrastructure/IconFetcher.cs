using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Infrastructure;

/// <summary>로컬 아이콘이 없을 때 공개 favicon 서비스에서 내려받아 캐시한다.</summary>
public static class IconFetcher
{
    private const int MaxBytes = 512 * 1024;
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(30);
    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim Gate = new(3);

    public static async Task<ImageSource?> LoadAsync(string domain)
    {
        var cachePath = Path.Combine(AppPaths.Icons, $"{Sanitize(domain)}.img");

        var cached = TryReadCache(cachePath);
        if (cached is not null)
        {
            return cached;
        }

        await Gate.WaitAsync();
        try
        {
            cached = TryReadCache(cachePath);
            if (cached is not null)
            {
                return cached;
            }

            var url = $"https://www.google.com/s2/favicons?sz=64&domain={Uri.EscapeDataString(domain)}";
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            if (response.Content.Headers.ContentLength is > MaxBytes)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (bytes.Length == 0 || bytes.Length > MaxBytes)
            {
                return null;
            }

            var image = Decode(bytes);
            if (image is null)
            {
                return null;
            }

            try
            {
                AppPaths.EnsureCreated();
                await File.WriteAllBytesAsync(cachePath, bytes);
            }
            catch (Exception ex)
            {
                Log.Warn($"아이콘 캐시 저장 실패({domain}): {ex.Message}");
            }

            return image;
        }
        catch (Exception ex)
        {
            Log.Warn($"아이콘 다운로드 실패({domain}): {ex.Message}");
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static ImageSource? TryReadCache(string path)
    {
        try
        {
            if (!File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > CacheLifetime)
            {
                return null;
            }

            return Decode(File.ReadAllBytes(path));
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static string Sanitize(string value)
    {
        var chars = value.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray();
        return new string(chars);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("Optimizer/1.0");
        return client;
    }
}

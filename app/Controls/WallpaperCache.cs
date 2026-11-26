using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace TaskbarStyler.Controls;

/// <summary>
/// The desktop wallpaper as an image for previews, reloaded when it changes. Images are read
/// through a stream: Windows keeps the current wallpaper in one file ("TranscodedWallpaper")
/// whose contents change, and loading by URI would keep showing the old picture. Loading is
/// asynchronous (a synchronous SetSource left the window blank); previews show the brand
/// gradient until <see cref="Changed"/> fires.
/// </summary>
static class WallpaperCache
{
    static string? _key;
    static ImageSource? _current;
    static readonly Dictionary<string, ImageSource> Thumbnails = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Pending = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised on the UI thread when the wallpaper or a thumbnail finished loading.</summary>
    public static event Action? Changed;

    /// <summary>The current wallpaper, or null while it loads (or if there is none).</summary>
    public static ImageSource? Current
    {
        get
        {
            if (_key == null) Refresh();
            return _current;
        }
    }

    /// <summary>Checks whether the wallpaper changed (cheap); call when the window regains focus.</summary>
    public static async void Refresh()
    {
        try
        {
            string? path = SystemInfo.WallpaperPath();
            string key = path == null ? "none" : $"{path}|{File.GetLastWriteTimeUtc(path).Ticks}";
            if (key == _key) return;
            _key = key;
            _current = path == null ? null : await LoadAsync(path, 1400);
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            SystemInfo.LogError("Loading wallpaper for preview", ex);
        }
    }

    /// <summary>A small, cached image of a Look's own wallpaper, or null while it loads.</summary>
    public static ImageSource? Thumbnail(string path)
    {
        if (Thumbnails.TryGetValue(path, out var image)) return image;
        if (Pending.Add(path)) _ = LoadThumbnailAsync(path);
        return null;
    }

    public static void Forget(string path) => Thumbnails.Remove(path);

    static async Task LoadThumbnailAsync(string path)
    {
        try
        {
            Thumbnails[path] = await LoadAsync(path, 480);
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            SystemInfo.LogError($"Loading look wallpaper {path}", ex);
        }
        finally
        {
            Pending.Remove(path);
        }
    }

    // Runs on the UI thread (the app's synchronization context brings awaits back there),
    // which BitmapImage requires.
    static async Task<ImageSource> LoadAsync(string path, int decodeWidth)
    {
        byte[] bytes = await File.ReadAllBytesAsync(path);
        var bitmap = new BitmapImage { DecodePixelWidth = decodeWidth };
        await bitmap.SetSourceAsync(new MemoryStream(bytes).AsRandomAccessStream());
        return bitmap;
    }
}

namespace TaskbarStyler;

/// <summary>The app's icon (app.ico, embedded), at whatever size Windows needs.</summary>
static class AppIcon
{
    static Stream Open() =>
        typeof(AppIcon).Assembly.GetManifestResourceStream("TaskbarStyler.app.ico")
        ?? throw new InvalidOperationException("app.ico isn't embedded in the app.");

    /// <summary>All sizes; windows pick the small and large ones they need from it.</summary>
    public static Icon Full()
    {
        using var stream = Open();
        return new Icon(stream);
    }

    /// <summary>The best image for one size, e.g. the tray's small icon.</summary>
    public static Icon Sized(Size size)
    {
        using var stream = Open();
        return new Icon(stream, size);
    }
}

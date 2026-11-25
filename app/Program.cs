namespace TaskbarStyler;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, @"Local\TaskbarStyler_App", out bool first);
        if (!first) return; // already running

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
    }
}

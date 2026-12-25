namespace MyIsland;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Chế độ canh chạy riêng, không nạp giao diện cho nhẹ.
        if (args is [Taskbar.GuardArgument, var id] && int.TryParse(id, out int processId))
        {
            Taskbar.RestoreWhenExited(processId);
            return 0;
        }
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

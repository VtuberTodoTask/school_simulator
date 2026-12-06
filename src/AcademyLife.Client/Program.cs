using Raylib_cs;

namespace AcademyLife.Client;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        int? seed = null;
        if (args is ["--seed", var value] && int.TryParse(value, out int number)) seed = number;
        try
        {
            Raylib.SetConfigFlags(ConfigFlags.ResizableWindow | ConfigFlags.Msaa4xHint);
            Raylib.InitWindow(1280, 720, "AcademyLife | 学園生活手帳");
            Raylib.SetWindowMinSize(800, 450);
            Raylib.SetTargetFPS(60);
            Raylib.SetExitKey(KeyboardKey.Null);
            using var app = new JournalApp(seed);
            app.Run();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "AcademyLife", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { if (Raylib.IsWindowReady()) Raylib.CloseWindow(); }
    }
}

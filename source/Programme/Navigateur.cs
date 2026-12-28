using System.Diagnostics;

namespace BarakTracker;

/// <summary>Ouvre la page de Tarkov Sentinel dans une fenêtre à part, de préférence sur le deuxième écran.</summary>
public static class Navigateur
{
    public static void Ouvrir()
    {
        string url = "http://localhost:" + Program.Port + "/";
        try
        {
            // Chrome ou Edge en mode « application » : une fenêtre sans barre d'adresse. Sinon, le navigateur par défaut.
            string nav = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe")
            }.FirstOrDefault(File.Exists);
            if (nav != null)
            {
                var ecran = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => !s.Primary);
                string a = "--app=" + url;
                if (ecran != null) a += " --window-position=" + ecran.WorkingArea.X + "," + ecran.WorkingArea.Y + " --window-size=" + ecran.WorkingArea.Width + "," + ecran.WorkingArea.Height;
                Process.Start(new ProcessStartInfo(nav, a) { UseShellExecute = false });
                if (ecran != null) Task.Run(() => Fenetres.PlacerSurEcran(ecran.WorkingArea));
                return;
            }
        }
        catch { }
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}

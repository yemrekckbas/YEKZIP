using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace YEKZİP
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            try
            {
                RegisterFileAssociation();

                if (e.Args.Length > 0 && File.Exists(e.Args[0]))
                {
                    var archiveViewer = new ArchiveViewer();
                    archiveViewer.LoadArchive(e.Args[0]);
                    archiveViewer.Show();
                }
                else
                {
                    new MainWindow().Show();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Başlangıç hatası: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }
        }

        private void OpenFile(string filePath)
        {
            if (!ValidateFile(filePath))
            {
                Shutdown();
                return;
            }

            try
            {
                var archiveViewer = new ArchiveViewer();
                archiveViewer.LoadArchive(filePath);
                archiveViewer.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening archive:\n{ex.Message}",
                                "Error",
                                MessageBoxButton.OK,
                                MessageBoxImage.Error);
                Shutdown();
            }
        }

        private bool ValidateFile(string filePath)
        {
            if (!File.Exists(filePath))
            {
                MessageBox.Show($"File not found:\n{filePath}",
                              "Error",
                              MessageBoxButton.OK,
                              MessageBoxImage.Error);
                return false;
            }

            if (!Path.GetExtension(filePath).Equals(".yek", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Invalid file extension. Only .yek files are supported.",
                              "Error",
                              MessageBoxButton.OK,
                              MessageBoxImage.Warning);
                return false;
            }

            return true;
        }

        private void ShowError(Exception error)
        {
            MessageBox.Show($"Critical error:\n{error.Message}\n\nThe application will close.",
                          "Fatal Error",
                          MessageBoxButton.OK,
                          MessageBoxImage.Error);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            CleanupTempFiles();

            // Tüm aynı isimli çalışan AppLister işlemlerini kapat
            try
            {
                foreach (var process in Process.GetProcessesByName("AppLister"))
                {
                    if (process.Id != Process.GetCurrentProcess().Id)
                    {
                        process.Kill();
                    }
                }

                // Son olarak kendi işlemini de tamamen sonlandır
                Process.GetCurrentProcess().Kill();
            }
            catch
            {
                // Hataları yut
            }

            base.OnExit(e);
        }

        private void CleanupTempFiles()
        {
            string tempFolder = Path.Combine(Path.GetTempPath(), "YekArchiveTemp");
            try
            {
                if (Directory.Exists(tempFolder))
                {
                    Directory.Delete(tempFolder, true);
                }
            }
            catch
            {
                // Ignore cleanup errors
            }
        }

        public static void RegisterFileAssociation()
        {
            try
            {
                string appPath = System.Reflection.Assembly.GetExecutingAssembly().Location;

                using (RegistryKey key = Registry.ClassesRoot.CreateSubKey(".yek"))
                {
                    key.SetValue("", "YekArchiveFile");
                }

                using (RegistryKey key = Registry.ClassesRoot.CreateSubKey(@"YekArchiveFile\shell\open\command"))
                {
                    key.SetValue("", $"\"{appPath}\" \"%1\"");
                }
            }
            catch (UnauthorizedAccessException)
            {
               
            }
        }
    }
}

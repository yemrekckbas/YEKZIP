using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using YekArchive;
using Microsoft.WindowsAPICodePack.Dialogs;
using System.Collections.Generic;

namespace YEKZİP
{
    public partial class ArchiveViewer : Window, INotifyPropertyChanged
    {
        private string _archivePath;
        private string _windowTitle = "YEK Arşiv Görüntüleyici";
        private string _tempExtractPath;
        private string _currentPath = "";
        private Stack<string> _navigationHistory = new Stack<string>();

        public ObservableCollection<ArchiveItem> ArchiveItems { get; } = new();
        public ObservableCollection<FolderItem> FolderItems { get; } = new();

        public string WindowTitle
        {
            get => _windowTitle;
            set
            {
                _windowTitle = value;
                OnPropertyChanged(nameof(WindowTitle));
            }
        }

        public string CurrentPath
        {
            get => _currentPath;
            set
            {
                _currentPath = value;
                OnPropertyChanged(nameof(CurrentPath));
                UpdatePathDisplay();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public ArchiveViewer()
        {
            InitializeComponent();
            DataContext = this;

            _tempExtractPath = Path.Combine(Path.GetTempPath(), "YekArchiveTemp");
            if (!Directory.Exists(_tempExtractPath))
                Directory.CreateDirectory(_tempExtractPath);

            BackButton.IsEnabled = false;

            // Sürükle-bırak olayını etkinleştir
            this.AllowDrop = true;
            this.Drop += ArchiveViewer_Drop;
            this.Closing += ArchiveViewer_Closing;
        }

        private void ArchiveViewer_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files.Length > 0 && files[0].EndsWith(".yek"))
                {
                    LoadArchive(files[0]);
                }
            }
        }

        private void ArchiveViewer_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Geçici dizini temizle
            if (Directory.Exists(_tempExtractPath))
            {
                try
                {
                    Directory.Delete(_tempExtractPath, true);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ArchiveViewer_Closing] Geçici dizin silme hatası: {ex.Message}");
                }
            }

            // Açık akışları ve kaynakları serbest bırak
            ArchiveItems.Clear();
            FolderItems.Clear();
            _navigationHistory.Clear();
            _archivePath = null;
            _currentPath = null;

            // Çalışan process'leri kontrol et ve sonlandır
            foreach (var process in Process.GetProcessesByName("YEKZIP"))
            {
                try
                {
                    if (process.MainWindowHandle != IntPtr.Zero && process.Id != Process.GetCurrentProcess().Id)
                    {
                        process.Kill();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ArchiveViewer_Closing] Process sonlandırma hatası: {ex.Message}");
                }
            }
        }

        private void UpdatePathDisplay()
        {
            if (string.IsNullOrEmpty(_archivePath))
                return;

            string archiveName = Path.GetFileName(_archivePath);

            if (string.IsNullOrEmpty(_currentPath))
                ArchivePathTextBox.Text = archiveName;
            else
                ArchivePathTextBox.Text = $"{archiveName}\\{_currentPath}";
        }

        public void LoadArchive(string archivePath)
        {
            try
            {
                _archivePath = archivePath;

                string archiveName = Path.GetFileName(archivePath);
                WindowTitle = archiveName;

                _navigationHistory.Clear();
                CurrentPath = "";

                BackButton.IsEnabled = false;

                LoadArchiveContents();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Arşiv yüklenemedi: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine($"[LoadArchive] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void LoadArchiveContents()
        {
            try
            {
                ArchiveItems.Clear();
                FolderItems.Clear();

                var archiveInfo = YekArchiveCreator.GetArchiveInfo(_archivePath);

                if (archiveInfo?.Files != null)
                {
                    long totalOriginalSize = 0;
                    long totalCompressedSize = 0;
                    Dictionary<string, FolderItem> folderDict = new Dictionary<string, FolderItem>();

                    string tempFolderPath = Path.Combine(Path.GetTempPath(), "YekArchiveTempFolder");
                    if (!Directory.Exists(tempFolderPath))
                        Directory.CreateDirectory(tempFolderPath);

                    foreach (var file in archiveInfo.Files)
                    {
                        string directory = Path.GetDirectoryName(file.RelativePath);

                        if (!string.IsNullOrEmpty(directory))
                        {
                            string[] folders = directory.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                            string currentPath = "";

                            for (int i = 0; i < folders.Length; i++)
                            {
                                string folderName = folders[i];
                                string parentPath = currentPath;

                                if (string.IsNullOrEmpty(currentPath))
                                    currentPath = folderName;
                                else
                                    currentPath = Path.Combine(currentPath, folderName);

                                if (!folderDict.ContainsKey(currentPath))
                                {
                                    var folderIcon = IconHelper.GetIconForPath(tempFolderPath);
                                    if (folderIcon == null)
                                    {
                                        Debug.WriteLine($"[LoadArchiveContents] Klasör simgesi null: {currentPath}");
                                    }

                                    var folderItem = new FolderItem
                                    {
                                        Name = folderName,
                                        FullPath = currentPath,
                                        ParentPath = parentPath,
                                        Icon = folderIcon
                                    };

                                    folderDict.Add(currentPath, folderItem);
                                    FolderItems.Add(folderItem);
                                }
                            }
                        }
                    }

                    try
                    {
                        if (Directory.Exists(tempFolderPath))
                            Directory.Delete(tempFolderPath);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[LoadArchiveContents] Geçici klasör silme hatası: {ex.Message}");
                    }

                    foreach (var file in archiveInfo.Files)
                    {
                        string fileExt = Path.GetExtension(file.RelativePath).ToLower();
                        string directory = Path.GetDirectoryName(file.RelativePath);

                        var fileIcon = IconHelper.GetIconForExtension(fileExt);
                        if (fileIcon == null)
                        {
                            Debug.WriteLine($"[LoadArchiveContents] Dosya simgesi null: {file.RelativePath}");
                        }

                        var item = new ArchiveItem
                        {
                            Name = Path.GetFileName(file.RelativePath),
                            FullPath = file.RelativePath,
                            Directory = directory,
                            OriginalSize = FormatFileSize(file.OriginalSize),
                            CompressedSize = FormatFileSize(file.CompressedSize),
                            Type = GetFileType(fileExt),
                            LastModified = file.LastWriteTime.ToString("dd.MM.yyyy HH:mm"),
                            Icon = fileIcon,
                            RawOriginalSize = file.OriginalSize,
                            RawCompressedSize = file.CompressedSize
                        };

                        ArchiveItems.Add(item);

                        totalOriginalSize += file.OriginalSize;
                        totalCompressedSize += file.CompressedSize;
                    }

                    StatusTextBlock.Text = _archivePath;
                    ItemCountTextBlock.Text = $"{ArchiveItems.Count} öğe, {FormatFileSize(totalOriginalSize)} / {FormatFileSize(totalCompressedSize)}";

                    UpdateFileList();
                }
                else
                {
                    MessageBox.Show("Arşiv bilgileri okunamadı.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Arşiv içeriği yüklenemedi: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine($"[LoadArchiveContents] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void UpdateFileList()
        {
            try
            {
                var tempItems = new List<object>();

                foreach (var folder in FolderItems)
                {
                    if (string.IsNullOrEmpty(CurrentPath) && string.IsNullOrEmpty(folder.ParentPath) ||
                        !string.IsNullOrEmpty(CurrentPath) && folder.ParentPath == CurrentPath)
                    {
                        tempItems.Add(folder);
                        Debug.WriteLine($"[UpdateFileList] Klasör eklendi: {folder.FullPath}, Simge: {(folder.Icon != null ? "Başarılı" : "Null")}");
                    }
                }

                foreach (var file in ArchiveItems)
                {
                    if (string.IsNullOrEmpty(CurrentPath) && string.IsNullOrEmpty(file.Directory) ||
                        !string.IsNullOrEmpty(CurrentPath) && file.Directory == CurrentPath)
                    {
                        tempItems.Add(file);
                        Debug.WriteLine($"[UpdateFileList] Dosya eklendi: {file.FullPath}, Simge: {(file.Icon != null ? "Başarılı" : "Null")}");
                    }
                }

                FileListView.ItemsSource = tempItems;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Liste güncellenemedi: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine($"[UpdateFileList] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private string GetFileType(string ext) => ext.ToLower() switch
        {
            ".txt" => "Metin Dosyası",
            ".doc" or ".docx" => "Word Belgesi",
            ".xls" or ".xlsx" => "Excel Dosyası",
            ".pdf" => "PDF Dosyası",
            ".jpg" or ".png" or ".jpeg" or ".gif" => "Resim Dosyası",
            ".mp3" or ".wav" => "Ses Dosyası",
            ".mp4" or ".avi" => "Video Dosyası",
            ".exe" => "Uygulama",
            ".zip" or ".rar" or ".yek" => "Arşiv",
            _ => "Dosya"
        };

        private string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.##} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.##} MB";
            return $"{bytes / (1024.0 * 1024 * 1024):0.##} GB";
        }

        private void FileListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (FileListView.SelectedItem is FolderItem folderItem)
            {
                _navigationHistory.Push(CurrentPath);
                CurrentPath = folderItem.FullPath;
                BackButton.IsEnabled = true;
                UpdateFileList();
            }
            else if (FileListView.SelectedItem is ArchiveItem item)
            {
                try
                {
                    string tempFilePath = ExtractFileToTemp(item.FullPath);

                    if (File.Exists(tempFilePath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = tempFilePath,
                            UseShellExecute = true
                        });
                    }
                    else
                    {
                        MessageBox.Show("Dosya çıkarılamadı.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Dosya açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                    Debug.WriteLine($"[FileListView_MouseDoubleClick] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
                }
            }
        }

        private string ExtractFileToTemp(string relativePath)
        {
            try
            {
                string tempFilePath = Path.Combine(_tempExtractPath, Path.GetFileName(relativePath));
                bool success = YekArchiveCreator.ExtractSingleFile(_archivePath, relativePath, tempFilePath, overwrite: true);
                if (!success)
                {
                    throw new InvalidOperationException("Dosya arşivde bulunamadı.");
                }
                return tempFilePath;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ExtractFileToTemp] Hata: {relativePath}, {ex.Message}\nStackTrace: {ex.StackTrace}");
                throw;
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (_navigationHistory.Count > 0)
            {
                CurrentPath = _navigationHistory.Pop();

                if (_navigationHistory.Count == 0)
                    BackButton.IsEnabled = false;

                UpdateFileList();
            }
        }

        private void ExtractButton_Click(object sender, RoutedEventArgs e)
        {
            ExtractArchive();
        }

        private void SilButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Bu özellik henüz uygulanmadı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void EkleButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var archiveWindow = new ArchiveWindow();
                archiveWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Arşiv penceresi açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine($"[EkleButton_Click] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void BulButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Bu özellik henüz uygulanmadı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ExtractMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ExtractArchive();
        }

        private void ExtractArchive()
        {
            try
            {
                var dialog = new CommonOpenFileDialog
                {
                    IsFolderPicker = true,
                    Title = "Arşivi çıkarmak için klasör seçin"
                };

                if (dialog.ShowDialog() == CommonFileDialogResult.Ok)
                {
                    string targetDirectory = dialog.FileName;

                    YekArchiveCreator.ExtractYekArchive(_archivePath, targetDirectory);

                    MessageBox.Show($"Arşiv başarıyla çıkarıldı: {targetDirectory}",
                        "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Arşiv çıkarılamadı: {ex.Message}",
                    "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine($"[ExtractArchive] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void OpenMenuItem_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new OpenFileDialog
            {
                Filter = "YEK Arşivleri (*.yek)|*.yek|Tüm Dosyalar (*.*)|*.*",
                Title = "YEK Arşivi Aç"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                LoadArchive(openFileDialog.FileName);
            }
        }

        private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void InfoButton_Click(object sender, RoutedEventArgs e)
        {
            ShowArchiveInfo();
        }

        private void ArchiveInfoMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ShowArchiveInfo();
        }

        private void ShowArchiveInfo()
        {
            try
            {
                long totalOriginalSize = 0;
                long totalCompressedSize = 0;

                foreach (var item in ArchiveItems)
                {
                    totalOriginalSize += item.RawOriginalSize;
                    totalCompressedSize += item.RawCompressedSize;
                }

                string compressionRatio = totalOriginalSize > 0 ?
                    ((1 - (double)totalCompressedSize / totalOriginalSize) * 100).ToString("0.##") : "0";

                string message = $"Arşiv: {Path.GetFileName(_archivePath)}\n" +
                                $"Konum: {Path.GetDirectoryName(_archivePath)}\n" +
                                $"Toplam Dosya: {ArchiveItems.Count}\n" +
                                $"Orijinal Boyut: {FormatFileSize(totalOriginalSize)}\n" +
                                $"Sıkıştırılmış Boyut: {FormatFileSize(totalCompressedSize)}\n" +
                                $"Sıkıştırma Oranı: %{compressionRatio}";

                MessageBox.Show(message, "Arşiv Bilgisi", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Arşiv bilgisi alınamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine($"[ShowArchiveInfo] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void TestButton_Click(object sender, RoutedEventArgs e)
        {
            VerifyArchive();
        }

        private void VerifyArchiveMenuItem_Click(object sender, RoutedEventArgs e)
        {
            VerifyArchive();
        }

        private void VerifyArchive()
        {
            try
            {
                int successCount = 0;
                int failCount = 0;

                var archiveInfo = YekArchiveCreator.GetArchiveInfo(_archivePath);

                if (archiveInfo == null || archiveInfo.Files == null)
                {
                    MessageBox.Show("Arşiv bilgileri okunamadı.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                foreach (var item in ArchiveItems)
                {
                    string tempFile = Path.Combine(_tempExtractPath, Path.GetFileName(item.FullPath));
                    bool success = YekArchiveCreator.ExtractSingleFile(_archivePath, item.FullPath, tempFile, overwrite: true);

                    if (!success || !File.Exists(tempFile))
                    {
                        failCount++;
                        continue;
                    }

                    string actualHash = ComputeSHA256(tempFile);

                    var fileEntry = archiveInfo.Files.Find(f => f.RelativePath == item.FullPath);

                    if (fileEntry != null && !string.IsNullOrEmpty(fileEntry.Hash))
                    {
                        if (actualHash.Equals(fileEntry.Hash, StringComparison.OrdinalIgnoreCase))
                            successCount++;
                        else
                            failCount++;
                    }
                    else
                    {
                        failCount++;
                    }

                    try
                    {
                        if (File.Exists(tempFile))
                            File.Delete(tempFile);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[VerifyArchive] Geçici dosya silme hatası: {tempFile}, Hata: {ex.Message}");
                    }
                }

                MessageBox.Show($"Doğrulama tamamlandı:\nBaşarılı: {successCount}\nHatalı: {failCount}",
                    "Doğrulama", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Doğrulama sırasında hata oluştu: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                Debug.WriteLine($"[VerifyArchive] Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private string ComputeSHA256(string filePath)
        {
            try
            {
                using (var sha256 = System.Security.Cryptography.SHA256.Create())
                {
                    using (var stream = File.OpenRead(filePath))
                    {
                        byte[] hash = sha256.ComputeHash(stream);
                        return BitConverter.ToString(hash).Replace("-", string.Empty);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ComputeSHA256] Hata: {filePath}, {ex.Message}\nStackTrace: {ex.StackTrace}");
                throw;
            }
        }

        private void RepairButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Bu özellik henüz uygulanmadı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void SelectAllMenuItem_Click(object sender, RoutedEventArgs e)
        {
            FileListView.SelectAll();
        }

        private void ClearSelectionMenuItem_Click(object sender, RoutedEventArgs e)
        {
            FileListView.UnselectAll();
        }

        private void AboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("YEK Arşiv Görüntüleyici\nSürüm 1.0\n© 2025", "Hakkında", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public class ArchiveItem
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public string Directory { get; set; }
        public string OriginalSize { get; set; }
        public string CompressedSize { get; set; }
        public string Type { get; set; }
        public string LastModified { get; set; }
        public ImageSource Icon { get; set; }
        public long RawOriginalSize { get; set; }
        public long RawCompressedSize { get; set; }
    }

    public class FolderItem
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public string ParentPath { get; set; }
        public ImageSource Icon { get; set; }
        public string Type => "Klasör";
        public string OriginalSize => "";
        public string CompressedSize => "";
        public string LastModified => "";
    }
}
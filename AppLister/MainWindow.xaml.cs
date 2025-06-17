using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YekArchive;

namespace YEKZİP
{
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private string currentDirectory;
        private string _windowTitle = "Dosya Gezgini";

        public ObservableCollection<FileItem> FileItems { get; } = new();
        public ObservableCollection<string> RecentPaths { get; } = new();

        public string WindowTitle
        {
            get { return _windowTitle; }
            set
            {
                _windowTitle = value;
                OnPropertyChanged("WindowTitle");
            }
        }

        // INotifyPropertyChanged için gerekli event
        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public MainWindow()
        {
            InitializeComponent();

            currentDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            LoadDirectory(currentDirectory);

            AddressComboBox.ItemsSource = RecentPaths;
            AddressComboBox.SelectedItem = currentDirectory;
            DataContext = this; // Bu önemli, XAML binding için


            UpdateWindowTitle();
        }

        private void UpdateWindowTitle()
        {
            try
            {
                string currentPath = currentDirectory;
                if (string.IsNullOrEmpty(currentPath))
                    currentPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

                string folderName = new DirectoryInfo(currentPath).Name;
                WindowTitle = folderName + " - Dosya Gezgini";
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UpdateWindowTitle] Hata: {ex.Message}");
                WindowTitle = "Dosya Gezgini";
            }
        }

        private void LoadDirectory(string path)
        {
            Debug.WriteLine($"[LoadDirectory] Yükleniyor: {path}");

            if (!Directory.Exists(path)) return;

            try
            {
                FileItems.Clear();
                int fileCount = 0;
                long totalBytes = 0;

                foreach (var dir in Directory.GetDirectories(path))
                {
                    var info = new DirectoryInfo(dir);
                    FileItems.Add(new FileItem
                    {
                        Name = info.Name,
                        Path = info.FullName,
                        Type = "Klasör",
                        LastModified = info.LastWriteTime.ToString("dd.MM.yyyy HH:mm"),
                        Size = "",
                        IsDirectory = true,
                        Icon = IconHelper.GetIconForPath(info.FullName)
                    });
                }

                foreach (var file in Directory.GetFiles(path))
                {
                    var info = new FileInfo(file);
                    totalBytes += info.Length;
                    fileCount++;
                    FileItems.Add(new FileItem
                    {
                        Name = info.Name,
                        Path = info.FullName,
                        Type = GetFileType(info.Extension),
                        LastModified = info.LastWriteTime.ToString("dd.MM.yyyy HH:mm"),
                        Size = FormatFileSize(info.Length),
                        IsDirectory = false,
                        Icon = IconHelper.GetIconForPath(info.FullName)
                    });
                }

                currentDirectory = path;

                if (!RecentPaths.Contains(path))
                    RecentPaths.Insert(0, path);

                StatusTextBlock.Text = currentDirectory;
                ItemCountTextBlock.Text = $"{FileItems.Count} öğe, {fileCount} dosya, {FormatFileSize(totalBytes)} toplam";
                AddressComboBox.Text = currentDirectory;

                if (BackButton != null)
                    BackButton.IsEnabled = Directory.GetParent(currentDirectory) != null;

                // Dizin değiştiğinde başlığı güncelle
                UpdateWindowTitle();

                Debug.WriteLine($"[LoadDirectory] Tamamlandı: {path}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Klasör yüklenemedi: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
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
            ".zip" or ".rar" => "Arşiv",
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
            if (FileListView.SelectedItem is not FileItem item) return;

            if (item.IsDirectory)
            {
                LoadDirectory(item.Path);
            }
            else
            {
                try
                {
                    // .yek uzantılı dosyaları özel olarak işle
                    if (Path.GetExtension(item.Path).ToLower() == ".yek")
                    {
                        // ArchiveViewer'ı aç
                        var archiveViewer = new ArchiveViewer();
                        archiveViewer.LoadArchive(item.Path);
                        archiveViewer.Show();
                    }
                    else
                    {
                        // Normal dosyalar için varsayılan davranış
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = item.Path,
                            UseShellExecute = true
                        });
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Dosya açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            Debug.WriteLine("[BackButton_Click] Geri butonuna basıldı.");

            try
            {
                string? parent = Directory.GetParent(currentDirectory)?.FullName;

                if (!string.IsNullOrEmpty(parent))
                {
                    LoadDirectory(parent);
                }
                else
                {
                    MessageBox.Show("Kök dizindesiniz, daha geri gidemezsiniz.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Geri gidilemedi: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void AddressComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (AddressComboBox.SelectedItem is string selectedPath && Directory.Exists(selectedPath))
            {
                if (selectedPath != currentDirectory)
                {
                    LoadDirectory(selectedPath);
                }
            }
        }

        private void AddressComboBox_Loaded(object sender, RoutedEventArgs e)
        {
            if (!RecentPaths.Contains(currentDirectory))
                RecentPaths.Insert(0, currentDirectory);
            AddressComboBox.SelectedItem = currentDirectory;
        }

        private void AddressComboBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                string path = AddressComboBox.Text;

                if (Directory.Exists(path))
                {
                    if (path != currentDirectory)
                    {
                        LoadDirectory(path);
                    }
                }
                else
                {
                    MessageBox.Show("Dizin bulunamadı.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                }

                e.Handled = true;
            }
        }

        private void AddressComboBox_MouseEnter(object sender, MouseEventArgs e)
        {
            if (AddressComboBox.IsEditable)
            {
                var textBox = GetTextBoxFromComboBox(AddressComboBox);
                if (textBox != null)
                {
                    textBox.SelectAll();
                    Clipboard.SetText(AddressComboBox.Text);
                }
            }
        }

        private TextBox GetTextBoxFromComboBox(ComboBox comboBox)
        {
            // ComboBox'ın şablonundaki "PART_EditableTextBox" öğesini buluyoruz
            var textBox = comboBox.Template.FindName("PART_EditableTextBox", comboBox) as TextBox;

            return textBox; // Elde edilen TextBox'ı döndürüyoruz
        }

        private void ExtractButton_Click(object sender, RoutedEventArgs e)
        {
            if (FileListView.SelectedItem is FileItem selectedItem)
            {
                string selectedPath = selectedItem.Path;
                string extension = Path.GetExtension(selectedPath).ToLower();

                if (extension == ".yek" || extension == ".zip")
                {
                    var dialog = new System.Windows.Forms.FolderBrowserDialog
                    {
                        Description = "Arşivi çıkarmak için klasör seçin",
                        SelectedPath = currentDirectory
                    };

                    if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        string targetDirectory = dialog.SelectedPath;

                        try
                        {
                            if (extension == ".yek")
                            {
                                YekArchiveCreator.ExtractYekArchive(selectedPath, targetDirectory);
                                MessageBox.Show($"Arşiv başarıyla çıkarıldı: {targetDirectory}", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                            }
                            else if (extension == ".zip")
                            {
                                Process.Start(new ProcessStartInfo
                                {
                                    FileName = "explorer.exe",
                                    Arguments = $"/select,\"{selectedPath}\"",
                                    UseShellExecute = true
                                });
                                MessageBox.Show("ZIP dosyası sistemin varsayılan sıkıştırma aracına açıldı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                            }
                            LoadDirectory(currentDirectory); // Dizin güncellemesi
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show($"Arşiv çıkarılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                    }
                }
                else
                {
                    MessageBox.Show("Lütfen .yek veya .zip uzantılı bir dosya/klasör seçin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                MessageBox.Show("Lütfen önce bir dosya veya klasör seçin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (FileListView.SelectedItem is FileItem selectedItem)
            {
                string selectedPath = selectedItem.Path;

                var result = MessageBox.Show($"Silmek istediğinize emin misiniz?\n{selectedPath}", "Onay", MessageBoxButton.YesNo, MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        if (selectedItem.IsDirectory)
                        {
                            Directory.Delete(selectedPath, true);
                        }
                        else
                        {
                            File.Delete(selectedPath);
                        }
                        LoadDirectory(currentDirectory); // Dizin güncellemesi
                        MessageBox.Show("Dosya/klasör başarıyla silindi.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Silme başarısız: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            else
            {
                MessageBox.Show("Lütfen önce bir dosya veya klasör seçin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void FindButton_Click(object sender, RoutedEventArgs e)
        {
            
        }

        private void InfoButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Bilgi tıklandı - içerik eklenecek.");
        }

        private void RepairButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Onar tıklandı - içerik eklenecek.");
        }

        private void Eklebtn_Click(object sender, RoutedEventArgs e)
        {
            if (FileListView.SelectedItem is FileItem selectedItem)
            {
                string selectedPath = selectedItem.Path;

                // ArchiveWindow'u oluştur
                var archiveWindow = new ArchiveWindow()
                {
                    Owner = this
                };

                // Seçilen dosya/klasör yolunu ayarla
                archiveWindow.SetSelectedFilePath(selectedPath);

                bool? result = archiveWindow.ShowDialog();

                if (result == true)
                {
                    LoadDirectory(currentDirectory);
                }
            }
            else
            {
                MessageBox.Show("Lütfen önce bir dosya veya klasör seçin.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void MenuItem_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("ekle tıklandı - içerik eklenecek.");
        }

        private void MenuItem_Click_1(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("ekle tıklandı - içerik eklenecek.");
        }

        private void MenuItem_Click_2(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("ekle tıklandı - içerik eklenecek.");
        }

        private void OpenMenuItem_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("ekle tıklandı - içerik eklenecek.");

        }

        private void SaveMenuItem_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("ekle tıklandı - içerik eklenecek.");

        }

        private void CopyMenuItem_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("ekle tıklandı - içerik eklenecek.");

        }
    }
}
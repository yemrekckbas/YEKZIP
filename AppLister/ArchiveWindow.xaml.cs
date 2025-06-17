using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using YekArchive;

namespace YEKZİP
{
    public partial class ArchiveWindow : Window
    {
        private string? selectedFilePath;
        private const string YEK_EXTENSION = ".yek";
        private const string ZIP_EXTENSION = ".zip";

        // Sıkıştırma düzeyleri için sabit eşleme
        private static readonly Dictionary<string, string> CompressionLevelMapping = new()
        {
            { "en hızlı", "en hızlı" },
            { "hızlı", "hızlı" },
            { "normal", "normal" },
            { "yüksek", "yüksek" },
            { "çok yüksek", "çok yüksek" }
        };

        public ArchiveWindow()
        {
            InitializeComponent();
            InitializeComboBoxes();
        }

        public ArchiveWindow(string initialFilePath) : this()
        {
            SetSelectedFilePath(initialFilePath);
        }

        private void InitializeComboBoxes()
        {
            try
            {
                // Archive Name
                if (ArchiveNameComboBox != null)
                {
                    ArchiveNameComboBox.Items.Clear();
                    ArchiveNameComboBox.Items.Add(new ComboBoxItem { Content = "YeniArsiv" + YEK_EXTENSION });
                    ArchiveNameComboBox.SelectedIndex = 0;
                }

                // Archive Format
                if (ArchiveFormatComboBox != null)
                {
                    ArchiveFormatComboBox.SelectedIndex = 0; // Default: .yek
                    ArchiveFormatComboBox.SelectionChanged += ArchiveFormatComboBox_SelectionChanged;
                }

                // Compression Method
                if (ArchiveCompressionMethodComboBox != null)
                {
                    ArchiveCompressionMethodComboBox.SelectedIndex = 1; // Default: LZMA2
                    ArchiveCompressionMethodComboBox.ToolTip = new ToolTip
                    {
                        Content = "ZIP formatı seçildiğinde sıkıştırma yöntemi devre dışı bırakılır, çünkü ZIP yalnızca kendi sıkıştırma algoritmasını kullanır."
                    };
                }

                // Compression Level
                if (ArchiveCompressionLevelComboBox != null)
                {
                    ArchiveCompressionLevelComboBox.SelectedIndex = 4; // Default: Çok yüksek
                    ArchiveCompressionLevelComboBox.ToolTip = new ToolTip
                    {
                        Content = "Daha yüksek düzeyler daha iyi sıkıştırma sağlar ancak daha fazla zaman alır."
                    };
                }

                // Dictionary Size
                if (ArchiveDictionarySizeComboBox != null)
                {
                    ArchiveDictionarySizeComboBox.SelectedIndex = ArchiveDictionarySizeComboBox.Items.OfType<ComboBoxItem>()
                        .ToList().FindIndex(item => item.Content.ToString() == "128 MB");
                    ToolTip dictionaryTooltip = new ToolTip
                    {
                        Content = "Küçük dosyalar için 4 MB - 16 MB, büyük dosyalar için 32 MB - 256 MB önerilir. 124 KB'lık dosyalar için 128 MB idealdir. Büyük sözlük boyutları daha fazla bellek gerektirir."
                    };
                    ArchiveDictionarySizeComboBox.ToolTip = dictionaryTooltip;
                }

                // Word Size (NumFastBytes)
                if (WordSizeComboBox != null)
                {
                    WordSizeComboBox.SelectedIndex = WordSizeComboBox.Items.OfType<ComboBoxItem>()
                        .ToList().FindIndex(item => item.Content.ToString() == "273");
                    WordSizeComboBox.ToolTip = new ToolTip
                    {
                        Content = "Daha yüksek değerler (örn. 273) daha iyi sıkıştırma sağlar ancak daha fazla CPU kullanır. Önerilen: 128 veya 273."
                    };
                }

                // Match Finder
                if (MatchFinderComboBox != null)
                {
                    MatchFinderComboBox.Items.Clear();
                    MatchFinderComboBox.Items.Add(new ComboBoxItem { Content = "BT2" });
                    MatchFinderComboBox.Items.Add(new ComboBoxItem { Content = "BT4" });
                    MatchFinderComboBox.SelectedIndex = 1; // Default: BT4
                    MatchFinderComboBox.ToolTip = new ToolTip
                    {
                        Content = "BT4 dengeli sıkıştırma sağlar, BT2 ise hızlıdır."
                    };
                    // ZIP formatı seçildiğinde devre dışı bırak
                    ArchiveFormatComboBox.SelectionChanged += (s, e) =>
                    {
                        var selectedFormat = (ArchiveFormatComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString();
                        MatchFinderComboBox.IsEnabled = selectedFormat != ZIP_EXTENSION;
                        if (selectedFormat == ZIP_EXTENSION)
                        {
                            MatchFinderComboBox.SelectedIndex = -1;
                        }
                    };
                }

                // Solid Block Size
                if (SolidBlockSizeComboBox != null)
                {
                    SolidBlockSizeComboBox.SelectedIndex = 5; // Default: 256 MB
                    SolidBlockSizeComboBox.IsEnabled = false;
                }

                // Split Size
                if (SplitSizeComboBox != null)
                {
                    SplitSizeComboBox.SelectedIndex = 1; // Default: 100 MB
                    SplitSizeComboBox.IsEnabled = false;
                }

                // Thread Count
                if (ThreadCountComboBox != null)
                {
                    ThreadCountComboBox.Items.Clear();
                    ThreadCountComboBox.Items.Add(new ComboBoxItem { Content = "Otomatik" });
                    for (int i = 1; i <= Environment.ProcessorCount; i++)
                    {
                        ThreadCountComboBox.Items.Add(new ComboBoxItem { Content = i.ToString() });
                    }
                    ThreadCountComboBox.SelectedIndex = 0; // Default: Otomatik
                }

                // Hash Algorithm
                if (HashAlgorithmComboBox != null)
                {
                    HashAlgorithmComboBox.SelectedIndex = 0; // Default: SHA256
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ayarlar yüklenirken bir hata oluştu. Lütfen tekrar deneyin.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                LogErrorAsync($"ComboBox başlatma hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void ArchiveFormatComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                var selectedItem = ArchiveFormatComboBox.SelectedItem as ComboBoxItem;
                string selectedFormat = selectedItem?.Content?.ToString() ?? YEK_EXTENSION;
                string currentName = ArchiveNameComboBox.Text ?? "YeniArsiv";
                string nameWithoutExtension = Path.GetFileNameWithoutExtension(currentName);
                ArchiveNameComboBox.Text = nameWithoutExtension + selectedFormat;

                // ZIP seçildiğinde sıkıştırma yöntemi ve eşleşme bulucuyu devre dışı bırak
                ArchiveCompressionMethodComboBox.IsEnabled = selectedFormat != ZIP_EXTENSION;
                MatchFinderComboBox.IsEnabled = selectedFormat != ZIP_EXTENSION;
                if (selectedFormat == ZIP_EXTENSION)
                {
                    ArchiveCompressionMethodComboBox.SelectedIndex = -1;
                    MatchFinderComboBox.SelectedIndex = -1;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Arşiv formatı değiştirme hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SolidArchiveCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            if (SolidBlockSizeComboBox != null)
            {
                SolidBlockSizeComboBox.IsEnabled = true;
            }
        }

        private void SolidArchiveCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            if (SolidBlockSizeComboBox != null)
            {
                SolidBlockSizeComboBox.IsEnabled = false;
            }
        }

        private void SplitArchiveCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            if (SplitSizeComboBox != null)
            {
                SplitSizeComboBox.IsEnabled = true;
            }
        }

        private void SplitArchiveCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            if (SplitSizeComboBox != null)
            {
                SplitSizeComboBox.IsEnabled = false;
            }
        }

        public void SetSelectedFilePath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                {
                    throw new ArgumentException("Geçersiz veya mevcut olmayan klasör yolu.");
                }
                selectedFilePath = path;
                string name = Path.GetFileNameWithoutExtension(path);
                var selectedFormat = ArchiveFormatComboBox.SelectedItem as ComboBoxItem;
                string extension = selectedFormat?.Content?.ToString() ?? YEK_EXTENSION;
                ArchiveNameComboBox.Text = name + extension;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Klasör seçimi sırasında bir hata oluştu. Lütfen geçerli bir klasör seçin.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                LogErrorAsync($"Dosya yolu ayarlama hatası: {path}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private async void OkButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(selectedFilePath) || !Directory.Exists(selectedFilePath))
                {
                    MessageBox.Show("Lütfen geçerli bir klasör seçin! Arşivleme yalnızca klasörleri destekler.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var settings = await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    string archiveName = ArchiveNameComboBox.Text?.Trim() ?? "YeniArsiv";
                    var selectedFormat = ArchiveFormatComboBox.SelectedItem as ComboBoxItem;
                    string extension = selectedFormat?.Content?.ToString() ?? YEK_EXTENSION;
                    if (!archiveName.EndsWith(YEK_EXTENSION, StringComparison.OrdinalIgnoreCase) && !archiveName.EndsWith(ZIP_EXTENSION, StringComparison.OrdinalIgnoreCase))
                    {
                        archiveName += extension;
                    }
                    archiveName = string.Concat(archiveName.Split(Path.GetInvalidFileNameChars()));

                    string dictionarySizeText = (ArchiveDictionarySizeComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "128 MB";
                    string compressionLevelText = (ArchiveCompressionLevelComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString()?.ToLowerInvariant() ?? "çok yüksek";
                    string compressionLevel = CompressionLevelMapping.TryGetValue(compressionLevelText, out var mappedLevel) ? mappedLevel : "çok yüksek";
                    int wordSize = int.TryParse((WordSizeComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString(), out int parsed) ? Math.Max(5, Math.Min(parsed, 273)) : 273;
                    string matchFinder = (MatchFinderComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "BT4";
                    bool isSolid = SolidArchiveCheckBox?.IsChecked ?? false;
                    long solidBlockSize = isSolid && SolidBlockSizeComboBox?.SelectedItem != null && long.TryParse((SolidBlockSizeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString().Split(' ')[0], out long size) ? size * 1024 * 1024 : 0L;
                    bool splitArchive = SplitArchiveCheckBox?.IsChecked ?? false;
                    long splitSize = splitArchive && SplitSizeComboBox?.SelectedItem != null && long.TryParse((SplitSizeComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString().Split(' ')[0], out long split) ? split * 1024 * 1024 : 0L;
                    int threadCount = (ThreadCountComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString() == "Otomatik" ? Environment.ProcessorCount : int.TryParse((ThreadCountComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString(), out int parsedThread) ? Math.Max(1, Math.Min(parsedThread, Environment.ProcessorCount)) : Environment.ProcessorCount;
                    string hashAlgorithm = (HashAlgorithmComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "SHA256";
                    bool deleteAfterArchive = DeleteAfterArchiveCheckBox?.IsChecked ?? false;
                    bool testArchive = TestArchiveCheckBox?.IsChecked ?? false;

                    // Ayarları doğrula
                    if (extension != ZIP_EXTENSION)
                    {
                        // Sözcük boyutu doğrulaması
                        if (wordSize < 5 || wordSize > 273)
                        {
                            throw new ArgumentException("Sözcük boyutu 5 ile 273 arasında olmalıdır.");
                        }

                        // Sözlük boyutu doğrulaması
                        if (!dictionarySizeText.Contains("MB") || !long.TryParse(dictionarySizeText.Split(' ')[0], out long dictSizeMB))
                        {
                            throw new ArgumentException("Geçersiz sözlük boyutu formatı. Lütfen geçerli bir MB değeri seçin (örneğin, 128 MB).");
                        }
                        if (dictSizeMB * 1024 * 1024 > 256 * 1024 * 1024)
                        {
                            throw new ArgumentException("Sözlük boyutu 256 MB'ı aşmamalıdır.");
                        }

                        // Eşleşme bulucu doğrulaması
                        if (matchFinder != "BT2" && matchFinder != "BT4")
                        {
                            throw new ArgumentException("Geçersiz eşleşme bulucu. BT2 veya BT4 seçilmelidir.");
                        }
                    }

                    return new
                    {
                        ArchiveName = archiveName,
                        Extension = extension,
                        DictionarySizeText = dictionarySizeText,
                        CompressionLevel = compressionLevel,
                        WordSize = wordSize,
                        MatchFinder = matchFinder,
                        IsSolid = isSolid,
                        SolidBlockSize = solidBlockSize,
                        SplitArchive = splitArchive,
                        SplitSize = splitSize,
                        ThreadCount = threadCount,
                        HashAlgorithm = hashAlgorithm,
                        DeleteAfterArchive = deleteAfterArchive,
                        TestArchive = testArchive
                    };
                });

                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string outputPath = Path.Combine(desktopPath, settings.ArchiveName);

                if (File.Exists(outputPath))
                {
                    var result = MessageBox.Show($"Dosya zaten mevcut: {settings.ArchiveName}. Üzerine yazılsın mı?", "Uyarı", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (result != MessageBoxResult.Yes)
                    {
                        return;
                    }
                }

                byte compressionMethod = GetCompressionMethod(settings.Extension);
                var dictionarySize = new YekArchive.DictionarySize(settings.DictionarySizeText);

                var progressWindow = new ArchiveProgressWindow(
                    inputDirectory: selectedFilePath,
                    outputPath: outputPath,
                    compressionType: (YekArchive.CompressionType)compressionMethod,
                    dictionarySize: dictionarySize,
                    compressionLevel: settings.CompressionLevel,
                    isSolid: settings.IsSolid,
                    wordSize: settings.WordSize,
                    solidBlockSize: settings.SolidBlockSize,
                    splitSize: settings.SplitSize,
                    threadCount: settings.ThreadCount,
                    hashAlgorithm: settings.HashAlgorithm,
                    deleteAfterArchive: settings.DeleteAfterArchive,
                    testArchive: settings.TestArchive,
                    lzma2MatchFinder: settings.MatchFinder
                )
                {
                    Owner = this
                };

                bool? dialogResult = progressWindow.ShowDialog();
                if (dialogResult == true)
                {
                    MessageBox.Show($"Arşiv başarıyla oluşturuldu: {outputPath}", "Başarılı", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show("Arşivleme işlemi iptal edildi veya başarısız oldu.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show($"Geçersiz ayar: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                await LogErrorAsync($"Arşivleme başlatma hatası (Geçersiz ayar): {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Arşiv oluşturulurken bir hata oluştu. Lütfen ayarlarınızı kontrol edin ve tekrar deneyin.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                await LogErrorAsync($"Arşivleme başlatma hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private byte GetCompressionMethod(string archiveExtension)
        {
            try
            {
                if (archiveExtension.Equals(ZIP_EXTENSION, StringComparison.OrdinalIgnoreCase))
                {
                    return YekArchiveCreator.COMPRESSION_LZMA2; // 1
                }

                string selectedContent = Application.Current.Dispatcher.Invoke(() =>
                {
                    var selected = ArchiveCompressionMethodComboBox?.SelectedItem as ComboBoxItem;
                    return selected?.Content?.ToString();
                });

                return selectedContent switch
                {
                    "LZMA" => YekArchiveCreator.COMPRESSION_LZMA, // 0
                    "LZMA2" => YekArchiveCreator.COMPRESSION_LZMA2, // 1
                    _ => YekArchiveCreator.COMPRESSION_LZMA2 // Varsayılan: 1
                };
            }
            catch (Exception ex)
            {
                MessageBox.Show("Sıkıştırma yöntemi seçilirken hata oluştu. Varsayılan yöntem (LZMA2) kullanılıyor.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                LogErrorAsync($"Sıkıştırma yöntemi alma hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                return YekArchiveCreator.COMPRESSION_LZMA2; // 1
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void HelpButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Arşiv oluşturmak için bir klasör seçtikten sonra sıkıştırma ayarlarını seçip 'Tamam' butonuna tıklayın.\n\n" +
                            "Arşiv Biçimi: .yek veya .zip seçebilirsiniz.\n" +
                            "Sıkıştırma Yöntemi: LZMA veya LZMA2 (.zip için otomatik olarak ZIP kullanılır).\n" +
                            "Sıkıştırma Düzeyi: Daha yüksek düzeyler daha iyi sıkıştırma sağlar ancak daha yavaştır.\n" +
                            "Sözlük Boyutu: Büyük dosyalar için daha büyük boyutlar önerilir (örn. 128 MB).\n" +
                            "Sözcük Boyutu: Daha yüksek değerler daha iyi sıkıştırma sağlar (örn. 273).\n" +
                            "Eşleşme Bulucu: BT4 dengeli, BT2 hızlıdır.\n" +
                            "Katı Arşiv: Daha iyi sıkıştırma sağlar ancak çıkarma işlemi yavaş olabilir.\n" +
                            "Parçalara Böl: Arşivi belirtilen boyutlarda birden fazla parçaya böler.\n" +
                            "İş Parçacığı Sayısı: Daha yüksek değerler işlemi hızlandırır ancak daha fazla CPU kullanır.\n" +
                            "Hash Algoritması: Dosya bütünlüğü için kullanılır (örn. SHA256, SHA512).",
                            "Yardım", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void GozatButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dialog = new System.Windows.Forms.FolderBrowserDialog
                {
                    Description = "Klasör Seç",
                    ShowNewFolderButton = false
                };

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    SetSelectedFilePath(dialog.SelectedPath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Klasör seçimi sırasında bir hata oluştu. Lütfen tekrar deneyin.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                LogErrorAsync($"Klasör seçme hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void ResetCheckboxes()
        {
            try
            {
                if (DeleteAfterArchiveCheckBox != null) DeleteAfterArchiveCheckBox.IsChecked = false;
                if (SolidArchiveCheckBox != null) SolidArchiveCheckBox.IsChecked = false;
                if (TestArchiveCheckBox != null) TestArchiveCheckBox.IsChecked = false;
                if (KeepDirectoryStructureCheckBox != null) KeepDirectoryStructureCheckBox.IsChecked = true;
                if (StoreFileTimeCheckBox != null) StoreFileTimeCheckBox.IsChecked = true;
                if (SplitArchiveCheckBox != null) SplitArchiveCheckBox.IsChecked = false;
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Checkbox sıfırlama hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void EnableAllControls()
        {
            try
            {
                if (ArchiveFormatComboBox != null) ArchiveFormatComboBox.IsEnabled = true;
                if (ArchiveCompressionMethodComboBox != null) ArchiveCompressionMethodComboBox.IsEnabled = true;
                if (ArchiveCompressionLevelComboBox != null) ArchiveCompressionLevelComboBox.IsEnabled = true;
                if (ArchiveDictionarySizeComboBox != null) ArchiveDictionarySizeComboBox.IsEnabled = true;
                if (WordSizeComboBox != null) WordSizeComboBox.IsEnabled = true;
                if (MatchFinderComboBox != null) MatchFinderComboBox.IsEnabled = true;
                if (SolidBlockSizeComboBox != null) SolidBlockSizeComboBox.IsEnabled = SolidArchiveCheckBox?.IsChecked ?? false;
                if (SplitSizeComboBox != null) SplitSizeComboBox.IsEnabled = SplitArchiveCheckBox?.IsChecked ?? false;
                if (ThreadCountComboBox != null) ThreadCountComboBox.IsEnabled = true;
                if (HashAlgorithmComboBox != null) HashAlgorithmComboBox.IsEnabled = true;
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Kontrolleri etkinleştirme hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetArchiveFormat(string format)
        {
            try
            {
                var item = ArchiveFormatComboBox?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == format);
                if (item != null)
                {
                    ArchiveFormatComboBox.SelectedItem = item;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Arşiv formatı ayarlama hatası: {format}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetCompressionMethod(string method)
        {
            try
            {
                var item = ArchiveCompressionMethodComboBox?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == method);
                if (item != null)
                {
                    ArchiveCompressionMethodComboBox.SelectedItem = item;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Sıkıştırma yöntemi ayarlama hatası: {method}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetCompressionLevel(string level)
        {
            try
            {
                var item = ArchiveCompressionLevelComboBox?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == level);
                if (item != null)
                {
                    ArchiveCompressionLevelComboBox.SelectedItem = item;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Sıkıştırma düzeyi ayarlama hatası: {level}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetDictionarySize(string size)
        {
            try
            {
                var item = ArchiveDictionarySizeComboBox?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == size);
                if (item != null)
                {
                    ArchiveDictionarySizeComboBox.SelectedItem = item;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Sözlük boyutu ayarlama hatası: {size}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetWordSize(string size)
        {
            try
            {
                var item = WordSizeComboBox?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == size);
                if (item != null)
                {
                    WordSizeComboBox.SelectedItem = item;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Sözcük boyutu ayarlama hatası: {size}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetMatchFinder(string matchFinder)
        {
            try
            {
                var item = MatchFinderComboBox?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == matchFinder);
                if (item != null)
                {
                    MatchFinderComboBox.SelectedItem = item;
                }
                else
                {
                    MatchFinderComboBox.SelectedItem = MatchFinderComboBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == "BT4");
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Eşleşme bulucu ayarlama hatası: {matchFinder}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetSolidBlockSize(string size)
        {
            try
            {
                var item = SolidBlockSizeComboBox?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Content.ToString() == size);
                if (item != null)
                {
                    SolidBlockSizeComboBox.SelectedItem = item;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Katı arşiv blok boyutu ayarlama hatası: {size}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private void SetCheckboxState(string checkboxText, bool isChecked)
        {
            try
            {
                switch (checkboxText)
                {
                    case "Katı arşiv oluştur":
                        if (SolidArchiveCheckBox != null) SolidArchiveCheckBox.IsChecked = isChecked;
                        break;
                    case "Arşivleme sonrasında dosyaları sil":
                        if (DeleteAfterArchiveCheckBox != null) DeleteAfterArchiveCheckBox.IsChecked = isChecked;
                        break;
                    case "Arşivlenmiş dosyaları sına":
                        if (TestArchiveCheckBox != null) TestArchiveCheckBox.IsChecked = isChecked;
                        break;
                    case "Klasör yapısını koru":
                        if (KeepDirectoryStructureCheckBox != null) KeepDirectoryStructureCheckBox.IsChecked = isChecked;
                        break;
                    case "Dosya zaman bilgisini sakla":
                        if (StoreFileTimeCheckBox != null) StoreFileTimeCheckBox.IsChecked = isChecked;
                        break;
                    case "Parçalara böl":
                        if (SplitArchiveCheckBox != null) SplitArchiveCheckBox.IsChecked = isChecked;
                        break;
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Checkbox ayarlama hatası: {checkboxText}, Hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private async Task LogErrorAsync(string message)
        {
            try
            {
                string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "archive_window_error.log");
                await File.AppendAllTextAsync(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}: {message}\n");
                Debug.WriteLine($"Error: {message}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LogError hatası: {ex.Message}");
            }
        }

        private void HashAlgorithmComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

        }
    }
}
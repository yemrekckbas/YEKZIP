using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using YekArchive;

namespace YEKZİP
{
    public partial class ArchiveProgressWindow : Window
    {
        private readonly string inputDirectory; // Giriş klasörü
        private readonly string outputPath; // Çıkış dosya yolu
        private readonly YekArchive.CompressionType compressionType; // Sıkıştırma türü
        private readonly DictionarySize dictionarySize; // Sözlük boyutu
        private readonly string compressionLevel; // Sıkıştırma seviyesi
        private readonly bool isSolid; // Katı arşivleme durumu
        private readonly int wordSize; // Kelime boyutu
        private readonly long solidBlockSize; // Katı blok boyutu
        private readonly long splitSize; // Bölme boyutu
        private readonly int threadCount; // İş parçacığı sayısı
        private readonly string hashAlgorithm; // Hash algoritması
        private readonly bool testArchive; // Arşiv testi yapılıp yapılmayacağı
        private readonly string lzma2MatchFinder; // Eşleşme bulucu
        private readonly bool deleteAfterArchive; // Arşivlemeden sonra silme
        private CancellationTokenSource cts; // İptal işlemi için token
        private bool isPaused; // Duraklatma durumu
        private ManualResetEventSlim pauseEvent; // Duraklatma olayı

        public ArchiveProgressWindow(
            string inputDirectory,
            string outputPath,
            YekArchive.CompressionType compressionType,
            DictionarySize dictionarySize,
            string compressionLevel,
            bool isSolid,
            int wordSize,
            long solidBlockSize,
            long splitSize,
            int threadCount,
            string hashAlgorithm,
            bool deleteAfterArchive,
            bool testArchive,
            string lzma2MatchFinder = "BT4") // Varsayılan BT4
        {
            InitializeComponent();
            this.inputDirectory = inputDirectory ?? throw new ArgumentNullException(nameof(inputDirectory), "Giriş klasörü belirtilmelidir.");
            this.outputPath = outputPath ?? throw new ArgumentNullException(nameof(outputPath), "Çıkış dosyası yolu belirtilmelidir.");
            this.compressionType = compressionType;
            this.dictionarySize = dictionarySize ?? throw new ArgumentNullException(nameof(dictionarySize), "Sözlük boyutu belirtilmelidir.");
            this.compressionLevel = compressionLevel?.ToLowerInvariant() ?? "yüksek";
            this.isSolid = isSolid && GetTotalSize() < 1 * 1024 * 1024 * 1024; // 1 GB'dan büyükse katı arşivleme kapalı
            this.wordSize = Math.Max(5, Math.Min(wordSize > 0 ? wordSize : 128, 273));
            this.solidBlockSize = solidBlockSize > 0 ? Math.Min(solidBlockSize, 32 * 1024 * 1024) : 32 * 1024 * 1024;
            this.splitSize = splitSize >= 0 ? splitSize : 0;
            this.threadCount = threadCount > 0 ? Math.Min(threadCount, Environment.ProcessorCount) : Environment.ProcessorCount;
            this.hashAlgorithm = hashAlgorithm ?? "SHA256";
            this.deleteAfterArchive = deleteAfterArchive;
            this.testArchive = testArchive;
            // Eşleşme bulucu doğrulama
            this.lzma2MatchFinder = (lzma2MatchFinder == "BT2" || lzma2MatchFinder == "BT4") ? lzma2MatchFinder : "BT4";
            if (lzma2MatchFinder != this.lzma2MatchFinder)
            {
                LogErrorAsync($"Geçersiz eşleşme bulucu: {lzma2MatchFinder}. Varsayılan olarak BT4 kullanılıyor.");
            }
            this.cts = new CancellationTokenSource();
            this.isPaused = false;
            this.pauseEvent = new ManualResetEventSlim(true); // Başlangıçta duraklatılmamış

            Loaded += ArchiveProgressWindow_Loaded;
            Closing += ArchiveProgressWindow_Closing;
        }

        private async void ArchiveProgressWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    ProgressBar.Value = 0;
                    CurrentFileTextBlock.Text = "Başlatılıyor...";
                    ProcessedFilesTextBlock.Text = "0 / 0";
                    RemainingTimeTextBlock.Text = "Hesaplanıyor...";
                    TotalSizeTextBlock.Text = "0 B / 0 B";
                    CompressionRatioTextBlock.Text = "0%";
                    ElapsedTimeTextBlock.Text = "00:00:00";
                    SpeedTextBlock.Text = "0 B/s";
                    ProcessedSizeTextBlock.Text = "0 B";
                    CompressedSizeTextBlock.Text = "0 B";
                    StatusTextBlock.Text = "Başlatılıyor...";
                    ErrorTextBlock.Visibility = Visibility.Collapsed;
                    PauseButton.Content = "Duraklat";
                }, DispatcherPriority.Normal);

                await StartArchiving();
            }
            catch (Exception ex)
            {
                await LogErrorAsync($"Arşivleme başlatma hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                await ShowErrorMessageAsync($"Arşivleme başlatılırken hata oluştu: {ex.Message}", true);
            }
        }

        private async Task StartArchiving()
        {
            try
            {
                var startTime = DateTime.Now;
                var lastProgressUpdate = DateTime.MinValue;
                var lastReportedSize = 0L;
                var stopwatch = Stopwatch.StartNew();

                var progress = new Progress<YekArchive.ArchiveProgressEventArgs>(args =>
                {
                    // 500ms'den kısa sürede aynı boyutta güncelleme gelirse atla
                    if (DateTime.Now - lastProgressUpdate < TimeSpan.FromMilliseconds(500) && args.ProcessedSize == lastReportedSize)
                        return;

                    Dispatcher.InvokeAsync(() =>
                    {
                        try
                        {
                            if (args.TotalSize > 0)
                            {
                                double progressPercentage = (args.ProcessedSize * 100.0) / args.TotalSize;
                                ProgressBar.Value = Math.Min(progressPercentage, 100);
                                CompressionRatioTextBlock.Text = $"{progressPercentage:F1}%";
                                TotalSizeTextBlock.Text = $"{FormatSize(args.ProcessedSize)} / {FormatSize(args.TotalSize)}";
                                ProcessedFilesTextBlock.Text = $"{args.ProcessedFiles} / {args.TotalFiles}";
                                CurrentFileTextBlock.Text = string.IsNullOrEmpty(args.CurrentFile) ? "Bilinmeyen dosya" : Path.GetFileName(args.CurrentFile);
                                ProcessedSizeTextBlock.Text = FormatSize(args.ProcessedSize);
                                CompressedSizeTextBlock.Text = FormatSize(args.CompressedSize);

                                StatusTextBlock.Text = isPaused ? "Duraklatıldı" : (string.IsNullOrEmpty(args.FileStatus) ? "Sıkıştırılıyor" : args.FileStatus);
                                if (!string.IsNullOrEmpty(args.ErrorMessage))
                                {
                                    ErrorTextBlock.Text = args.ErrorMessage;
                                    ErrorTextBlock.Visibility = Visibility.Visible;
                                    // Hata mesajı göster ve pencereyi kapat
                                    ShowErrorMessageAsync(args.ErrorMessage, true);
                                }
                                else
                                {
                                    ErrorTextBlock.Visibility = Visibility.Collapsed;
                                }

                                TimeSpan elapsed = stopwatch.Elapsed;
                                ElapsedTimeTextBlock.Text = $"{elapsed.Hours:D2}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";

                                double speed = args.ProcessedSize / Math.Max(elapsed.TotalSeconds, 1);
                                SpeedTextBlock.Text = $"{FormatSize((long)speed)}/s";

                                if (args.ProcessedSize > 10 * 1024 * 1024 && elapsed.TotalSeconds > 0 && speed > 0)
                                {
                                    long remainingBytes = args.TotalSize - args.ProcessedSize;
                                    double secondsRemaining = remainingBytes / speed;
                                    TimeSpan remaining = TimeSpan.FromSeconds(secondsRemaining);
                                    RemainingTimeTextBlock.Text = $"{remaining.Hours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";
                                }
                                else
                                {
                                    RemainingTimeTextBlock.Text = "Hesaplanıyor...";
                                }
                            }
                            else
                            {
                                ProgressBar.Value = 0;
                                TotalSizeTextBlock.Text = "0 B / 0 B";
                                CompressionRatioTextBlock.Text = "0%";
                                ProcessedSizeTextBlock.Text = "0 B";
                                CompressedSizeTextBlock.Text = "0 B";
                                RemainingTimeTextBlock.Text = "Hesaplanıyor...";
                                StatusTextBlock.Text = isPaused ? "Duraklatıldı" : "Başlatılıyor...";
                            }
                        }
                        catch (Exception ex)
                        {
                            LogErrorAsync($"İlerleme güncelleme hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                        }
                    }, DispatcherPriority.Normal);

                    lastProgressUpdate = DateTime.Now;
                    lastReportedSize = args.ProcessedSize;
                });

                // compressionType'ı doğru byte değerine çevir
                byte compressionMethod = compressionType switch
                {
                    YekArchive.CompressionType.ZIP => YekArchiveCreator.COMPRESSION_LZMA2, // 1
                    YekArchive.CompressionType.LZMA => YekArchiveCreator.COMPRESSION_LZMA, // 0
                    YekArchive.CompressionType.LZMA2 => YekArchiveCreator.COMPRESSION_LZMA2, // 1
                    _ => YekArchiveCreator.COMPRESSION_LZMA2 // Varsayılan: 1
                };

                await LogProgressAsync($"Arşivleme başlatılıyor, compressionMethod: {compressionMethod}, lzma2MatchFinder: {lzma2MatchFinder}");

                // Arşivleme işlemini başlat
                await Task.Run(async () =>
                {
                    await YekArchiveCreator.CreateYekArchive(
                        inputDirectory: inputDirectory,
                        archivePath: outputPath,
                        compressionMethod: compressionMethod,
                        dictionarySize: dictionarySize,
                        progress: progress,
                        cancellationToken: cts.Token,
                        compressionLevel: compressionLevel,
                        isSolid: isSolid,
                        wordSize: wordSize,
                        solidBlockSize: solidBlockSize,
                        splitSize: splitSize,
                        threadCount: threadCount,
                        hashAlgorithm: hashAlgorithm,
                        matchFinder: lzma2MatchFinder,
                        pauseEvent: pauseEvent);
                });

                // Arşiv testi
                if (testArchive)
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        CurrentFileTextBlock.Text = "Arşiv test ediliyor...";
                        StatusTextBlock.Text = "Test Ediliyor";
                    }, DispatcherPriority.Normal);

                    try
                    {
                        var archiveInfo = YekArchiveCreator.GetArchiveInfo(outputPath);
                        await LogProgressAsync($"Arşiv testi başarılı: {archiveInfo.Files.Count} dosya bulundu.");
                    }
                    catch (Exception ex)
                    {
                        await LogErrorAsync($"Arşiv testi hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                        await ShowErrorMessageAsync($"Arşiv testi başarısız: {ex.Message}", true);
                        return;
                    }
                }

                // Arşivlemeden sonra dosyaları sil
                if (deleteAfterArchive)
                {
                    try
                    {
                        Directory.Delete(inputDirectory, true);
                        await LogProgressAsync("Orijinal dosyalar silindi.");
                    }
                    catch (Exception ex)
                    {
                        await LogErrorAsync($"Dosyalar silinirken hata: {ex.Message}\nStackTrace: {ex.StackTrace}");
                        await ShowErrorMessageAsync($"Dosyalar silinirken hata: {ex.Message}", true);
                        return;
                    }
                }

                // Başarı mesajı ve pencere kapatma
                await LogProgressAsync("Arşivleme başarıyla tamamlandı.");
                await Dispatcher.InvokeAsync(() =>
                {
                    StatusTextBlock.Text = "Tamamlandı";
                    MessageBox.Show(this, $"Arşiv başarıyla oluşturuldu: {outputPath}", "Başarılı", MessageBoxButton.OK, MessageBoxImage.Information);
                    DialogResult = true;
                    Close();
                }, DispatcherPriority.Normal);
            }
            catch (OperationCanceledException)
            {
                await LogProgressAsync("Arşivleme işlemi iptal edildi.");
                await Dispatcher.InvokeAsync(() =>
                {
                    StatusTextBlock.Text = "İptal Edildi";
                    MessageBox.Show(this, "Arşivleme işlemi kullanıcı tarafından iptal edildi.", "İptal", MessageBoxButton.OK, MessageBoxImage.Information);
                    DialogResult = false;
                    Close();
                }, DispatcherPriority.Normal);
            }
            catch (Exception ex)
            {
                await LogErrorAsync($"Arşivleme hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                await ShowErrorMessageAsync($"Arşivleme sırasında hata oluştu: {ex.Message}", true);
            }
            finally
            {
                // Kaynakları temizle
                cts?.Dispose();
                cts = null;
                pauseEvent?.Dispose();
                pauseEvent = null;
            }
        }

        private void BackgroundButton_Click(object sender, RoutedEventArgs e)
        {
            LogProgressAsync("Arka plana alma işlemi başlatıldı (işlevsellik uygulanmadı).");
            Dispatcher.InvokeAsync(() =>
            {
                MessageBox.Show(this, "Arka plan özelliği henüz uygulanmadı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
            }, DispatcherPriority.Normal);
        }

        private void PauseButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!isPaused)
                {
                    pauseEvent.Reset(); // Duraklat
                    Dispatcher.InvokeAsync(() =>
                    {
                        PauseButton.Content = "Devam";
                        StatusTextBlock.Text = "Duraklatıldı";
                    }, DispatcherPriority.Normal);
                    isPaused = true;
                    LogProgressAsync("Arşivleme duraklatıldı.");
                }
                else
                {
                    pauseEvent.Set(); // Devam et
                    Dispatcher.InvokeAsync(() =>
                    {
                        PauseButton.Content = "Duraklat";
                        StatusTextBlock.Text = "Sıkıştırılıyor";
                    }, DispatcherPriority.Normal);
                    isPaused = false;
                    LogProgressAsync("Arşivleme devam ediyor.");
                }
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Duraklat/Devam hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                ShowErrorMessageAsync($"Duraklatma işlemi başarısız: {ex.Message}", true);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                cts?.Cancel();
                LogProgressAsync("İptal işlemi başlatıldı.");
                Dispatcher.InvokeAsync(() =>
                {
                    StatusTextBlock.Text = "İptal Ediliyor";
                }, DispatcherPriority.Normal);
            }
            catch (Exception ex)
            {
                LogErrorAsync($"İptal hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                ShowErrorMessageAsync($"İptal işlemi başarısız: {ex.Message}", true);
            }
        }

        private void ArchiveProgressWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                if (cts != null && !cts.IsCancellationRequested)
                {
                    cts.Cancel();
                }
                cts?.Dispose();
                cts = null;
                pauseEvent?.Dispose();
                pauseEvent = null;
                LogProgressAsync("Pencere kapatılıyor.");
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Pencere kapatma hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
            }
        }

        private string FormatSize(long bytes)
        {
            string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
            int counter = 0;
            decimal number = bytes;
            while (Math.Round(number / 1024) >= 1 && counter < suffixes.Length - 1)
            {
                number /= 1024;
                counter++;
            }
            return $"{number:F2} {suffixes[counter]}";
        }

        private long GetTotalSize()
        {
            try
            {
                long totalSize = 0;
                foreach (var file in Directory.EnumerateFiles(inputDirectory, "*.*", SearchOption.AllDirectories))
                {
                    try
                    {
                        totalSize += new FileInfo(file).Length;
                    }
                    catch (Exception ex)
                    {
                        LogErrorAsync($"Dosya boyutu okuma hatası: {file}, Hata: {ex.Message}");
                    }
                }
                return totalSize;
            }
            catch (Exception ex)
            {
                LogErrorAsync($"Toplam boyut hesaplama hatası: {ex.Message}\nStackTrace: {ex.StackTrace}");
                return 0;
            }
        }

        private Task LogProgressAsync(string message)
        {
            try
            {
                string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "archive_progress.log");
                return File.AppendAllTextAsync(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}: {message}\n")
                    .ContinueWith(_ => Debug.WriteLine($"İlerleme: {message}"), TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LogProgress hatası: {ex.Message}");
                return Task.CompletedTask;
            }
        }

        private Task LogErrorAsync(string message)
        {
            try
            {
                string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "archive_progress_error.log");
                return File.AppendAllTextAsync(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}: {message}\n")
                    .ContinueWith(_ => Debug.WriteLine($"Hata: {message}"), TaskScheduler.Default);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LogError hatası: {ex.Message}");
                return Task.CompletedTask;
            }
        }

        private Task ShowErrorMessageAsync(string message, bool closeApplication)
        {
            return Dispatcher.InvokeAsync(() =>
            {
                StatusTextBlock.Text = "Hata Oluştu";
                MessageBox.Show(this, message, "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
                DialogResult = false;
                if (closeApplication)
                {
                    Close();
                }
            }, DispatcherPriority.Normal).Task;
        }
    }
}
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using SevenZip;
using SevenZip.Compression.LZMA;
using System.Threading;
using System.Threading.Tasks;
using YekArchive;

namespace YEKZİP
{
    public static class CompressionHelper
    {
        // Sabitler
        private const int BUFFER_SIZE = 128 * 1024; // Dosya akışı için tampon boyutu
        private const int DEFAULT_DICTIONARY_SIZE = 8 * 1024 * 1024; // 8 MB varsayılan sözlük boyutu
        private const string DEFAULT_MATCH_FINDER = "bt2"; // Varsayılan eşleşme bulucu
        private const int DEFAULT_NUM_FAST_BYTES = 64; // Varsayılan hızlı bayt sayısı

        // LZMA için yapılandırma
        private static int _lzmaDictionarySize = DEFAULT_DICTIONARY_SIZE;
        private static string _lzmaMatchFinder = DEFAULT_MATCH_FINDER;
        private static int _lzmaAlgorithm = 1; // Normal
        private static int _lzmaNumFastBytes = DEFAULT_NUM_FAST_BYTES;

        // LZMA2 için yapılandırma
        private static int _lzma2DictionarySize = DEFAULT_DICTIONARY_SIZE;
        private static string _lzma2MatchFinder = DEFAULT_MATCH_FINDER;
        private static int _lzma2Algorithm = 1; // Normal
        private static int _lzma2NumFastBytes = DEFAULT_NUM_FAST_BYTES;

        /// <summary>
        /// Sıkıştırma ayarlarını temsil eden sınıf.
        /// </summary>
        public class CompressionOptions
        {
            public string CompressionMethod { get; set; } = "LZMA2"; // LZMA, LZMA2, ZIP
            public long DictionarySize { get; set; } = DEFAULT_DICTIONARY_SIZE;
            public string CompressionLevel { get; set; } = "Normal";
            public string MatchFinder { get; set; } = DEFAULT_MATCH_FINDER;
            public int WordSize { get; set; } = DEFAULT_NUM_FAST_BYTES;
            public bool IsSolid { get; set; } = true;
            public long SolidBlockSize { get; set; } = 256 * 1024 * 1024; // 256 MB
            public long SplitSize { get; set; } = 0; // 0 = bölme yok
            public int ThreadCount { get; set; } = Environment.ProcessorCount;
            public string HashAlgorithm { get; set; } = "SHA256";

            public void Validate()
            {
                if (!new[] { "LZMA", "LZMA2", "ZIP" }.Contains(CompressionMethod.ToUpper()))
                    throw new ArgumentException("Geçersiz sıkıştırma yöntemi. Seçenekler: LZMA, LZMA2, ZIP.");
                DictionarySize = Math.Min(Math.Max(DictionarySize, 64 * 1024), 256 * 1024 * 1024); // 64 KB - 256 MB
                if (!new[] { "en hızlı", "hızlı", "normal", "yüksek", "çok yüksek" }.Contains(CompressionLevel.ToLower()))
                    CompressionLevel = "normal";
                MatchFinder = ValidateMatchFinder(MatchFinder);
                WordSize = Math.Max(16, Math.Min(WordSize, 273));
                ThreadCount = Math.Max(1, Math.Min(ThreadCount, Environment.ProcessorCount));
                if (!new[] { "SHA256", "SHA1", "MD5" }.Contains(HashAlgorithm.ToUpper()))
                    HashAlgorithm = "SHA256";
            }

            public void PrintSummary()
            {
                Console.WriteLine("Sıkıştırma Ayarları Özeti:");
                Console.WriteLine($" - Yöntem: {CompressionMethod}");
                Console.WriteLine($" - Sözlük Boyutu: {DictionarySize / (1024 * 1024)} MB");
                Console.WriteLine($" - Sıkıştırma Seviyesi: {CompressionLevel}");
                Console.WriteLine($" - Eşleşme Bulucu: {MatchFinder}");
                Console.WriteLine($" - Kelime Boyutu: {WordSize}");
                Console.WriteLine($" - Katı Arşiv: {(IsSolid ? "Evet" : "Hayır")}");
                Console.WriteLine($" - Katı Blok Boyutu: {SolidBlockSize / (1024 * 1024)} MB");
                Console.WriteLine($" - Bölümleme Boyutu: {(SplitSize == 0 ? "Yok" : $"{SplitSize / (1024 * 1024)} MB")}");
                Console.WriteLine($" - İş Parçacığı Sayısı: {ThreadCount}");
                Console.WriteLine($" - Karma Algoritması: {HashAlgorithm}");
            }
        }

        /// <summary>
        /// Kullanıcıdan interaktif olarak sıkıştırma ayarlarını alır.
        /// </summary>
        public static CompressionOptions GetUserCompressionOptions()
        {
            var options = new CompressionOptions();
            Console.WriteLine("Sıkıştırma Ayarlarını Yapılandırın (Varsayılan değerler için Enter tuşuna basın):");

            // Sıkıştırma Yöntemi
            Console.WriteLine("Sıkıştırma Yöntemi (LZMA, LZMA2, ZIP) [Varsayılan: LZMA2]: ");
            string method = Console.ReadLine()?.Trim().ToUpper();
            options.CompressionMethod = string.IsNullOrWhiteSpace(method) ? "LZMA2" : method;

            // Sözlük Boyutu
            Console.WriteLine("Sözlük Boyutu (MB cinsinden, 0.06 - 256) [Varsayılan: 8]: ");
            if (int.TryParse(Console.ReadLine()?.Trim(), out int dictSizeMB))
                options.DictionarySize = dictSizeMB * 1024 * 1024;
            else
                options.DictionarySize = DEFAULT_DICTIONARY_SIZE;

            // Sıkıştırma Seviyesi
            Console.WriteLine("Sıkıştırma Seviyesi (en hızlı, hızlı, normal, yüksek, çok yüksek) [Varsayılan: normal]: ");
            string level = Console.ReadLine()?.Trim().ToLower();
            options.CompressionLevel = string.IsNullOrWhiteSpace(level) ? "normal" : level;

            // Eşleşme Bulucu
            Console.WriteLine("Eşleşme Bulucu (bt2, bt4) [Varsayılan: bt2]: ");
            string finder = Console.ReadLine()?.Trim().ToLower();
            options.MatchFinder = string.IsNullOrWhiteSpace(finder) ? DEFAULT_MATCH_FINDER : finder;

            // Kelime Boyutu
            Console.WriteLine("Kelime Boyutu (16 - 273) [Varsayılan: 64]: ");
            if (int.TryParse(Console.ReadLine()?.Trim(), out int wordSize))
                options.WordSize = wordSize;
            else
                options.WordSize = DEFAULT_NUM_FAST_BYTES;

            // Katı Arşiv
            Console.WriteLine("Katı Arşiv Kullanılsın mı? (evet/hayır) [Varsayılan: evet]: ");
            string solid = Console.ReadLine()?.Trim().ToLower();
            options.IsSolid = solid != "hayır";

            // Katı Blok Boyutu
            Console.WriteLine("Katı Blok Boyutu (MB cinsinden) [Varsayılan: 256]: ");
            if (int.TryParse(Console.ReadLine()?.Trim(), out int blockSizeMB))
                options.SolidBlockSize = blockSizeMB * 1024 * 1024;
            else
                options.SolidBlockSize = 256 * 1024 * 1024;

            // Bölümleme Boyutu
            Console.WriteLine("Bölümleme Boyutu (MB cinsinden, 0 = bölme yok) [Varsayılan: 0]: ");
            if (int.TryParse(Console.ReadLine()?.Trim(), out int splitSizeMB))
                options.SplitSize = splitSizeMB * 1024 * 1024;
            else
                options.SplitSize = 0;

            // İş Parçacığı Sayısı
            Console.WriteLine($"İş Parçacığı Sayısı (1 - {Environment.ProcessorCount}) [Varsayılan: {Environment.ProcessorCount}]: ");
            if (int.TryParse(Console.ReadLine()?.Trim(), out int threads))
                options.ThreadCount = threads;
            else
                options.ThreadCount = Environment.ProcessorCount;

            // Karma Algoritması
            Console.WriteLine("Karma Algoritması (SHA256, SHA1, MD5) [Varsayılan: SHA256]: ");
            string hash = Console.ReadLine()?.Trim().ToUpper();
            options.HashAlgorithm = string.IsNullOrWhiteSpace(hash) ? "SHA256" : hash;

            options.Validate();
            options.PrintSummary();
            Console.WriteLine("Ayarları onaylıyor musunuz? (evet/hayır): ");
            if (Console.ReadLine()?.Trim().ToLower() != "evet")
            {
                Console.WriteLine("Ayarlar iptal edildi.");
                return GetUserCompressionOptions(); // Yeniden başlat
            }

            return options;
        }

        /// <summary>
        /// Toplam dosya boyutuna göre optimize edilmiş iş parçacığı sayısını belirler.
        /// </summary>
        public static int OptimizeThreadCount(long totalSize)
        {
            int maxThreads = Environment.ProcessorCount;
            if (totalSize < 100 * 1024 * 1024) // 100 MB'dan küçükse
                return 1;
            else if (totalSize < 1 * 1024 * 1024 * 1024) // 1 GB'dan küçükse
                return Math.Min(2, maxThreads);
            else
                return Math.Min(4, maxThreads);
        }

        /// <summary>
        /// Tek bir dosyayı sıkıştırır.
        /// </summary>
        public static void CompressFile(string inputFile, string outputFile, CompressionOptions options, IProgress<ArchiveProgressEventArgs> progress = null)
        {
            options.Validate();
            ConfigureSettings(options);
            bool useLzma2 = options.CompressionMethod.ToUpper() == "LZMA2";
            CompressFile(inputFile, outputFile, useLzma2, options.CompressionLevel, options.WordSize, progress, options.SplitSize, options.ThreadCount);
        }

        /// <summary>
        /// Tek bir dosyayı sıkıştırır (detaylı parametrelerle).
        /// </summary>
        private static void CompressFile(
            string inputFile,
            string outputFile,
            bool useLzma2,
            string compressionLevel,
            int wordSize,
            IProgress<ArchiveProgressEventArgs> progress,
            long splitSize,
            int threadCount)
        {
            try
            {
                if (!File.Exists(inputFile))
                    throw new FileNotFoundException($"Giriş dosyası bulunamadı: {inputFile}");

                Console.WriteLine($"Sıkıştırma başlıyor: {inputFile} -> {outputFile}");
                Debug.WriteLine($"Giriş dosyası boyutu: {new FileInfo(inputFile).Length} bayt");

                var encoder = new Encoder();
                if (useLzma2)
                    ConfigureLzma2EncoderProperties(encoder, compressionLevel, wordSize);
                else
                    ConfigureLzmaEncoderProperties(encoder, compressionLevel, wordSize);

                long totalSize = new FileInfo(inputFile).Length;
                long processedBytes = 0;
                int processedFiles = 0;

                if (splitSize > 0)
                {
                    using (var inputStream = new FileStream(inputFile, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE))
                    {
                        long inputLength = inputStream.Length;
                        int partIndex = 0;

                        while (processedBytes < inputLength)
                        {
                            string partOutputFile = $"{outputFile}.part{partIndex:D3}";
                            if (!WaitForFileAccess(partOutputFile))
                                throw new IOException($"Dosya erişilemez durumda: {partOutputFile}");

                            using (var outputStream = new FileStream(partOutputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                            {
                                encoder.WriteCoderProperties(outputStream);
                                for (int i = 0; i < 8; i++)
                                    outputStream.WriteByte((byte)(Math.Min(splitSize, inputLength - processedBytes) >> (8 * i)));

                                inputStream.Seek(processedBytes, SeekOrigin.Begin);
                                encoder.Code(inputStream, outputStream, Math.Min(splitSize, inputLength - processedBytes), -1, new ProgressHandler(bytes =>
                                {
                                    processedBytes += bytes;
                                    processedFiles = 1;
                                    progress?.Report(new ArchiveProgressEventArgs
                                    {
                                        CurrentFile = inputFile,
                                        ProcessedFiles = processedFiles,
                                        TotalFiles = 1,
                                        ProcessedSize = processedBytes,
                                        TotalSize = totalSize,
                                        CompressedSize = outputStream.Length,
                                        FileStatus = "Sıkıştırılıyor"
                                    });
                                    Console.WriteLine($"İlerleme: {processedBytes}/{totalSize} bayt");
                                }));

                                outputStream.Flush();
                                Console.WriteLine($"Parça {partIndex} tamamlandı: {partOutputFile}, Boyut: {outputStream.Length} bayt");
                            }

                            partIndex++;
                        }
                    }
                }
                else
                {
                    if (!WaitForFileAccess(outputFile))
                        throw new IOException($"Dosya erişilemez durumda: {outputFile}");

                    using (var inputStream = new FileStream(inputFile, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE))
                    using (var outputStream = new FileStream(outputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                    {
                        encoder.WriteCoderProperties(outputStream);

                        long inputLength = inputStream.Length;
                        for (int i = 0; i < 8; i++)
                            outputStream.WriteByte((byte)(inputLength >> (8 * i)));

                        encoder.Code(inputStream, outputStream, inputLength, -1, new ProgressHandler(bytes =>
                        {
                            processedBytes += bytes;
                            processedFiles = 1;
                            progress?.Report(new ArchiveProgressEventArgs
                            {
                                CurrentFile = inputFile,
                                ProcessedFiles = processedFiles,
                                TotalFiles = 1,
                                ProcessedSize = processedBytes,
                                TotalSize = totalSize,
                                CompressedSize = outputStream.Length,
                                FileStatus = "Sıkıştırılıyor"
                            });
                            Console.WriteLine($"İlerleme: {processedBytes}/{totalSize} bayt");
                        }));

                        outputStream.Flush();
                        Console.WriteLine($"Sıkıştırma tamamlandı: {outputFile}, Boyut: {outputStream.Length} bayt");
                    }
                }
            }
            catch (Exception ex)
            {
                string errorMessage = $"Sıkıştırma hatası: {ex.Message}";
                Console.WriteLine(errorMessage);
                LogError(errorMessage);
                throw;
            }
        }

        /// <summary>
        /// Birden fazla dosyayı sıkıştırır.
        /// </summary>
        public static void CompressFiles(List<string> inputFiles, string outputFile, CompressionOptions options, IProgress<ArchiveProgressEventArgs> progress = null)
        {
            options.Validate();
            ConfigureSettings(options);
            bool useLzma2 = options.CompressionMethod.ToUpper() == "LZMA2";
            if (options.CompressionMethod.ToUpper() == "ZIP")
            {
                CompressFilesToZip(inputFiles, outputFile, progress, options.SplitSize);
            }
            else if (options.IsSolid)
            {
                CompressFilesSolid(inputFiles, outputFile, useLzma2, options.CompressionLevel, options.WordSize, options.SolidBlockSize, progress, options.SplitSize, options.ThreadCount);
            }
            else
            {
                foreach (var file in inputFiles)
                {
                    string singleOutput = Path.Combine(Path.GetDirectoryName(outputFile), Path.GetFileNameWithoutExtension(file) + Path.GetExtension(outputFile));
                    CompressFile(file, singleOutput, options, progress);
                }
            }
        }

        /// <summary>
        /// Birden fazla dosyayı katı arşiv olarak sıkıştırır.
        /// </summary>
        private static void CompressFilesSolid(
            List<string> inputFiles,
            string outputFile,
            bool useLzma2,
            string compressionLevel,
            int wordSize,
            long solidBlockSize,
            IProgress<ArchiveProgressEventArgs> progress,
            long splitSize,
            int threadCount)
        {
            try
            {
                if (inputFiles == null || inputFiles.Count == 0)
                    throw new ArgumentException("Giriş dosyaları listesi boş olamaz.");

                Console.WriteLine($"Katı arşiv sıkıştırma başlıyor: {inputFiles.Count} dosya -> {outputFile}");
                var blocks = GroupFilesByBlockSize(inputFiles, solidBlockSize);
                threadCount = Math.Max(1, Math.Min(threadCount, blocks.Count));
                var blockGroups = new List<List<List<string>>>();
                int blocksPerThread = Math.Max(1, blocks.Count / threadCount);
                for (int i = 0; i < blocks.Count; i += blocksPerThread)
                {
                    var group = blocks.GetRange(i, Math.Min(blocksPerThread, blocks.Count - i));
                    blockGroups.Add(group);
                }

                long totalSize = inputFiles.Sum(f => new FileInfo(f).Length);
                long processedBytesTotal = 0;
                int processedFiles = 0;

                if (splitSize > 0)
                {
                    int partIndex = 0;
                    long currentPartSize = 0;

                    using (var tempOutputStream = new MemoryStream())
                    {
                        var tasks = new List<Task>();
                        foreach (var blockGroup in blockGroups)
                        {
                            tasks.Add(Task.Run(() =>
                            {
                                using (var tempStream = new MemoryStream())
                                {
                                    foreach (var block in blockGroup)
                                    {
                                        var encoder = new Encoder();
                                        if (useLzma2)
                                            ConfigureLzma2EncoderProperties(encoder, compressionLevel, wordSize);
                                        else
                                            ConfigureLzmaEncoderProperties(encoder, compressionLevel, wordSize);

                                        long blockTotalSize = block.Sum(f => new FileInfo(f).Length);

                                        lock (tempOutputStream)
                                        {
                                            encoder.WriteCoderProperties(tempStream);
                                            for (int i = 0; i < 8; i++)
                                                tempStream.WriteByte((byte)(blockTotalSize >> (8 * i)));
                                        }

                                        using (var combinedInputStream = new CombinedStream(block))
                                        {
                                            long processedBytes = 0;
                                            encoder.Code(combinedInputStream, tempStream, blockTotalSize, -1, new ProgressHandler(bytes =>
                                            {
                                                processedBytes += bytes;
                                                lock (progress)
                                                {
                                                    processedBytesTotal += bytes;
                                                    processedFiles += block.Count;
                                                    progress?.Report(new ArchiveProgressEventArgs
                                                    {
                                                        CurrentFile = block.FirstOrDefault() ?? "Katı Arşiv",
                                                        ProcessedFiles = processedFiles,
                                                        TotalFiles = inputFiles.Count,
                                                        ProcessedSize = processedBytesTotal,
                                                        TotalSize = totalSize,
                                                        CompressedSize = tempStream.Length,
                                                        FileStatus = "Sıkıştırılıyor"
                                                    });
                                                    Console.WriteLine($"İlerleme: {processedBytesTotal}/{totalSize} bayt");
                                                }
                                            }));
                                        }

                                        tempStream.Flush();
                                    }

                                    lock (tempOutputStream)
                                    {
                                        tempStream.Position = 0;
                                        tempStream.CopyTo(tempOutputStream);
                                    }
                                }
                            }));
                        }

                        Task.WaitAll(tasks.ToArray());

                        byte[] data = tempOutputStream.ToArray();
                        long dataPosition = 0;
                        while (dataPosition < data.Length)
                        {
                            long remainingInPart = splitSize - currentPartSize;
                            if (remainingInPart <= 0 || dataPosition == 0)
                            {
                                if (currentPartSize > 0)
                                {
                                    string partOutputFile = $"{outputFile}.part{partIndex:D3}";
                                    if (!WaitForFileAccess(partOutputFile))
                                        throw new IOException($"Dosya erişilemez durumda: {partOutputFile}");

                                    using (var partOutputStream = new FileStream(partOutputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                                    {
                                        partOutputStream.Write(data, (int)(dataPosition - currentPartSize), (int)currentPartSize);
                                        partOutputStream.Flush();
                                        Console.WriteLine($"Parça {partIndex} yazıldı: {partOutputFile}, Boyut: {currentPartSize} bayt");
                                    }
                                }
                                partIndex++;
                                currentPartSize = 0;
                                remainingInPart = splitSize;
                            }

                            long bytesToWrite = Math.Min(remainingInPart, data.Length - dataPosition);
                            if (bytesToWrite > 0)
                            {
                                currentPartSize += bytesToWrite;
                                dataPosition += bytesToWrite;
                            }
                        }

                        if (currentPartSize > 0)
                        {
                            string partOutputFile = $"{outputFile}.part{partIndex:D3}";
                            if (!WaitForFileAccess(partOutputFile))
                                throw new IOException($"Dosya erişilemez durumda: {partOutputFile}");

                            using (var partOutputStream = new FileStream(partOutputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                            {
                                partOutputStream.Write(data, (int)(dataPosition - currentPartSize), (int)currentPartSize);
                                partOutputStream.Flush();
                                Console.WriteLine($"Son parça {partIndex} yazıldı: {partOutputFile}, Boyut: {currentPartSize} bayt");
                            }
                        }
                    }
                }
                else
                {
                    if (!WaitForFileAccess(outputFile))
                        throw new IOException($"Dosya erişilemez durumda: {outputFile}");

                    using (var outputStream = new FileStream(outputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                    {
                        var tasks = new List<Task>();
                        foreach (var blockGroup in blockGroups)
                        {
                            tasks.Add(Task.Run(() =>
                            {
                                using (var tempStream = new MemoryStream())
                                {
                                    foreach (var block in blockGroup)
                                    {
                                        var encoder = new Encoder();
                                        if (useLzma2)
                                            ConfigureLzma2EncoderProperties(encoder, compressionLevel, wordSize);
                                        else
                                            ConfigureLzmaEncoderProperties(encoder, compressionLevel, wordSize);

                                        long blockTotalSize = block.Sum(f => new FileInfo(f).Length);

                                        lock (outputStream)
                                        {
                                            encoder.WriteCoderProperties(tempStream);
                                            for (int i = 0; i < 8; i++)
                                                tempStream.WriteByte((byte)(blockTotalSize >> (8 * i)));
                                        }

                                        using (var combinedInputStream = new CombinedStream(block))
                                        {
                                            long processedBytes = 0;
                                            encoder.Code(combinedInputStream, tempStream, blockTotalSize, -1, new ProgressHandler(bytes =>
                                            {
                                                processedBytes += bytes;
                                                lock (progress)
                                                {
                                                    processedBytesTotal += bytes;
                                                    processedFiles += block.Count;
                                                    progress?.Report(new ArchiveProgressEventArgs
                                                    {
                                                        CurrentFile = block.FirstOrDefault() ?? "Katı Arşiv",
                                                        ProcessedFiles = processedFiles,
                                                        TotalFiles = inputFiles.Count,
                                                        ProcessedSize = processedBytesTotal,
                                                        TotalSize = totalSize,
                                                        CompressedSize = tempStream.Length,
                                                        FileStatus = "Sıkıştırılıyor"
                                                    });
                                                    Console.WriteLine($"İlerleme: {processedBytesTotal}/{totalSize} bayt");
                                                }
                                            }));
                                        }

                                        tempStream.Flush();
                                        lock (outputStream)
                                        {
                                            tempStream.Position = 0;
                                            tempStream.CopyTo(outputStream);
                                        }
                                    }
                                }
                            }));
                        }

                        Task.WaitAll(tasks.ToArray());
                        outputStream.Flush();
                        Console.WriteLine($"Sıkıştırma tamamlandı: {outputFile}, Boyut: {outputStream.Length} bayt");
                    }
                }
            }
            catch (Exception ex)
            {
                string errorMessage = $"Katı arşiv sıkıştırma hatası: {ex.Message}";
                Console.WriteLine(errorMessage);
                LogError(errorMessage);
                throw;
            }
        }

        /// <summary>
        /// Birden fazla dosyayı optimize edilmiş katı arşiv olarak sıkıştırır.
        /// </summary>
        public static async Task CompressFilesSolidOptimized(
            List<string> inputFiles,
            string outputFile,
            IProgress<ArchiveProgressEventArgs> progress,
            long solidBlockSize,
            int threadCount,
            CancellationToken cancellationToken)
        {
            try
            {
                if (inputFiles == null || inputFiles.Count == 0)
                    throw new ArgumentException("Giriş dosyaları listesi boş olamaz.");

                Console.WriteLine($"Optimize edilmiş katı arşiv sıkıştırma başlıyor: {inputFiles.Count} dosya -> {outputFile}");
                var blocks = GroupFilesByBlockSize(inputFiles, solidBlockSize);
                threadCount = Math.Max(1, Math.Min(threadCount, blocks.Count));
                var blockGroups = new List<List<List<string>>>();
                int blocksPerThread = Math.Max(1, blocks.Count / threadCount);
                for (int i = 0; i < blocks.Count; i += blocksPerThread)
                {
                    var group = blocks.GetRange(i, Math.Min(blocksPerThread, blocks.Count - i));
                    blockGroups.Add(group);
                }

                long totalSize = inputFiles.Sum(f => new FileInfo(f).Length);
                long processedBytesTotal = 0;
                int processedFiles = 0;

                using (var outputStream = new FileStream(outputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                {
                    var tasks = new List<Task>();
                    foreach (var blockGroup in blockGroups)
                    {
                        tasks.Add(Task.Run(async () =>
                        {
                            using (var tempStream = new MemoryStream())
                            {
                                foreach (var block in blockGroup)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    var encoder = new Encoder();
                                    ConfigureLzma2EncoderProperties(encoder, "yüksek", 128); // Varsayılan yüksek ayarlar

                                    long blockTotalSize = block.Sum(f => new FileInfo(f).Length);

                                    lock (outputStream)
                                    {
                                        encoder.WriteCoderProperties(tempStream);
                                        for (int i = 0; i < 8; i++)
                                            tempStream.WriteByte((byte)(blockTotalSize >> (8 * i)));
                                    }

                                    using (var combinedInputStream = new CombinedStream(block))
                                    {
                                        long processedBytes = 0;
                                        encoder.Code(combinedInputStream, tempStream, blockTotalSize, -1, new ProgressHandler(bytes =>
                                        {
                                            processedBytes += bytes;
                                            lock (progress)
                                            {
                                                processedBytesTotal += bytes;
                                                processedFiles += block.Count;
                                                progress?.Report(new ArchiveProgressEventArgs
                                                {
                                                    CurrentFile = block.FirstOrDefault() ?? "Katı Arşiv",
                                                    ProcessedFiles = processedFiles,
                                                    TotalFiles = inputFiles.Count,
                                                    ProcessedSize = processedBytesTotal,
                                                    TotalSize = totalSize,
                                                    CompressedSize = tempStream.Length,
                                                    FileStatus = "Sıkıştırılıyor"
                                                });
                                                Console.WriteLine($"İlerleme: {processedBytesTotal}/{totalSize} bayt");
                                            }
                                        }));
                                    }

                                    tempStream.Flush();
                                    lock (outputStream)
                                    {
                                        tempStream.Position = 0;
                                        tempStream.CopyToAsync(outputStream, cancellationToken);
                                    }
                                }
                            }
                        }, cancellationToken));
                    }

                    await Task.WhenAll(tasks);
                    await outputStream.FlushAsync(cancellationToken);
                    Console.WriteLine($"Sıkıştırma tamamlandı: {outputFile}, Boyut: {outputStream.Length} bayt");
                }
            }
            catch (Exception ex)
            {
                string errorMessage = $"Optimize edilmiş katı arşiv sıkıştırma hatası: {ex.Message}";
                Console.WriteLine(errorMessage);
                LogError(errorMessage);
                throw;
            }
        }

        /// <summary>
        /// Birden fazla dosyayı ZIP formatında sıkıştırır.
        /// </summary>
        public static void CompressFilesToZip(
            List<string> inputFiles,
            string outputFile,
            IProgress<ArchiveProgressEventArgs> progress,
            long splitSize,
            ManualResetEventSlim pauseEvent = null)
        {
            try
            {
                if (inputFiles == null || inputFiles.Count == 0)
                    throw new ArgumentException("Giriş dosyaları listesi boş olamaz.");

                Console.WriteLine($"ZIP sıkıştırma başlıyor: {inputFiles.Count} dosya -> {outputFile}");
                long totalSize = inputFiles.Sum(f => new FileInfo(f).Length);
                long processedBytesTotal = 0;
                int processedFiles = 0;

                if (splitSize > 0)
                {
                    int partIndex = 0;
                    long currentPartSize = 0;

                    using (var tempOutputStream = new MemoryStream())
                    {
                        using (var zipArchive = new System.IO.Compression.ZipArchive(tempOutputStream, System.IO.Compression.ZipArchiveMode.Create, true))
                        {
                            foreach (var file in inputFiles)
                            {
                                pauseEvent?.Wait();
                                if (!File.Exists(file))
                                    throw new FileNotFoundException($"Dosya bulunamadı: {file}");

                                var fileInfo = new FileInfo(file);
                                var entry = zipArchive.CreateEntry(Path.GetFileName(file), System.IO.Compression.CompressionLevel.Optimal);
                                using (var entryStream = entry.Open())
                                using (var fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE))
                                {
                                    fileStream.CopyTo(entryStream);
                                    processedBytesTotal += fileStream.Length;
                                    processedFiles++;
                                    progress?.Report(new ArchiveProgressEventArgs
                                    {
                                        CurrentFile = file,
                                        ProcessedFiles = processedFiles,
                                        TotalFiles = inputFiles.Count,
                                        ProcessedSize = processedBytesTotal,
                                        TotalSize = totalSize,
                                        CompressedSize = tempOutputStream.Length,
                                        FileStatus = "Sıkıştırılıyor"
                                    });
                                    Console.WriteLine($"İlerleme: {processedBytesTotal}/{totalSize} bayt");
                                }
                            }
                        }

                        byte[] data = tempOutputStream.ToArray();
                        long dataPosition = 0;
                        while (dataPosition < data.Length)
                        {
                            pauseEvent?.Wait();
                            long remainingInPart = splitSize - currentPartSize;
                            if (remainingInPart <= 0 || dataPosition == 0)
                            {
                                if (currentPartSize > 0)
                                {
                                    string partOutputFile = $"{outputFile}.part{partIndex:D3}";
                                    if (!WaitForFileAccess(partOutputFile))
                                        throw new IOException($"Dosya erişilemez durumda: {partOutputFile}");

                                    using (var partOutputStream = new FileStream(partOutputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                                    {
                                        partOutputStream.Write(data, (int)(dataPosition - currentPartSize), (int)currentPartSize);
                                        partOutputStream.Flush();
                                        Console.WriteLine($"Parça {partIndex} yazıldı: {partOutputFile}, Boyut: {currentPartSize} bayt");
                                    }
                                }
                                partIndex++;
                                currentPartSize = 0;
                                remainingInPart = splitSize;
                            }

                            long bytesToWrite = Math.Min(remainingInPart, data.Length - dataPosition);
                            if (bytesToWrite > 0)
                            {
                                currentPartSize += bytesToWrite;
                                dataPosition += bytesToWrite;
                            }
                        }

                        if (currentPartSize > 0)
                        {
                            pauseEvent?.Wait();
                            string partOutputFile = $"{outputFile}.part{partIndex:D3}";
                            if (!WaitForFileAccess(partOutputFile))
                                throw new IOException($"Dosya erişilemez durumda: {partOutputFile}");

                            using (var partOutputStream = new FileStream(partOutputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                            {
                                partOutputStream.Write(data, (int)(dataPosition - currentPartSize), (int)currentPartSize);
                                partOutputStream.Flush();
                                Console.WriteLine($"Son parça {partIndex} yazıldı: {partOutputFile}, Boyut: {currentPartSize} bayt");
                            }
                        }
                    }
                }
                else
                {
                    if (!WaitForFileAccess(outputFile))
                        throw new IOException($"Dosya erişilemez durumda: {outputFile}");

                    using (var outputStream = new FileStream(outputFile, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                    using (var zipArchive = new System.IO.Compression.ZipArchive(outputStream, System.IO.Compression.ZipArchiveMode.Create, true))
                    {
                        foreach (var file in inputFiles)
                        {
                            pauseEvent?.Wait();
                            if (!File.Exists(file))
                                throw new FileNotFoundException($"Dosya bulunamadı: {file}");

                            var fileInfo = new FileInfo(file);
                            var entry = zipArchive.CreateEntry(Path.GetFileName(file), System.IO.Compression.CompressionLevel.Optimal);
                            using (var entryStream = entry.Open())
                            using (var fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE))
                            {
                                fileStream.CopyTo(entryStream);
                                processedBytesTotal += fileStream.Length;
                                processedFiles++;
                                progress?.Report(new ArchiveProgressEventArgs
                                {
                                    CurrentFile = file,
                                    ProcessedFiles = processedFiles,
                                    TotalFiles = inputFiles.Count,
                                    ProcessedSize = processedBytesTotal,
                                    TotalSize = totalSize,
                                    CompressedSize = outputStream.Length,
                                    FileStatus = "Sıkıştırılıyor"
                                });
                                Console.WriteLine($"İlerleme: {processedBytesTotal}/{totalSize} bayt");
                            }
                        }
                    }
                }

                Console.WriteLine($"ZIP sıkıştırma tamamlandı: {outputFile}");
            }
            catch (Exception ex)
            {
                string errorMessage = $"ZIP sıkıştırma hatası: {ex.Message}";
                Console.WriteLine(errorMessage);
                LogError(errorMessage);
                throw;
            }
        }

        /// <summary>
        /// Dosyaları katı blok boyutuna göre gruplandırır.
        /// </summary>
        private static List<List<string>> GroupFilesByBlockSize(List<string> inputFiles, long solidBlockSize)
        {
            var blocks = new List<List<string>>();
            var currentBlock = new List<string>();
            long currentBlockSize = 0;

            foreach (var file in inputFiles)
            {
                long fileSize = new FileInfo(file).Length;

                if (currentBlockSize + fileSize > solidBlockSize && currentBlock.Count > 0)
                {
                    blocks.Add(currentBlock);
                    currentBlock = new List<string>();
                    currentBlockSize = 0;
                }

                currentBlock.Add(file);
                currentBlockSize += fileSize;
            }

            if (currentBlock.Count > 0)
            {
                blocks.Add(currentBlock);
            }

            return blocks;
        }

        /// <summary>
        /// LZMA sıkıştırma ayarlarını yapılandırır.
        /// </summary>
        private static void ConfigureLzmaEncoderProperties(Encoder encoder, string compressionLevel, int wordSize)
        {
            CoderPropID[] propIDs = {
                CoderPropID.DictionarySize,
                CoderPropID.PosStateBits,
                CoderPropID.LitContextBits,
                CoderPropID.LitPosBits,
                CoderPropID.Algorithm,
                CoderPropID.NumFastBytes,
                CoderPropID.MatchFinder,
                CoderPropID.EndMarker
            };

            _lzmaNumFastBytes = wordSize;

            switch (compressionLevel.ToLower())
            {
                case "en hızlı":
                    _lzmaAlgorithm = 0;
                    _lzmaNumFastBytes = Math.Min(_lzmaNumFastBytes, 16);
                    break;
                case "hızlı":
                    _lzmaAlgorithm = 0;
                    _lzmaNumFastBytes = Math.Min(_lzmaNumFastBytes, 32);
                    break;
                case "normal":
                    _lzmaAlgorithm = 1;
                    _lzmaNumFastBytes = Math.Min(_lzmaNumFastBytes, 64);
                    break;
                case "yüksek":
                    _lzmaAlgorithm = 1;
                    _lzmaNumFastBytes = Math.Max(_lzmaNumFastBytes, 128);
                    break;
                case "çok yüksek":
                    _lzmaAlgorithm = 2;
                    _lzmaNumFastBytes = Math.Max(_lzmaNumFastBytes, 273);
                    break;
                default:
                    _lzmaAlgorithm = 1;
                    _lzmaNumFastBytes = 64;
                    break;
            }

            object[] properties = {
                _lzmaDictionarySize,
                2,
                3,
                0,
                _lzmaAlgorithm,
                _lzmaNumFastBytes,
                _lzmaMatchFinder,
                false
            };

            try
            {
                encoder.SetCoderProperties(propIDs, properties);
                Console.WriteLine($"LZMA ayarları uygulandı: DictionarySize={_lzmaDictionarySize / (1024 * 1024)} MB, NumFastBytes={_lzmaNumFastBytes}, MatchFinder={_lzmaMatchFinder}");
            }
            catch (Exception ex)
            {
                string errorMessage = $"LZMA ayarları yapılandırılırken hata: {ex.Message}";
                Console.WriteLine(errorMessage);
                LogError(errorMessage);
                throw;
            }
        }

        /// <summary>
        /// LZMA2 sıkıştırma ayarlarını yapılandırır.
        /// </summary>
        private static void ConfigureLzma2EncoderProperties(Encoder encoder, string compressionLevel, int wordSize)
        {
            CoderPropID[] propIDs = {
                CoderPropID.DictionarySize,
                CoderPropID.PosStateBits,
                CoderPropID.LitContextBits,
                CoderPropID.LitPosBits,
                CoderPropID.Algorithm,
                CoderPropID.NumFastBytes,
                CoderPropID.MatchFinder,
                CoderPropID.EndMarker
            };

            _lzma2NumFastBytes = wordSize;

            switch (compressionLevel.ToLower())
            {
                case "en hızlı":
                    _lzma2Algorithm = 0;
                    _lzma2NumFastBytes = Math.Min(_lzma2NumFastBytes, 16);
                    break;
                case "hızlı":
                    _lzma2Algorithm = 0;
                    _lzma2NumFastBytes = Math.Min(_lzma2NumFastBytes, 32);
                    break;
                case "normal":
                    _lzma2Algorithm = 1;
                    _lzma2NumFastBytes = Math.Min(_lzma2NumFastBytes, 64);
                    break;
                case "yüksek":
                    _lzma2Algorithm = 1;
                    _lzma2NumFastBytes = Math.Max(_lzma2NumFastBytes, 128);
                    break;
                case "çok yüksek":
                    _lzma2Algorithm = 2;
                    _lzma2NumFastBytes = Math.Max(_lzma2NumFastBytes, 273);
                    break;
                default:
                    _lzma2Algorithm = 1;
                    _lzma2NumFastBytes = 64;
                    break;
            }

            object[] properties = {
                _lzma2DictionarySize,
                2,
                3,
                0,
                _lzma2Algorithm,
                _lzma2NumFastBytes,
                _lzma2MatchFinder,
                false
            };

            try
            {
                encoder.SetCoderProperties(propIDs, properties);
                Console.WriteLine($"LZMA2 ayarları uygulandı: DictionarySize={_lzma2DictionarySize / (1024 * 1024)} MB, NumFastBytes={_lzma2NumFastBytes}, MatchFinder={_lzma2MatchFinder}");
            }
            catch (Exception ex)
            {
                string errorMessage = $"LZMA2 ayarları yapılandırılırken hata: {ex.Message}";
                Console.WriteLine(errorMessage);
                LogError(errorMessage);
                throw;
            }
        }

        /// <summary>
        /// Ayarları yapılandırır.
        /// </summary>
        private static void ConfigureSettings(CompressionOptions options)
        {
            if (options.CompressionMethod.ToUpper() == "LZMA")
            {
                ConfigureLzmaSettings(options.DictionarySize, options.CompressionLevel, options.MatchFinder);
            }
            else if (options.CompressionMethod.ToUpper() == "LZMA2")
            {
                ConfigureLzma2Settings(options.DictionarySize, options.CompressionLevel, options.MatchFinder);
            }
            // ZIP için ek ayar gerekmez
        }

        /// <summary>
        /// LZMA ayarlarını yapılandırır.
        /// </summary>
        public static void ConfigureLzmaSettings(long dictionarySize, string compressionLevel, string matchFinder)
        {
            _lzmaDictionarySize = (int)Math.Min(Math.Max(dictionarySize, 64 * 1024), 256 * 1024 * 1024);
            _lzmaMatchFinder = ValidateMatchFinder(matchFinder);
            switch (compressionLevel.ToLower())
            {
                case "en hızlı":
                    _lzmaAlgorithm = 0;
                    _lzmaNumFastBytes = 16;
                    break;
                case "hızlı":
                    _lzmaAlgorithm = 0;
                    _lzmaNumFastBytes = 32;
                    break;
                case "normal":
                    _lzmaAlgorithm = 1;
                    _lzmaNumFastBytes = 64;
                    break;
                case "yüksek":
                    _lzmaAlgorithm = 1;
                    _lzmaNumFastBytes = 128;
                    break;
                case "çok yüksek":
                    _lzmaAlgorithm = 2;
                    _lzmaNumFastBytes = 273;
                    break;
                default:
                    _lzmaAlgorithm = 1;
                    _lzmaNumFastBytes = 64;
                    break;
            }
            Console.WriteLine($"LZMA ayarları: DictionarySize={_lzmaDictionarySize / (1024 * 1024)} MB, CompressionLevel={compressionLevel}, MatchFinder={_lzmaMatchFinder}");
        }

        /// <summary>
        /// LZMA2 ayarlarını yapılandırır.
        /// </summary>
        public static void ConfigureLzma2Settings(long dictionarySize, string compressionLevel, string matchFinder)
        {
            _lzma2DictionarySize = (int)Math.Min(Math.Max(dictionarySize, 64 * 1024), 256 * 1024 * 1024);
            _lzma2MatchFinder = ValidateMatchFinder(matchFinder);
            switch (compressionLevel.ToLower())
            {
                case "en hızlı":
                    _lzma2Algorithm = 0;
                    _lzma2NumFastBytes = 16;
                    break;
                case "hızlı":
                    _lzma2Algorithm = 0;
                    _lzma2NumFastBytes = 32;
                    break;
                case "normal":
                    _lzma2Algorithm = 1;
                    _lzma2NumFastBytes = 64;
                    break;
                case "yüksek":
                    _lzma2Algorithm = 1;
                    _lzma2NumFastBytes = 128;
                    break;
                case "çok yüksek":
                    _lzma2Algorithm = 2;
                    _lzma2NumFastBytes = 273;
                    break;
                default:
                    _lzma2Algorithm = 1;
                    _lzma2NumFastBytes = 64;
                    break;
            }
            Console.WriteLine($"LZMA2 ayarları: DictionarySize={_lzma2DictionarySize / (1024 * 1024)} MB, CompressionLevel={compressionLevel}, MatchFinder={_lzma2MatchFinder}");
        }

        /// <summary>
        /// Eşleşme bulucuyu doğrular.
        /// </summary>
        private static string ValidateMatchFinder(string matchFinder)
        {
            string normalized = matchFinder?.ToLowerInvariant() ?? DEFAULT_MATCH_FINDER;
            string result = normalized switch
            {
                "bt2" => "bt2",
                "bt4" => "bt4",
                _ => DEFAULT_MATCH_FINDER
            };
            if (normalized != result)
                Console.WriteLine($"Geçersiz eşleşme bulucu '{normalized}'. Varsayılan '{result}' kullanılıyor.");
            return result;
        }

        /// <summary>
        /// Sıkıştırma ilerlemesini takip eden yardımcı sınıf.
        /// </summary>
        private class ProgressHandler : ICodeProgress
        {
            private readonly Action<long> _progressCallback;
            private long _lastReportedBytes;

            public ProgressHandler(Action<long> progressCallback)
            {
                _progressCallback = progressCallback;
                _lastReportedBytes = 0;
            }

            public void SetProgress(long inSize, long outSize)
            {
                long processedBytes = inSize - _lastReportedBytes;
                _lastReportedBytes = inSize;
                _progressCallback?.Invoke(processedBytes);
            }
        }

        /// <summary>
        /// Birden fazla dosyayı tek bir akışta birleştiren özel Stream sınıfı.
        /// </summary>
        private class CombinedStream : Stream
        {
            private readonly List<string> _filePaths;
            private int _currentFileIndex;
            private FileStream _currentStream;
            private long _position;

            public CombinedStream(List<string> filePaths)
            {
                _filePaths = filePaths ?? throw new ArgumentNullException(nameof(filePaths));
                _currentFileIndex = 0;
                _position = 0;

                if (_filePaths.Count == 0)
                    throw new ArgumentException("Dosya listesi boş olamaz.", nameof(filePaths));

                OpenNextStream();
            }

            private void OpenNextStream()
            {
                if (_currentStream != null)
                {
                    _currentStream.Dispose();
                    _currentStream = null;
                }

                if (_currentFileIndex < _filePaths.Count)
                {
                    _currentStream = new FileStream(_filePaths[_currentFileIndex], FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE);
                    _currentFileIndex++;
                }
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;

            public override long Length
            {
                get
                {
                    long totalLength = 0;
                    foreach (var file in _filePaths)
                    {
                        totalLength += new FileInfo(file).Length;
                    }
                    return totalLength;
                }
            }

            public override long Position
            {
                get => _position;
                set => throw new NotSupportedException("Seeking is not supported.");
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int totalBytesRead = 0;

                while (count > 0 && _currentFileIndex <= _filePaths.Count)
                {
                    if (_currentStream == null || _currentStream.Position >= _currentStream.Length)
                    {
                        OpenNextStream();
                        if (_currentStream == null)
                            break;
                    }

                    int bytesRead = _currentStream.Read(buffer, offset, count);
                    totalBytesRead += bytesRead;
                    _position += bytesRead;
                    offset += bytesRead;
                    count -= bytesRead;
                }

                return totalBytesRead;
            }

            public override void Flush()
            {
                // Boş işlem
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException("Seeking is not supported.");
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException("Setting length is not supported.");
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException("Writing is not supported.");
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (_currentStream != null)
                    {
                        _currentStream.Dispose();
                        _currentStream = null;
                    }
                }
                base.Dispose(disposing);
            }
        }

        /// <summary>
        /// Dosya erişimini kontrol eder ve erişim sağlanana kadar bekler.
        /// </summary>
        private static bool WaitForFileAccess(string filePath, int maxRetries = 5, int delayMs = 100)
        {
            for (int i = 0; i < maxRetries; i++)
            {
                try
                {
                    using (var stream = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    {
                        return true;
                    }
                }
                catch (IOException)
                {
                    Thread.Sleep(delayMs);
                }
            }
            return false;
        }

        /// <summary>
        /// Hataları masaüstüne bir log dosyasına kaydeder.
        /// </summary>
        private static void LogError(string message)
        {
            try
            {
                string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "compression_helper_error.log");
                File.AppendAllText(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}: {message}\n");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Log yazma hatası: {ex.Message}");
            }
        }
    }
}
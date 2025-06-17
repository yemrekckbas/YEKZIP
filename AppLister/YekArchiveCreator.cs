using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using YEKZİP;
using SevenZip;
using System.IO.Compression;
using SZipLZMA = SevenZip.Compression.LZMA;

namespace YekArchive
{
    public enum CompressionType
    {
        ZIP,
        LZMA,
        LZMA2
    }

    public class YekArchiveCreator
    {
        public const string ARCHIVE_SIGNATURE = "YEKHEADER";
        public const byte COMPRESSION_LZMA = 0;
        public const byte COMPRESSION_LZMA2 = 1;
        private const int PROPERTY_SIZE = 5;
        private const int BUFFER_SIZE = 128 * 1024;

        private static readonly ManualResetEventSlim _pauseEvent = new ManualResetEventSlim(true);

        public static void Pause() => _pauseEvent.Reset();
        public static void Resume() => _pauseEvent.Set();

        public static async Task CreateYekArchive(
            string inputDirectory,
            string archivePath,
            byte compressionMethod = COMPRESSION_LZMA2,
            DictionarySize dictionarySize = null,
            IProgress<ArchiveProgressEventArgs> progress = null,
            CancellationToken cancellationToken = default,
            string compressionLevel = "yüksek",
            bool isSolid = true,
            int wordSize = 64,
            long solidBlockSize = 256 * 1024 * 1024,
            long splitSize = 0,
            int threadCount = 1,
            string hashAlgorithm = "SHA256",
            string matchFinder = "BT4",
            ManualResetEventSlim pauseEvent = null)
        {
            List<string> outputFiles = new List<string>();
            long totalSize = 0;
            long processedSize = 0;

            try
            {
                if (!Directory.Exists(inputDirectory))
                    throw new DirectoryNotFoundException($"Dizin bulunamadı: {inputDirectory}");

                string[] files = Directory.GetFiles(inputDirectory, "*.*", SearchOption.AllDirectories);
                if (files.Length == 0)
                    throw new Exception($"Arşivlenecek dosya bulunamadı: {inputDirectory}");

                totalSize = files.Sum(file => new FileInfo(file).Length);
                if (totalSize == 0)
                    throw new InvalidOperationException("Arşivlenecek dosyaların toplam boyutu sıfır.");

                // compressionMethod doğrulama
                if (compressionMethod != COMPRESSION_LZMA && compressionMethod != COMPRESSION_LZMA2)
                {
                    LogYekError($"Geçersiz sıkıştırma metodu: {compressionMethod}. Varsayılan olarak LZMA2 kullanılıyor.");
                    compressionMethod = COMPRESSION_LZMA2;
                }

                // matchFinder doğrulama
                if (matchFinder != "BT2" && matchFinder != "BT4")
                {
                    LogYekError($"Geçersiz eşleşme bulucu: {matchFinder}. Varsayılan olarak BT4 kullanılıyor.");
                    matchFinder = "BT4";
                }

                LogYekError($"Arşivleme başlatılıyor: {inputDirectory}, Dosya Sayısı: {files.Length}, Toplam Boyut: {totalSize} bayt, Sıkıştırma: {(compressionMethod == COMPRESSION_LZMA2 ? "LZMA2" : "LZMA")}, Eşleşme Bulucu: {matchFinder}");

                bool isZip = archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                if (isZip)
                {
                    CompressionHelper.CompressFilesToZip(
                        files.ToList(),
                        archivePath,
                        progress,
                        splitSize,
                        pauseEvent ?? _pauseEvent
                    );

                    LogYekError($"ZIP arşiv başarıyla oluşturuldu: {archivePath}");
                    progress?.Report(new ArchiveProgressEventArgs
                    {
                        CurrentFile = null,
                        ProcessedFiles = files.Length,
                        TotalFiles = files.Length,
                        ProcessedSize = totalSize,
                        TotalSize = totalSize,
                        CompressedSize = new FileInfo(archivePath).Length,
                        FileStatus = "Tamamlandı",
                        ErrorMessage = null
                    });
                    return;
                }

                List<FileEntryInfo> fileEntries = new List<FileEntryInfo>();
                foreach (string file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    pauseEvent?.Wait(cancellationToken);

                    FileInfo fileInfo = new FileInfo(file);
                    string relativePath = file.Substring(inputDirectory.Length).TrimStart('\\', '/').Replace("\0", "").Trim();
                    if (string.IsNullOrEmpty(relativePath) || relativePath.Length > 260)
                        throw new ArgumentException($"Geçersiz veya çok uzun dosya yolu: {relativePath}");

                    try
                    {
                        byte[] testBytes = Encoding.UTF8.GetBytes(relativePath);
                        string testPath = Encoding.UTF8.GetString(testBytes);
                        if (testPath != relativePath)
                            throw new ArgumentException($"Dosya yolu UTF-8 uyumlu değil: {relativePath}");
                    }
                    catch (Exception ex)
                    {
                        throw new ArgumentException($"Dosya yolu işlenemiyor: {relativePath}, Hata: {ex.Message}");
                    }

                    if (fileInfo.Length == 0)
                    {
                        LogYekError($"Boş dosya atlanıyor: {file}");
                        continue;
                    }

                    FileEntryInfo entry = new FileEntryInfo
                    {
                        RelativePath = relativePath,
                        OriginalSize = fileInfo.Length,
                        LastWriteTime = NormalizeDateTime(fileInfo.LastWriteTime),
                        CreationTime = NormalizeDateTime(fileInfo.CreationTime),
                        LastAccessTime = NormalizeDateTime(fileInfo.LastAccessTime),
                        Attributes = fileInfo.Attributes,
                        Hash = ComputeFileHash(file, hashAlgorithm)
                    };

                    fileEntries.Add(entry);
                }

                if (fileEntries.Count == 0)
                    throw new Exception("Arşivlenecek geçerli dosya bulunamadı.");

                dictionarySize ??= new DictionarySize("8 MB");

                bool useLzma2 = compressionMethod == COMPRESSION_LZMA2;
                if (useLzma2)
                    CompressionHelper.ConfigureLzma2Settings(dictionarySize.SizeInBytes, compressionLevel, matchFinder);
                else
                    CompressionHelper.ConfigureLzmaSettings(dictionarySize.SizeInBytes, compressionLevel, matchFinder);

                if (splitSize > 0)
                {
                    string basePath = Path.Combine(Path.GetDirectoryName(archivePath), Path.GetFileNameWithoutExtension(archivePath));
                    string extension = Path.GetExtension(archivePath);
                    for (int partIndex = 1; partIndex <= 9999; partIndex++)
                    {
                        string partPath = $"{basePath}.part{partIndex:D3}{extension}";
                        if (File.Exists(partPath) && !WaitForFileAccess(partPath))
                            throw new IOException($"Parça dosyası erişilemez: {partPath}");
                        outputFiles.Add(partPath);
                        if (partIndex == 1) break;
                    }
                }
                else
                {
                    outputFiles.Add(archivePath);
                }

                long currentPartSize = 0;
                int currentPartIndex = 0;
                FileStream currentOutputStream = null;

                try
                {
                    currentOutputStream = new FileStream(outputFiles[currentPartIndex], FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE);
                    long headerPosition = WriteTemporaryHeader(currentOutputStream, fileEntries, compressionMethod, (int)(dictionarySize.SizeInBytes / (1024 * 1024)));
                    currentPartSize = currentOutputStream.Position;

                    if (isSolid)
                    {
                        List<string> filePaths = fileEntries.Select(entry => Path.Combine(inputDirectory, entry.RelativePath)).ToList();
                        string tempCompressedFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}_solid.lzma");

                        try
                        {
                            await CompressionHelper.CompressFilesSolidOptimized(
                                inputFiles: filePaths,
                                outputFile: tempCompressedFile,
                                progress: new Progress<ArchiveProgressEventArgs>(args =>
                                {
                                    progress?.Report(new ArchiveProgressEventArgs
                                    {
                                        CurrentFile = args.CurrentFile ?? "Katı Arşiv",
                                        ProcessedFiles = args.ProcessedFiles,
                                        TotalFiles = fileEntries.Count,
                                        ProcessedSize = args.ProcessedSize,
                                        TotalSize = totalSize,
                                        CompressedSize = args.CompressedSize,
                                        FileStatus = "Sıkıştırılıyor",
                                        ErrorMessage = args.ErrorMessage
                                    });
                                    LogYekError($"Katı mod ilerleme: Dosya={args.CurrentFile}, İşlenen={args.ProcessedSize}/{totalSize}, Dosyalar={args.ProcessedFiles}/{fileEntries.Count}");
                                }),
                                solidBlockSize: solidBlockSize,
                                threadCount: Math.Min(threadCount, Environment.ProcessorCount),
                                cancellationToken: cancellationToken
                            );

                            using (var tempStream = new FileStream(tempCompressedFile, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE))
                            {
                                long dataStartPosition = currentOutputStream.Position;
                                byte[] buffer = new byte[BUFFER_SIZE];
                                int bytesRead;
                                long processedBlockSize = 0;

                                while ((bytesRead = tempStream.Read(buffer, 0, buffer.Length)) > 0)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    pauseEvent?.Wait(cancellationToken);

                                    if (splitSize > 0 && currentPartSize + bytesRead > splitSize && currentPartIndex < 9999)
                                    {
                                        currentOutputStream.Position = headerPosition;
                                        WriteArchiveHeader(currentOutputStream, fileEntries, compressionMethod, (int)(dictionarySize.SizeInBytes / (1024 * 1024)));
                                        await currentOutputStream.FlushAsync();
                                        currentOutputStream.Dispose();

                                        currentPartIndex++;
                                        if (currentPartIndex >= outputFiles.Count)
                                        {
                                            string newPartPath = $"{Path.Combine(Path.GetDirectoryName(archivePath), Path.GetFileNameWithoutExtension(archivePath))}.part{currentPartIndex + 1:D3}{Path.GetExtension(archivePath)}";
                                            if (File.Exists(newPartPath) && !WaitForFileAccess(newPartPath))
                                                throw new IOException($"Yeni parça dosyası erişilemez: {newPartPath}");
                                            outputFiles.Add(newPartPath);
                                        }

                                        currentOutputStream = new FileStream(outputFiles[currentPartIndex], FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE);
                                        headerPosition = WriteTemporaryHeader(currentOutputStream, fileEntries, compressionMethod, (int)(dictionarySize.SizeInBytes / (1024 * 1024)));
                                        currentPartSize = currentOutputStream.Position;
                                        dataStartPosition = currentOutputStream.Position;
                                    }

                                    currentOutputStream.Write(buffer, 0, bytesRead);
                                    currentPartSize += bytesRead;
                                    processedBlockSize += bytesRead;
                                    Interlocked.Add(ref processedSize, bytesRead);

                                    if (processedBlockSize >= 1024 * 1024)
                                    {
                                        progress?.Report(new ArchiveProgressEventArgs
                                        {
                                            CurrentFile = "Katı Arşiv",
                                            ProcessedFiles = fileEntries.Count,
                                            TotalFiles = fileEntries.Count,
                                            ProcessedSize = processedSize,
                                            TotalSize = totalSize,
                                            CompressedSize = currentPartSize,
                                            FileStatus = "Sıkıştırılıyor",
                                            ErrorMessage = null
                                        });
                                        LogYekError($"Katı mod yazma ilerleme: İşlenen={processedSize}/{totalSize}, Sıkıştırılmış={currentPartSize}");
                                        processedBlockSize = 0;
                                    }
                                }

                                long dataEndPosition = currentOutputStream.Position;
                                int compressedSize = (int)(dataEndPosition - dataStartPosition);

                                if (compressedSize <= 13)
                                {
                                    LogYekError($"Geçersiz sıkıştırılmış boyut (katı arşiv): Sıkıştırılmış Boyut: {compressedSize}, Toplam Orijinal Boyut: {totalSize}");
                                    throw new InvalidOperationException($"Katı arşiv: Geçersiz sıkıştırılmış boyut: {compressedSize}");
                                }

                                foreach (var entry in fileEntries)
                                {
                                    entry.CompressedSize = (int)(compressedSize * (double)entry.OriginalSize / totalSize);
                                    if (entry.CompressedSize <= 0) entry.CompressedSize = 1;
                                    LogYekError($"Katı arşiv dosya boyutu: {entry.RelativePath}, Orijinal: {entry.OriginalSize}, Orantılı Sıkıştırılmış: {entry.CompressedSize}");
                                }

                                progress?.Report(new ArchiveProgressEventArgs
                                {
                                    CurrentFile = "Katı Arşiv",
                                    ProcessedFiles = fileEntries.Count,
                                    TotalFiles = fileEntries.Count,
                                    ProcessedSize = totalSize,
                                    TotalSize = totalSize,
                                    CompressedSize = currentPartSize,
                                    FileStatus = "Tamamlandı",
                                    ErrorMessage = null
                                });
                                LogYekError($"Katı mod son rapor: İşlenen={totalSize}/{totalSize}, Sıkıştırılmış={currentPartSize}");
                            }
                        }
                        finally
                        {
                            if (File.Exists(tempCompressedFile))
                            {
                                try
                                {
                                    File.Delete(tempCompressedFile);
                                }
                                catch (Exception ex)
                                {
                                    LogYekError($"Geçici dosya silme hatası: {tempCompressedFile}, Hata: {ex.Message}");
                                    throw new IOException($"Geçici dosya silinemedi: {tempCompressedFile}", ex);
                                }
                            }
                        }
                    }
                    else
                    {
                        var compressOptions = new CompressionHelper.CompressionOptions
                        {
                            CompressionMethod = useLzma2 ? "LZMA2" : "LZMA",
                            CompressionLevel = compressionLevel,
                            WordSize = wordSize,
                            DictionarySize = dictionarySize.SizeInBytes,
                            MatchFinder = matchFinder,
                            SplitSize = 0,
                            ThreadCount = threadCount,
                            HashAlgorithm = hashAlgorithm
                        };

                        var compressedDataList = new List<(byte[] Data, int Index, FileEntryInfo Entry)>();
                        await Task.Run(() => Parallel.ForEach(fileEntries, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, threadCount), CancellationToken = cancellationToken }, (entry, state, index) =>
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            pauseEvent?.Wait(cancellationToken);

                            string file = Path.Combine(inputDirectory, entry.RelativePath);
                            string tempCompressedFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}_{Path.GetFileName(file)}.lzma");

                            try
                            {
                                long processedFileSize = 0;
                                CompressionHelper.CompressFile(
                                    file,
                                    tempCompressedFile,
                                    compressOptions,
                                    new Progress<ArchiveProgressEventArgs>(args =>
                                    {
                                        Interlocked.Add(ref processedSize, args.ProcessedSize - processedFileSize);
                                        processedFileSize = args.ProcessedSize;
                                        progress?.Report(new ArchiveProgressEventArgs
                                        {
                                            CurrentFile = entry.RelativePath,
                                            ProcessedFiles = (int)index + 1,
                                            TotalFiles = fileEntries.Count,
                                            ProcessedSize = processedSize,
                                            TotalSize = totalSize,
                                            CompressedSize = args.CompressedSize,
                                            FileStatus = "Sıkıştırılıyor",
                                            ErrorMessage = args.ErrorMessage
                                        });
                                        LogYekError($"Katı olmayan mod ilerleme: Dosya={entry.RelativePath}, İşlenen={processedSize}/{totalSize}, Dosyalar={(int)index + 1}/{fileEntries.Count}");
                                    })
                                );

                                using (var tempStream = new FileStream(tempCompressedFile, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE))
                                {
                                    byte[] compressedData = new byte[tempStream.Length];
                                    tempStream.Read(compressedData, 0, compressedData.Length);
                                    lock (compressedDataList)
                                    {
                                        compressedDataList.Add((compressedData, (int)index, entry));
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                LogYekError($"Dosya sıkıştırma hatası: {file}, Hata: {ex.Message}");
                                throw;
                            }
                            finally
                            {
                                if (File.Exists(tempCompressedFile))
                                {
                                    try
                                    {
                                        File.Delete(tempCompressedFile);
                                    }
                                    catch (Exception ex)
                                    {
                                        LogYekError($"Geçici dosya silme hatası: {tempCompressedFile}, Hata: {ex.Message}");
                                        throw new IOException($"Geçici dosya silinemedi: {tempCompressedFile}", ex);
                                    }
                                }
                            }
                        }));

                        compressedDataList.Sort((a, b) => a.Index.CompareTo(b.Index));
                        int processedFiles = 0;
                        foreach (var item in compressedDataList)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            pauseEvent?.Wait(cancellationToken);

                            var (data, _, entry) = item;
                            processedFiles++;

                            if (data.Length <= 13)
                            {
                                LogYekError($"Geçersiz sıkıştırılmış boyut: Dosya #{item.Index + 1} ({entry.RelativePath}), Sıkıştırılmış Boyut: {data.Length}, Orijinal Boyut: {entry.OriginalSize}");
                                throw new InvalidOperationException($"Dosya #{item.Index + 1} ({entry.RelativePath}): Geçersiz sıkıştırılmış boyut: {data.Length}");
                            }

                            entry.CompressedSize = data.Length;

                            if (splitSize > 0 && currentPartSize + data.Length > splitSize && currentPartIndex < 9999)
                            {
                                currentOutputStream.Position = headerPosition;
                                WriteArchiveHeader(currentOutputStream, fileEntries, compressionMethod, (int)(dictionarySize.SizeInBytes / (1024 * 1024)));
                                await currentOutputStream.FlushAsync();
                                currentOutputStream.Dispose();

                                currentPartIndex++;
                                if (currentPartIndex >= outputFiles.Count)
                                {
                                    string newPartPath = $"{Path.Combine(Path.GetDirectoryName(archivePath), Path.GetFileNameWithoutExtension(archivePath))}.part{currentPartIndex + 1:D3}{Path.GetExtension(archivePath)}";
                                    if (File.Exists(newPartPath) && !WaitForFileAccess(newPartPath))
                                        throw new IOException($"Yeni parça dosyası erişilemez: {newPartPath}");
                                    outputFiles.Add(newPartPath);
                                }

                                currentOutputStream = new FileStream(outputFiles[currentPartIndex], FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE);
                                headerPosition = WriteTemporaryHeader(currentOutputStream, fileEntries, compressionMethod, (int)(dictionarySize.SizeInBytes / (1024 * 1024)));
                                currentPartSize = currentOutputStream.Position;
                            }

                            currentOutputStream.Write(data, 0, data.Length);
                            currentPartSize += data.Length;

                            progress?.Report(new ArchiveProgressEventArgs
                            {
                                CurrentFile = entry.RelativePath,
                                ProcessedFiles = processedFiles,
                                TotalFiles = fileEntries.Count,
                                ProcessedSize = processedSize,
                                TotalSize = totalSize,
                                CompressedSize = currentPartSize,
                                FileStatus = "Sıkıştırıldı",
                                ErrorMessage = null
                            });

                            LogYekError($"Dosya sıkıştırıldı: Dosya #{item.Index + 1} ({entry.RelativePath}), Sıkıştırılmış Boyut: {entry.CompressedSize} bayt");
                        }
                    }

                    currentOutputStream.Position = headerPosition;
                    WriteArchiveHeader(currentOutputStream, fileEntries, compressionMethod, (int)(dictionarySize.SizeInBytes / (1024 * 1024)));
                    await currentOutputStream.FlushAsync();

                    LogYekError($"Arşiv başarıyla oluşturuldu: {outputFiles[currentPartIndex]}, Toplam boyut: {currentOutputStream.Length} bayt");
                }
                finally
                {
                    if (currentOutputStream != null)
                    {
                        await currentOutputStream.DisposeAsync();
                    }
                }

                foreach (var outputFile in outputFiles)
                {
                    if (File.Exists(outputFile))
                    {
                        if (!WaitForFileAccess(outputFile))
                        {
                            LogYekError($"Dosya erişilemez durumda: {outputFile}, doğrulama atlanıyor.");
                            continue;
                        }

                        try
                        {
                            var archiveInfo = GetArchiveInfo(outputFile);
                            LogYekError($"Arşiv başlığı doğrulandı: {outputFile}, {archiveInfo.Files.Count} dosya bulundu.");
                        }
                        catch (Exception ex)
                        {
                            LogYekError($"Arşiv başlığı doğrulama hatası: {outputFile}, Hata: {ex.Message}, StackTrace: {ex.StackTrace}");
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                foreach (var outputFile in outputFiles)
                {
                    if (File.Exists(outputFile))
                    {
                        try
                        {
                            File.Delete(outputFile);
                        }
                        catch (Exception deleteEx)
                        {
                            LogYekError($"Arşiv dosyası silme hatası: {outputFile}, Hata: {deleteEx.Message}");
                        }
                    }
                }
                LogYekError("Arşivleme işlemi kullanıcı tarafından iptal edildi.");
                throw;
            }
            catch (Exception ex)
            {
                foreach (var outputFile in outputFiles)
                {
                    if (File.Exists(outputFile))
                    {
                        try
                        {
                            File.Delete(outputFile);
                        }
                        catch (Exception deleteEx)
                        {
                            LogYekError($"Arşiv dosyası silme hatası: {outputFile}, Hata: {deleteEx.Message}");
                        }
                    }
                }
                LogYekError($"Arşiv oluşturma hatası: {ex.Message}, StackTrace: {ex.StackTrace}");
                progress?.Report(new ArchiveProgressEventArgs
                {
                    CurrentFile = null,
                    ProcessedFiles = 0,
                    TotalFiles = 0,
                    ProcessedSize = 0,
                    TotalSize = totalSize,
                    CompressedSize = 0,
                    FileStatus = "Hata",
                    ErrorMessage = $"Arşiv oluşturma hatası: {ex.Message}"
                });
                throw;
            }
        }

        private static long WriteTemporaryHeader(FileStream archiveStream, List<FileEntryInfo> fileEntries, byte compressionMethod, int dictionarySize)
        {
            long headerPosition = archiveStream.Position;
            WriteArchiveHeader(archiveStream, fileEntries, compressionMethod, dictionarySize);
            return headerPosition;
        }

        private static void WriteArchiveHeader(FileStream archiveStream, List<FileEntryInfo> fileEntries, byte compressionMethod, int dictionarySize)
        {
            using (BinaryWriter writer = new BinaryWriter(archiveStream, Encoding.UTF8, true))
            {
                writer.Write(Encoding.UTF8.GetBytes(ARCHIVE_SIGNATURE));
                writer.Write((byte)1);
                writer.Write(compressionMethod);
                writer.Write(dictionarySize);
                writer.Write(fileEntries.Count);

                foreach (var fileEntry in fileEntries)
                {
                    byte[] pathBytes = Encoding.UTF8.GetBytes(fileEntry.RelativePath);
                    if (pathBytes.Length > 260)
                        throw new InvalidDataException($"Dosya yolu çok uzun: {fileEntry.RelativePath}");
                    writer.Write((ushort)pathBytes.Length);
                    writer.Write(pathBytes);
                    writer.Write(fileEntry.OriginalSize);
                    writer.Write(fileEntry.LastWriteTime.ToBinary());
                    writer.Write(fileEntry.CreationTime.ToBinary());
                    writer.Write(fileEntry.LastAccessTime.ToBinary());
                    writer.Write((int)fileEntry.Attributes);
                    byte[] hashBytes = Encoding.UTF8.GetBytes(fileEntry.Hash);
                    if (hashBytes.Length != 64 && hashBytes.Length != 32 && hashBytes.Length != 128)
                        throw new InvalidDataException($"Geçersiz hash uzunluğu: {fileEntry.Hash}");
                    writer.Write((ushort)hashBytes.Length);
                    writer.Write(hashBytes);
                    writer.Write(fileEntry.CompressedSize);
                }
            }
        }

        private static string ComputeFileHash(string filePath, string hashAlgorithm)
        {
            try
            {
                HashAlgorithm hasher = hashAlgorithm.ToUpper() switch
                {
                    "MD5" => MD5.Create(),
                    "SHA1" => SHA1.Create(),
                    "SHA512" => SHA512.Create(),
                    _ => SHA256.Create()
                };

                using (hasher)
                using (var stream = File.OpenRead(filePath))
                {
                    byte[] hash = hasher.ComputeHash(stream);
                    return BitConverter.ToString(hash).Replace("-", string.Empty);
                }
            }
            catch (Exception ex)
            {
                LogYekError($"Hash hesaplama hatası: {filePath}, Hata: {ex.Message}");
                return "ERROR-HASH";
            }
        }

        public static void ExtractYekArchive(string archivePath, string outputDirectory)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
                throw new ArgumentNullException(nameof(archivePath), "Arşiv dosyası yolu belirtilmelidir.");
            if (string.IsNullOrWhiteSpace(outputDirectory))
                throw new ArgumentNullException(nameof(outputDirectory), "Çıkış dizini belirtilmelidir.");

            if (!File.Exists(archivePath))
                throw new FileNotFoundException("Arşiv dosyası bulunamadı.", archivePath);

            if (new FileInfo(archivePath).Length == 0)
                throw new IOException("Arşiv dosyası boş.");

            try
            {
                Directory.CreateDirectory(outputDirectory);

                using (var archiveStream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.SequentialScan))
                {
                    var archiveInfo = ReadArchiveHeader(archiveStream);

                    foreach (var fileEntry in archiveInfo.Files)
                    {
                        string outputPath = Path.GetFullPath(Path.Combine(outputDirectory, fileEntry.RelativePath));
                        if (!outputPath.StartsWith(Path.GetFullPath(outputDirectory) + Path.DirectorySeparatorChar))
                            throw new SecurityException($"Geçersiz dosya yolu: {fileEntry.RelativePath}");

                        // Klasör hiyerarşisini oluştur
                        string directoryName = Path.GetDirectoryName(outputPath);
                        if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
                        {
                            Directory.CreateDirectory(directoryName);
                        }

                        LogYekError($"Çıkarılıyor: {fileEntry.RelativePath} [Sıkıştırılmış: {fileEntry.CompressedSize} bayt, Orijinal: {fileEntry.OriginalSize} bayt]");

                        try
                        {
                            long startPosition = archiveStream.Position;
                            if (archiveInfo.CompressionMethod == COMPRESSION_LZMA2)
                                DecompressFileLzma(archiveStream, outputPath, fileEntry.CompressedSize, isLzma2: true);
                            else
                                DecompressFileLzma(archiveStream, outputPath, fileEntry.CompressedSize, isLzma2: false);

                            SetFileMetadata(outputPath, fileEntry.LastWriteTime, fileEntry.CreationTime, fileEntry.LastAccessTime, fileEntry.Attributes);
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        {
                            SafeDeleteFile(outputPath);
                            throw new IOException($"'{fileEntry.RelativePath}' çıkarılırken hata oluştu: {ex.Message}", ex);
                        }
                        catch (Exception ex)
                        {
                            SafeDeleteFile(outputPath);
                            throw new InvalidOperationException($"'{fileEntry.RelativePath}' işlenirken beklenmeyen hata: {ex.Message}", ex);
                        }
                    }
                }

                LogYekError($"Arşiv başarıyla çıkarıldı: {outputDirectory}");
            }
            catch (Exception ex)
            {
                LogYekError($"Arşiv çıkarma hatası: {ex.Message}, StackTrace: {ex.StackTrace}");
                throw;
            }
        }

        public static bool ExtractSingleFile(string archivePath, string fileToExtract, string outputPath, bool overwrite = false)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
                throw new ArgumentNullException(nameof(archivePath), "Arşiv dosyası yolu belirtilmelidir.");
            if (string.IsNullOrWhiteSpace(fileToExtract))
                throw new ArgumentNullException(nameof(fileToExtract), "Çıkarılacak dosya belirtilmelidir.");
            if (string.IsNullOrWhiteSpace(outputPath))
                throw new ArgumentNullException(nameof(outputPath), "Çıkış dosyası yolu belirtilmelidir.");

            if (!File.Exists(archivePath))
                throw new FileNotFoundException("Arşiv dosyası bulunamadı.", archivePath);

            if (File.Exists(outputPath) && !overwrite)
                throw new IOException("Çıkarılacak dosya zaten mevcut ve üzerine yazma izni verilmedi.");

            try
            {
                using (var archiveStream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.SequentialScan))
                {
                    var archiveInfo = ReadArchiveHeader(archiveStream);

                    FileEntryInfo targetFile = null;
                    long currentPosition = archiveStream.Position;

                    foreach (var fileEntry in archiveInfo.Files)
                    {
                        if (string.Equals(fileEntry.RelativePath, fileToExtract, StringComparison.OrdinalIgnoreCase))
                        {
                            targetFile = fileEntry;
                            break;
                        }

                        currentPosition += fileEntry.CompressedSize;
                        archiveStream.Position = currentPosition;
                    }

                    if (targetFile == null)
                    {
                        LogYekError($"Dosya bulunamadı: {fileToExtract}");
                        return false;
                    }

                    string directoryName = Path.GetDirectoryName(outputPath);
                    if (!string.IsNullOrEmpty(directoryName))
                        Directory.CreateDirectory(directoryName);

                    LogYekError($"Çıkarılıyor: {targetFile.RelativePath} [Sıkıştırılmış: {targetFile.CompressedSize} bayt, Orijinal: {targetFile.OriginalSize} bayt]");

                    try
                    {
                        if (archiveInfo.CompressionMethod == COMPRESSION_LZMA2)
                            DecompressFileLzma(archiveStream, outputPath, targetFile.CompressedSize, isLzma2: true);
                        else
                            DecompressFileLzma(archiveStream, outputPath, targetFile.CompressedSize, isLzma2: false);

                        SetFileMetadata(outputPath, targetFile.LastWriteTime, targetFile.CreationTime, targetFile.LastAccessTime, targetFile.Attributes);

                        if (!string.IsNullOrEmpty(targetFile.Hash) && targetFile.Hash != "ERROR-HASH")
                        {
                            string extractedHash = ComputeFileHash(outputPath, targetFile.Hash.Length switch
                            {
                                32 => "MD5",
                                40 => "SHA1",
                                128 => "SHA512",
                                _ => "SHA256"
                            });
                            if (extractedHash != targetFile.Hash)
                            {
                                LogYekError($"Hash doğrulama hatası: {targetFile.RelativePath}, Beklenen: {targetFile.Hash}, Oluşan: {extractedHash}");
                                throw new InvalidDataException($"Çıkarılan dosyanın hash değeri orijinal ile eşleşmiyor: {targetFile.RelativePath}");
                            }
                        }

                        return true;
                    }
                    catch (Exception ex)
                    {
                        SafeDeleteFile(outputPath);
                        LogYekError($"'{targetFile.RelativePath}' çıkarılırken hata: {ex.Message}, StackTrace: {ex.StackTrace}");
                        throw new IOException($"'{targetFile.RelativePath}' çıkarılırken hata: {ex.Message}", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                LogYekError($"Tek dosya çıkarma hatası: {ex.Message}, StackTrace: {ex.StackTrace}");
                throw;
            }
        }

        private static void DecompressFileLzma(FileStream archiveStream, string outputPath, int compressedSize, bool isLzma2)
        {
            var decoder = new SZipLZMA.Decoder();
            byte[] properties = new byte[PROPERTY_SIZE];
            if (archiveStream.Read(properties, 0, PROPERTY_SIZE) != PROPERTY_SIZE)
                throw new InvalidDataException("LZMA özellik bilgisi bozuk.");

            byte[] lengthBytes = new byte[8];
            if (archiveStream.Read(lengthBytes, 0, 8) != 8)
                throw new InvalidDataException("Dosya boyutu bilgisi bozuk.");

            long originalSize = BitConverter.ToInt64(lengthBytes, 0);
            if (originalSize < 0 || originalSize > 10L * 1024 * 1024 * 1024)
                throw new InvalidDataException($"Geçersiz dosya boyutu: {originalSize} bayt.");

            long remainingCompressedSize = compressedSize - PROPERTY_SIZE - 8;
            if (remainingCompressedSize <= 0)
                throw new InvalidDataException($"Geçersiz kalan sıkıştırılmış boyut: {remainingCompressedSize}");

            decoder.SetDecoderProperties(properties);

            try
            {
                using (var outStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, BUFFER_SIZE))
                {
                    LogYekError($"Dosya çıkarılıyor: {outputPath}, Sıkıştırma: {(isLzma2 ? "LZMA2" : "LZMA")}, Orijinal Boyut: {originalSize}, Sıkıştırılmış Boyut: {remainingCompressedSize}");
                    decoder.Code(archiveStream, outStream, remainingCompressedSize, originalSize, null);
                    outStream.Flush();
                }
            }
            catch (Exception ex)
            {
                LogYekError($"Deşifre hatası: {outputPath}, Hata: {ex.Message}, StackTrace: {ex.StackTrace}");
                throw;
            }
        }

        private static void SetFileMetadata(string filePath, DateTime lastWriteTime, DateTime creationTime, DateTime lastAccessTime, FileAttributes attributes)
        {
            try
            {
                File.SetLastWriteTime(filePath, lastWriteTime);
                File.SetCreationTime(filePath, creationTime);
                File.SetLastAccessTime(filePath, lastAccessTime);
                File.SetAttributes(filePath, attributes);
            }
            catch (Exception ex)
            {
                LogYekError($"Uyarı: {Path.GetFileName(filePath)} dosya öznitelikleri ayarlanamadı: {ex.Message}");
            }
        }

        private static void SafeDeleteFile(string filePath)
        {
            if (File.Exists(filePath))
            {
                try { File.Delete(filePath); } catch { }
            }
        }

        public static ArchiveInfo ReadArchiveHeader(FileStream archiveStream)
        {
            ArchiveInfo archiveInfo = new ArchiveInfo();
            archiveInfo.Files = new List<FileEntryInfo>();

            try
            {
                using (BinaryReader reader = new BinaryReader(archiveStream, Encoding.UTF8, true))
                {
                    if (archiveStream.Length < ARCHIVE_SIGNATURE.Length)
                        throw new InvalidDataException("Arşiv dosyası çok kısa.");
                    byte[] signature = reader.ReadBytes(ARCHIVE_SIGNATURE.Length);
                    if (Encoding.UTF8.GetString(signature) != ARCHIVE_SIGNATURE)
                        throw new InvalidDataException($"Geçersiz YEK arşiv imzası: {Encoding.UTF8.GetString(signature)}");

                    if (archiveStream.Position >= archiveStream.Length)
                        throw new InvalidDataException("Versiyon bilgisi eksik.");
                    byte version = reader.ReadByte();
                    if (version != 1)
                        throw new NotSupportedException($"Desteklenmeyen versiyon: {version}");

                    if (archiveStream.Position >= archiveStream.Length)
                        throw new InvalidDataException("Sıkıştırma metodu bilgisi eksik.");
                    archiveInfo.CompressionMethod = reader.ReadByte();
                    if (archiveInfo.CompressionMethod > COMPRESSION_LZMA2)
                    {
                        LogYekError($"Uyarı: Bilinmeyen sıkıştırma metodu: {archiveInfo.CompressionMethod}. Varsayılan olarak LZMA2 kullanılıyor.");
                        archiveInfo.CompressionMethod = COMPRESSION_LZMA2;
                    }

                    if (archiveStream.Position >= archiveStream.Length)
                        throw new InvalidDataException("Sözlük boyutu bilgisi eksik.");
                    archiveInfo.DictionarySize = reader.ReadInt32();
                    if (archiveInfo.DictionarySize < 1 || archiveInfo.DictionarySize > 1024)
                        throw new InvalidDataException($"Geçersiz sözlük boyutu: {archiveInfo.DictionarySize}MB");

                    if (archiveStream.Position >= archiveStream.Length)
                        throw new InvalidDataException("Dosya sayısı bilgisi eksik.");
                    int fileCount = reader.ReadInt32();
                    if (fileCount < 0 || fileCount > 100000)
                        throw new InvalidDataException($"Geçersiz dosya sayısı: {fileCount}");

                    LogYekError($"Arşivde {fileCount} dosya bulunuyor (Sıkıştırma: {(archiveInfo.CompressionMethod == COMPRESSION_LZMA2 ? "LZMA2" : "LZMA")})");

                    for (int i = 0; i < fileCount; i++)
                    {
                        FileEntryInfo entry = new FileEntryInfo();

                        if (archiveStream.Position + 2 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: Yol uzunluğu bilgisi eksik.");
                        ushort pathLength = reader.ReadUInt16();
                        if (pathLength > 260)
                            throw new InvalidDataException($"Dosya #{i + 1}: Geçersiz yol uzunluğu: {pathLength}");
                        if (archiveStream.Position + pathLength > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: Dosya yolu verisi eksik.");
                        byte[] pathBytes = reader.ReadBytes(pathLength);
                        entry.RelativePath = Encoding.UTF8.GetString(pathBytes);

                        if (archiveStream.Position + 8 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: Orijinal boyut bilgisi eksik.");
                        entry.OriginalSize = reader.ReadInt64();
                        if (entry.OriginalSize < 0 || entry.OriginalSize > 10L * 1024 * 1024 * 1024)
                            throw new InvalidDataException($"Dosya #{i + 1}: Geçersiz dosya boyutu: {entry.OriginalSize}");

                        if (archiveStream.Position + 8 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: LastWriteTime bilgisi eksik.");
                        try
                        {
                            long timeBinary = reader.ReadInt64();
                            entry.LastWriteTime = DateTime.FromBinary(timeBinary);
                        }
                        catch
                        {
                            entry.LastWriteTime = DateTime.Now;
                            LogYekError($"Dosya #{i + 1}: Geçersiz LastWriteTime bilgisi, varsayılan kullanılıyor.");
                        }

                        if (archiveStream.Position + 8 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: CreationTime bilgisi eksik.");
                        try
                        {
                            long timeBinary = reader.ReadInt64();
                            entry.CreationTime = DateTime.FromBinary(timeBinary);
                        }
                        catch
                        {
                            entry.CreationTime = DateTime.Now;
                            LogYekError($"Dosya #{i + 1}: Geçersiz CreationTime bilgisi, varsayılan kullanılıyor.");
                        }

                        if (archiveStream.Position + 8 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: LastAccessTime bilgisi eksik.");
                        try
                        {
                            long timeBinary = reader.ReadInt64();
                            entry.LastAccessTime = DateTime.FromBinary(timeBinary);
                        }
                        catch
                        {
                            entry.LastAccessTime = DateTime.Now;
                            LogYekError($"Dosya #{i + 1}: Geçersiz LastAccessTime bilgisi, varsayılan kullanılıyor.");
                        }

                        if (archiveStream.Position + 4 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: Öznitelik bilgisi eksik.");
                        entry.Attributes = (FileAttributes)reader.ReadInt32();

                        if (archiveStream.Position + 2 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: Hash uzunluğu bilgisi eksik.");
                        ushort hashLength = reader.ReadUInt16();
                        if (hashLength != 64 && hashLength != 32 && hashLength != 128)
                            throw new InvalidDataException($"Dosya #{i + 1}: Geçersiz hash uzunluğu: {hashLength}");
                        if (archiveStream.Position + hashLength > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: Hash verisi eksik.");
                        entry.Hash = Encoding.UTF8.GetString(reader.ReadBytes(hashLength));

                        if (archiveStream.Position + 4 > archiveStream.Length)
                            throw new InvalidDataException($"Dosya #{i + 1}: Sıkıştırılmış boyut bilgisi eksik.");
                        int compressedSize = reader.ReadInt32();
                        if (compressedSize <= 0)
                            throw new InvalidDataException($"Dosya #{i + 1} ({entry.RelativePath}): Sıkıştırılmış boyut sıfır veya negatif: {compressedSize}");
                        if (entry.OriginalSize > 0 && compressedSize > entry.OriginalSize * 10)
                            throw new InvalidDataException($"Dosya #{i + 1} ({entry.RelativePath}): Sıkıştırılmış boyut çok büyük: {compressedSize}, Orijinal Boyut: {entry.OriginalSize}");
                        entry.CompressedSize = compressedSize;

                        LogYekError($"- Dosya #{i + 1}: {entry.RelativePath} (Orijinal: {entry.OriginalSize} bayt, Sıkıştırılmış: {entry.CompressedSize} bayt)");
                        archiveInfo.Files.Add(entry);
                    }
                }
            }
            catch (Exception ex)
            {
                LogYekError($"Başlık okuma hatası: {ex.Message}, StackTrace: {ex.StackTrace}");
                throw new InvalidDataException($"Arşiv başlığı bozuk: {ex.Message}", ex);
            }

            return archiveInfo;
        }

        public static ArchiveInfo GetArchiveInfo(string archivePath)
        {
            if (!File.Exists(archivePath))
            {
                throw new FileNotFoundException("Arşiv dosyası bulunamadı.", archivePath);
            }

            using (FileStream archiveStream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE))
            {
                return ReadArchiveHeader(archiveStream);
            }
        }

        private static DateTime NormalizeDateTime(DateTime dateTime)
        {
            if (dateTime < DateTime.MinValue.AddDays(1))
                return DateTime.MinValue.AddDays(1);
            if (dateTime > DateTime.MaxValue.AddDays(-1))
                return DateTime.MaxValue.AddDays(-1);
            return dateTime;
        }

        private static void LogYekError(string message)
        {
            try
            {
                string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "yek_archive_error.log");
                File.AppendAllText(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}: {message}\n");
            }
            catch { }
        }

        private static bool WaitForFileAccess(string filePath, int maxRetries = 5, int delayMs = 100)
        {
            for (int i = 0; i < maxRetries; i++)
            {
                try
                {
                    using (FileStream stream = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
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
    }

    public class ArchiveInfo
    {
        public byte CompressionMethod { get; set; }
        public int DictionarySize { get; set; }
        public List<FileEntryInfo> Files { get; set; } = new List<FileEntryInfo>();
    }

    public class FileEntryInfo
    {
        public string RelativePath { get; set; } = string.Empty;
        public long OriginalSize { get; set; }
        public DateTime LastWriteTime { get; set; }
        public DateTime CreationTime { get; set; }
        public DateTime LastAccessTime { get; set; }
        public FileAttributes Attributes { get; set; }
        public int CompressedSize
        {
            get => _compressedSize;
            set => _compressedSize = value > 0 ? value : throw new ArgumentException("Geçersiz sıkıştırılmış boyut.");
        }
        private int _compressedSize;
        public string Hash { get; set; } = string.Empty;
    }

    public class DictionarySize
    {
        public long SizeInBytes { get; private set; }

        public DictionarySize(string sizeString)
        {
            string[] parts = sizeString.Trim().Split(' ');
            if (parts.Length != 2)
            {
                SizeInBytes = 8 * 1024 * 1024; // Varsayılan 8 MB
                return;
            }

            if (!int.TryParse(parts[0], out int value))
            {
                SizeInBytes = 8 * 1024 * 1024;
                return;
            }

            string unit = parts[1].ToUpperInvariant();
            switch (unit)
            {
                case "KB":
                    SizeInBytes = value * 1024L;
                    break;
                case "MB":
                    SizeInBytes = value * 1024L * 1024L;
                    break;
                case "GB":
                    SizeInBytes = value * 1024L * 1024L * 1024L;
                    break;
                default:
                    SizeInBytes = 8 * 1024 * 1024;
                    break;
            }

            if (SizeInBytes < 64 * 1024 || SizeInBytes > 256 * 1024 * 1024)
                throw new ArgumentException("Sözlük boyutu 64 KB ile 256 MB arasında olmalıdır.");
        }

        public DictionarySize(long sizeInBytes)
        {
            if (sizeInBytes < 64 * 1024 || sizeInBytes > 256 * 1024 * 1024)
                throw new ArgumentException("Sözlük boyutu 64 KB ile 256 MB arasında olmalıdır.");
            SizeInBytes = sizeInBytes;
        }
    }

    public class ArchiveProgressEventArgs
    {
        public string CurrentFile { get; set; }
        public int ProcessedFiles { get; set; }
        public int TotalFiles { get; set; }
        public long ProcessedSize { get; set; }
        public long TotalSize { get; set; }
        public long CompressedSize { get; set; }
        public string FileStatus { get; set; }
        public string ErrorMessage { get; set; }
    }
}
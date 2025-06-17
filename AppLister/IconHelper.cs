using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YEKZİP
{
    public static class IconHelper
    {
        // Sabitler
        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

        // SHGetStockIconInfo için sabitler
        private const uint SIID_FOLDER = 3; // Klasör simgesi
        private const uint SHGSI_ICON = 0x000000100;
        private const uint SHGSI_LARGEICON = 0x000000000;

        // API'den ikon alma
        [DllImport("Shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(
            string pszPath,
            uint dwFileAttributes,
            out SHFILEINFO psfi,
            uint cbFileInfo,
            uint uFlags);

        // SHGetStockIconInfo
        [DllImport("Shell32.dll", CharSet = CharSet.Auto)]
        private static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref SHSTOCKICONINFO psii);

        // Bellek sızıntısını önlemek için ikonları serbest bırak
        [DllImport("User32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        // GDI nesnelerini temizlemek için
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        // API'den dönen bilgi yapısı
        [StructLayout(LayoutKind.Sequential)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        // SHGetStockIconInfo için yapı
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SHSTOCKICONINFO
        {
            public uint cbSize;
            public IntPtr hIcon;
            public int iSysImageIndex;
            public int iIcon;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szPath;
        }

        /// <summary>
        /// Belirtilen yola göre ikon döner
        /// </summary>
        public static ImageSource GetIconForPath(string path)
        {
            try
            {
                SHFILEINFO shinfo = new SHFILEINFO();
                bool isDirectory = Directory.Exists(path);
                uint attributes = isDirectory ? FILE_ATTRIBUTE_DIRECTORY : 0;

                IntPtr hImg = SHGetFileInfo(
                    path,
                    attributes,
                    out shinfo,
                    (uint)Marshal.SizeOf(typeof(SHFILEINFO)),
                    SHGFI_ICON | SHGFI_LARGEICON | (isDirectory ? SHGFI_USEFILEATTRIBUTES : 0));

                if (shinfo.hIcon != IntPtr.Zero)
                {
                    ImageSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                        shinfo.hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    imageSource.Freeze();
                    DestroyIcon(shinfo.hIcon);
                    return imageSource;
                }

                Debug.WriteLine($"[IconHelper.GetIconForPath] Simge alınamadı: {path}");
                return GetDefaultFileIcon();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[IconHelper.GetIconForPath] Hata: {path}, Mesaj: {ex.Message}");
                return GetDefaultFileIcon();
            }
        }

        /// <summary>
        /// Varsayılan klasör simgesini döner
        /// </summary>
        public static ImageSource GetFolderIcon()
        {
            try
            {
                // İlk deneme: SHGetFileInfo ile sistem klasör simgesi
                SHFILEINFO shinfo = new SHFILEINFO();
                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

                IntPtr hImg = SHGetFileInfo(
                    desktopPath, // Gerçek bir klasör yolu
                    FILE_ATTRIBUTE_DIRECTORY,
                    out shinfo,
                    (uint)Marshal.SizeOf(typeof(SHFILEINFO)),
                    SHGFI_ICON | SHGFI_LARGEICON);

                if (shinfo.hIcon != IntPtr.Zero)
                {
                    ImageSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                        shinfo.hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    imageSource.Freeze();
                    DestroyIcon(shinfo.hIcon);
                    Debug.WriteLine("[IconHelper.GetFolderIcon] SHGetFileInfo ile simge yüklendi.");
                    return imageSource;
                }

                // İkinci deneme: SHGetStockIconInfo
                SHSTOCKICONINFO sii = new SHSTOCKICONINFO();
                sii.cbSize = (uint)Marshal.SizeOf(typeof(SHSTOCKICONINFO));

                int hr = SHGetStockIconInfo(SIID_FOLDER, SHGSI_ICON | SHGSI_LARGEICON, ref sii);
                if (hr == 0 && sii.hIcon != IntPtr.Zero)
                {
                    ImageSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                        sii.hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    imageSource.Freeze();
                    DestroyIcon(sii.hIcon);
                    Debug.WriteLine("[IconHelper.GetFolderIcon] SHGetStockIconInfo ile simge yüklendi.");
                    return imageSource;
                }

                Debug.WriteLine("[IconHelper.GetFolderIcon] Simge alınamadı, varsayılan simge dönülüyor.");
                return GetDefaultFolderIcon();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[IconHelper.GetFolderIcon] Hata: {ex.Message}");
                return GetDefaultFolderIcon();
            }
        }

        /// <summary>
        /// Belirtilen dosya uzantısına göre simge döner
        /// </summary>
        public static ImageSource GetIconForExtension(string extension)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(extension))
                {
                    Debug.WriteLine("[IconHelper.GetIconForExtension] Geçersiz uzantı, varsayılan simge dönülüyor.");
                    return GetDefaultFileIcon();
                }

                string ext = extension.StartsWith(".") ? extension : $".{extension}";
                SHFILEINFO shinfo = new SHFILEINFO();

                IntPtr hImg = SHGetFileInfo(
                    ext,
                    FILE_ATTRIBUTE_NORMAL,
                    out shinfo,
                    (uint)Marshal.SizeOf(typeof(SHFILEINFO)),
                    SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES);

                if (shinfo.hIcon != IntPtr.Zero)
                {
                    ImageSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                        shinfo.hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    imageSource.Freeze();
                    DestroyIcon(shinfo.hIcon);
                    return imageSource;
                }

                Debug.WriteLine($"[IconHelper.GetIconForExtension] Simge alınamadı: {ext}, varsayılan simge dönülüyor.");
                return GetDefaultFileIcon();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[IconHelper.GetIconForExtension] Hata: {extension}, Mesaj: {ex.Message}");
                return GetDefaultFileIcon();
            }
        }

        /// <summary>
        /// Varsayılan klasör simgesini döner (sistem simgesi)
        /// </summary>
        private static ImageSource GetDefaultFolderIcon()
        {
            try
            {
                using (var icon = System.Drawing.SystemIcons.Shield) // Yedek olarak Shield simgesi
                using (var bitmap = icon.ToBitmap())
                {
                    IntPtr hBitmap = bitmap.GetHbitmap();
                    try
                    {
                        ImageSource imageSource = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap,
                            IntPtr.Zero,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        imageSource.Freeze();
                        Debug.WriteLine("[IconHelper.GetDefaultFolderIcon] SystemIcons.Shield yüklendi.");
                        return imageSource;
                    }
                    finally
                    {
                        DeleteObject(hBitmap);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[IconHelper.GetDefaultFolderIcon] Sistem simgesi yüklenemedi: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Varsayılan dosya simgesini döner (sistem simgesi)
        /// </summary>
        private static ImageSource GetDefaultFileIcon()
        {
            try
            {
                using (var icon = System.Drawing.SystemIcons.Application) // Yedek olarak Application simgesi
                using (var bitmap = icon.ToBitmap())
                {
                    IntPtr hBitmap = bitmap.GetHbitmap();
                    try
                    {
                        ImageSource imageSource = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap,
                            IntPtr.Zero,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        imageSource.Freeze();
                        Debug.WriteLine("[IconHelper.GetDefaultFileIcon] SystemIcons.Application yüklendi.");
                        return imageSource;
                    }
                    finally
                    {
                        DeleteObject(hBitmap);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[IconHelper.GetDefaultFileIcon] Sistem simgesi yüklenemedi: {ex.Message}");
                return null;
            }
        }
    }
}
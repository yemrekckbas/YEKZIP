using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YEKZİP
{
    public static class FileIconHelper
    {
        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, out SHFILEINFO psfi, uint cbSizeFileInfo, uint uFlags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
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

        private const uint SHGFI_ICON = 0x100;
        private const uint SHGFI_LARGEICON = 0x0;
        private const uint SHGFI_SMALLICON = 0x1;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x10;

        /// <summary>
        /// Dosya uzantısına göre ikon döndürür
        /// </summary>
        /// <param name="path">Dosyanın tam yolu veya uzantısı</param>
        /// <param name="isSmallIcon">Küçük ikon kullanılsın mı?</param>
        /// <returns>ImageSource olarak ikon</returns>
        public static ImageSource GetIcon(string path, bool isSmallIcon = false)
        {
            try
            {
                SHFILEINFO shinfo = new SHFILEINFO();
                uint flags = SHGFI_ICON | (isSmallIcon ? SHGFI_SMALLICON : SHGFI_LARGEICON);

                // Eğer dosya veya klasör yoksa, uzantıyı kullan
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    flags |= SHGFI_USEFILEATTRIBUTES;

                    // Eğer sadece uzantı verilmişse, tam dosya yolu oluştur
                    if (path.StartsWith("."))
                    {
                        path = "dummy" + path;
                    }
                }

                SHGetFileInfo(path, 0, out shinfo, (uint)Marshal.SizeOf(shinfo), flags);

                if (shinfo.hIcon == IntPtr.Zero)
                    return null;

                using (Icon icon = Icon.FromHandle(shinfo.hIcon))
                {
                    ImageSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                        icon.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());

                    // DllImport kullanıldığında ikonun bellekten temizlenmesi için
                    DestroyIcon(shinfo.hIcon);

                    return imageSource;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ikon alınırken hata: {ex.Message}");
                return null;
            }
        }

        // Windows API ikonları temizlemek için
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        /// <summary>
        /// Varsayılan ikonların yerine kullanılacak metot
        /// </summary>
        /// <param name="extension">Dosya uzantısı</param>
        /// <returns>ImageSource olarak ikon</returns>
        public static ImageSource GetDefaultIcon(string extension)
        {
            try
            {
                string iconPath;

                switch (extension.ToLower())
                {
                    case ".yek":
                        iconPath = "pack://application:,,,/Resources/archive.png";
                        break;
                    case ".txt":
                        iconPath = "pack://application:,,,/Resources/text.png";
                        break;
                    case ".doc":
                    case ".docx":
                        iconPath = "pack://application:,,,/Resources/word.png";
                        break;
                    case ".pdf":
                        iconPath = "pack://application:,,,/Resources/pdf.png";
                        break;
                    case ".jpg":
                    case ".png":
                    case ".jpeg":
                    case ".gif":
                        iconPath = "pack://application:,,,/Resources/image.png";
                        break;
                    default:
                        iconPath = "pack://application:,,,/Resources/file.png";
                        break;
                }

                return new BitmapImage(new Uri(iconPath));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Varsayılan ikon alınırken hata: {ex.Message}");
                return null;
            }
        }
    }
}
using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing;

namespace YEKZİP
{
    public class SystemIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                bool isFolder = parameter != null && parameter.ToString() == "Folder";
                using (Icon icon = isFolder ? SystemIcons.Shield : SystemIcons.Application)
                using (Bitmap bitmap = icon.ToBitmap())
                {
                    IntPtr hBitmap = bitmap.GetHbitmap();
                    try
                    {
                        ImageSource imageSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap,
                            IntPtr.Zero,
                            System.Windows.Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        imageSource.Freeze();
                        return imageSource;
                    }
                    finally
                    {
                        System.Runtime.InteropServices.Marshal.Release(hBitmap);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
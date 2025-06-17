using AppLister;

namespace YekArchive
{
    public class size
    {
        public long SizeInBytes { get; private set; }

        public size(string sizeText)
        {
            if (string.IsNullOrEmpty(sizeText))
                throw new ArgumentException("Sözlük boyutu boş olamaz.");

            string[] parts = sizeText.Split(' ');
            if (parts.Length != 2)
                throw new ArgumentException("Geçersiz sözlük boyutu formatı: " + sizeText);

            if (!long.TryParse(parts[0], out long size))
                throw new ArgumentException("Geçersiz sözlük boyutu: " + parts[0]);

            string unit = parts[1].ToUpper();
            SizeInBytes = unit switch
            {
                "KB" => size * 1024,
                "MB" => size * 1024 * 1024,
                "GB" => size * 1024 * 1024 * 1024,
                _ => throw new ArgumentException("Geçersiz birim: " + unit)
            };

            // Sözlük boyutu 1 MB ile 256 MB arasında olmalı
            if (SizeInBytes < 1024 * 1024 || SizeInBytes > 256 * 1024 * 1024)
                throw new ArgumentException("Sözlük boyutu 1 MB ile 256 MB arasında olmalıdır.");


        }
    }
}
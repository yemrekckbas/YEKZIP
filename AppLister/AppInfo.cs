using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;

namespace YEKZİP
{
    public class AppInfo // <-- BU ŞEKİLDE OLMALI
    {
        public string DisplayName { get; set; } = string.Empty;
        public ImageSource? Icon { get; set; }

        public string? Path { get; set; }
    }
}

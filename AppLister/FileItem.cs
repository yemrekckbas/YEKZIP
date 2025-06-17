using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;

namespace YEKZİP
{
    public class FileItem
    {
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string LastModified { get; set; } = string.Empty;
        public string Size { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public ImageSource Icon { get; set; }
    }
}

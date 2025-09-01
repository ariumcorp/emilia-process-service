using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Infrastructure.Services.Interfaces
{
    public interface IImagesServices
    {
        public bool TrySave(string dataUrl, string outputDirectory, string? fileNameWithoutExt,
                               out string? savedPath, out string? error);
        public byte[] Base64ToBytes(string base64OrDataUrl);
    }
}

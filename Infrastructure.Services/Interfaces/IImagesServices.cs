using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Infrastructure.Models;

namespace Infrastructure.Services.Interfaces
{
    public interface IImagesServices
    {
        public bool TrySave(string dataUrl, string outputDirectory, string? fileNameWithoutExt,
                               out string? savedPath, out string? error);

        /// <summary>
        /// Igual que TrySave, pero con overwrite = true reemplaza el archivo si ya existe
        /// (para que reprocesar una encuesta no genere copias _1, _2...).
        /// </summary>
        public bool TrySave(string dataUrl, string outputDirectory, string? fileNameWithoutExt, bool overwrite,
                               out string? savedPath, out string? error);

        /// <summary>
        /// Guarda una imagen que ya viene en bytes (p. ej. varbinary de SQL).
        /// La extensión se detecta por el contenido (jpg, png, gif, bmp, webp; .bin si no se reconoce).
        /// </summary>
        public bool TrySaveBytes(byte[] bytes, string outputDirectory, string fileNameWithoutExt, bool overwrite,
                               out string? savedPath, out string? error);

        public byte[] Base64ToBytes(string base64OrDataUrl);

        /// <summary>
        /// Obtiene los bytes de una imagen que viene en binario (prioridad) o en base64/data URL,
        /// con su extensión y content-type. El binario se identifica por su contenido; el base64
        /// por el mime del data URL (o por su contenido si no lo trae).
        /// </summary>
        public bool TryGetImage(byte[]? binaryImage, string? base64OrDataUrl,
                               out byte[]? bytes, out string extension, out string contentType, out string? error);

        /// <summary>
        /// Crea una miniatura JPEG (lado mayor = maxDimension) corrigiendo la orientación EXIF.
        /// Devuelve null si los bytes no son una imagen válida.
        /// </summary>
        public ImageThumbnail? CreateThumbnail(byte[] imageBytes, int maxDimension);
    }
}

using Infrastructure.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Infrastructure.Services.Implementations
{
    public class ImagesServices : IImagesServices
    {
        private readonly Regex DataUrlRegex = new(
        @"^\s*data:(?<mime>[\w\-\.+/]+);base64,(?<data>[A-Za-z0-9+/=\r\n]+)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private readonly Dictionary<string, string> MimeToExt = new(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = ".jpg",
            ["image/jpg"] = ".jpg",
            ["image/png"] = ".png",
            ["image/webp"] = ".webp",
            ["image/gif"] = ".gif",
            ["image/bmp"] = ".bmp",
            ["image/tiff"] = ".tif",
            ["image/x-icon"] = ".ico"
        };

        public bool TrySave(string dataUrl, string outputDirectory, string? fileNameWithoutExt, out string? savedPath, out string? error)
        {
            savedPath = null;
            error = null;

            if (string.IsNullOrWhiteSpace(dataUrl))
            {
                error = "El data URL está vacío.";
                return false;
            }

            // 1) Parsear data URL
            string mime;
            string base64;
            var m = DataUrlRegex.Match(dataUrl);
            if (m.Success)
            {
                mime = m.Groups["mime"].Value;
                base64 = m.Groups["data"].Value;
            }
            else
            {
                // Por si viene solo el base64 sin prefijo data:
                // intentamos asumir JPEG por defecto (puedes cambiarlo)
                mime = "image/jpeg";
                base64 = dataUrl.Trim();
            }

            // 2) Obtener extensión
            if (!MimeToExt.TryGetValue(mime, out var ext))
            {
                // fallback genérico
                ext = ".bin";
            }

            // 3) Decodificar Base64 (tolerando saltos de línea)
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                error = "El contenido base64 no es válido.";
                return false;
            }

            // 4) Asegurar la carpeta
            Directory.CreateDirectory(outputDirectory);

            // 5) Construir nombre de archivo
            var name = string.IsNullOrWhiteSpace(fileNameWithoutExt)
                ? $"img_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}"
                : fileNameWithoutExt!;

            // Evitar colisiones
            var path = Path.Combine(outputDirectory, name + ext);
            int i = 1;
            while (File.Exists(path))
            {
                path = Path.Combine(outputDirectory, $"{name}_{i++}{ext}");
            }

            // 6) Guardar
            File.WriteAllBytes(path, bytes);
            savedPath = path;
            return true;
        }

        public byte[] Base64ToBytes(string base64OrDataUrl)
        {
            if (string.IsNullOrWhiteSpace(base64OrDataUrl))
                throw new ArgumentException("Cadena base64 vacía.");

            // Si viene con "data:image/...;base64,"
            var commaIdx = base64OrDataUrl.IndexOf("base64,", StringComparison.OrdinalIgnoreCase);
            var pure = commaIdx >= 0 ? base64OrDataUrl[(commaIdx + "base64,".Length)..] : base64OrDataUrl;

            // A veces llega con espacios por URL-encoding: reemplazar por '+'
            pure = pure.Trim().Replace(' ', '+');

            return Convert.FromBase64String(pure);
        }
    }
}

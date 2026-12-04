using Infrastructure.Models;
using Infrastructure.Services.Interfaces;
using SkiaSharp;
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
            => TrySave(dataUrl, outputDirectory, fileNameWithoutExt, false, out savedPath, out error);

        public bool TrySave(string dataUrl, string outputDirectory, string? fileNameWithoutExt, bool overwrite, out string? savedPath, out string? error)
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
            while (!overwrite && File.Exists(path))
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

        public bool TrySaveBytes(byte[] bytes, string outputDirectory, string fileNameWithoutExt, bool overwrite,
                                 out string? savedPath, out string? error)
        {
            savedPath = null;
            error = null;

            if (bytes is null || bytes.Length == 0)
            {
                error = "La imagen está vacía.";
                return false;
            }

            Directory.CreateDirectory(outputDirectory);

            var ext = DetectExtension(bytes);
            var path = Path.Combine(outputDirectory, fileNameWithoutExt + ext);
            int i = 1;
            while (!overwrite && File.Exists(path))
            {
                path = Path.Combine(outputDirectory, $"{fileNameWithoutExt}_{i++}{ext}");
            }

            File.WriteAllBytes(path, bytes);
            savedPath = path;
            return true;
        }

        public bool TryGetImage(byte[]? binaryImage, string? base64OrDataUrl,
                                out byte[]? bytes, out string extension, out string contentType, out string? error)
        {
            bytes = null;
            extension = ".bin";
            contentType = "application/octet-stream";
            error = null;

            if (binaryImage is { Length: > 0 })
            {
                bytes = binaryImage;
                extension = DetectExtension(binaryImage);
            }
            else if (!string.IsNullOrWhiteSpace(base64OrDataUrl))
            {
                var m = DataUrlRegex.Match(base64OrDataUrl);
                try
                {
                    bytes = m.Success ? Convert.FromBase64String(m.Groups["data"].Value) : Base64ToBytes(base64OrDataUrl);
                }
                catch (FormatException)
                {
                    error = "El contenido base64 no es válido.";
                    return false;
                }

                if (bytes.Length == 0)
                {
                    error = "La imagen está vacía.";
                    return false;
                }

                // Mime del data URL si se reconoce; si no, se detecta por el contenido.
                extension = m.Success && MimeToExt.TryGetValue(m.Groups["mime"].Value, out var ext) ? ext : DetectExtension(bytes);
            }
            else
            {
                error = "Imagen sin contenido";
                return false;
            }

            contentType = ExtToContentType(extension);
            return true;
        }

        private static string ExtToContentType(string ext) => ext.ToLowerInvariant() switch
        {
            ".jpg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            ".tif" => "image/tiff",
            ".ico" => "image/x-icon",
            _ => "application/octet-stream",
        };

        private static string DetectExtension(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
            if (b.Length >= 4 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return ".png";
            if (b.Length >= 3 && b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46) return ".gif";
            if (b.Length >= 2 && b[0] == 0x42 && b[1] == 0x4D) return ".bmp";
            if (b.Length >= 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46
                && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return ".webp";
            return ".bin";
        }

        public ImageThumbnail? CreateThumbnail(byte[] imageBytes, int maxDimension)
        {
            if (imageBytes is null || imageBytes.Length == 0) return null;

            using var data = SKData.CreateCopy(imageBytes);
            using var codec = SKCodec.Create(data);
            if (codec is null) return null;

            // JPEG se puede decodificar directo a 1/2, 1/4 u 1/8 del tamaño: mucho más rápido que
            // decodificar la foto completa (p. ej. 4000x3000) para luego reducirla a PhotoMaxPx.
            var size = codec.Info.Size;
            float desired = (float)maxDimension / Math.Max(size.Width, size.Height);
            if (desired < 1f)
            {
                var scaled = codec.GetScaledDimensions(desired);
                if (Math.Max(scaled.Width, scaled.Height) >= maxDimension) size = scaled; // nunca por debajo del destino
            }

            var alpha = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
            using var decoded = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKImageInfo.PlatformColorType, alpha));
            var result = codec.GetPixels(decoded.Info, decoded.GetPixels());
            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return null;

            using var oriented = ApplyOrientation(decoded, codec.EncodedOrigin);

            double scale = Math.Min(1.0, (double)maxDimension / Math.Max(oriented.Width, oriented.Height));
            int w = Math.Max(1, (int)Math.Round(oriented.Width * scale));
            int h = Math.Max(1, (int)Math.Round(oriented.Height * scale));

            // JPEG no soporta transparencia: se pinta sobre fondo blanco.
            using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
            surface.Canvas.Clear(SKColors.White);
            using (var src = SKImage.FromBitmap(oriented))
                surface.Canvas.DrawImage(src, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));

            using var image = surface.Snapshot();
            using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 80);
            return new ImageThumbnail { Data = jpeg.ToArray(), Width = w, Height = h };
        }

        private static SKBitmap ApplyOrientation(SKBitmap src, SKEncodedOrigin origin)
        {
            if (origin == SKEncodedOrigin.TopLeft) return src.Copy();

            bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
                                or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            var dst = new SKBitmap(swap ? src.Height : src.Width, swap ? src.Width : src.Height);
            using var canvas = new SKCanvas(dst);

            switch (origin)
            {
                case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1, src.Width / 2f, 0); break;
                case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180, src.Width / 2f, src.Height / 2f); break;
                case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1, 0, src.Height / 2f); break;
                case SKEncodedOrigin.LeftTop:
                    canvas.Translate(dst.Width, 0); canvas.RotateDegrees(90); canvas.Scale(1, -1, 0, src.Height / 2f); break;
                case SKEncodedOrigin.RightTop:
                    canvas.Translate(dst.Width, 0); canvas.RotateDegrees(90); break;
                case SKEncodedOrigin.RightBottom:
                    canvas.Translate(0, dst.Height); canvas.RotateDegrees(-90); canvas.Scale(1, -1, 0, src.Height / 2f); break;
                case SKEncodedOrigin.LeftBottom:
                    canvas.Translate(0, dst.Height); canvas.RotateDegrees(-90); break;
            }

            using var srcImage = SKImage.FromBitmap(src);
            canvas.DrawImage(srcImage, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
            return dst;
        }
    }
}

namespace Infrastructure.Models
{
    /// <summary>Imagen reducida (JPEG) para incrustar en el xlsx.</summary>
    public class ImageThumbnail
    {
        public byte[] Data { get; set; } = [];
        public int Width { get; set; }
        public int Height { get; set; }
    }
}

namespace Infrastructure.DataAccessLayer
{
    public interface IBlobStorageService
    {
        /// <summary>Sube (o reemplaza) un blob en el contenedor configurado. Devuelve su ruta.</summary>
        Task<string> UploadAsync(string blobPath, byte[] data, string contentType, CancellationToken ct);
    }
}

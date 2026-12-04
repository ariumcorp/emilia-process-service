namespace Infrastructure.DataAccessLayer
{
    public interface IBlobStorageService
    {
        /// <summary>Sube (o reemplaza) un blob en el contenedor configurado. Devuelve su ruta.</summary>
        Task<string> UploadAsync(string blobPath, byte[] data, string contentType, CancellationToken ct);

        /// <summary>
        /// Abre un stream de escritura hacia el blob (lo reemplaza si existe): se sube por bloques mientras
        /// se escribe y el avance queda en el log. El blob queda confirmado al cerrar el stream
        /// (<c>DisposeAsync</c>); si el proceso falla antes, conviene borrarlo con <see cref="DeleteIfExistsAsync"/>.
        /// </summary>
        Task<Stream> OpenWriteAsync(string blobPath, string contentType, CancellationToken ct);

        /// <summary>Borra el blob si existe (p. ej. un reporte que quedó a medias). true si existía.</summary>
        Task<bool> DeleteIfExistsAsync(string blobPath, CancellationToken ct);

        /// <summary>
        /// Borra los blobs cuyo nombre empieza con <paramref name="prefix"/>, salvo <paramref name="keep"/>.
        /// Devuelve las rutas borradas.
        /// </summary>
        Task<List<string>> DeleteByPrefixAsync(string prefix, string? keep, CancellationToken ct);
    }
}

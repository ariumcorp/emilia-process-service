namespace Infrastructure.Models
{
    /// <summary>
    /// Azure Blob Storage (sección "BlobStorage"), el mismo contenedor que usa admin-center-backend.
    /// Autenticación, se usa la primera definida:
    ///   (a) ConnectionString → Azurite local o cuenta con key.
    ///   (b) SasUrl           → SAS del contenedor (permisos racwdl); en local, por user-secrets.
    ///   (c) AccountUrl       → Managed Identity / DefaultAzureCredential (servidores).
    /// Las credenciales van en user-secrets / variables de entorno, no en appsettings.
    /// </summary>
    public class BlobStorageOptions
    {
        public string? ConnectionString { get; set; }
        public string? AccountUrl { get; set; }
        public string? SasUrl { get; set; }

        /// <summary>Contenedor del ambiente: dev-emilia | qa-emilia | prod-emilia.</summary>
        public string Container { get; set; } = string.Empty;

        /// <summary>
        /// Tamaño en MB de cada bloque al subir en streaming (los xlsx de reportes). Es también la memoria
        /// que ocupa cada subida en curso. Rango válido 4–100; fuera de él se usa 16 y se avisa en el log.
        /// </summary>
        public int UploadBlockSizeMB { get; set; } = 16;
    }
}

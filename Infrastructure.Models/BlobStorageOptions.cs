namespace Infrastructure.Models
{
    /// <summary>
    /// Azure Blob Storage (sección "BlobStorage"), el mismo contenedor que usa admin-center-backend.
    /// Autenticación, se usa la primera definida:
    ///   (a) ConnectionString → Azurite local o cuenta con key.
    ///   (b) AccountUrl       → Managed Identity / DefaultAzureCredential.
    ///   (c) SasUrl           → SAS del contenedor (permisos racwdl).
    /// Las credenciales van en user-secrets / variables de entorno, no en appsettings.
    /// </summary>
    public class BlobStorageOptions
    {
        public string? ConnectionString { get; set; }
        public string? AccountUrl { get; set; }
        public string? SasUrl { get; set; }

        /// <summary>Contenedor del ambiente: dev-emilia | qa-emilia | prod-emilia.</summary>
        public string Container { get; set; } = string.Empty;
    }
}

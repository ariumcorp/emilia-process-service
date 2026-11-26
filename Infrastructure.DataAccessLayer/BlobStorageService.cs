using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Infrastructure.Models;
using Microsoft.Extensions.Options;

namespace Infrastructure.DataAccessLayer
{
    /// <summary>Azure Blob Storage, mismo contenedor que admin-center-backend (dev-emilia | qa-emilia | prod-emilia).</summary>
    public class BlobStorageService : IBlobStorageService
    {
        private readonly Lazy<BlobContainerClient> _container;

        public BlobStorageService(IOptions<BlobStorageOptions> options)
        {
            var o = options.Value;
            // Se crea al primer uso: si el reporte está apagado, el servicio arranca sin credenciales de Blob.
            _container = new Lazy<BlobContainerClient>(() => CreateContainerClient(o));
        }

        public async Task<string> UploadAsync(string blobPath, byte[] data, string contentType, CancellationToken ct)
        {
            var blob = _container.Value.GetBlobClient(blobPath);
            await blob.UploadAsync(new BinaryData(data), new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            }, ct);
            return blobPath;
        }

        private static BlobContainerClient CreateContainerClient(BlobStorageOptions o)
        {
            if (string.IsNullOrWhiteSpace(o.Container))
                throw new InvalidOperationException("BlobStorage:Container no está configurado (dev-emilia | qa-emilia | prod-emilia).");

            if (!string.IsNullOrWhiteSpace(o.ConnectionString))
                return new BlobContainerClient(o.ConnectionString, o.Container);

            if (!string.IsNullOrWhiteSpace(o.AccountUrl))
                return new BlobServiceClient(new Uri(o.AccountUrl), new DefaultAzureCredential()).GetBlobContainerClient(o.Container);

            if (!string.IsNullOrWhiteSpace(o.SasUrl))
            {
                var client = new BlobContainerClient(new Uri(o.SasUrl));
                if (!string.Equals(client.Name, o.Container, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"La SAS es del contenedor '{client.Name}' pero BlobStorage:Container es '{o.Container}'.");
                return client;
            }

            throw new InvalidOperationException("Blob Storage sin credenciales: configura BlobStorage:ConnectionString, BlobStorage:AccountUrl o BlobStorage:SasUrl.");
        }
    }
}

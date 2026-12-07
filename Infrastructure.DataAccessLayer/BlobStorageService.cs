using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;
using Infrastructure.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.DataAccessLayer
{
    /// <summary>Azure Blob Storage, mismo contenedor que admin-center-backend (dev-emilia | qa-emilia | prod-emilia).</summary>
    public class BlobStorageService : IBlobStorageService
    {
        private readonly BlobStorageOptions _options;
        private readonly ILogger<BlobStorageService> _logger;
        private readonly object _lock = new();
        private BlobContainerClient? _container;

        public BlobStorageService(IOptions<BlobStorageOptions> options, ILogger<BlobStorageService> logger)
        {
            _options = options.Value;
            _logger = logger;

            var blockMb = _options.UploadBlockSizeMB;
            if (blockMb < MinBlockSizeMB || blockMb > MaxBlockSizeMB)
            {
                _logger.LogWarning("BlobStorage:UploadBlockSizeMB = {value} fuera de rango ({min}-{max}); se usa {default} MB",
                    blockMb, MinBlockSizeMB, MaxBlockSizeMB, DefaultBlockSizeMB);
                blockMb = DefaultBlockSizeMB;
            }
            _streamBlockSize = blockMb * 1024 * 1024;
        }

        private const int DefaultBlockSizeMB = 16, MinBlockSizeMB = 4, MaxBlockSizeMB = 100;

        /// <summary>Tamaño de cada bloque al subir en streaming (también es lo que se guarda en memoria por subida).</summary>
        private readonly int _streamBlockSize;
        private static readonly TimeSpan ProgressLogInterval = TimeSpan.FromSeconds(10);

        public async Task<string> UploadAsync(string blobPath, byte[] data, string contentType, CancellationToken ct)
        {
            var blob = GetContainer().GetBlobClient(blobPath);
            await blob.UploadAsync(new BinaryData(data), new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            }, ct);
            return blobPath;
        }

        public async Task<Stream> OpenWriteAsync(string blobPath, string contentType, CancellationToken ct)
        {
            var blob = GetContainer().GetBlockBlobClient(blobPath);
            _logger.LogInformation("Blob {blob}: subida en streaming iniciada (bloques de {mb} MB)", blobPath, _streamBlockSize / 1024 / 1024);
            return await blob.OpenWriteAsync(overwrite: true, new BlockBlobOpenWriteOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
                BufferSize = _streamBlockSize,
                ProgressHandler = new UploadProgressLogger(_logger, blobPath, ProgressLogInterval),
            }, ct);
        }

        public async Task<bool> DeleteIfExistsAsync(string blobPath, CancellationToken ct)
        {
            var response = await GetContainer().GetBlobClient(blobPath).DeleteIfExistsAsync(cancellationToken: ct);
            return response.Value;
        }

        public async Task<List<string>> DeleteByPrefixAsync(string prefix, string? keep, CancellationToken ct)
        {
            var container = GetContainer();
            var deleted = new List<string>();
            await foreach (var item in container.GetBlobsAsync(prefix: prefix, cancellationToken: ct))
            {
                if (string.Equals(item.Name, keep, StringComparison.Ordinal)) continue;
                if ((await container.GetBlobClient(item.Name).DeleteIfExistsAsync(cancellationToken: ct)).Value)
                    deleted.Add(item.Name);
            }
            return deleted;
        }

        /// <summary>Registra en el log los MB subidos y la velocidad, como máximo una vez por intervalo.</summary>
        private sealed class UploadProgressLogger : IProgress<long>
        {
            private readonly ILogger _logger;
            private readonly string _blobPath;
            private readonly TimeSpan _interval;
            private readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
            private TimeSpan _lastLog = TimeSpan.Zero;

            public UploadProgressLogger(ILogger logger, string blobPath, TimeSpan interval)
            {
                _logger = logger;
                _blobPath = blobPath;
                _interval = interval;
            }

            public void Report(long sent)
            {
                var elapsed = _sw.Elapsed;
                if (elapsed - _lastLog < _interval) return;
                _lastLog = elapsed;
                double mb = sent / 1024d / 1024d;
                _logger.LogInformation("Blob {blob}: {sent:F1} MB subidos, {speed:F1} MB/s",
                    _blobPath, mb, elapsed.TotalSeconds > 0 ? mb / elapsed.TotalSeconds : 0);
            }
        }

        /// <summary>
        /// Crea el cliente al primer uso (si un flujo no usa Blob, el servicio arranca sin credenciales).
        /// Si la configuración está mal NO se guarda el error: el siguiente uso lo vuelve a intentar.
        /// </summary>
        private BlobContainerClient GetContainer()
        {
            if (_container is not null) return _container;
            lock (_lock)
            {
                return _container ??= CreateContainerClient(_options);
            }
        }

        /// <summary>
        /// Credencial, se usa la primera definida:
        ///   1) ConnectionString → Azurite local o cuenta con key.
        ///   2) SasUrl           → SAS del contenedor (user-secrets / variable de entorno en local).
        ///   3) AccountUrl       → Managed Identity / DefaultAzureCredential (servidores).
        /// SasUrl va antes que AccountUrl: en local la SAS de user-secrets gana sobre el AccountUrl
        /// de appsettings, sin tener que anularlo; en los servidores no hay SasUrl y se usa AccountUrl.
        /// </summary>
        private BlobContainerClient CreateContainerClient(BlobStorageOptions o)
        {
            if (string.IsNullOrWhiteSpace(o.Container))
                throw new InvalidOperationException("BlobStorage:Container no está configurado (dev-emilia | qa-emilia | prod-emilia).");

            if (!string.IsNullOrWhiteSpace(o.ConnectionString))
            {
                _logger.LogInformation("Blob Storage: contenedor {container} con BlobStorage:ConnectionString", o.Container);
                return new BlobContainerClient(o.ConnectionString, o.Container);
            }

            if (!string.IsNullOrWhiteSpace(o.SasUrl))
            {
                if (!Uri.TryCreate(o.SasUrl.Trim(), UriKind.Absolute, out var sasUri))
                    throw new InvalidOperationException(
                        "BlobStorage:SasUrl no es una URL válida; debe ser la SAS completa del contenedor (https://<cuenta>.blob.core.windows.net/<contenedor>?...).");

                var client = new BlobContainerClient(sasUri);
                if (!string.Equals(client.Name, o.Container, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"La SAS es del contenedor '{client.Name}' pero BlobStorage:Container es '{o.Container}'.");

                _logger.LogInformation("Blob Storage: contenedor {container} con BlobStorage:SasUrl", o.Container);
                return client;
            }

            if (!string.IsNullOrWhiteSpace(o.AccountUrl))
            {
                if (!Uri.TryCreate(o.AccountUrl.Trim(), UriKind.Absolute, out var accountUri))
                    throw new InvalidOperationException("BlobStorage:AccountUrl no es una URL válida (https://<cuenta>.blob.core.windows.net).");

                _logger.LogInformation("Blob Storage: contenedor {container} con Managed Identity (BlobStorage:AccountUrl)", o.Container);
                return new BlobServiceClient(accountUri, new DefaultAzureCredential()).GetBlobContainerClient(o.Container);
            }

            throw new InvalidOperationException("Blob Storage sin credenciales: configura BlobStorage:ConnectionString, BlobStorage:SasUrl o BlobStorage:AccountUrl.");
        }
    }
}

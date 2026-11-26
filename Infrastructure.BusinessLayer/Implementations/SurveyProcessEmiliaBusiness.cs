using Infrastructure.BusinessLayer.Interfaces;
using Infrastructure.DataAccessLayer;
using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;
using Infrastructure.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.BusinessLayer.Implementations
{
    /// <summary>
    /// Flujo de la BD Emilia: sube a Azure Blob Storage las fotos de las encuestas pendientes y las marca
    /// como procesadas. El reporte Excel va aparte, bajo pedido (<see cref="SurveyReportBusiness"/>).
    /// </summary>
    public class SurveyProcessEmiliaBusiness : ISurveyProcessEmiliaBusiness
    {
        private readonly ILogger<SurveyProcessEmiliaBusiness> _logger;
        private readonly ISurveyProcessedEmiliaRepository _surveyProcessedEmiliaRepository;
        private readonly IBlobStorageService _blobStorageService;
        private readonly IImagesServices _imagesServices;
        private readonly WorkerOptions _options;

        public SurveyProcessEmiliaBusiness(ILogger<SurveyProcessEmiliaBusiness> logger,
            ISurveyProcessedEmiliaRepository surveyProcessedEmiliaRepository,
            IBlobStorageService blobStorageService,
            IImagesServices imagesServices, IOptions<WorkerOptions> options)
        {
            _logger = logger;
            _surveyProcessedEmiliaRepository = surveyProcessedEmiliaRepository;
            _blobStorageService = blobStorageService;
            _imagesServices = imagesServices;
            _options = options.Value;
        }

        public async Task ProcessedSurveyProcessedImg(CancellationToken ct)
        {
            _logger.LogInformation("Start IMG survey processed (Emilia): {time}", DateTimeOffset.Now);

            var records = _surveyProcessedEmiliaRepository.GetSurveyProcessImgPending(_options.EmiliaBatchSize);
            int processed = 0;

            foreach (var item in records)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    await UploadImages(item.SurveyProcessedGuid, ct);
                    _surveyProcessedEmiliaRepository.MarkProcessedSurveyProcessedImg(item.SurveyProcessedGuid);
                    processed++;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Falla de Blob (red, credenciales...): la encuesta queda pendiente y se reintenta en el siguiente ciclo.
                    _logger.LogError(ex, "No se pudieron subir a Blob las fotos de la encuesta {guid}; queda pendiente", item.SurveyProcessedGuid);
                }
            }

            _logger.LogInformation("Finish IMG survey processed (Emilia): {time} ({processed}/{count} encuestas)",
                DateTimeOffset.Now, processed, records.Count);
        }

        /// <summary>Sube las fotos a {EmiliaImagesBlobPrefix}/{guid}/img_{guid}_{idx}.ext (reemplaza si ya existen).</summary>
        private async Task UploadImages(Guid guid, CancellationToken ct)
        {
            var folder = $"{_options.EmiliaImagesBlobPrefix.Trim('/')}/{guid}";
            var images = _surveyProcessedEmiliaRepository.GetImgSurveyProcess(guid);

            for (int idx = 0; idx < images.Count; idx++)
            {
                ct.ThrowIfCancellationRequested();
                var img = images[idx];

                // Imagen inválida o vacía: no tiene arreglo reintentando, se registra y se sigue.
                if (!_imagesServices.TryGetImage(img.BinaryImage, img.Base64Image, out var bytes, out var ext, out var contentType, out var error))
                {
                    _logger.LogWarning("Error en imagen {idx} de {guid}: {error}", idx, guid, error);
                    continue;
                }

                var blobPath = $"{folder}/img_{guid}_{idx:D4}{ext}";
                await _blobStorageService.UploadAsync(blobPath, bytes!, contentType, ct);
                _logger.LogDebug("Subida a Blob: {blob}", blobPath);
            }
        }
    }
}

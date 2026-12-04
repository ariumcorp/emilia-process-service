using System.Diagnostics;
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
            var cycle = Stopwatch.StartNew();
            var records = _surveyProcessedEmiliaRepository.GetSurveyProcessImgPending(_options.EmiliaBatchSize);
            _logger.LogInformation("Emilia: {count} encuestas pendientes de subir fotos (consulta {ms} ms)",
                records.Count, cycle.ElapsedMilliseconds);
            if (records.Count == 0) return;

            int processed = 0, failed = 0, totalImages = 0;
            long totalBytes = 0;

            for (int i = 0; i < records.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var item = records[i];
                var sw = Stopwatch.StartNew();
                try
                {
                    var stats = await UploadImages(item.SurveyProcessedGuid, ct);
                    _surveyProcessedEmiliaRepository.MarkProcessedSurveyProcessedImg(item.SurveyProcessedGuid);
                    processed++;
                    totalImages += stats.Uploaded;
                    totalBytes += stats.Bytes;

                    _logger.LogInformation(
                        "Emilia [{n}/{count}] encuesta {guid}: {uploaded}/{images} fotos subidas ({skipped} inválidas), {kb} KB en {ms} ms (lectura BD {readMs} ms, subida Blob {uploadMs} ms)",
                        i + 1, records.Count, item.SurveyProcessedGuid, stats.Uploaded, stats.Total, stats.Skipped,
                        stats.Bytes / 1024, sw.ElapsedMilliseconds, stats.ReadMs, stats.UploadMs);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Falla de Blob (red, credenciales...): la encuesta queda pendiente y se reintenta en el siguiente ciclo.
                    failed++;
                    _logger.LogError(ex, "Emilia [{n}/{count}] no se pudieron subir a Blob las fotos de la encuesta {guid} tras {ms} ms; queda pendiente",
                        i + 1, records.Count, item.SurveyProcessedGuid, sw.ElapsedMilliseconds);
                }
            }

            _logger.LogInformation(
                "Emilia: fin del ciclo, {processed}/{count} encuestas procesadas, {failed} con error, {images} fotos, {mb:F1} MB en {sec:F1} s",
                processed, records.Count, failed, totalImages, totalBytes / 1024d / 1024d, cycle.Elapsed.TotalSeconds);
        }

        private sealed record UploadStats(int Total, int Uploaded, int Skipped, long Bytes, long ReadMs, long UploadMs);

        /// <summary>Sube las fotos a {EmiliaImagesBlobPrefix}/{guid}/img_{guid}_{idx}.ext (reemplaza si ya existen).</summary>
        private async Task<UploadStats> UploadImages(Guid guid, CancellationToken ct)
        {
            var folder = $"{_options.EmiliaImagesBlobPrefix.Trim('/')}/{guid}";
            var read = Stopwatch.StartNew();
            var images = _surveyProcessedEmiliaRepository.GetImgSurveyProcess(guid);
            long readMs = read.ElapsedMilliseconds;

            int uploaded = 0, skipped = 0;
            long bytesTotal = 0, uploadMs = 0;

            for (int idx = 0; idx < images.Count; idx++)
            {
                ct.ThrowIfCancellationRequested();
                var img = images[idx];

                // Imagen inválida o vacía: no tiene arreglo reintentando, se registra y se sigue.
                if (!_imagesServices.TryGetImage(img.BinaryImage, img.Base64Image, out var bytes, out var ext, out var contentType, out var error))
                {
                    skipped++;
                    _logger.LogWarning("Error en imagen {idx} de {guid}: {error}", idx, guid, error);
                    continue;
                }

                var blobPath = $"{folder}/img_{guid}_{idx:D4}{ext}";
                var sw = Stopwatch.StartNew();
                await _blobStorageService.UploadAsync(blobPath, bytes!, contentType, ct);
                uploadMs += sw.ElapsedMilliseconds;
                uploaded++;
                bytesTotal += bytes!.Length;
                _logger.LogDebug("Subida a Blob: {blob} ({kb} KB en {ms} ms)", blobPath, bytes.Length / 1024, sw.ElapsedMilliseconds);
            }

            return new UploadStats(images.Count, uploaded, skipped, bytesTotal, readMs, uploadMs);
        }
    }
}

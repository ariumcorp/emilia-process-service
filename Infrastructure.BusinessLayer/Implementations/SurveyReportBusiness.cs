using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Infrastructure.BusinessLayer.Interfaces;
using Infrastructure.DataAccessLayer;
using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;
using Infrastructure.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.BusinessLayer.Implementations
{
    public class SurveyReportBusiness : ISurveyReportBusiness
    {
        private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string StatusDone = "DONE";
        private const string StatusError = "ERROR";
        private const string StatusInProgress = "IN_PROGRESS";

        private readonly ILogger<SurveyReportBusiness> _logger;
        private readonly ISurveyReportRepository _surveyReportRepository;
        private readonly IBlobStorageService _blobStorageService;
        private readonly IImagesServices _imagesServices;
        private readonly IExcelServices _excelServices;
        private readonly ITranslationService _translationService;
        private readonly SurveyReportOptions _options;

        // El Worker es singleton y conserva esta instancia, así que la revisión de expirados se espacia entre ciclos.
        private DateTime _nextExpireCheckUtc = DateTime.MinValue;

        public SurveyReportBusiness(ILogger<SurveyReportBusiness> logger, ISurveyReportRepository surveyReportRepository,
            IBlobStorageService blobStorageService, IImagesServices imagesServices, IExcelServices excelServices,
            ITranslationService translationService, IOptions<SurveyReportOptions> options)
        {
            _logger = logger;
            _surveyReportRepository = surveyReportRepository;
            _blobStorageService = blobStorageService;
            _imagesServices = imagesServices;
            _excelServices = excelServices;
            _translationService = translationService;
            _options = options.Value;
        }

        public async Task ProcessPendingReports(CancellationToken ct)
        {
            await ExpireOldReports(ct);

            for (int i = 0; i < _options.MaxJobsPerTick && !ct.IsCancellationRequested; i++)
            {
                var claimed = _surveyReportRepository.ClaimJob(_options.StaleMinutes, _options.MaxAttempts);

                // Abandonadas que agotaron los intentos: el SP ya las cerró en ERROR; quedan sus xlsx a medias.
                foreach (var abandoned in claimed.Where(j => j.Status == StatusError))
                {
                    _logger.LogWarning("Reporte {id}: cerrado en ERROR tras {attempts} intentos sin terminar", abandoned.Id, abandoned.Attempts);
                    await CleanupJobBlobs(abandoned, keep: null, reason: "intentos agotados");
                }

                var job = claimed.FirstOrDefault(j => j.Status == StatusInProgress);
                if (job is null) return;

                await ProcessJob(job, ct);
            }
        }

        /// <summary>
        /// Pasa a EXPIRED las solicitudes DONE con más de SurveyReport:ExpireAfterDays y borra su xlsx de Azure Blob
        /// (la regla de lifecycle del contenedor queda como respaldo). Si falla, solo se registra: la generación sigue.
        /// </summary>
        private async Task ExpireOldReports(CancellationToken ct)
        {
            if (_options.ExpireAfterDays <= 0 || DateTime.UtcNow < _nextExpireCheckUtc) return;
            _nextExpireCheckUtc = DateTime.UtcNow.AddMinutes(Math.Max(1, _options.ExpireCheckMinutes));

            List<ExpiredSurveyReportJob> expired;
            try
            {
                expired = _surveyReportRepository.ExpireJobs(_options.ExpireAfterDays);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudieron marcar como EXPIRED los reportes con más de {days} días", _options.ExpireAfterDays);
                return;
            }

            if (expired.Count == 0)
            {
                _logger.LogDebug("Reportes: revisión de expirados sin cambios (más de {days} días); próxima revisión {next:yyyy-MM-dd HH:mm} UTC",
                    _options.ExpireAfterDays, _nextExpireCheckUtc);
                return;
            }

            _logger.LogInformation("Reportes: {count} solicitudes con más de {days} días marcadas como EXPIRED",
                expired.Count, _options.ExpireAfterDays);

            foreach (var job in expired)
            {
                if (ct.IsCancellationRequested) return;
                try
                {
                    var deleted = new List<string>();
                    if (IsReportBlob(job.BlobName) && await _blobStorageService.DeleteIfExistsAsync(job.BlobName!, ct))
                        deleted.Add(job.BlobName!);
                    deleted.AddRange(await _blobStorageService.DeleteByPrefixAsync(JobBlobPrefix(job.Id, job.CompanyCode), null, ct));

                    if (deleted.Count > 0)
                        _logger.LogInformation("Reporte {id} expirado: borrado de Blob {blobs}", job.Id, string.Join(", ", deleted));
                    else
                        _logger.LogInformation("Reporte {id} expirado: su xlsx ya no estaba en Blob ({blob})", job.Id, job.BlobName);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Queda EXPIRED en la BD; el lifecycle del contenedor lo borrará.
                    _logger.LogWarning(ex, "Reporte {id} expirado: no se pudo borrar {blob} de Blob", job.Id, job.BlobName);
                }
            }
        }

        /// <summary>Solo se tocan blobs bajo SurveyReport:BlobPrefix (lo mismo que exige admin-center-backend para descargar).</summary>
        private bool IsReportBlob(string? blobName) =>
            !string.IsNullOrWhiteSpace(blobName) && blobName.StartsWith(_options.BlobPrefix.TrimEnd('/') + "/", StringComparison.Ordinal);

        /// <summary>Prefijo de todos los xlsx de una solicitud (uno por día en que se intentó).</summary>
        private string JobBlobPrefix(int jobId, string? companyCode)
        {
            var company = string.IsNullOrWhiteSpace(companyCode) ? "company" : companyCode;
            return $"{_options.BlobPrefix.TrimEnd('/')}/{company}/reporte_{jobId}_";
        }

        /// <summary>
        /// Borra los xlsx que dejaron otros intentos de la solicitud (p. ej. si el servicio se detuvo a la mitad
        /// o el intento fue otro día), salvo <paramref name="keep"/>. Si falla, solo se registra.
        /// </summary>
        private async Task CleanupJobBlobs(SurveyReportJob job, string? keep, string reason)
        {
            try
            {
                var deleted = await _blobStorageService.DeleteByPrefixAsync(JobBlobPrefix(job.Id, job.CompanyCode), keep, CancellationToken.None);
                if (deleted.Count > 0)
                    _logger.LogInformation("Reporte {id}: borrados {count} xlsx de otros intentos ({reason}): {blobs}",
                        job.Id, deleted.Count, reason, string.Join(", ", deleted));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Reporte {id}: no se pudieron borrar los xlsx de otros intentos ({reason})", job.Id, reason);
            }
        }

        private async Task ProcessJob(SurveyReportJob job, CancellationToken ct)
        {
            _logger.LogInformation("Reporte {id} de {user} ({company}): intento {attempt}, filtro {filter}",
                job.Id, job.CreatedBy, job.CompanyCode, job.Attempts, job.FilterJson);

            // Un intento anterior pudo dejar su xlsx (servicio detenido a la mitad, o fue otro día y el nombre cambia).
            if (job.Attempts > 1)
                await CleanupJobBlobs(job, keep: null, reason: "reintento");

            try
            {
                var filter = ReportFilter.Parse(job.FilterJson);
                var total = Stopwatch.StartNew();

                // 1) Encuestas según el filtro de la solicitud (columnas dinámicas del SP).
                var rows = _surveyReportRepository.GetReportRows(job.FilterJson, job.UserInfo);
                _logger.LogInformation("Reporte {id}: {count} encuestas obtenidas en {ms} ms (fotos: {includeImages}, encuestas elegidas: {selected})",
                    job.Id, rows.Count, total.ElapsedMilliseconds, filter.IncludeImages,
                    filter.ProcessedSurveyIds.Count == 0 ? "todas" : filter.ProcessedSurveyIds.Count);

                // El SP filtra por processedSurveyIds; esto es el respaldo si en algún ambiente aún no lo hace,
                // para no entregar encuestas que el usuario no eligió.
                if (filter.ProcessedSurveyIds.Count > 0)
                {
                    int before = rows.Count;
                    rows = rows.Where(r => r.SurveyId is long id && filter.ProcessedSurveyIds.Contains(id)).ToList();
                    if (rows.Count != before)
                        _logger.LogWarning("Reporte {id}: el SP devolvió {extra} encuestas fuera de processedSurveyIds; se descartaron (¿falta actualizar org.proc_get_spr_survey_processed_report?)",
                            job.Id, before - rows.Count);
                }

                // El límite lo decide Emilia en el claim; appsettings solo es el respaldo.
                int maxSurveys = job.MaxSurveys is > 0 ? job.MaxSurveys.Value : _options.MaxSurveys;
                if (rows.Count > maxSurveys)
                {
                    Finish(job, StatusError, errorMessage:
                        $"mme_error_survey_report_too_many_surveys: {rows.Count} encuestas; el máximo es {maxSurveys}. Reduce el rango de fechas o las regiones.");
                    return;
                }

                // 2) Documento por lotes, en el idioma por defecto: fotos del lote (si se pidieron),
                //    filas al xlsx y avance en la solicitud para que el admin-center lo muestre.
                var translator = await _translationService.GetDefaultTranslatorAsync(ct);
                ReportProgress(job.Id, rows.Count, 0);

                // 3) El xlsx se escribe en streaming directo a Azure Blob (donde lo descarga admin-center-backend):
                //    se va subiendo por bloques mientras se arma, sin cargar el archivo completo en memoria.
                var blobName = $"{JobBlobPrefix(job.Id, job.CompanyCode)}{DateTime.UtcNow:yyyy-MM-dd}.xlsx";

                int images = 0;
                long imagesMs = 0, bytes;
                var lastProgress = DateTime.UtcNow;
                var build = Stopwatch.StartNew();
                var output = new CountingStream(await _blobStorageService.OpenWriteAsync(blobName, XlsxContentType, ct));
                try
                {
                    using (var workbook = _excelServices.CreateProcessedSurveysWorkbook(translator, output))
                    {
                        var batches = rows.Chunk(Math.Max(1, _options.ImageBatchSize)).ToList();
                        var nextImages = filter.IncludeImages && batches.Count > 0
                            ? FetchImagesAsync(batches[0], job.UserInfo) : null;

                        for (int b = 0; b < batches.Count; b++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var batch = batches[b];
                            if (nextImages is not null)
                            {
                                var swImages = Stopwatch.StartNew();
                                var batchImages = await nextImages;
                                // La consulta del siguiente lote corre mientras se arma este.
                                nextImages = b + 1 < batches.Count ? FetchImagesAsync(batches[b + 1], job.UserInfo) : null;
                                images += AddImages(batch, batchImages);
                                imagesMs += swImages.ElapsedMilliseconds;
                            }

                            workbook.AddRows(batch);
                            foreach (var row in batch) row.Images.Clear(); // ya quedaron en el xlsx

                            if (DateTime.UtcNow - lastProgress >= TimeSpan.FromSeconds(_options.ProgressIntervalSeconds)
                                || workbook.RowCount == rows.Count)
                            {
                                ReportProgress(job.Id, rows.Count, workbook.RowCount);
                                lastProgress = DateTime.UtcNow;
                                _logger.LogInformation("Reporte {id}: {done}/{count} encuestas ({pct}%), {images} fotos, {mb:F1} MB escritos, {sec:F1} s",
                                    job.Id, workbook.RowCount, rows.Count,
                                    rows.Count == 0 ? 100 : workbook.RowCount * 100 / rows.Count, images,
                                    output.BytesWritten / 1024d / 1024d, build.Elapsed.TotalSeconds);
                            }
                        }

                        _logger.LogInformation("Reporte {id}: cerrando xlsx ({rows} encuestas, {images} fotos)", job.Id, workbook.RowCount, images);
                        workbook.Finish();
                    }

                    // Al cerrar el stream se sube el último bloque y se confirma el blob.
                    await output.DisposeAsync();
                    bytes = output.BytesWritten;
                }
                catch
                {
                    // El blob quedaría a medias: se cierra y se borra (con CancellationToken.None, también al apagar).
                    await DiscardBlob(output, blobName);
                    throw;
                }

                var fileName = $"{translator["lbl_processed_survey", "Processed Surveys"]} {filter.Range}.xlsx";
                Finish(job, StatusDone, blobName, fileName, rows.Count, rows.Count);

                _logger.LogInformation("Reporte {id} listo: {blob} ({surveys} encuestas, {images} fotos, {mb:F1} MB, idioma {lang}); fotos {imagesSec:F1} s, total {sec:F1} s",
                    job.Id, blobName, rows.Count, images, bytes / 1024d / 1024d, translator.Language, imagesMs / 1000d, total.Elapsed.TotalSeconds);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // El servicio se está deteniendo: la solicitud queda IN_PROGRESS y se retoma
                // cuando pasen SurveyReport:StaleMinutes.
                _logger.LogWarning("Reporte {id} interrumpido por apagado del servicio", job.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generando el reporte {id}", job.Id);
                Finish(job, StatusError, errorMessage: ex.Message);
                // DiscardBlob ya borró el de este intento; esto cubre los de intentos anteriores o si aquel borrado falló.
                await CleanupJobBlobs(job, keep: null, reason: "error");
            }
        }

        /// <summary>Cierra el stream de un reporte que falló y borra el blob a medias; si no se puede, solo se registra.</summary>
        private async Task DiscardBlob(Stream output, string blobName)
        {
            try { await output.DisposeAsync(); } catch { /* el error original es el que importa */ }
            try
            {
                await _blobStorageService.DeleteIfExistsAsync(blobName, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo borrar el blob incompleto {blob}", blobName);
            }
        }

        /// <summary>Stream de solo escritura que cuenta los bytes escritos (tamaño del xlsx subido).</summary>
        private sealed class CountingStream : Stream
        {
            private readonly Stream _inner;
            private bool _disposed;

            public CountingStream(Stream inner) => _inner = inner;

            public long BytesWritten { get; private set; }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => BytesWritten; set => throw new NotSupportedException(); }

            public override void Write(byte[] buffer, int offset, int count)
            {
                _inner.Write(buffer, offset, count);
                BytesWritten += count;
            }

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                _inner.Write(buffer);
                BytesWritten += buffer.Length;
            }

            public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct)
            {
                await _inner.WriteAsync(buffer.AsMemory(offset, count), ct);
                BytesWritten += count;
            }

            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
            {
                await _inner.WriteAsync(buffer, ct);
                BytesWritten += buffer.Length;
            }

            // El stream de Azure sube (stage) un bloque por cada Flush, aunque el buffer no esté lleno, y un blob
            // admite como máximo 50.000 bloques. ZipArchive hace Flush al cerrar cada entrada (una por foto), así que
            // con muchas fotos se superaba el límite (BlockListTooLong). Se ignoran: los bloques se suben al llenarse
            // el buffer y el último al cerrar el stream (DisposeAsync), que además confirma el blob.
            public override void Flush() { }
            public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();

            public override async ValueTask DisposeAsync()
            {
                if (_disposed) return;
                _disposed = true;
                await _inner.DisposeAsync();
                await base.DisposeAsync();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !_disposed)
                {
                    _disposed = true;
                    _inner.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        /// <summary>Guarda el avance del documento; si falla, el reporte sigue (solo se pierde ese dato en pantalla).</summary>
        private void ReportProgress(int id, int total, int processed)
        {
            try
            {
                _surveyReportRepository.UpdateProgress(id, total, processed);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo guardar el avance del reporte {id} ({processed}/{total})", id, processed, total);
            }
        }

        /// <summary>
        /// Lee de la BD las fotos de un lote en segundo plano, para que la consulta del siguiente lote
        /// corra mientras se arma el actual. Sin _spr_id no hay fotos que buscar.
        /// </summary>
        private Task<List<SurveyReportImage>> FetchImagesAsync(SurveyProcessedXlsxRow[] batch, string userInfo)
        {
            var ids = batch.Where(r => r.SurveyId is not null).Select(r => r.SurveyId!.Value).Distinct().ToList();
            if (ids.Count == 0) return Task.FromResult(new List<SurveyReportImage>());

            return Task.Run(() => _surveyReportRepository.GetImages(ids, userInfo, _options.ImagesPerSurvey));
        }

        /// <summary>Crea las miniaturas del lote en paralelo (CPU) y las agrega a sus filas en el orden del SP.</summary>
        private int AddImages(SurveyProcessedXlsxRow[] batch, List<SurveyReportImage> images)
        {
            var bySurvey = batch.Where(r => r.SurveyId is not null)
                                .GroupBy(r => r.SurveyId!.Value)
                                .ToDictionary(g => g.Key, g => g.ToList());
            if (bySurvey.Count == 0)
            {
                _logger.LogWarning("El SP del reporte no devolvió la columna _spr_id; el xlsx sale sin fotos");
                return 0;
            }

            var thumbs = images.AsParallel().AsOrdered()
                               .WithDegreeOfParallelism(Math.Max(1, _options.ThumbnailParallelism ?? Environment.ProcessorCount))
                               .Select(img => (img.ProcessedSurveyId, Thumb: CreateThumbnail(img)))
                               .ToList();

            int total = 0;
            foreach (var (surveyId, thumb) in thumbs)
            {
                if (thumb is null || !bySurvey.TryGetValue(surveyId, out var targets)) continue;

                foreach (var row in targets) row.Images.Add(thumb);
                total++;
            }
            return total;
        }

        private ImageThumbnail? CreateThumbnail(SurveyReportImage img)
        {
            try
            {
                var bytes = img.BinaryImage is { Length: > 0 }
                    ? img.BinaryImage
                    : string.IsNullOrWhiteSpace(img.Base64Image) ? null : _imagesServices.Base64ToBytes(img.Base64Image);

                var thumb = bytes is null ? null : _imagesServices.CreateThumbnail(bytes, _options.PhotoMaxPx);
                if (thumb is null)
                    _logger.LogWarning("Foto {id} de la encuesta {survey} vacía o no es una imagen válida", img.Id, img.ProcessedSurveyId);
                return thumb;
            }
            catch (FormatException)
            {
                _logger.LogWarning("Foto {id} de la encuesta {survey}: base64 inválido", img.Id, img.ProcessedSurveyId);
                return null;
            }
        }

        private void Finish(SurveyReportJob job, string status, string? blobName = null, string? fileName = null,
            int? rowCount = null, int? surveyCount = null, string? errorMessage = null)
        {
            try
            {
                _surveyReportRepository.FinishJob(job.Id, status, blobName, fileName, rowCount, surveyCount,
                    errorMessage is { Length: > 2000 } ? errorMessage[..2000] : errorMessage);
            }
            catch (Exception ex)
            {
                // Si no se pudo cerrar, queda IN_PROGRESS y se reintenta tras SurveyReport:StaleMinutes.
                _logger.LogError(ex, "No se pudo cerrar el reporte {id} en {status}", job.Id, status);
            }
        }

        /// <summary>Lo que el worker necesita del filter_json de la solicitud.</summary>
        /// <param name="ProcessedSurveyIds">spr_id de las filas elegidas en el grid; vacío = todas las del filtro.</param>
        private sealed record ReportFilter(bool IncludeImages, string Range, HashSet<long> ProcessedSurveyIds)
        {
            public static ReportFilter Parse(string json)
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
                var root = doc.RootElement;

                bool includeImages = root.TryGetProperty("includeImages", out var inc)
                                     && inc.ValueKind is JsonValueKind.True;

                string start = "", end = "";
                var processedIds = new HashSet<long>();
                if (root.TryGetProperty("where", out var where))
                {
                    start = FormatDate(where, "startDate");
                    end = FormatDate(where, "endDate");

                    // admin-center-backend los manda como string ("1520"); se aceptan también números.
                    if (where.TryGetProperty("processedSurveyIds", out var ids) && ids.ValueKind is JsonValueKind.Array)
                        foreach (var id in ids.EnumerateArray())
                            if (id.ValueKind is JsonValueKind.Number ? id.TryGetInt64(out var n)
                                : id.ValueKind is JsonValueKind.String && long.TryParse(id.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                                processedIds.Add(n);
                }

                return new ReportFilter(includeImages, start == end ? start : $"{start} - {end}", processedIds);
            }

            private static string FormatDate(JsonElement where, string name) =>
                where.TryGetProperty(name, out var v) && DateTime.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? d.ToString("dd-MM-yyyy")
                    : "";
        }
    }
}

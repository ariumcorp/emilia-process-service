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

        private readonly ILogger<SurveyReportBusiness> _logger;
        private readonly ISurveyReportRepository _surveyReportRepository;
        private readonly IBlobStorageService _blobStorageService;
        private readonly IImagesServices _imagesServices;
        private readonly IExcelServices _excelServices;
        private readonly ITranslationService _translationService;
        private readonly SurveyReportOptions _options;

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
            for (int i = 0; i < _options.MaxJobsPerTick && !ct.IsCancellationRequested; i++)
            {
                var job = _surveyReportRepository.ClaimJob(_options.StaleMinutes, _options.MaxAttempts);
                if (job is null) return;

                await ProcessJob(job, ct);
            }
        }

        private async Task ProcessJob(SurveyReportJob job, CancellationToken ct)
        {
            _logger.LogInformation("Reporte {id} de {user} ({company}): intento {attempt}, filtro {filter}",
                job.Id, job.CreatedBy, job.CompanyCode, job.Attempts, job.FilterJson);
            try
            {
                var filter = ReportFilter.Parse(job.FilterJson);

                // 1) Encuestas según el filtro de la solicitud (columnas dinámicas del SP).
                var rows = _surveyReportRepository.GetReportRows(job.FilterJson, job.UserInfo);
                if (rows.Count > _options.MaxSurveys)
                {
                    Finish(job, StatusError, errorMessage:
                        $"mme_error_survey_report_too_many_surveys: {rows.Count} encuestas; el máximo es {_options.MaxSurveys}. Reduce el rango de fechas o las regiones.");
                    return;
                }

                // 2) Documento por lotes, en el idioma por defecto: fotos del lote (si se pidieron),
                //    filas al xlsx y avance en la solicitud para que el admin-center lo muestre.
                var translator = await _translationService.GetDefaultTranslatorAsync(ct);
                ReportProgress(job.Id, rows.Count, 0);

                byte[] xlsx;
                int images = 0;
                var lastProgress = DateTime.UtcNow;
                using (var workbook = _excelServices.CreateProcessedSurveysWorkbook(translator))
                {
                    foreach (var batch in rows.Chunk(Math.Max(1, _options.ImageBatchSize)))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (filter.IncludeImages) images += AddImages(batch, job.UserInfo);

                        workbook.AddRows(batch);
                        foreach (var row in batch) row.Images.Clear(); // ya quedaron dentro del xlsx

                        if (DateTime.UtcNow - lastProgress >= TimeSpan.FromSeconds(_options.ProgressIntervalSeconds)
                            || workbook.RowCount == rows.Count)
                        {
                            ReportProgress(job.Id, rows.Count, workbook.RowCount);
                            lastProgress = DateTime.UtcNow;
                        }
                    }
                    xlsx = workbook.Finish();
                }

                // 4) Azure Blob, donde lo descarga admin-center-backend.
                var company = string.IsNullOrWhiteSpace(job.CompanyCode) ? "company" : job.CompanyCode;
                var blobName = $"{_options.BlobPrefix.TrimEnd('/')}/{company}/{job.Id}_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
                await _blobStorageService.UploadAsync(blobName, xlsx, XlsxContentType, ct);

                var fileName = $"{translator["lbl_processed_survey", "Processed Surveys"]} {filter.Range}.xlsx";
                Finish(job, StatusDone, blobName, fileName, rows.Count, rows.Count);

                _logger.LogInformation("Reporte {id} listo: {blob} ({surveys} encuestas, {images} fotos, {kb} KB, idioma {lang})",
                    job.Id, blobName, rows.Count, images, xlsx.Length / 1024, translator.Language);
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

        /// <summary>Busca las fotos de un lote de encuestas y agrega sus miniaturas a cada fila.</summary>
        private int AddImages(IEnumerable<SurveyProcessedXlsxRow> batch, string userInfo)
        {
            var bySurvey = batch.Where(r => r.SurveyId is not null)
                                .GroupBy(r => r.SurveyId!.Value)
                                .ToDictionary(g => g.Key, g => g.ToList());
            if (bySurvey.Count == 0)
            {
                _logger.LogWarning("El SP del reporte no devolvió la columna _spr_id; el xlsx sale sin fotos");
                return 0;
            }

            int total = 0;
            foreach (var img in _surveyReportRepository.GetImages(bySurvey.Keys, userInfo, _options.ImagesPerSurvey))
            {
                var thumb = CreateThumbnail(img);
                if (thumb is null || !bySurvey.TryGetValue(img.ProcessedSurveyId, out var targets)) continue;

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
        private sealed record ReportFilter(bool IncludeImages, string Range)
        {
            public static ReportFilter Parse(string json)
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
                var root = doc.RootElement;

                bool includeImages = root.TryGetProperty("includeImages", out var inc)
                                     && inc.ValueKind is JsonValueKind.True;

                string start = "", end = "";
                if (root.TryGetProperty("where", out var where))
                {
                    start = FormatDate(where, "startDate");
                    end = FormatDate(where, "endDate");
                }

                return new ReportFilter(includeImages, start == end ? start : $"{start} - {end}");
            }

            private static string FormatDate(JsonElement where, string name) =>
                where.TryGetProperty(name, out var v) && DateTime.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? d.ToString("dd-MM-yyyy")
                    : "";
        }
    }
}

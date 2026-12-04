using Infrastructure.BusinessLayer.Interfaces;
using Infrastructure.Models;
using Infrastructure.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace EmiliaProcessService
{
    /// <summary>
    /// En cada ciclo corre en paralelo los flujos activos, cada uno independiente:
    ///   - Emilia_ML: fotos guardadas en disco (flujo original).
    ///   - Emilia:    fotos de la BD Emilia subidas a Azure Blob.
    ///   - Reportes:  xlsx bajo pedido del admin-center (cfg.srj_survey_report_job), subido a Azure Blob.
    /// Si un flujo falla, los demás siguen funcionando.
    /// </summary>
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly WorkerOptions _options;
        private readonly ISurveyProcessBusiness _surveyProcessBusiness;
        private readonly ISurveyProcessEmiliaBusiness _surveyProcessEmiliaBusiness;
        private readonly ISurveyReportBusiness _surveyReportBusiness;
        private readonly ISettingsService _settingsService;

        public Worker(ILogger<Worker> logger, IOptions<WorkerOptions> options, ISurveyProcessBusiness surveyProcessBusiness,
            ISurveyProcessEmiliaBusiness surveyProcessEmiliaBusiness, ISurveyReportBusiness surveyReportBusiness,
            ISettingsService settingsService)
        {
            _logger = logger;
            _options = options.Value;
            _surveyProcessBusiness = surveyProcessBusiness;
            _surveyProcessEmiliaBusiness = surveyProcessEmiliaBusiness;
            _surveyReportBusiness = surveyReportBusiness;
            _settingsService = settingsService;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Worker iniciado con intervalo de {interval} segundos (env: {env}); Emilia_ML: {ml}, Emilia: {emilia}, Reportes: {reports}",
                _options.IntervalSeconds, Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), _options.ProcessEmiliaML, _options.ProcessEmilia, _options.ProcessReports);

            while (!stoppingToken.IsCancellationRequested)
            {
                var flows = new List<Task>();
                if (_options.ProcessEmiliaML)
                    flows.Add(RunFlow("Emilia_ML", () => _surveyProcessBusiness.ProcessedSurveyProcessedImg(), stoppingToken));
                if (_options.ProcessEmilia)
                    flows.Add(RunFlow("Emilia", () => _surveyProcessEmiliaBusiness.ProcessedSurveyProcessedImg(stoppingToken), stoppingToken));
                if (_options.ProcessReports)
                    flows.Add(RunFlow("Reportes", () => _surveyReportBusiness.ProcessPendingReports(stoppingToken), stoppingToken));

                await Task.WhenAll(flows);
                _logger.LogInformation("Tick {time}", DateTimeOffset.Now);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_options.IntervalSeconds), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            }
            _logger.LogInformation("Worker detenido");
        }

        private async Task RunFlow(string name, Func<Task> flow, CancellationToken stoppingToken)
        {
            try
            {
                await Task.Run(flow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error no controlado en el flujo {flow}", name);
                if (name == "Emilia_ML")
                    _settingsService.TaskInProcess = false;
            }
        }
    }
}

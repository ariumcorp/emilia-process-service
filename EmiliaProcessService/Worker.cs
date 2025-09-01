using Infrastructure.BusinessLayer.Implementations;
using Infrastructure.BusinessLayer.Interfaces;
using Infrastructure.Models;
using Infrastructure.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace EmiliaProcessService
{
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly WorkerOptions _options;
        private readonly ISurveyProcessBusiness _surveyProcessBusiness;
        private readonly ISettingsService _settingsService;

        public Worker(ILogger<Worker> logger, IOptions<WorkerOptions> options, ISurveyProcessBusiness surveyProcessBusiness, ISettingsService settingsService)
        {
            _logger = logger;
            _options = options.Value;
            _surveyProcessBusiness = surveyProcessBusiness;
            _settingsService = settingsService;

        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Worker iniciado con intervalo de {interval} segundos (env: {env})", _options.IntervalSeconds, Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (!_settingsService.TaskInProcess)
                    {
                        await _surveyProcessBusiness.ProcessedSurveyProcessedImg();
                        _logger.LogInformation("Tick {time}", DateTimeOffset.Now);
                        await Task.Delay(TimeSpan.FromSeconds(_options.IntervalSeconds), stoppingToken);
                    }
                    
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error no controlado en el ciclo");
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    _settingsService.TaskInProcess = false;
                }

            }
            _logger.LogInformation("Worker detenido");
        }
    }
}

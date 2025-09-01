using Infrastructure.BusinessLayer.Interfaces;
using Infrastructure.DataAccessLayer.Repositories.Implementations;
using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;
using Infrastructure.Services.Implementations;
using Infrastructure.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Infrastructure.BusinessLayer.Implementations
{
    public class SurveyProcessBusiness : ISurveyProcessBusiness
    {
        private readonly ILogger<SurveyProcessBusiness> _logger;
        private readonly ISurveyProcessedRepository _surveyProcessedRepository;
        private readonly ISystemConfigurationRepository _systemConfigurationRepository;
        private readonly ISettingsService _settingsService;
        private readonly IImagesServices _imagesServices;
        private IConfiguration _configuration;
        public SurveyProcessBusiness(ISurveyProcessedRepository surveyProcessedRepository, ISystemConfigurationRepository systemConfigurationRepository, ISettingsService settingsService, ILogger<SurveyProcessBusiness> logger, IImagesServices imagesServices)
        {
            _surveyProcessedRepository = surveyProcessedRepository;
            _systemConfigurationRepository = systemConfigurationRepository;
            _settingsService = settingsService;
            _logger = logger;
            _imagesServices = imagesServices;

        }

        public async Task ProcessedSurveyProcessedImg()
        {
            _logger.LogInformation("Start IMG survey processed: {time}", DateTimeOffset.Now);
            var records = _surveyProcessedRepository.GetSurveyProcessImgPending();
            if (records.Count > 0)
            {
                _settingsService.TaskInProcess = true;
                await ProcessedImg(records);
                _settingsService.TaskInProcess = false;
            }
            _logger.LogInformation("Finish IMG survey processed: {time}", DateTimeOffset.Now);
        }


        private async Task ProcessedImg(List<SurveyProcessed> records)
        {
            var systemConfi = _systemConfigurationRepository.GetPathImgProcessed().FirstOrDefault();

            if (records.Count > 0 && !String.IsNullOrEmpty(systemConfi?.TextValue))
            {

                foreach (var item in records)
                {
                    var path = $"{systemConfi.TextValue}EMILIA\\SURVEY\\{item.SurveyProcessedGuid}\\";
                    var listImg = _surveyProcessedRepository.GetImgSurveyProcess(item.SurveyProcessedGuid);
                    int idx = 0;
                    foreach (var img in listImg)
                    {
                        if (_imagesServices.TrySave(img.Base64Image, path, $"img_{img.SurveyProcessedGuid}_{idx:D4}", out var ruta, out var error))
                        {
                            //_surveyProcessedRepository.AddBinaryImageSurveyProcced(img.Id);
                            Console.WriteLine($"Guardada: {ruta}");
                        }
                        else
                        {
                            Console.WriteLine($"Error en índice {idx}: {error}");
                        }
                        idx++;
                    }

                    _surveyProcessedRepository.MarkProcessedSurveyProcessedImg(item.SurveyProcessedGuid);
                }
            }
        }
    }
}

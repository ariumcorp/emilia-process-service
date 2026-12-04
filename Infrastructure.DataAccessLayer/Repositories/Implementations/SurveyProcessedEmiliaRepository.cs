using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;

namespace Infrastructure.DataAccessLayer.Repositories.Implementations
{
    /// <summary>Encuestas procesadas de la BD Emilia (conexión EmiliaCoreDatabaseConnection).</summary>
    public class SurveyProcessedEmiliaRepository : ISurveyProcessedEmiliaRepository
    {
        private readonly IDatabaseService _databaseService;

        public SurveyProcessedEmiliaRepository(IDatabaseService databaseService)
        {
            _databaseService = databaseService;
        }

        public List<SurveyProcessed> GetSurveyProcessImgPending(int batchSize)
        {
            return _databaseService.ExecuteQueryOn<SurveyProcessed>(DatabaseConnections.Emilia,
                "EXEC [org].[proc_get_spr_survey_processed_img_pending] @batch_size = @batchSize",
                new { batchSize });
        }

        public List<SurveyProcessedImages> GetImgSurveyProcess(Guid surveyProcessedGuid)
        {
            return _databaseService.ExecuteQueryOn<SurveyProcessedImages>(DatabaseConnections.Emilia,
                "EXEC [org].[proc_get_spi_survey_processed_images_by_guid] @survey_processed_guid = @surveyProcessedGuid",
                new { surveyProcessedGuid });
        }

        public List<ResponseDB> MarkProcessedSurveyProcessedImg(Guid surveyProcessedGuid)
        {
            return _databaseService.ExecuteQueryOn<ResponseDB>(DatabaseConnections.Emilia,
                "EXEC [org].[proc_update_spr_survey_processed_process_img] @survey_processed_guid = @surveyProcessedGuid",
                new { surveyProcessedGuid });
        }
    }
}

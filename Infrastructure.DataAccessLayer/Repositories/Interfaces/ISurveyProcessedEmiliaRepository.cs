using Infrastructure.Models;

namespace Infrastructure.DataAccessLayer.Repositories.Interfaces
{
    /// <summary>
    /// Encuestas procesadas de la BD Emilia (org.spr_survey_processed / org.spi_survey_processed_images).
    /// El flujo de Emilia_ML sigue en <see cref="ISurveyProcessedRepository"/>.
    /// </summary>
    public interface ISurveyProcessedEmiliaRepository
    {
        public List<SurveyProcessed> GetSurveyProcessImgPending(int batchSize);
        public List<SurveyProcessedImages> GetImgSurveyProcess(Guid surveyProcessedGuid);
        public List<ResponseDB> MarkProcessedSurveyProcessedImg(Guid surveyProcessedGuid);
    }
}

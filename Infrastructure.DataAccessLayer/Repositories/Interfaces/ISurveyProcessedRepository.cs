using Infrastructure.Models;

namespace Infrastructure.DataAccessLayer.Repositories.Interfaces
{
    public interface ISurveyProcessedRepository
    {
        public List<SurveyProcessed> GetSurveyProcessImgPending();
        public List<SurveyProcessedImages> GetImgSurveyProcess(Guid SurveyProcessedGuid);
        public List<ResponseDB> MarkProcessedSurveyProcessedImg(Guid SurveyProcessedGuid);
        public List<ResponseDB> AddBinaryImageSurveyProcced(long id);


    }
}

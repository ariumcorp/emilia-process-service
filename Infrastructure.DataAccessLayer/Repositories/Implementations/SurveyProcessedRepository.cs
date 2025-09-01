using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Infrastructure.DataAccessLayer.Repositories.Implementations
{
    public class SurveyProcessedRepository : ISurveyProcessedRepository
    {
        private readonly IDatabaseService _databaseService;

        public SurveyProcessedRepository(IDatabaseService databaseService)
        {
            _databaseService = databaseService;
        }

        public List<SurveyProcessed> GetSurveyProcessImgPending()
        {
            return _databaseService.ExecuteQuery<SurveyProcessed>("EXEC [Emilia].[GetSurveyProcessImgPending]");

        }
        public List<SurveyProcessedImages> GetImgSurveyProcess(Guid SurveyProcessedGuid)
        {
            return _databaseService.ExecuteQuery<SurveyProcessedImages>($"EXEC [Emilia].[GetImgSurveyProcess] @SurveyProcessedGuid='{SurveyProcessedGuid}'");
        }


        public List<ResponseDB> MarkProcessedSurveyProcessedImg(Guid SurveyProcessedGuid)
        {
            return _databaseService.ExecuteQuery<ResponseDB>($"EXEC [Emilia].[MarkProcessedSurveyProcessedImg] @SurveyProcessedGuid='{SurveyProcessedGuid}'");
        }

        public List<ResponseDB> AddBinaryImageSurveyProcced(long id)
        {
            return _databaseService.ExecuteQuery<ResponseDB>($"EXEC [Emilia].[AddBinaryImageSurveyProcced] @id={id}");
        }
    }
}

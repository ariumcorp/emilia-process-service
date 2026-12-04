using System.Text.Json;
using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;

namespace Infrastructure.DataAccessLayer.Repositories.Implementations
{
    /// <summary>Cola cfg.srj_survey_report_job y datos del reporte (BD Emilia).</summary>
    public class SurveyReportRepository : ISurveyReportRepository
    {
        /// <summary>Columna técnica con el spr_id; las que empiezan con "_" no se muestran en el xlsx.</summary>
        public const string SurveyIdColumn = "_spr_id";

        private readonly IDatabaseService _databaseService;

        public SurveyReportRepository(IDatabaseService databaseService)
        {
            _databaseService = databaseService;
        }

        public List<SurveyReportJob> ClaimJob(int staleMinutes, int maxAttempts)
        {
            var payload = JsonSerializer.Serialize(new { id = (int?)null, staleMinutes, maxAttempts, returnAbandoned = true });
            return _databaseService.ExecuteQueryOn<SurveyReportJob>(DatabaseConnections.Emilia,
                "EXEC [cfg].[proc_claim_srj_survey_report_job] @payload_json = @payload",
                new { payload });
        }

        public void UpdateProgress(int id, int total, int processed)
        {
            var payload = JsonSerializer.Serialize(new { id, total, processed });
            _databaseService.ExecuteQueryOn<dynamic>(DatabaseConnections.Emilia,
                "EXEC [cfg].[proc_update_srj_survey_report_job_progress] @payload_json = @payload",
                new { payload });
        }

        public void FinishJob(int id, string status, string? blobName, string? fileName, int? rowCount, int? surveyCount, string? errorMessage)
        {
            var payload = JsonSerializer.Serialize(new { id, status, blobName, fileName, rowCount, surveyCount, errorMessage });
            _databaseService.ExecuteQueryOn<dynamic>(DatabaseConnections.Emilia,
                "EXEC [cfg].[proc_finish_srj_survey_report_job] @payload_json = @payload",
                new { payload });
        }

        public List<ExpiredSurveyReportJob> ExpireJobs(int expireAfterDays)
        {
            var payload = JsonSerializer.Serialize(new { expireAfterDays });
            return _databaseService.ExecuteQueryOn<ExpiredSurveyReportJob>(DatabaseConnections.Emilia,
                "EXEC [cfg].[proc_expire_srj_survey_report_job] @payload_json = @payload",
                new { payload });
        }

        public List<SurveyProcessedXlsxRow> GetReportRows(string filterJson, string userInfo)
        {
            // Columnas dinámicas: se respetan nombre y orden de lo que devuelva el SP.
            var rows = _databaseService.ExecuteQueryOn<dynamic>(DatabaseConnections.Emilia,
                "EXEC [org].[proc_get_spr_survey_processed_report] @filter_json = @filterJson, @user_info = @userInfo",
                new { filterJson, userInfo });

            return rows.Cast<IDictionary<string, object?>>().Select(r => new SurveyProcessedXlsxRow
            {
                SurveyId = r.TryGetValue(SurveyIdColumn, out var id) && id is not null and not DBNull ? Convert.ToInt64(id) : null,
                Columns = r.Select(c => new XlsxColumnValue { Name = c.Key, Value = c.Value }).ToList(),
            }).ToList();
        }

        public List<SurveyReportImage> GetImages(IEnumerable<long> surveyIds, string userInfo, int maxPerSurvey)
        {
            var surveyIdsJson = JsonSerializer.Serialize(surveyIds);
            return _databaseService.ExecuteQueryOn<SurveyReportImage>(DatabaseConnections.Emilia,
                "EXEC [org].[proc_get_spe_survey_processed_export_images] @survey_ids_json = @surveyIdsJson, @user_info = @userInfo, @max_per_survey = @maxPerSurvey",
                new { surveyIdsJson, userInfo, maxPerSurvey });
        }
    }
}

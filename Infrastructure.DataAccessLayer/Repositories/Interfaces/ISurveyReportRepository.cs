using Infrastructure.Models;

namespace Infrastructure.DataAccessLayer.Repositories.Interfaces
{
    /// <summary>Cola cfg.srj_survey_report_job (BD Emilia) y datos del reporte Excel.</summary>
    public interface ISurveyReportRepository
    {
        /// <summary>
        /// Toma la siguiente solicitud PENDING (o IN_PROGRESS abandonada) y la devuelve en IN_PROGRESS.
        /// También devuelve, en ERROR, las abandonadas que el SP acaba de cerrar por agotar maxAttempts.
        /// Lista vacía si no hay nada.
        /// </summary>
        List<SurveyReportJob> ClaimJob(int staleMinutes, int maxAttempts);

        /// <summary>Avance de la generación del documento: encuestas escritas en el xlsx de las que devolvió el SP.</summary>
        void UpdateProgress(int id, int total, int processed);

        /// <summary>Cierra la solicitud en DONE (con blob) o ERROR (con mensaje).</summary>
        void FinishJob(int id, string status, string? blobName, string? fileName, int? rowCount, int? surveyCount, string? errorMessage);

        /// <summary>Pasa a EXPIRED las solicitudes DONE terminadas hace más de expireAfterDays; devuelve las que marcó.</summary>
        List<ExpiredSurveyReportJob> ExpireJobs(int expireAfterDays);

        /// <summary>Filas del reporte con columnas dinámicas ([org].[proc_get_spr_survey_processed_report]).</summary>
        List<SurveyProcessedXlsxRow> GetReportRows(string filterJson, string userInfo);

        /// <summary>Fotos de un lote de encuestas (spr_id), máximo maxPerSurvey por encuesta.</summary>
        List<SurveyReportImage> GetImages(IEnumerable<long> surveyIds, string userInfo, int maxPerSurvey);
    }
}

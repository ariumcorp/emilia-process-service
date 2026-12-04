namespace Infrastructure.Models
{
    /// <summary>Solicitud de cfg.srj_survey_report_job tomada por el worker.</summary>
    public class SurveyReportJob
    {
        public int Id { get; set; }
        public string? Status { get; set; }

        /// <summary>{ "where": { startDate, endDate, regionIds, surveyIds }, "includeImages": bool }</summary>
        public string FilterJson { get; set; } = "{}";

        /// <summary>Usuario y compañía del token de quien pidió el reporte.</summary>
        public string UserInfo { get; set; } = "{}";

        public string? CompanyCode { get; set; }
        public int Attempts { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime? CreatedDatetime { get; set; }

        /// <summary>
        /// Máximo de encuestas que Emilia permite para esta solicitud (columna MaxSurveys de
        /// cfg.proc_claim_srj_survey_report_job). Si viene NULL o en 0, se usa SurveyReport:MaxSurveys.
        /// </summary>
        public int? MaxSurveys { get; set; }
    }

    /// <summary>Solicitud que cfg.proc_expire_srj_survey_report_job acaba de pasar a EXPIRED.</summary>
    public class ExpiredSurveyReportJob
    {
        public int Id { get; set; }
        public string? CompanyCode { get; set; }
        public string? BlobName { get; set; }
    }

    /// <summary>Foto de una encuesta para el reporte (base64 o binario).</summary>
    public class SurveyReportImage
    {
        public long ProcessedSurveyId { get; set; }
        public long Id { get; set; }
        public string? Base64Image { get; set; }
        public byte[]? BinaryImage { get; set; }
    }
}

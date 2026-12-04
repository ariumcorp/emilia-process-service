namespace Infrastructure.BusinessLayer.Interfaces
{
    /// <summary>
    /// Reporte Excel de encuestas procesadas bajo pedido: atiende las solicitudes que el admin-center
    /// deja en cfg.srj_survey_report_job (BD Emilia), genera el xlsx y lo sube a Azure Blob.
    /// </summary>
    public interface ISurveyReportBusiness
    {
        /// <summary>Atiende las solicitudes pendientes (hasta SurveyReport:MaxJobsPerTick por ciclo).</summary>
        Task ProcessPendingReports(CancellationToken ct);
    }
}

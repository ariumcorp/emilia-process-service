namespace Infrastructure.Models
{
    public class WorkerOptions
    {
        public int IntervalSeconds { get; set; } = 10;

        /// <summary>Flujo original: fotos de Emilia_ML guardadas en disco.</summary>
        public bool ProcessEmiliaML { get; set; } = true;

        /// <summary>Flujo nuevo: fotos de la BD Emilia subidas a Azure Blob Storage.</summary>
        public bool ProcessEmilia { get; set; } = true;

        /// <summary>Reporte Excel bajo pedido del admin-center (cola cfg.srj_survey_report_job de la BD Emilia).</summary>
        public bool ProcessReports { get; set; } = true;

        /// <summary>Encuestas de Emilia que se procesan por ciclo.</summary>
        public int EmiliaBatchSize { get; set; } = 100;

        /// <summary>
        /// Carpeta del contenedor de Blob (BlobStorage:Container) donde se suben las fotos de Emilia:
        /// {EmiliaImagesBlobPrefix}/{guid}/img_{guid}_{idx}.ext
        /// </summary>
        public string EmiliaImagesBlobPrefix { get; set; } = "survey/admin-center/Processed-Images/";
    }
}

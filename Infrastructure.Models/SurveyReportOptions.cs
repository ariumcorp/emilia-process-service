namespace Infrastructure.Models
{
    /// <summary>Reporte Excel de encuestas procesadas que pide el admin-center (sección "SurveyReport").</summary>
    public class SurveyReportOptions
    {
        /// <summary>Prefijo del blob; admin-center-backend solo descarga blobs bajo este prefijo.</summary>
        public string BlobPrefix { get; set; } = "survey/admin-center/survey-reports/";

        /// <summary>
        /// Máximo de encuestas por reporte cuando Emilia no lo define (columna MaxSurveys del claim en NULL).
        /// Si se pasa, la solicitud termina en ERROR.
        /// </summary>
        public int MaxSurveys { get; set; } = 1000000;

        /// <summary>Máximo de fotos por encuesta en el xlsx.</summary>
        public int ImagesPerSurvey { get; set; } = 10;

        /// <summary>Encuestas por consulta de fotos (las fotos originales pesan cientos de KB).</summary>
        public int ImageBatchSize { get; set; } = 50;

        /// <summary>Lado mayor de cada foto incrustada .</summary>
        public int PhotoMaxPx { get; set; } = 240;

        /// <summary>Miniaturas que se generan a la vez (CPU). Vacío = núcleos disponibles.</summary>
        public int? ThumbnailParallelism { get; set; }

        /// <summary>Solicitudes IN_PROGRESS sin terminar después de estos minutos se vuelven a tomar.</summary>
        public int StaleMinutes { get; set; } = 360;

        /// <summary>Intentos máximos por solicitud.</summary>
        public int MaxAttempts { get; set; } = 3;

        /// <summary>Cada cuántos segundos, como mínimo, se guarda el avance del documento en la solicitud.</summary>
        public int ProgressIntervalSeconds { get; set; } = 2;

        /// <summary>Solicitudes que se atienden por ciclo del worker.</summary>
        public int MaxJobsPerTick { get; set; } = 5;

        /// <summary>
        /// Días que vive el xlsx en Azure Blob; debe coincidir con la regla de lifecycle del contenedor.
        /// Las solicitudes DONE más viejas se marcan EXPIRED para que admin-center-backend no intente
        /// descargar un blob ya borrado. 0 desactiva el paso.
        /// </summary>
        public int ExpireAfterDays { get; set; } = 31;

        /// <summary>Cada cuántos minutos, como mínimo, se revisan las solicitudes a expirar.</summary>
        public int ExpireCheckMinutes { get; set; } = 60;
    }
}

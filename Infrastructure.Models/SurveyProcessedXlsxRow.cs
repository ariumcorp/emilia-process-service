namespace Infrastructure.Models
{
    /// <summary>
    /// Fila del reporte Excel. Las columnas son dinámicas: vienen tal cual del SP
    /// [org].[proc_get_spr_survey_processed_report] (nombre = encabezado, en el mismo orden).
    /// Las fotos van al final de la fila.
    /// </summary>
    public class SurveyProcessedXlsxRow
    {
        /// <summary>spr_id de la encuesta (columna técnica _spr_id), para buscar sus fotos.</summary>
        public long? SurveyId { get; set; }

        /// <summary>Columnas en el orden del SP. Name = alias "llave_tolgee|Texto por defecto".</summary>
        public List<XlsxColumnValue> Columns { get; set; } = [];

        /// <summary>Miniaturas de las fotos de la encuesta (se llenan en el proceso, no vienen de SQL).</summary>
        public List<ImageThumbnail> Images { get; set; } = [];
    }

    public class XlsxColumnValue
    {
        public string Name { get; set; } = string.Empty;
        public object? Value { get; set; }
    }
}

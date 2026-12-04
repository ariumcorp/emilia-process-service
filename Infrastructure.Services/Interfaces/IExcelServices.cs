using Infrastructure.Models;

namespace Infrastructure.Services.Interfaces
{
    public interface IExcelServices
    {
        /// <summary>
        /// Empieza el reporte Excel "Processed Surveys" escribiéndolo en streaming sobre <paramref name="output"/>
        /// (p. ej. el stream de subida a Azure Blob), para llenarlo por lotes sin cargarlo en memoria:
        /// hoja General con las columnas que devolvió el SP (traducidas al idioma por defecto; las que
        /// empiezan con "_" se ocultan), las fotos al final de cada fila y la fila "Total: N" al cerrar.
        /// El stream no se cierra; quien lo abrió lo cierra después de <see cref="IProcessedSurveysWorkbook.Finish"/>.
        /// </summary>
        public IProcessedSurveysWorkbook CreateProcessedSurveysWorkbook(Translator translator, Stream output);
    }

    /// <summary>Reporte Excel en construcción.</summary>
    public interface IProcessedSurveysWorkbook : IDisposable
    {
        /// <summary>Encuestas escritas hasta ahora.</summary>
        int RowCount { get; }

        /// <summary>Fotos escritas hasta ahora.</summary>
        int ImageCount { get; }

        /// <summary>Escribe un lote de encuestas (con sus fotos) al final de la hoja.</summary>
        void AddRows(IEnumerable<SurveyProcessedXlsxRow> rows);

        /// <summary>Escribe encabezados, total y el resto del xlsx en el stream de salida.</summary>
        void Finish();
    }
}

using Infrastructure.Models;

namespace Infrastructure.Services.Interfaces
{
    public interface IExcelServices
    {
        /// <summary>
        /// Empieza el reporte Excel "Processed Surveys" para llenarlo por lotes (y así poder
        /// informar el avance): hoja General con las columnas que devolvió el SP (traducidas al
        /// idioma por defecto; las que empiezan con "_" se ocultan), las fotos al final de cada fila
        /// y la fila "Total: N" al cerrar.
        /// </summary>
        public IProcessedSurveysWorkbook CreateProcessedSurveysWorkbook(Translator translator);

        /// <summary>Atajo: arma el reporte completo de una vez.</summary>
        public byte[] BuildProcessedSurveysWorkbook(List<SurveyProcessedXlsxRow> rows, Translator translator);
    }

    /// <summary>Reporte Excel en construcción.</summary>
    public interface IProcessedSurveysWorkbook : IDisposable
    {
        /// <summary>Encuestas escritas hasta ahora.</summary>
        int RowCount { get; }

        /// <summary>Escribe un lote de encuestas (con sus fotos) al final de la hoja.</summary>
        void AddRows(IEnumerable<SurveyProcessedXlsxRow> rows);

        /// <summary>Escribe encabezados y total, y devuelve el xlsx.</summary>
        byte[] Finish();
    }
}

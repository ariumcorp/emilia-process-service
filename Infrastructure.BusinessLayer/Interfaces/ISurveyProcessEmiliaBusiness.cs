namespace Infrastructure.BusinessLayer.Interfaces
{
    /// <summary>
    /// Flujo de la BD Emilia: sube a Azure Blob Storage las fotos de las encuestas pendientes
    /// y las marca como procesadas.
    /// El flujo de Emilia_ML sigue en <see cref="ISurveyProcessBusiness"/>.
    /// </summary>
    public interface ISurveyProcessEmiliaBusiness
    {
        Task ProcessedSurveyProcessedImg(CancellationToken ct);
    }
}

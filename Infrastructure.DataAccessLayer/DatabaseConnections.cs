namespace Infrastructure.DataAccessLayer
{
    /// <summary>Nombres de las cadenas de conexión (sección "ConnectionStrings").</summary>
    public static class DatabaseConnections
    {
        /// <summary>Emilia_ML: encuestas pendientes, imágenes en base64, marcado y configuración (flujo existente).</summary>
        public const string EmiliaML = "EmiliaDatabaseConnection";

        /// <summary>Emilia: datos de las encuestas para el xlsx diario (org.spr_survey_processed).</summary>
        public const string Emilia = "EmiliaCoreDatabaseConnection";
    }
}

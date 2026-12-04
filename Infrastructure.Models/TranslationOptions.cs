namespace Infrastructure.Models
{
    /// <summary>
    /// Traducciones de Tolgee (sección "Translations"), las mismas que usa el admin-center.
    /// Se consulta GET {Url}/{Language} con el header X-API-Key.
    /// </summary>
    public class TranslationOptions
    {
        /// <summary>Endpoint de Tolgee, p. ej. http://host:8090/v2/projects/translations</summary>
        public string? Url { get; set; }

        /// <summary>API Key de Tolgee (user-secrets / variables de entorno, no en appsettings).</summary>
        public string? ApiKey { get; set; }

        /// <summary>Idioma por defecto de la configuración de traducciones (codeTranslation con isDefault = 1).</summary>
        public string Language { get; set; } = "es-GT";

        /// <summary>Minutos que se guarda en memoria el diccionario descargado.</summary>
        public int CacheMinutes { get; set; } = 30;
    }
}

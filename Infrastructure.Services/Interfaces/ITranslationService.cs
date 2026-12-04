namespace Infrastructure.Services.Interfaces
{
    public interface ITranslationService
    {
        /// <summary>
        /// Devuelve el traductor del idioma por defecto (Tolgee, con caché en memoria).
        /// Si Tolgee no responde o no está configurado, el traductor usa los textos por defecto (inglés).
        /// </summary>
        Task<Translator> GetDefaultTranslatorAsync(CancellationToken ct);
    }

    /// <summary>Diccionario llave → texto de un idioma, con texto por defecto si falta la llave.</summary>
    public sealed class Translator
    {
        private readonly IReadOnlyDictionary<string, string> _texts;

        public Translator(string language, IReadOnlyDictionary<string, string> texts)
        {
            Language = language;
            _texts = texts;
        }

        public string Language { get; }

        public string this[string key, string defaultText] =>
            _texts.TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text) ? text : defaultText;
    }
}

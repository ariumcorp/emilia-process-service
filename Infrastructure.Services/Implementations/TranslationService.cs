using System.Net.Http.Json;
using Infrastructure.Models;
using Infrastructure.Services.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services.Implementations
{
    /// <summary>
    /// Obtiene las traducciones de Tolgee igual que identity-provider-backend:
    /// GET {Url}/{codeTranslation} con header X-API-Key → { "es-GT": { "lbl_...": "texto" } }.
    /// </summary>
    public class TranslationService : ITranslationService
    {
        public const string HttpClientName = "Tolgee";
        private static readonly TimeSpan FailureCacheTime = TimeSpan.FromMinutes(1);

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _cache;
        private readonly ILogger<TranslationService> _logger;
        private readonly TranslationOptions _options;
        private readonly SemaphoreSlim _gate = new(1, 1);

        public TranslationService(IHttpClientFactory httpClientFactory, IMemoryCache cache,
            ILogger<TranslationService> logger, IOptions<TranslationOptions> options)
        {
            _httpClientFactory = httpClientFactory;
            _cache = cache;
            _logger = logger;
            _options = options.Value;
        }

        public async Task<Translator> GetDefaultTranslatorAsync(CancellationToken ct)
        {
            string language = _options.Language;
            string cacheKey = $"translations:{language}";

            if (_cache.TryGetValue(cacheKey, out Translator? cached) && cached is not null)
                return cached;

            await _gate.WaitAsync(ct);
            try
            {
                if (_cache.TryGetValue(cacheKey, out cached) && cached is not null)
                    return cached;

                var texts = await DownloadAsync(language, ct);
                var translator = new Translator(language, texts ?? new Dictionary<string, string>());

                // Si falló, se reintenta pronto; si no, se guarda el tiempo configurado.
                var ttl = texts is null ? FailureCacheTime : TimeSpan.FromMinutes(Math.Max(1, _options.CacheMinutes));
                _cache.Set(cacheKey, translator, ttl);
                return translator;
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<IReadOnlyDictionary<string, string>?> DownloadAsync(string language, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(_options.Url) || string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                _logger.LogWarning("Translations:Url o Translations:ApiKey no configurados; el xlsx usará los textos por defecto.");
                return null;
            }

            try
            {
                var client = _httpClientFactory.CreateClient(HttpClientName);
                using var request = new HttpRequestMessage(HttpMethod.Get, $"{_options.Url.TrimEnd('/')}/{Uri.EscapeDataString(language)}");
                request.Headers.Add("X-API-Key", _options.ApiKey);

                using var response = await client.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();

                var body = await response.Content.ReadFromJsonAsync<Dictionary<string, Dictionary<string, string>>>(ct);
                if (body is not null && body.TryGetValue(language, out var texts))
                {
                    _logger.LogInformation("Traducciones {language} cargadas: {count} llaves", language, texts.Count);
                    return texts;
                }

                _logger.LogWarning("Tolgee no devolvió traducciones para {language}", language);
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "No se pudieron obtener las traducciones de Tolgee ({language}); se usan los textos por defecto.", language);
                return null;
            }
        }
    }
}

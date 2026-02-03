using System.Data;
using Dapper;
using GestorDocumentosWorker.Data;

namespace GestorDocumentosWorker.Services
{
    public interface ISettingsService
    {
        Task<string?> GetSettingValueAsync(string key);
        Task<string> GetBaseFilePathAsync();
        Task<string> FindExcelFileInBasePathAsync();
    }

    public class SettingsService : ISettingsService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly ILogger<SettingsService> _logger;

        public SettingsService(IDbConnectionFactory dbConnectionFactory, ILogger<SettingsService> logger)
        {
            _dbConnectionFactory = dbConnectionFactory;
            _logger = logger;
        }

        public async Task<string?> GetSettingValueAsync(string key)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            var result = await connection.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT value FROM settings_system WHERE key = @key AND available = true",
                new { key });
            return result?.value?.ToString();
        }

        public async Task<string> GetBaseFilePathAsync()
        {
            var basePath = await GetSettingValueAsync("BASE_FILE_PATH");
            if (string.IsNullOrEmpty(basePath))
            {
                throw new InvalidOperationException("BASE_FILE_PATH no está configurado en settings_system");
            }
            return basePath;
        }

        public async Task<string> FindExcelFileInBasePathAsync()
        {
            string basePath = await GetBaseFilePathAsync();
            
            if (!Directory.Exists(basePath))
            {
                throw new DirectoryNotFoundException($"El directorio BASE_FILE_PATH no existe: {basePath}");
            }

            // Buscar archivos .xlsx y .xlsm en la raíz del directorio
            var excelFiles = Directory.GetFiles(basePath, "*.xlsx", SearchOption.TopDirectoryOnly)
                .Concat(Directory.GetFiles(basePath, "*.xlsm", SearchOption.TopDirectoryOnly))
                .ToList();

            if (excelFiles.Count == 0)
            {
                throw new FileNotFoundException($"No se encontraron archivos Excel (.xlsx/.xlsm) en {basePath}");
            }

            if (excelFiles.Count > 1)
            {
                _logger.LogWarning("Se encontraron múltiples archivos Excel en {BasePath}: {Files}", 
                    basePath, string.Join(", ", excelFiles.Select(Path.GetFileName)));
                throw new InvalidOperationException(
                    $"Se encontraron {excelFiles.Count} archivos Excel en {basePath}. " +
                    "Especifique el archivo en file_path o deje solo un archivo en el directorio.");
            }

            string filePath = excelFiles[0];
            _logger.LogInformation("Archivo Excel encontrado automáticamente: {FilePath}", filePath);
            return filePath;
        }
    }
}

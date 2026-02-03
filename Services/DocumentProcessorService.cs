using System.Globalization;
using System.Data;
using System.Text.Json;
using OfficeOpenXml;
using CsvHelper;
using CsvHelper.Configuration;
using Dapper;
using GestorDocumentosWorker.Data;
using GestorDocumentosWorker.Entities;

namespace GestorDocumentosWorker.Services
{
    public interface IDocumentProcessorService
    {
        Task ProcessExcelAsync(string filePath);
        Task ProcessCsvAsync(string filePath);
        Task<List<string>> ReadAndSaveSheetNamesAsync(string filePath);
        Task ProcessReadSheetsJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken);
        Task ProcessReadHeadersJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken);
        Task ProcessLoadValuesJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken);
        Task ProcessDeleteAndReloadJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken);
    }

    public class DocumentProcessorService : IDocumentProcessorService
    {
        private readonly IMetadataFieldService _fieldService;
        private readonly IMetadataValueService _valueService;
        private readonly IMetadataTemplateService _templateService;
        private readonly IMetadataTemplateFieldService _templateFieldService;
        private readonly IFileService _fileService;
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly ISettingsService _settingsService;
        private readonly ILogger<DocumentProcessorService> _logger;

        private readonly Dictionary<string, MetadataFieldEntity> _fieldCache = new();
        private readonly Dictionary<string, MetadataTemplateEntity> _templateCache = new();
        private readonly Dictionary<string, FileEntity> _fileCache = new();

        // Constructor
        public DocumentProcessorService(
            IMetadataFieldService fieldService,
            IMetadataValueService valueService,
            IMetadataTemplateService templateService,
            IMetadataTemplateFieldService templateFieldService,
            IFileService fileService,
            IDbConnectionFactory dbConnectionFactory,
            ISettingsService settingsService,
            ILogger<DocumentProcessorService> logger)
        {
            _fieldService = fieldService;
            _valueService = valueService;
            _templateService = templateService;
            _templateFieldService = templateFieldService;
            _fileService = fileService;
            _dbConnectionFactory = dbConnectionFactory;
            _settingsService = settingsService;
            _logger = logger;
        }

        // Process Excel file
        public async Task ProcessExcelAsync(string filePath)
        {
            _fieldCache.Clear();
            _templateCache.Clear();
            _fileCache.Clear();

            try
            {
                // Validate file exists and is accessible
                if (!File.Exists(filePath))
                {
                    _logger.LogError("El archivo no existe: {FilePath}", filePath);
                    return;
                }

                var fileInfo = new FileInfo(filePath);
                if (fileInfo.Length == 0)
                {
                    _logger.LogError("El archivo está vacío: {FilePath}", filePath);
                    return;
                }

                _logger.LogInformation("Intentando cargar archivo Excel: {FilePath} (Tamaño: {Size} bytes)", 
                    filePath, fileInfo.Length);

                // We use FileShare.ReadWrite to allow opening even if Excel has it open.
                using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var ms = new MemoryStream();
                await fileStream.CopyToAsync(ms);
                ms.Position = 0;

                // Use EPPlus to load the Excel file
                ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                using var package = new ExcelPackage(ms);
                var workbook = package.Workbook;

                if (workbook.Worksheets.Count == 0)
                {
                    throw new InvalidOperationException($"El archivo Excel '{filePath}' no contiene hojas de cálculo.");
                }

                _logger.LogInformation("Archivo cargado exitosamente con EPPlus");
                await ProcessWorkbook(workbook);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error crítico al cargar el archivo Excel {FilePath}. " +
                    "El procesamiento de este archivo se ha detenido. " +
                    "Verifique los mensajes anteriores para más detalles sobre la causa del error.", 
                    filePath);
            }
        }

        // Process workbook
        private async Task ProcessWorkbook(OfficeOpenXml.ExcelWorkbook workbook)
        {
            foreach (var worksheet in workbook.Worksheets)
            {
                _logger.LogInformation("Procesando hoja: {SheetName}", worksheet.Name);
                
                using var connection = _dbConnectionFactory.CreateConnection();
                connection.Open();
                using var transaction = connection.BeginTransaction();

                try
                {
                    // 1. Sheet -> Template
                    if (!_templateCache.TryGetValue(worksheet.Name, out var template))
                    {
                        template = await _templateService.FindOrCreateAsync(worksheet.Name, $"Template generated from sheet {worksheet.Name}");
                        _templateCache[worksheet.Name] = template;
                    }

                    // 2. Fila 1 siempre nombres de encabezados
                    var fieldMap = new Dictionary<int, MetadataFieldEntity>();
                    int nomenclatureColumnIndex = -1;
                    var detectedHeaders = new List<string>();

                    int lastCol = worksheet.Dimension?.End.Column ?? 0;
                    if (lastCol == 0) continue;

                    for (int i = 1; i <= lastCol; i++)
                    {
                        var cell = worksheet.Cells[1, i];
                        string fieldName = (cell.Value?.ToString() ?? string.Empty).Trim();
                        
                        if (string.IsNullOrEmpty(fieldName)) continue;

                        detectedHeaders.Add(fieldName);

                        if (!_fieldCache.TryGetValue(fieldName, out var field))
                        {
                            field = await _fieldService.FindOrCreateAsync(fieldName, "string");
                            _fieldCache[fieldName] = field;
                        }
                        
                        fieldMap[i] = field;

                        await _templateFieldService.FindOrCreateAsync(template.id, field.id, i);

                        if (fieldName.Equals("NOMENCLATURA", StringComparison.OrdinalIgnoreCase))
                        {
                            nomenclatureColumnIndex = i;
                        }
                    }

                    _logger.LogInformation("Hoja {SheetName}: Cabeceras detectadas: [{Headers}]", 
                        worksheet.Name, string.Join(", ", detectedHeaders));

                    if (nomenclatureColumnIndex == -1)
                    {
                        _logger.LogWarning("No se encontró la columna 'NOMENCLATURA' en la hoja {SheetName}. Saltando...", worksheet.Name);
                        continue;
                    }

                    // 3. Fila 2 en adelante representaran los valores
                    var batchValues = new List<MetadataValueEntity>();
                    const int batchSize = 500;

                    int lastRow = worksheet.Dimension?.End.Row ?? 0;
                    for (int rowNum = 2; rowNum <= lastRow; rowNum++)
                    {
                        var nomenclatureCell = worksheet.Cells[rowNum, nomenclatureColumnIndex];
                        string fileName = (nomenclatureCell.Value?.ToString() ?? string.Empty).Trim();
                        if (string.IsNullOrEmpty(fileName)) continue;

                        if (!_fileCache.TryGetValue(fileName, out var file))
                        {
                            file = await _fileService.FindOrCreateAsync(fileName);
                            _fileCache[fileName] = file;
                        }

                        // Registrar path de la carpeta si el archivo tiene folder_id
                        if (file.folder_id.HasValue)
                        {
                            await LogFolderPathAsync(connection, transaction, file.folder_id.Value);
                        }

                        foreach (var entry in fieldMap)
                        {
                            int colIndex = entry.Key;
                            var field = entry.Value;
                            var cell = worksheet.Cells[rowNum, colIndex];
                            string cellValue = (cell.Value?.ToString() ?? string.Empty).Trim();

                            batchValues.Add(new MetadataValueEntity
                            {
                                file_id = file.id,
                                field_id = field.id,
                                capture_value = cellValue,
                                capture_by = "system-cts",
                                available = true
                            });

                            if (batchValues.Count >= batchSize)
                            {
                                await InsertValuesBatchAsync(connection, transaction, batchValues);
                                batchValues.Clear();
                            }
                        }
                    }

                    if (batchValues.Count > 0)
                    {
                        await InsertValuesBatchAsync(connection, transaction, batchValues);
                    }

                    transaction.Commit();
                    _logger.LogInformation("Hoja {SheetName} procesada exitosamente.", worksheet.Name);
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    _logger.LogError(ex, "Error al procesar la hoja {SheetName}", worksheet.Name);
                }
            }
        }

        // Process CSV file
        public async Task ProcessCsvAsync(string filePath)
        {
            _fieldCache.Clear();
            _templateCache.Clear();
            _fileCache.Clear();

            var config = new CsvConfiguration(CultureInfo.InvariantCulture) { HasHeaderRecord = false };
            using var reader = new StreamReader(filePath);
            using var csv = new CsvReader(reader, config);

            var rows = csv.GetRecords<dynamic>().ToList();
            if (rows.Count == 0) return;

            // 1. First Row is Header
            var headerRow = (IDictionary<string, object>)rows[0];
            string templateName = Path.GetFileNameWithoutExtension(filePath);
            
            using var connection = _dbConnectionFactory.CreateConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                var template = await _templateService.FindOrCreateAsync(templateName, $"Template generated from CSV {templateName}");

                var fieldMap = new Dictionary<int, MetadataFieldEntity>();
                int nomenclatureColumnIndex = -1;
                var detectedHeaders = new List<string>();

                int colCounter = 0;
                foreach (var kvp in headerRow)
                {
                    string fieldName = kvp.Value?.ToString()?.Trim() ?? string.Empty;
                    if (string.IsNullOrEmpty(fieldName)) { colCounter++; continue; }

                    detectedHeaders.Add(fieldName);

                    if (!_fieldCache.TryGetValue(fieldName, out var field))
                    {
                        field = await _fieldService.FindOrCreateAsync(fieldName, "string");
                        _fieldCache[fieldName] = field;
                    }
                    fieldMap[colCounter] = field;

                    await _templateFieldService.FindOrCreateAsync(template.id, field.id, colCounter);

                    if (fieldName.Equals("NOMENCLATURA", StringComparison.OrdinalIgnoreCase))
                    {
                        nomenclatureColumnIndex = colCounter;
                    }
                    colCounter++;
                }

                _logger.LogInformation("CSV {FileName}: Cabeceras detectadas: [{Headers}]", 
                    templateName, string.Join(", ", detectedHeaders));

                if (nomenclatureColumnIndex == -1)
                {
                    _logger.LogWarning("No se encontró la columna 'NOMENCLATURA' en el CSV {FileName}. Saltando...", templateName);
                    return;
                }

                var batchValues = new List<MetadataValueEntity>();
                for (int i = 1; i < rows.Count; i++)
                {
                    var dataRow = (IDictionary<string, object>)rows[i];
                    var values = dataRow.Values.ToList();
                    string fileName = values[nomenclatureColumnIndex]?.ToString()?.Trim() ?? string.Empty;
                    if (string.IsNullOrEmpty(fileName)) continue;

                    if (!_fileCache.TryGetValue(fileName, out var file))
                    {
                        file = await _fileService.FindOrCreateAsync(fileName);
                        _fileCache[fileName] = file;
                    }

                    // Registrar path de la carpeta si el archivo tiene folder_id
                    if (file.folder_id.HasValue)
                    {
                        await LogFolderPathAsync(connection, transaction, file.folder_id.Value);
                    }

                    foreach (var entry in fieldMap)
                    {
                        int colIndex = entry.Key;
                        var field = entry.Value;
                        string cellValue = values[colIndex]?.ToString()?.Trim() ?? string.Empty;

                        batchValues.Add(new MetadataValueEntity
                        {
                            file_id = file.id,
                            field_id = field.id,
                            capture_value = cellValue,
                            capture_by = "system-cts",
                            available = true
                        });

                        if (batchValues.Count >= 500)
                        {
                            await InsertValuesBatchAsync(connection, transaction, batchValues);
                            batchValues.Clear();
                        }
                    }
                }

                if (batchValues.Count > 0) await InsertValuesBatchAsync(connection, transaction, batchValues);
                transaction.Commit();
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                _logger.LogError(ex, "Error al procesar el CSV {FilePath}", filePath);
            }
        }

        // Read and save sheet names
        public async Task<List<string>> ReadAndSaveSheetNamesAsync(string filePath)
        {
            var sheetNames = new List<string>();

            try
            {
                // Validate file exists and is accessible
                if (!File.Exists(filePath))
                {
                    _logger.LogError("El archivo no existe: {FilePath}", filePath);
                    return sheetNames;
                }

                var fileInfo = new FileInfo(filePath);
                if (fileInfo.Length == 0)
                {
                    _logger.LogError("El archivo está vacío: {FilePath}", filePath);
                    return sheetNames;
                }

                _logger.LogInformation("Leyendo nombres de hojas del archivo Excel: {FilePath}", filePath);

                // We use FileShare.ReadWrite to allow opening even if Excel has it open.
                using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var ms = new MemoryStream();
                await fileStream.CopyToAsync(ms);
                ms.Position = 0;

                // Use EPPlus to load the Excel file
                ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                using var package = new ExcelPackage(ms);
                var workbook = package.Workbook;

                if (workbook.Worksheets.Count == 0)
                {
                    _logger.LogWarning("El archivo Excel '{FilePath}' no contiene hojas de cálculo.", filePath);
                    return sheetNames;
                }

                // Read sheet names and save them as templates
                using var connection = _dbConnectionFactory.CreateConnection();
                connection.Open();

                foreach (var worksheet in workbook.Worksheets)
                {
                    string sheetName = worksheet.Name;
                    sheetNames.Add(sheetName);

                    // Save sheet name as template if it doesn't exist
                    try
                    {
                        var existingTemplate = await _templateService.GetByNameAsync(sheetName);
                        MetadataTemplateEntity template;

                        if (existingTemplate == null)
                        {
                            // Create new template
                            template = await _templateService.FindOrCreateAsync(
                                sheetName, 
                                $"Template generado automáticamente desde la hoja '{sheetName}' del archivo {Path.GetFileName(filePath)}"
                            );

                            // Register CREATE action in history_actions
                            var createAction = new HistoryAction
                            {
                                action = "CREATE",
                                timestamp = DateTime.UtcNow,
                                details = new Dictionary<string, object>
                                {
                                    { "source", "worker" },
                                    { "file_path", filePath },
                                    { "file_name", Path.GetFileName(filePath) },
                                    { "sheet_name", sheetName }
                                }
                            };

                            var historyActions = new List<HistoryAction> { createAction };
                            string historyActionsJson = JsonSerializer.Serialize(historyActions);
                            await _templateService.UpdateHistoryActionsAsync(template.id, historyActionsJson);

                            _logger.LogInformation("Hoja '{SheetName}' guardada como template (ID: {TemplateId}) con acción CREATE registrada", 
                                sheetName, template.id);
                        }
                        else
                        {
                            template = existingTemplate;
                            _logger.LogInformation("Hoja '{SheetName}' ya existe como template (ID: {TemplateId})", 
                                sheetName, template.id);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al guardar la hoja '{SheetName}' como template", sheetName);
                    }
                }

                _logger.LogInformation("Se encontraron {Count} hojas en el archivo: [{SheetNames}]", 
                    sheetNames.Count, string.Join(", ", sheetNames));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error crítico al leer los nombres de las hojas del archivo Excel {FilePath}", filePath);
            }

            return sheetNames;
        }

        // Process read sheets job
        public async Task ProcessReadSheetsJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken)
        {
            await jobService.UpdateJobProgressAsync(job.id, 10, "Obteniendo ruta base de archivos...");
            
            // Si file_path está vacío o es solo el nombre del archivo, buscar en BASE_FILE_PATH
            string filePath = job.file_path;
            
            if (string.IsNullOrEmpty(filePath) || (!Path.IsPathRooted(filePath) && !File.Exists(filePath)))
            {
                await jobService.UpdateJobProgressAsync(job.id, 15, "Buscando archivo Excel en BASE_FILE_PATH...");
                try
                {
                    filePath = await _settingsService.FindExcelFileInBasePathAsync();
                    _logger.LogInformation("Archivo Excel encontrado automáticamente: {FilePath}", filePath);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al buscar archivo Excel en BASE_FILE_PATH");
                    throw;
                }
            }
            
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"El archivo no existe: {filePath}");
            }
            
            await jobService.UpdateJobProgressAsync(job.id, 20, $"Procesando archivo: {Path.GetFileName(filePath)}");
            var sheetNames = await ReadAndSaveSheetNamesAsync(filePath);
            await jobService.UpdateJobProgressAsync(job.id, 100, $"Se encontraron {sheetNames.Count} hojas: {string.Join(", ", sheetNames)}");
        }

        // Process read headers job
        public async Task ProcessReadHeadersJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(job.sheet_name))
            {
                throw new ArgumentException("sheet_name es requerido para READ_HEADERS");
            }

            if (!job.template_id.HasValue)
            {
                throw new ArgumentException("template_id es requerido para READ_HEADERS");
            }

            await jobService.UpdateJobProgressAsync(job.id, 10, "Obteniendo ruta del archivo Excel...");

            // Si file_path está vacío o no existe, buscar en BASE_FILE_PATH
            string filePath = job.file_path;
            if (string.IsNullOrEmpty(filePath) || (!Path.IsPathRooted(filePath) && !File.Exists(filePath)))
            {
                await jobService.UpdateJobProgressAsync(job.id, 15, "Buscando archivo Excel en BASE_FILE_PATH...");
                try
                {
                    filePath = await _settingsService.FindExcelFileInBasePathAsync();
                    _logger.LogInformation("Archivo Excel encontrado automáticamente: {FilePath}", filePath);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al buscar archivo Excel en BASE_FILE_PATH");
                    throw;
                }
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"El archivo no existe: {filePath}");
            }

            await jobService.UpdateJobProgressAsync(job.id, 20, "Abriendo archivo Excel...");

            using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var ms = new MemoryStream();
            await fileStream.CopyToAsync(ms);
            ms.Position = 0;

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var package = new ExcelPackage(ms);
            var workbook = package.Workbook;

            var worksheet = workbook.Worksheets.FirstOrDefault(ws => ws.Name == job.sheet_name);
            if (worksheet == null)
            {
                throw new InvalidOperationException($"No se encontró la hoja '{job.sheet_name}' en el archivo");
            }

            await jobService.UpdateJobProgressAsync(job.id, 30, "Leyendo encabezados de la fila 1...");

            using var connection = _dbConnectionFactory.CreateConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                var template = await _templateService.GetByIdAsync(job.template_id.Value);
                if (template == null)
                {
                    throw new InvalidOperationException($"Template con ID {job.template_id.Value} no encontrado");
                }

                var fieldMap = new Dictionary<int, MetadataFieldEntity>();
                var detectedHeaders = new List<string>();

                int lastCol = worksheet.Dimension?.End.Column ?? 0;
                if (lastCol == 0)
                {
                    throw new InvalidOperationException("La hoja está vacía");
                }

                await jobService.UpdateJobProgressAsync(job.id, 50, $"Procesando {lastCol} columnas...");

                for (int i = 1; i <= lastCol; i++)
                {
                    var cell = worksheet.Cells[1, i];
                    string fieldName = (cell.Value?.ToString() ?? string.Empty).Trim();

                    if (string.IsNullOrEmpty(fieldName)) continue;

                    detectedHeaders.Add(fieldName);

                    if (!_fieldCache.TryGetValue(fieldName, out var field))
                    {
                        field = await _fieldService.FindOrCreateAsync(fieldName, "string");
                        _fieldCache[fieldName] = field;
                    }

                    fieldMap[i] = field;
                    await _templateFieldService.FindOrCreateAsync(template.id, field.id, i);

                    int progress = 50 + (int)((i / (double)lastCol) * 40);
                    await jobService.UpdateJobProgressAsync(job.id, progress, $"Procesando columna {i}/{lastCol}: {fieldName}");
                }

                // Registrar acción UPDATE en history_actions
                var existingHistory = string.IsNullOrEmpty(template.history_actions) 
                    ? new List<HistoryAction>() 
                    : JsonSerializer.Deserialize<List<HistoryAction>>(template.history_actions) ?? new List<HistoryAction>();

                var updateAction = new HistoryAction
                {
                    action = "UPDATE",
                    timestamp = DateTime.UtcNow,
                    details = new Dictionary<string, object>
                    {
                        { "source", "worker" },
                        { "file_path", job.file_path },
                        { "sheet_name", job.sheet_name },
                        { "headers_count", detectedHeaders.Count },
                        { "headers", detectedHeaders }
                    }
                };

                existingHistory.Add(updateAction);
                string historyActionsJson = JsonSerializer.Serialize(existingHistory);
                await _templateService.UpdateHistoryActionsAsync(template.id, historyActionsJson);

                transaction.Commit();
                await jobService.UpdateJobProgressAsync(job.id, 100, $"Se procesaron {detectedHeaders.Count} encabezados");
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // Process load values job
        public async Task ProcessLoadValuesJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(job.sheet_name))
            {
                throw new ArgumentException("sheet_name es requerido para LOAD_VALUES");
            }

            if (!job.template_id.HasValue)
            {
                throw new ArgumentException("template_id es requerido para LOAD_VALUES");
            }

            await jobService.UpdateJobProgressAsync(job.id, 10, "Obteniendo ruta del archivo Excel...");

            // Si file_path está vacío o no existe, buscar en BASE_FILE_PATH
            string filePath = job.file_path;
            if (string.IsNullOrEmpty(filePath) || (!Path.IsPathRooted(filePath) && !File.Exists(filePath)))
            {
                await jobService.UpdateJobProgressAsync(job.id, 15, "Buscando archivo Excel en BASE_FILE_PATH...");
                try
                {
                    filePath = await _settingsService.FindExcelFileInBasePathAsync();
                    _logger.LogInformation("Archivo Excel encontrado automáticamente: {FilePath}", filePath);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al buscar archivo Excel en BASE_FILE_PATH");
                    throw;
                }
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"El archivo no existe: {filePath}");
            }

            await jobService.UpdateJobProgressAsync(job.id, 20, "Abriendo archivo Excel...");

            using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var ms = new MemoryStream();
            await fileStream.CopyToAsync(ms);
            ms.Position = 0;

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var package = new ExcelPackage(ms);
            var workbook = package.Workbook;

            var worksheet = workbook.Worksheets.FirstOrDefault(ws => ws.Name == job.sheet_name);
            if (worksheet == null)
            {
                throw new InvalidOperationException($"No se encontró la hoja '{job.sheet_name}' en el archivo");
            }

            await jobService.UpdateJobProgressAsync(job.id, 20, "Preparando procesamiento de valores...");

            using var connection = _dbConnectionFactory.CreateConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                var template = await _templateService.GetByIdAsync(job.template_id.Value);
                if (template == null)
                {
                    throw new InvalidOperationException($"Template con ID {job.template_id.Value} no encontrado");
                }

                // Obtener campos del template
                var templateFields = await connection.QueryAsync<MetadataTemplateFieldsEntity>(
                    "SELECT * FROM metadata_template_fields WHERE metadata_template_id = @templateId ORDER BY \"order\"",
                    new { templateId = template.id }, transaction);

                var fieldMap = new Dictionary<int, MetadataFieldEntity>();
                int nomenclatureColumnIndex = -1;

                foreach (var tf in templateFields)
                {
                    var field = await connection.QueryFirstOrDefaultAsync<MetadataFieldEntity>(
                        "SELECT * FROM metadata_fields WHERE id = @id", 
                        new { id = tf.metadata_field_id }, transaction);
                    
                    if (field != null)
                    {
                        fieldMap[tf.order] = field;
                        if (field.name.Equals("NOMENCLATURA", StringComparison.OrdinalIgnoreCase))
                        {
                            nomenclatureColumnIndex = tf.order;
                        }
                    }
                }

                if (nomenclatureColumnIndex == -1)
                {
                    throw new InvalidOperationException("No se encontró la columna 'NOMENCLATURA' en el template");
                }

                int lastRow = worksheet.Dimension?.End.Row ?? 0;
                if (lastRow <= 1)
                {
                    throw new InvalidOperationException("No hay filas de datos para procesar");
                }

                int totalRows = lastRow - 1; // Excluir fila de encabezados
                var batchValues = new List<MetadataValueEntity>();
                const int batchSize = 500;
                int processedRows = 0;

                await jobService.UpdateJobProgressAsync(job.id, 30, $"Procesando {totalRows} filas de datos...");

                for (int rowNum = 2; rowNum <= lastRow; rowNum++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException("Job cancelado");
                    }

                    var nomenclatureCell = worksheet.Cells[rowNum, nomenclatureColumnIndex];
                    string fileName = (nomenclatureCell.Value?.ToString() ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(fileName)) continue;

                    if (!_fileCache.TryGetValue(fileName, out var file))
                    {
                        file = await _fileService.FindOrCreateAsync(fileName);
                        _fileCache[fileName] = file;
                    }

                    // Registrar path de la carpeta si el archivo tiene folder_id
                    if (file.folder_id.HasValue)
                    {
                        await LogFolderPathAsync(connection, transaction, file.folder_id.Value);
                    }

                    foreach (var entry in fieldMap)
                    {
                        int colIndex = entry.Key;
                        var field = entry.Value;
                        var cell = worksheet.Cells[rowNum, colIndex];
                        string cellValue = (cell.Value?.ToString() ?? string.Empty).Trim();

                        batchValues.Add(new MetadataValueEntity
                        {
                            file_id = file.id,
                            field_id = field.id,
                            capture_value = cellValue,
                            capture_by = "system-cts",
                            available = true
                        });

                        if (batchValues.Count >= batchSize)
                        {
                            await InsertValuesBatchAsync(connection, transaction, batchValues);
                            batchValues.Clear();
                        }
                    }

                    processedRows++;
                    if (processedRows % 100 == 0)
                    {
                        int progress = 30 + (int)((processedRows / (double)totalRows) * 60);
                        await jobService.UpdateJobProgressAsync(job.id, progress, 
                            $"Procesadas {processedRows}/{totalRows} filas");
                    }
                }

                if (batchValues.Count > 0)
                {
                    await InsertValuesBatchAsync(connection, transaction, batchValues);
                }

                transaction.Commit();
                await jobService.UpdateJobProgressAsync(job.id, 100, $"Se procesaron {processedRows} filas exitosamente");
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // Process delete and reload job
        public async Task ProcessDeleteAndReloadJobAsync(ProcessJobEntity job, IProcessJobService jobService, CancellationToken cancellationToken)
        {
            await jobService.UpdateJobProgressAsync(job.id, 10, "Iniciando eliminación y recarga...");

            if (!job.template_id.HasValue)
            {
                throw new ArgumentException("template_id es requerido para DELETE_AND_RELOAD");
            }

            using var connection = _dbConnectionFactory.CreateConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                await jobService.UpdateJobProgressAsync(job.id, 20, "Eliminando datos existentes...");

                // Eliminar valores de metadata asociados al template
                await connection.ExecuteAsync(@"
                    DELETE FROM metadata_values 
                    WHERE field_id IN (
                        SELECT metadata_field_id 
                        FROM metadata_template_fields 
                        WHERE metadata_template_id = @templateId
                    )", new { templateId = job.template_id.Value }, transaction);

                // Eliminar campos del template
                await connection.ExecuteAsync(@"
                    DELETE FROM metadata_template_fields 
                    WHERE metadata_template_id = @templateId", 
                    new { templateId = job.template_id.Value }, transaction);

                await jobService.UpdateJobProgressAsync(job.id, 50, "Datos eliminados. Recargando...");

                transaction.Commit();

                // Ahora ejecutar READ_HEADERS y luego LOAD_VALUES
                if (!string.IsNullOrEmpty(job.sheet_name))
                {
                    await ProcessReadHeadersJobAsync(job, jobService, cancellationToken);
                    await ProcessLoadValuesJobAsync(job, jobService, cancellationToken);
                }

                await jobService.UpdateJobProgressAsync(job.id, 100, "Eliminación y recarga completada");
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // Insert values batch
        private async Task InsertValuesBatchAsync(IDbConnection connection, IDbTransaction transaction, IEnumerable<MetadataValueEntity> items)
        {
            string sql = @"INSERT INTO metadata_values (file_id, capture_by, capture_value, field_id, created_at, updated_at, available) 
                           VALUES (@file_id, @capture_by, @capture_value, @field_id, NOW(), NOW(), @available)";
            await connection.ExecuteAsync(sql, items, transaction);
        }

        // Log folder path
        private async Task LogFolderPathAsync(IDbConnection connection, IDbTransaction transaction, int folderId)
        {
            try
            {
                var folder = await connection.QueryFirstOrDefaultAsync<FolderEntity>(
                    "SELECT * FROM folders WHERE id = @folderId",
                    new { folderId },
                    transaction);

                if (folder != null)
                {
                    // Por ahora solo registrar una cadena "ruta_del_archivo"
                    _logger.LogInformation("Carpeta leída - ID: {FolderId}, Path: ruta_del_archivo", folderId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error al leer la carpeta con ID {FolderId}", folderId);
            }
        }
    }
}

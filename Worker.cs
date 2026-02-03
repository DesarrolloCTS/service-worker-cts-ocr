namespace GestorDocumentosWorker;

using GestorDocumentosWorker.Data;
using GestorDocumentosWorker.Services;
using Dapper;
using Microsoft.Extensions.Configuration;
using GestorDocumentosWorker.Services.Ocr;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IDbConnectionFactory _dbConnectionFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;

    public Worker(
        ILogger<Worker> logger, 
        IDbConnectionFactory dbConnectionFactory,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration)
    {
        _logger = logger;
        _dbConnectionFactory = dbConnectionFactory;
        _scopeFactory = scopeFactory;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("🚀 CTS - VISOR - Worker - Starting...");

        //🗂 1.- Connect to the database
        try
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            var result = connection.ExecuteScalar<int>("SELECT 1");

            if (result == 1)
            {
                _logger.LogInformation("✅ Database connected successfully.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error connecting to the database: {ErrorMessage}", ex.Message);
            return;
        }

        int maxConcurrentJobs = _configuration.GetValue<int>("Worker:MaxConcurrentJobs", 3);
        int pollingIntervalSeconds = _configuration.GetValue<int>("Worker:JobPollingIntervalSeconds", 5);
        var pollingInterval = TimeSpan.FromSeconds(pollingIntervalSeconds);

        _logger.LogInformation("🔄 CTS - VISOR - Worker - Configured: MaxConcurrentJobs={MaxJobs}, PollingInterval={Interval}s", 
            maxConcurrentJobs, pollingIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            //🗂 2.- Main loop
            try
            {
                //🗂 3.- Get services
                using var scope = _scopeFactory.CreateScope();
                var processJobService = scope.ServiceProvider.GetRequiredService<IProcessJobService>();
                var documentProcessor = scope.ServiceProvider.GetRequiredService<IDocumentProcessorService>();
         

                var ocrJobService = scope.ServiceProvider.GetRequiredService<OcrJobService>();
                await ocrJobService.RunOnceAsync();


                // Get number of jobs in processing
                int processingCount = await processJobService.GetProcessingJobsCountAsync();
                int availableSlots = maxConcurrentJobs - processingCount;

                if (availableSlots > 0)
                {
                    //🗂 4.- Get pending jobs (limited by available slots)
                    var pendingJobs = await processJobService.GetPendingJobsAsync(availableSlots);

                    if (pendingJobs.Any())
                    {
                        _logger.LogInformation("⌛ CTS - VISOR - Worker - Processing {Count} pending job(s)", pendingJobs.Count);

                        //🗂 5.- Process jobs in parallel (up to the concurrency limit)
                        var tasks = pendingJobs.Select(job => ProcessJobAsync(job, documentProcessor, processJobService, stoppingToken));
                        await Task.WhenAll(tasks);
                    }
                }
                else
                {
                    _logger.LogDebug("🔄 CTS - VISOR - Worker - Concurrency limit reached ({MaxJobs} jobs in processing)", maxConcurrentJobs);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en el ciclo principal del worker");
            }

            //🗂 6.- Wait before the next iteration
            await Task.Delay(pollingInterval, stoppingToken);
        }
        _logger.LogInformation("🏁 CTS - VISOR - Worker - Stopped.");
    }

    private async Task ProcessJobAsync(
        Entities.ProcessJobEntity job,
        IDocumentProcessorService documentProcessor,
        IProcessJobService processJobService,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Procesando job ID={JobId}, Tipo={JobType}, Archivo={FilePath}", 
            job.id, job.job_type, job.file_path);

        try
        {
            await processJobService.UpdateJobProgressAsync(job.id, 10, "Iniciando procesamiento...");

            switch (job.job_type)
            {
                case "READ_SHEETS":
                    // Process read sheets job
                    await documentProcessor.ProcessReadSheetsJobAsync(job, processJobService, cancellationToken);
                    break;
                case "READ_HEADERS":
                    // Process read headers job
                    await documentProcessor.ProcessReadHeadersJobAsync(job, processJobService, cancellationToken);
                    break;
                case "LOAD_VALUES":
                    // Process load values job
                    await documentProcessor.ProcessLoadValuesJobAsync(job, processJobService, cancellationToken);
                    break;
                case "DELETE_AND_RELOAD":
                    // Process delete and reload job
                    await documentProcessor.ProcessDeleteAndReloadJobAsync(job, processJobService, cancellationToken);
                    break;
                
                default:
                    // Job type unknown
                    throw new InvalidOperationException($"Tipo de job desconocido: {job.job_type}");
            }

            await processJobService.CompleteJobAsync(job.id);
            _logger.LogInformation("Job ID={JobId} completado exitosamente", job.id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al procesar job ID={JobId}", job.id);
            await processJobService.CompleteJobAsync(job.id, ex.Message);
        }
    }
}

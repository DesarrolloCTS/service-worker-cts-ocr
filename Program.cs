using GestorDocumentosWorker;
using GestorDocumentosWorker.Data;
using GestorDocumentosWorker.Services;
using GestorDocumentosWorker.Repositories;
using GestorDocumentosWorker.Services.Ocr;
using Elastic.Clients.Elasticsearch;
using GestorDocumentosWorker.Services.Search;

//tesseract


// Create the host builder.
var builder = Host.CreateApplicationBuilder(args);

// Add services to the container.
builder.Services.AddSingleton<IDbConnectionFactory, DbConnectionFactory>();
builder.Services.AddScoped<IMetadataFieldService, MetadataFieldService>();
builder.Services.AddScoped<IMetadataValueService, MetadataValueService>();
builder.Services.AddScoped<IMetadataTemplateService, MetadataTemplateService>();
builder.Services.AddScoped<IMetadataTemplateFieldService, MetadataTemplateFieldService>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<IDocumentProcessorService, DocumentProcessorService>();
builder.Services.AddScoped<IProcessJobService, ProcessJobService>();
builder.Services.AddScoped<ISettingsService, SettingsService>();


// OCR
builder.Services.AddScoped<IFileRepository, FileRepository>();
builder.Services.AddScoped<OcrJobService>();

builder.Services.AddScoped<PdfImageService>();
builder.Services.AddScoped<TesseractService>();
builder.Services.AddScoped<IOcrService, TesseractService>();
builder.Services.AddScoped<IElasticIndexService, ElasticIndexService>();

builder.Services.AddSingleton(sp =>
{
    var settings = new ElasticsearchClientSettings(
        new Uri("http://localhost:9200")
    );

    return new ElasticsearchClient(settings);
});

//Add hosted services to the container.
builder.Services.AddHostedService<Worker>();

//Build the host.
var host = builder.Build();
host.Run();
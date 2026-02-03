using System.Text.Json;
using GestorDocumentosWorker.Entities;
using GestorDocumentosWorker.Repositories;
using GestorDocumentosWorker.Services.Ocr;
using GestorDocumentosWorker.Services.Search;

namespace GestorDocumentosWorker.Services.Ocr
{
    public class OcrJobService
    {
        private readonly IOcrService _ocr;
        private readonly PdfImageService _pdf;
        private readonly IFileRepository _repo;
        private readonly IElasticIndexService _elastic;

        public OcrJobService(
            IOcrService ocr,
            PdfImageService pdf,
            IFileRepository repo,
            IElasticIndexService elastic)
        {
            _ocr = ocr;
            _pdf = pdf;
            _repo = repo;
            _elastic = elastic;
        }

        public async Task RunOnceAsync()
        {
            // 1️⃣ Tomar archivo pendiente de la base
            var file = await _repo.ClaimNextPendingOcrAsync();
            if (file == null) return;

            var ocr = file.OcrObject ?? new OcrActionResult();
            ocr.attempts++;
            ocr.status = "processing";
            ocr.startedAt = DateTime.UtcNow;

            await _repo.UpdateOcrAsync(file.id, ocr);

            try
            {
                // 2️⃣ Borrar OCR previo en Elastic si existe
                await _elastic.DeleteDocumentAsync(file.id);

                // 3️⃣ Convertir PDF a imágenes
                var images = await _pdf.PdfToImagesAsync(file.path);
                ocr.pages = images.Count;
                ocr.indexedPages = 0;

                int pageNumber = 1;

                foreach (var image in images)
                {
                    // 4️⃣ Procesar cada imagen con Tesseract
                    var text = await _ocr.RunOnImageAsync(image);

                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        // 5️⃣ Indexar página en Elasticsearch
                        await _elastic.IndexPageAsync(file.id, pageNumber, text);
                        ocr.indexedPages++;
                    }

                    // 6️⃣ Limpiar archivo temporal
                    File.Delete(image);
                    pageNumber++;
                }

                ocr.status = "done";
            }
            catch (Exception ex)
            {
                ocr.status = "error";
                ocr.lastError = ex.GetType().Name;
                ocr.errorMessage = ex.Message;
            }
            finally
            {
                ocr.finishedAt = DateTime.UtcNow;
                await _repo.UpdateOcrAsync(file.id, ocr);
            }
        }
    }
}

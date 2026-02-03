using GestorDocumentosWorker.Services.Ocr;
using GestorDocumentosWorker.Entities;

namespace GestorDocumentosWorker.Repositories
{
    public interface IFileRepository
    {
        // Tomar el siguiente archivo pendiente de OCR
        Task<FileEntity?> ClaimNextPendingOcrAsync();

        // Actualizar el objeto OCR (status, páginas, errores, etc.)
        Task<bool> UpdateOcrAsync(int fileId, OcrActionResult ocr);
    }
}

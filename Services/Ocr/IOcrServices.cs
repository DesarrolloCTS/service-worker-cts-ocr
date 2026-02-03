
using System.Threading.Tasks;

namespace GestorDocumentosWorker.Services.Ocr
{
    public interface IOcrService
    {
        Task<string> RunOnImageAsync(string imagePath);
        
    }
}

using System.Threading.Tasks;
using GestorDocumentosWorker.Services.Search;

namespace GestorDocumentosWorker.Services.Ocr
{
    public interface IElasticOcrIndexer
    {
        Task IndexPageAsync(DocumentPageElastic page);
        Task DeleteByFileAsync(int fileId);
    }
}

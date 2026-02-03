using GestorDocumentosWorker.Services.Ocr;
namespace GestorDocumentosWorker.Services.Search
{
  public interface IElasticOcrIndexer
  {
    Task IndexPageAsync(DocumentPageElastic page);
    Task DeleteByFileAsync(int fileId);
  }
}

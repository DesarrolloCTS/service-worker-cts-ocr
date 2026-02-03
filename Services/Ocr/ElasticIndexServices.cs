using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.QueryDsl;
using GestorDocumentosWorker.Services.Ocr;

namespace GestorDocumentosWorker.Services.Search
{
    public interface IElasticIndexService
    {
        Task IndexPageAsync(int fileId, int pageNumber, string text);
        Task DeleteDocumentAsync(int fileId);
    }

    public class ElasticIndexService : IElasticIndexService
    {
        private const string IndexName = "documents_ocr_pages";
        private readonly ElasticsearchClient _client;

        public ElasticIndexService(ElasticsearchClient client)
        {
            _client = client;
        }

        public async Task IndexPageAsync(int fileId, int pageNumber, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            var doc = new DocumentPageElastic
            {
                file_id = fileId,
                page = pageNumber,
                text = text,
                indexed_at = DateTime.UtcNow
            };

            await _client.IndexAsync(doc, i => i
                .Index(IndexName)
            );
        }

        public async Task DeleteDocumentAsync(int fileId)
        {
            var request = new DeleteByQueryRequest(IndexName)
            {
                Query = new TermQuery
                {
                    Field = "file_id",
                    Value = fileId
                }
            };

            await _client.DeleteByQueryAsync(request);
        }
    }
}

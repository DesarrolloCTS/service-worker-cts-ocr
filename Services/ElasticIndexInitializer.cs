using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Mapping;

namespace GestorDocumentosWorker.Services.Search
{
    public class ElasticIndexInitializer
    {
        private readonly ElasticsearchClient _client;

        public ElasticIndexInitializer(ElasticsearchClient client)
        {
            _client = client;
        }

        public async Task EnsureOcrIndexAsync()
        {
            const string indexName = "documents_ocr_pages";

            var exists = await _client.Indices.ExistsAsync(indexName);
            if (exists.Exists) return;

            await _client.Indices.CreateAsync(indexName, c => c
                .Mappings(m => m
                    .Properties(new Properties
                    {
                        {
                            "file_id",
                            new IntegerNumberProperty()
                        },
                        {
                            "page",
                            new IntegerNumberProperty()
                        },
                        {
                            "text",
                            new TextProperty
                            {
                                Analyzer = "standard"
                            }
                        }
                    })
                )
            );
        }
    }
}

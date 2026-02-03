using System.Data;
using System.Text.Json;
using Dapper;
using GestorDocumentosWorker.Data;
using GestorDocumentosWorker.Entities;
using GestorDocumentosWorker.Services.Ocr;

namespace GestorDocumentosWorker.Repositories
{
    public class FileRepository : IFileRepository
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public FileRepository(IDbConnectionFactory dbConnectionFactory)
        {
            _dbConnectionFactory = dbConnectionFactory;
        }

        public async Task<FileEntity?> ClaimNextPendingOcrAsync()
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            connection.Open();

            using var transaction = connection.BeginTransaction();

            var file = await connection.QueryFirstOrDefaultAsync<FileEntity>(@"
                SELECT *
                FROM files
                WHERE ocr->>'status' = 'pending'
                ORDER BY created_at ASC
                LIMIT 1
                FOR UPDATE SKIP LOCKED
            ", transaction: transaction);

            if (file == null)
            {
                transaction.Rollback();
                return null;
            }

            transaction.Commit();
            return file;
        }

        public async Task<bool> UpdateOcrAsync(int fileId, OcrActionResult ocr)
        {
            using var connection = _dbConnectionFactory.CreateConnection();

            var rows = await connection.ExecuteAsync(@"
                UPDATE files
                SET ocr = @ocr::jsonb,
                    updated_at = NOW()
                WHERE id = @fileId
            ", new
            {
                fileId,
                ocr = JsonSerializer.Serialize(ocr)
            });

            return rows > 0;
        }

      
    }
}

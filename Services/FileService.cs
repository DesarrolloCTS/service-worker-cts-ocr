using System.Data;
using Dapper;
using GestorDocumentosWorker.Data;
using GestorDocumentosWorker.Entities;

namespace GestorDocumentosWorker.Services
{
    public interface IFileService
    {
        Task<FileEntity?> GetByNameAsync(string name);
        Task<int> CreateAsync(FileEntity file);
        Task<bool> UpdateAsync(FileEntity file);
        Task<FileEntity> FindOrCreateAsync(string name);
    }

    public class FileService : IFileService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public FileService(IDbConnectionFactory dbConnectionFactory)
        {
            _dbConnectionFactory = dbConnectionFactory;
        }

        public async Task<FileEntity?> GetByNameAsync(string name)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<FileEntity>(
                "SELECT * FROM files WHERE name = @name", new { name });
        }

        public async Task<int> CreateAsync(FileEntity file)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"INSERT INTO files (name, editable, path, size, index_order, ocr, folder_id, created_at, updated_at, available) 
                           VALUES (@name, @editable, @path, @size, @index_order, @ocr::jsonb, @folder_id, NOW(), NOW(), @available) 
                           RETURNING id";
            return await connection.ExecuteScalarAsync<int>(sql, file);
        }

        public async Task<bool> UpdateAsync(FileEntity file)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"UPDATE files 
                           SET name = @name, editable = @editable, path = @path, size = @size, 
                               index_order = @index_order, ocr = @ocr::jsonb, folder_id = @folder_id, updated_at = NOW() 
                           WHERE id = @id";
            int rows = await connection.ExecuteAsync(sql, file);
            return rows > 0;
        }

        public async Task<FileEntity> FindOrCreateAsync(string name)
        {
            var existing = await GetByNameAsync(name);
            if (existing != null) return existing;

            var newFile = new FileEntity
            {
                name = name,
                editable = false,
                path = "/",
                size = 0,
                ocr = "{\"saved\": false, \"applied\": false}",
                folder_id = null
            };
            newFile.id = await CreateAsync(newFile);
            return newFile;
        }
    }
}

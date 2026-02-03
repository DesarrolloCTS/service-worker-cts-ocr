using System.Data;
using Dapper;
using GestorDocumentosWorker.Data;
using GestorDocumentosWorker.Entities;

namespace GestorDocumentosWorker.Services
{
    public interface IMetadataFieldService
    {
        Task<MetadataFieldEntity?> GetByNameAsync(string name);
        Task<int> CreateAsync(MetadataFieldEntity field);
        Task<bool> UpdateAsync(MetadataFieldEntity field);
        Task<bool> HardDeleteAsync(int id);
        Task<MetadataFieldEntity> FindOrCreateAsync(string name, string dataType);
    }

    public class MetadataFieldService : IMetadataFieldService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public MetadataFieldService(IDbConnectionFactory dbConnectionFactory)
        {
            _dbConnectionFactory = dbConnectionFactory;
        }

        public async Task<MetadataFieldEntity?> GetByNameAsync(string name)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<MetadataFieldEntity>(
                "SELECT * FROM metadata_fields WHERE name = @name", new { name });
        }

        public async Task<int> CreateAsync(MetadataFieldEntity field)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"INSERT INTO metadata_fields (name, editable, data_type, created_at, updated_at, available) 
                           VALUES (@name, @editable, @data_type, NOW(), NOW(), @available) 
                           RETURNING id";
            return await connection.ExecuteScalarAsync<int>(sql, field);
        }

        public async Task<bool> UpdateAsync(MetadataFieldEntity field)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"UPDATE metadata_fields 
                           SET name = @name, editable = @editable, data_type = @data_type, updated_at = NOW() 
                           WHERE id = @id";
            int rows = await connection.ExecuteAsync(sql, field);
            return rows > 0;
        }

        public async Task<bool> HardDeleteAsync(int id)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            int rows = await connection.ExecuteAsync("DELETE FROM metadata_fields WHERE id = @id", new { id });
            return rows > 0;
        }

        public async Task<MetadataFieldEntity> FindOrCreateAsync(string name, string dataType)
        {
            var existing = await GetByNameAsync(name);
            if (existing != null) return existing;

            var newField = new MetadataFieldEntity { name = name, data_type = dataType };
            newField.id = await CreateAsync(newField);
            return newField;
        }
    }

    public interface IMetadataValueService
    {
        Task<int> CreateAsync(MetadataValueEntity value);
        Task<bool> UpdateAsync(MetadataValueEntity value);
        Task<bool> HardDeleteAsync(int id);
        // FindOrCreate for values usually depends on file_id and field_id
        Task<MetadataValueEntity> FindOrCreateAsync(int fileId, int fieldId, string captureValue, string captureBy);
    }

    public class MetadataValueService : IMetadataValueService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public MetadataValueService(IDbConnectionFactory dbConnectionFactory)
        {
            _dbConnectionFactory = dbConnectionFactory;
        }

        public async Task<int> CreateAsync(MetadataValueEntity value)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"INSERT INTO metadata_values (file_id, capture_by, capture_value, field_id, created_at, updated_at, available) 
                           VALUES (@file_id, @capture_by, @capture_value, @field_id, NOW(), NOW(), @available) 
                           RETURNING id";
            return await connection.ExecuteScalarAsync<int>(sql, value);
        }

        public async Task<bool> UpdateAsync(MetadataValueEntity value)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"UPDATE metadata_values 
                           SET capture_by = @capture_by, capture_value = @capture_value, updated_at = NOW() 
                           WHERE id = @id";
            int rows = await connection.ExecuteAsync(sql, value);
            return rows > 0;
        }

        public async Task<bool> HardDeleteAsync(int id)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            int rows = await connection.ExecuteAsync("DELETE FROM metadata_values WHERE id = @id", new { id });
            return rows > 0;
        }

        public async Task<MetadataValueEntity> FindOrCreateAsync(int fileId, int fieldId, string captureValue, string captureBy)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            var existing = await connection.QueryFirstOrDefaultAsync<MetadataValueEntity>(
                "SELECT * FROM metadata_values WHERE file_id = @fileId AND field_id = @fieldId", 
                new { fileId, fieldId });

            if (existing != null)
            {
                if (existing.capture_value != captureValue)
                {
                    existing.capture_value = captureValue;
                    existing.capture_by = captureBy;
                    await UpdateAsync(existing);
                }
                return existing;
            }

            var newValue = new MetadataValueEntity 
            { 
                file_id = fileId, 
                field_id = fieldId, 
                capture_value = captureValue, 
                capture_by = captureBy 
            };
            newValue.id = await CreateAsync(newValue);
            return newValue;
        }
    }

    // Similar structure for Templates if needed...
    public interface IMetadataTemplateService
    {
        Task<MetadataTemplateEntity?> GetByNameAsync(string name);
        Task<MetadataTemplateEntity?> GetByIdAsync(int id);
        Task<int> CreateAsync(MetadataTemplateEntity template);
        Task<bool> HardDeleteAsync(int id);
        Task<MetadataTemplateEntity> FindOrCreateAsync(string name, string description);
        Task<bool> UpdateHistoryActionsAsync(int templateId, string historyActionsJson);
    }

    public class MetadataTemplateService : IMetadataTemplateService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public MetadataTemplateService(IDbConnectionFactory dbConnectionFactory) { _dbConnectionFactory = dbConnectionFactory; }

        public async Task<MetadataTemplateEntity?> GetByNameAsync(string name)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<MetadataTemplateEntity>(
                "SELECT * FROM metadata_templates WHERE name = @name", new { name });
        }

        public async Task<MetadataTemplateEntity?> GetByIdAsync(int id)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<MetadataTemplateEntity>(
                "SELECT * FROM metadata_templates WHERE id = @id", new { id });
        }

        public async Task<int> CreateAsync(MetadataTemplateEntity template)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"INSERT INTO metadata_templates (name, editable, description, history_actions, created_at, updated_at, available) 
                           VALUES (@name, @editable, @description, @history_actions::jsonb, NOW(), NOW(), @available) 
                           RETURNING id";
            return await connection.ExecuteScalarAsync<int>(sql, template);
        }

        public async Task<bool> HardDeleteAsync(int id)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.ExecuteAsync("DELETE FROM metadata_templates WHERE id = @id", new { id }) > 0;
        }

        public async Task<MetadataTemplateEntity> FindOrCreateAsync(string name, string description)
        {
            var existing = await GetByNameAsync(name);
            if (existing != null) return existing;
            var newTemplate = new MetadataTemplateEntity { name = name, description = description };
            newTemplate.id = await CreateAsync(newTemplate);
            return newTemplate;
        }

        public async Task<bool> UpdateHistoryActionsAsync(int templateId, string historyActionsJson)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"
                UPDATE metadata_templates 
                SET history_actions = @historyActionsJson::jsonb,
                    updated_at = NOW()
                WHERE id = @templateId";
            int rows = await connection.ExecuteAsync(sql, new { templateId, historyActionsJson });
            return rows > 0;
        }
    }

    public interface IMetadataTemplateFieldService
    {
        Task<int> CreateAsync(MetadataTemplateFieldsEntity templateField);
        Task<bool> HardDeleteAsync(int id);
        Task<MetadataTemplateFieldsEntity> FindOrCreateAsync(int templateId, int fieldId, int order);
    }

    public class MetadataTemplateFieldService : IMetadataTemplateFieldService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public MetadataTemplateFieldService(IDbConnectionFactory dbConnectionFactory) { _dbConnectionFactory = dbConnectionFactory; }

        public async Task<int> CreateAsync(MetadataTemplateFieldsEntity templateField)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"INSERT INTO metadata_template_fields (metadata_template_id, metadata_field_id, ""order"", created_at, updated_at, available) 
                           VALUES (@metadata_template_id, @metadata_field_id, @order, NOW(), NOW(), @available) 
                           RETURNING id";
            return await connection.ExecuteScalarAsync<int>(sql, templateField);
        }

        public async Task<bool> HardDeleteAsync(int id)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.ExecuteAsync("DELETE FROM metadata_template_fields WHERE id = @id", new { id }) > 0;
        }

        public async Task<MetadataTemplateFieldsEntity> FindOrCreateAsync(int templateId, int fieldId, int order)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            var existing = await connection.QueryFirstOrDefaultAsync<MetadataTemplateFieldsEntity>(
                "SELECT * FROM metadata_template_fields WHERE metadata_template_id = @templateId AND metadata_field_id = @fieldId", 
                new { templateId, fieldId });

            if (existing != null) return existing;

            var newRel = new MetadataTemplateFieldsEntity 
            { 
                metadata_template_id = templateId, 
                metadata_field_id = fieldId, 
                order = order 
            };
            newRel.id = await CreateAsync(newRel);
            return newRel;
        }
    }
}

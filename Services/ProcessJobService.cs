using System.Data;
using Dapper;
using GestorDocumentosWorker.Data;
using GestorDocumentosWorker.Entities;

namespace GestorDocumentosWorker.Services
{
    public interface IProcessJobService
    {
        Task<List<ProcessJobEntity>> GetPendingJobsAsync(int limit);
        Task<ProcessJobEntity?> GetByIdAsync(int id);
        Task<bool> MarkJobAsProcessingAsync(int jobId);
        Task<bool> UpdateJobProgressAsync(int jobId, int progress, string? progressMessage);
        Task<bool> CompleteJobAsync(int jobId, string? errorMessage = null);
        Task<bool> CancelJobAsync(int jobId);
        Task<int> GetProcessingJobsCountAsync();
    }

    public class ProcessJobService : IProcessJobService
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;

        public ProcessJobService(IDbConnectionFactory dbConnectionFactory)
        {
            _dbConnectionFactory = dbConnectionFactory;
        }

        // Get pending jobs with limit
        public async Task<List<ProcessJobEntity>> GetPendingJobsAsync(int limit)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction();

            try
            {
                // Usar FOR UPDATE SKIP LOCKED para evitar que múltiples workers procesen el mismo job
                string sql = @"
                    SELECT * FROM process_jobs 
                    WHERE status = 'PENDING'::process_jobs_status_enum 
                      AND available = true
                    ORDER BY created_at ASC 
                    LIMIT @limit
                    FOR UPDATE SKIP LOCKED";

                var jobs = (await connection.QueryAsync<ProcessJobEntity>(sql, new { limit }, transaction))
                    .ToList();

                // Marcar jobs como PROCESSING inmediatamente para evitar duplicados
                if (jobs.Any())
                {
                    var jobIds = jobs.Select(j => j.id).ToList();
                    string updateSql = @"
                        UPDATE process_jobs 
                        SET status = 'PROCESSING'::process_jobs_status_enum, 
                            started_at = NOW(),
                            updated_at = NOW()
                        WHERE id = ANY(@jobIds)";
                    await connection.ExecuteAsync(updateSql, new { jobIds = jobIds.ToArray() }, transaction);
                }

                transaction.Commit();
                return jobs;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        // Get job by id
        public async Task<ProcessJobEntity?> GetByIdAsync(int id)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.QueryFirstOrDefaultAsync<ProcessJobEntity>(
                "SELECT * FROM process_jobs WHERE id = @id", new { id });
        }

        // Mark job as processing
        public async Task<bool> MarkJobAsProcessingAsync(int jobId)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"
                UPDATE process_jobs 
                SET status = 'PROCESSING'::process_jobs_status_enum, 
                    started_at = NOW(),
                    updated_at = NOW()
                WHERE id = @jobId AND status = 'PENDING'::process_jobs_status_enum";
            int rows = await connection.ExecuteAsync(sql, new { jobId });
            return rows > 0;
        }

        // Update job progress
        public async Task<bool> UpdateJobProgressAsync(int jobId, int progress, string? progressMessage)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"
                UPDATE process_jobs 
                SET progress = @progress, 
                    progress_message = @progressMessage,
                    updated_at = NOW()
                WHERE id = @jobId";
            int rows = await connection.ExecuteAsync(sql, new { jobId, progress, progressMessage });
            return rows > 0;
        }

        // Complete job
        public async Task<bool> CompleteJobAsync(int jobId, string? errorMessage = null)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string statusValue = string.IsNullOrEmpty(errorMessage) ? "COMPLETED" : "FAILED";
            string sql = @"
                UPDATE process_jobs 
                SET status = CAST(@statusValue AS process_jobs_status_enum), 
                    error_message = @errorMessage,
                    completed_at = NOW(),
                    progress = CASE WHEN @statusValue = 'COMPLETED' THEN 100 ELSE progress END,
                    updated_atR = NOW()
                WHERE id = @jobId";
            int rows = await connection.ExecuteAsync(sql, new { jobId, statusValue, errorMessage });
            return rows > 0;
        }

        // Cancel job
        public async Task<bool> CancelJobAsync(int jobId)
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            string sql = @"
                UPDATE process_jobs 
                SET status = 'CANCELLED'::process_jobs_status_enum,
                    completed_at = NOW(),
                    updated_at = NOW()
                WHERE id = @jobId AND status IN ('PENDING'::process_jobs_status_enum, 'PROCESSING'::process_jobs_status_enum)";
            int rows = await connection.ExecuteAsync(sql, new { jobId });
            return rows > 0;
        }

        // Get processing jobs count
        public async Task<int> GetProcessingJobsCountAsync()
        {
            using var connection = _dbConnectionFactory.CreateConnection();
            return await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM process_jobs WHERE status = 'PROCESSING'::process_jobs_status_enum AND available = true");
        }
    }
}

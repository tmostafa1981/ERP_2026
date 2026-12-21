using System;

namespace ERP.LoadTesting.Models
{
    public enum ExecutionMode
    {
        HttpApi = 1,
        DirectSqlStoredProcedure = 2
    }

    public class LoadTestConfig
    {
        public ExecutionMode Mode { get; set; } = ExecutionMode.DirectSqlStoredProcedure;

        // HTTP API Configuration (تطبيق ERP.Web الفعلي)
        public string ApiBaseUrl { get; set; } = "https://localhost:7148";
        public string ApiEndpoint { get; set; } = "/Documents/Create";

        // SQL Server Configuration (يُضبط عبر متغير البيئة ERP_LOADTEST_SQL_CONNECTION فقط - يمنع كتابة كلمات مرور في الكود)
        public string SqlConnectionString { get; set; } =
            Environment.GetEnvironmentVariable("ERP_LOADTEST_SQL_CONNECTION") ?? string.Empty;

        // NBomber Concurrency Load Settings
        public int ConcurrencyRate { get; set; } = 50;       // 50 requests per second / 50 concurrent copies
        public int DurationSeconds { get; set; } = 30;       // Test duration in seconds
        public int WarmUpDurationSeconds { get; set; } = 5;  // Warmup duration in seconds

        // Multi-Tenant / Multi-Branch Configuration
        public int MinBranchId { get; set; } = 1;
        public int MaxBranchId { get; set; } = 42;
    }
}

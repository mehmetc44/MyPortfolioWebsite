using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Server.Data;

namespace Server.Health
{
    public class SupabaseHealthCheck : IHealthCheck
    {
        private const string IeltsBotPingUrl = "https://ielts-bot-z27m.onrender.com";

        private readonly AppDbContext _dbContext;
        private readonly HttpClient _httpClient;
        private readonly string _supabaseUrl;

        public SupabaseHealthCheck(AppDbContext dbContext, HttpClient httpClient, IConfiguration configuration)
        {
            _dbContext = dbContext;
            _httpClient = httpClient;
            _supabaseUrl = Environment.GetEnvironmentVariable("SUPABASE_URL") 
                           ?? configuration["SUPABASE_URL"] 
                           ?? configuration["Supabase:Url"] 
                           ?? "";
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                // 1. Ping Supabase PostgreSQL Database via EF Core query
                var dbTask = _dbContext.Database.CanConnectAsync(cancellationToken);

                // 2. Ping Supabase Storage REST API endpoint to keep project active
                var storageTask = PingSupabaseStorageAsync(cancellationToken);

                // 3. Ping external IELTS bot service to keep Render instance awake
                var ieltsBotTask = PingIeltsBotAsync(cancellationToken);

                await Task.WhenAll(dbTask, storageTask, ieltsBotTask);

                bool canConnectDb = await dbTask;
                bool canConnectStorage = await storageTask;
                string ieltsBotPingStatus = await ieltsBotTask;

                var data = new Dictionary<string, object>
                {
                    ["ieltsBotPingStatus"] = ieltsBotPingStatus
                };

                if (canConnectDb && canConnectStorage)
                {
                    return HealthCheckResult.Healthy("Supabase Database and Storage services are active.", data);
                }
                else if (canConnectDb)
                {
                    return HealthCheckResult.Degraded("Supabase Database is healthy, Storage ping pending.", data: data);
                }

                return HealthCheckResult.Unhealthy("Failed to ping Supabase services.", data: data);
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy($"Supabase health check error: {ex.Message}");
            }
        }

        private async Task<bool> PingSupabaseStorageAsync(CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(_supabaseUrl))
            {
                return true;
            }

            try
            {
                var healthUrl = $"{_supabaseUrl.TrimEnd('/')}/storage/v1/health";
                using var request = new HttpRequestMessage(HttpMethod.Get, healthUrl);
                using var response = await _httpClient.SendAsync(request, cancellationToken);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        private async Task<string> PingIeltsBotAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

                using var request = new HttpRequestMessage(HttpMethod.Get, IeltsBotPingUrl);
                using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
                return $"{(int)response.StatusCode} {response.ReasonPhrase}".Trim();
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return "Timeout";
            }
            catch (Exception ex)
            {
                return $"Error: {ex.Message}";
            }
        }
    }
}

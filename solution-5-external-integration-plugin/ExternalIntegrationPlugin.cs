// ============================================================================
// SOLUTION 5: External Integration Plugin
// ============================================================================
// Organization:   Halyse Technologies
// Author:         Mohammed Anees (Senior D365 Architect)
// Version:        1.0.0
// Platform:       Microsoft Dataverse / Dynamics 365 (v9.x+)
//
// BUSINESS REQUIREMENT:
// When key records (Accounts, Orders) are created or updated in Dataverse,
// the data must be pushed to an external ERP system (e.g., SAP, NetSuite,
// Business Central) via a REST API. This must happen automatically, reliably,
// and with full retry logic and error logging.
//
// THIS PLUGIN:
//   1. Triggers on Create/Update of configured entities (Post-Operation)
//   2. Builds a structured JSON payload from the Dataverse record
//   3. Calls an external REST API (Azure Function acting as ERP gateway)
//   4. Handles HTTP retries with exponential backoff
//   5. Logs all integration calls to new_integrationlog entity
//   6. On failure: logs error, optionally blocks save (configurable)
//   7. Reads endpoint URL and API key from SecureConfig (encrypted in PRT)
//
// PLUGIN REGISTRATION:
//   Entity:  account
//   Message: Create, Update
//   Stage:   Post-Operation (40)  ← MUST be post — record must exist first
//   Mode:    Synchronous (can switch to Async for non-critical integrations)
//   Unsecure Config: entity=account;blockonfailure=false;timeout=30
//   Secure Config:   endpoint=https://erp-gw.azure.com/api/sync;apikey=Bearer abc123
//
// IMPORTANT NOTES ON HTTP IN PLUGINS:
//   - Plugins in Sandbox isolation CAN make outbound HTTP calls
//   - Use System.Net.Http.HttpClient (available in Sandbox)
//   - Timeout is critical — default is 2 minutes in Dataverse sandbox
//   - Keep total timeout well under 2 minutes to avoid plugin timeout errors
//   - Do NOT use static HttpClient in plugins (no proper lifecycle in sandbox)
// ============================================================================

using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins
{
    /// <summary>
    /// Pushes Dataverse record changes to an external ERP system via HTTP REST API.
    /// Configurable per entity via unsecure/secure plugin configuration.
    /// </summary>
    public class ExternalIntegrationPlugin : PluginBase
    {
        // Allow depth 2 — may be triggered by other plugins
        protected override int MaxDepth => 2;

        // ── Constructors ────────────────────────────────────────────────────
        public ExternalIntegrationPlugin()
            : base(typeof(ExternalIntegrationPlugin)) { }

        public ExternalIntegrationPlugin(string unsecure, string secure)
            : base(typeof(ExternalIntegrationPlugin), unsecure, secure) { }

        // ── Core Logic ───────────────────────────────────────────────────────
        protected override void ExecutePlugin(PluginContext context)
        {
            // ── Parse configuration ────────────────────────────────────────
            var config          = new SecureConfigHelper(context.UnsecureConfig, context.SecureConfig);
            var endpoint        = config.GetSecure("endpoint");
            var apiKey          = config.GetSecure("apikey");
            var blockOnFailure  = config.GetBool("blockonfailure", false);
            var timeoutSeconds  = config.GetInt("timeout", 20);
            var entityName      = config.GetUnsecure("entity", context.EntityName);

            if (string.IsNullOrWhiteSpace(endpoint))
            {
                context.Trace("No endpoint configured in secureConfig. " +
                    "Set: endpoint=https://your-endpoint.com/api/sync");
                return;
            }

            // ── Get the record data ────────────────────────────────────────
            var target    = context.GetTarget();
            var recordId  = context.RecordId;

            if (target == null && recordId == Guid.Empty)
            {
                context.Trace("No target entity and no record ID — aborting.");
                return;
            }

            // Retrieve the full record to build a complete payload
            // (Target only contains changed fields on Update)
            var fullRecord = RetrieveFullRecord(context, entityName, recordId);
            if (fullRecord == null)
            {
                context.Trace("Could not retrieve full record — aborting integration.");
                return;
            }

            // ── Build payload ──────────────────────────────────────────────
            var payload = IntegrationPayloadBuilder.Build(
                context, fullRecord, entityName);

            context.Trace("Integration payload built. Entity: {0}, RecordId: {1}",
                entityName, recordId);

            // ── Call external API ──────────────────────────────────────────
            var (success, responseBody, statusCode) = CallExternalApiAsync(
                context, endpoint, apiKey, payload, timeoutSeconds)
                .GetAwaiter().GetResult();

            // ── Log integration attempt ────────────────────────────────────
            LogIntegrationAttempt(context, entityName, recordId,
                payload, success, responseBody, statusCode);

            // ── Handle failure ─────────────────────────────────────────────
            if (!success)
            {
                context.Trace("Integration call FAILED. Status: {0}, Response: {1}",
                    statusCode, responseBody);

                if (blockOnFailure)
                {
                    context.Block(
                        $"Record save blocked: ERP synchronization failed (HTTP {statusCode}). " +
                        $"Please contact your system administrator. " +
                        $"Error: {TruncateForUser(responseBody, 200)}"
                    );
                }
                // If blockOnFailure=false, just log and continue
            }
            else
            {
                context.Trace("Integration call SUCCEEDED. Status: {0}", statusCode);

                // Stamp the last sync time on the record
                StampSyncTime(context, entityName, recordId, responseBody);
            }
        }

        // ── Full Record Retrieval ─────────────────────────────────────────────

        private Entity RetrieveFullRecord(PluginContext context,
            string entityName, Guid recordId)
        {
            try
            {
                // Retrieve all columns for integration payload
                return context.AdminService.Retrieve(
                    entityName, recordId, new ColumnSet(true));
            }
            catch (Exception ex)
            {
                context.Trace("Failed to retrieve full record: {0}", ex.Message);
                return null;
            }
        }

        // ── External API Call with Retry ──────────────────────────────────────

        /// <summary>
        /// Calls the external REST API with retry logic (max 3 attempts).
        /// Uses exponential backoff: 1s → 2s → 4s between retries.
        /// </summary>
        private async Task<(bool Success, string Body, int StatusCode)> CallExternalApiAsync(
            PluginContext context,
            string endpoint,
            string apiKey,
            string jsonPayload,
            int timeoutSeconds)
        {
            var maxRetries = 3;
            var lastStatus = 0;
            var lastBody   = string.Empty;

            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                context.Trace("HTTP attempt {0}/{1} → {2}", attempt, maxRetries, endpoint);

                try
                {
                    using var httpClient = new HttpClient
                    {
                        Timeout = TimeSpan.FromSeconds(timeoutSeconds)
                    };

                    // Set headers
                    if (!string.IsNullOrEmpty(apiKey))
                    {
                        if (apiKey.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                            httpClient.DefaultRequestHeaders.Add("Authorization", apiKey);
                        else
                            httpClient.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
                    }

                    httpClient.DefaultRequestHeaders.Add("X-Source-System", "Dynamics365");
                    httpClient.DefaultRequestHeaders.Add("X-Request-Id", Guid.NewGuid().ToString());

                    var content  = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                    var response = await httpClient.PostAsync(endpoint, content);

                    lastStatus = (int)response.StatusCode;
                    lastBody   = await response.Content.ReadAsStringAsync();

                    context.Trace("HTTP response: {0} | Body (first 500): {1}",
                        lastStatus, TruncateForLog(lastBody, 500));

                    // Success
                    if (response.IsSuccessStatusCode)
                        return (true, lastBody, lastStatus);

                    // Retryable errors: 429 (rate limit), 502/503/504 (server errors)
                    if (lastStatus == 429 || lastStatus >= 500)
                    {
                        if (attempt < maxRetries)
                        {
                            var delay = (int)Math.Pow(2, attempt - 1) * 1000; // 1s, 2s, 4s
                            context.Trace("Retryable error {0}. Waiting {1}ms before retry.",
                                lastStatus, delay);
                            await Task.Delay(delay);
                            continue;
                        }
                    }

                    // Non-retryable error (400, 401, 403, 404, etc.)
                    return (false, lastBody, lastStatus);
                }
                catch (TaskCanceledException)
                {
                    context.Trace("HTTP timeout on attempt {0} (>{1}s).", attempt, timeoutSeconds);
                    lastStatus = 408;
                    lastBody   = "Request timed out";
                    if (attempt >= maxRetries)
                        return (false, lastBody, lastStatus);
                }
                catch (Exception ex)
                {
                    context.Trace("HTTP exception on attempt {0}: {1}", attempt, ex.Message);
                    lastBody   = ex.Message;
                    lastStatus = 0;
                    if (attempt >= maxRetries)
                        return (false, lastBody, lastStatus);
                }

                // Wait before next retry
                if (attempt < maxRetries)
                    await Task.Delay((int)Math.Pow(2, attempt - 1) * 1000);
            }

            return (false, lastBody, lastStatus);
        }

        // ── Integration Log ───────────────────────────────────────────────────

        /// <summary>
        /// Logs every integration attempt to new_integrationlog for monitoring.
        /// This is non-blocking — failures here do not affect the main operation.
        /// </summary>
        private void LogIntegrationAttempt(PluginContext context,
            string entityName, Guid recordId,
            string payload, bool success, string responseBody, int statusCode)
        {
            try
            {
                var log = new Entity(Entities.IntegrationLog)
                {
                    ["new_name"]         = $"{entityName} sync — {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC",
                    ["new_entityname"]   = entityName,
                    ["new_recordid"]     = recordId.ToString(),
                    ["new_success"]      = success,
                    ["new_statuscode"]   = statusCode,
                    ["new_requestbody"]  = TruncateForLog(payload, 4000),
                    ["new_responsebody"] = TruncateForLog(responseBody, 4000),
                    ["new_calledon"]     = DateTime.UtcNow,
                    ["new_calledby"]     = new EntityReference(Entities.SystemUser, context.UserId),
                };

                context.AdminService.Create(log);
                context.Trace("Integration log created.");
            }
            catch (Exception ex)
            {
                // Non-blocking — log failure must never crash the integration
                context.Trace("WARNING: Failed to create integration log: {0}", ex.Message);
            }
        }

        // ── Post-Success: Stamp Sync Timestamp ──────────────────────────────

        private void StampSyncTime(PluginContext context,
            string entityName, Guid recordId, string responseBody)
        {
            try
            {
                // Try to extract an ERP reference ID from the response
                string erpRef = null;
                try
                {
                    using var doc = JsonDocument.Parse(responseBody);
                    if (doc.RootElement.TryGetProperty("erpId", out var erpId))
                        erpRef = erpId.GetString();
                }
                catch { /* Response may not be JSON */ }

                var update = new Entity(entityName, recordId)
                {
                    ["new_erpsynced"]       = true,
                    ["new_erplastsyncdate"] = DateTime.UtcNow,
                };

                if (!string.IsNullOrEmpty(erpRef))
                    update["new_erpref"] = erpRef;

                context.AdminService.Update(update);
                context.Trace("ERP sync stamp updated on record.");
            }
            catch (Exception ex)
            {
                context.Trace("WARNING: Could not stamp sync time: {0}", ex.Message);
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static string TruncateForLog(string value, int maxLength)
            => value?.Length > maxLength ? value.Substring(0, maxLength) + "...[truncated]" : value;

        private static string TruncateForUser(string value, int maxLength)
            => value?.Length > maxLength ? value.Substring(0, maxLength) + "..." : value;
    }
}

// ============================================================================
// SOLUTION 5: Integration Payload Builder
// ============================================================================
// PURPOSE:
// Builds a structured, clean JSON payload from a Dataverse Entity record.
// Separates payload construction from HTTP logic for testability.
//
// Handles: string, int, decimal, Money, DateTime, bool, OptionSetValue,
//          EntityReference — all serialized cleanly.
// ============================================================================

using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Xrm.Sdk;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins
{
    /// <summary>
    /// Builds the JSON payload sent to the external ERP system.
    /// </summary>
    public static class IntegrationPayloadBuilder
    {
        /// <summary>
        /// Constructs a JSON payload from the Dataverse entity record.
        /// </summary>
        public static string Build(PluginContext context, Entity entity, string entityName)
        {
            var payload = new Dictionary<string, object>
            {
                // Envelope metadata
                ["_meta"] = new Dictionary<string, object>
                {
                    ["sourceSystem"]  = "MicrosoftDataverse",
                    ["entityName"]    = entityName,
                    ["recordId"]      = entity.Id.ToString(),
                    ["operation"]     = context.MessageName,
                    ["timestamp"]     = DateTime.UtcNow.ToString("o"),
                    ["initiatedBy"]   = context.UserId.ToString(),
                    ["correlationId"] = context.ExecutionContext.CorrelationId.ToString(),
                },

                // Record data (all non-system attributes)
                ["data"] = BuildDataDictionary(entity),
            };

            return JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented       = false,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            });
        }

        /// <summary>
        /// Converts all entity attributes to a serializable dictionary,
        /// skipping system/internal attributes and null values.
        /// </summary>
        private static Dictionary<string, object> BuildDataDictionary(Entity entity)
        {
            var data = new Dictionary<string, object>();

            // System attributes to skip (not useful for ERP)
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "versionnumber", "importsequencenumber", "overriddencreatedon",
                "utcconversiontimezonecode", "timezoneruleversionnumber",
                "entityimage", "entityimage_timestamp", "entityimageid",
            };

            foreach (var attribute in entity.Attributes)
            {
                if (skip.Contains(attribute.Key)) continue;
                if (attribute.Value == null) continue;

                var serializable = ConvertToSerializable(attribute.Value);
                if (serializable != null)
                    data[attribute.Key] = serializable;
            }

            return data;
        }

        /// <summary>
        /// Converts Dataverse-specific types to JSON-serializable objects.
        /// </summary>
        private static object ConvertToSerializable(object value)
        {
            if (value == null) return null;

            return value switch
            {
                string s              => s,
                int i                 => i,
                long l                => l,
                decimal d             => d,
                double dbl            => dbl,
                float f               => f,
                bool b                => b,
                Guid g                => g.ToString(),
                DateTime dt           => dt.ToUniversalTime().ToString("o"),
                Money m               => new { amount = m.Value, currency = "USD" },
                OptionSetValue osv    => new { value = osv.Value },
                EntityReference er    => new
                {
                    id           = er.Id.ToString(),
                    logicalName  = er.LogicalName,
                    name         = er.Name,
                },
                _                     => value.ToString()
            };
        }
    }
}

// ============================================================================
// SOLUTION 4: Field-Level Audit Log Plugin
// ============================================================================
// Organization:   Halyse Technologies
// Author:         Mohammed Anees (Senior D365 Architect)
// Version:        2.5.0
// Platform:       Microsoft Dataverse / Dynamics 365 (v9.x+)
//
// BUSINESS REQUIREMENT:
// Regulated industries (Finance, Healthcare, Government) require an immutable
// audit trail of EVERY field change — who changed what, from what value,
// to what value, and when. Dataverse's built-in auditing covers this for
// most entities, but some organizations need:
//   - Custom audit entity for reporting via Power BI
//   - Field-level change capture with old AND new values
//   - Configurable field list per entity (not every field needs auditing)
//   - Secure, tamper-proof records (written as SYSTEM, owned by audit team)
//   - Batch insert for efficiency (one ExecuteMultiple call per save)
//
// THIS PLUGIN:
//   - Compares PreImage vs Target for configured fields
//   - Creates one new_auditlog record per changed field
//   - Batches all creates into a single ExecuteMultiple request
//   - Is GENERIC — the same plugin handles multiple entities via config
//   - Uses unsecureConfig to specify which entity/fields to audit
//
// PLUGIN REGISTRATION (register one step per entity to audit):
//   Entity:  account (or opportunity, incident, etc.)
//   Message: Update
//   Stage:   Post-Operation (40)
//   Mode:    Synchronous
//   Filtering Attributes: (set to the fields you want to audit)
//   Unsecure Config: entity=account;fields=name,revenue,creditlimit,statuscode
//
// PRE-IMAGE:
//   Alias: PreImage
//   Attributes: (all fields listed in unsecure config "fields" setting)
//
// WHY POST-OPERATION?
//   Pre-Operation: record not yet saved — PostImage not available
//   Post-Operation: record saved — both PreImage and PostImage available
//   We use Post-Operation so the audit log reflects the COMMITTED state.
// ============================================================================

using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins
{
    /// <summary>
    /// Generic field-level audit log plugin.
    /// Captures before/after values of configured fields into a custom audit entity.
    /// One plugin class handles ALL entities via unsecureConfig.
    /// </summary>
    public class AuditLogPlugin : PluginBase
    {
        // Audit this plugin even if triggered by another plugin (depth 2 allowed)
        protected override int MaxDepth => 3;

        // ── Constructors ────────────────────────────────────────────────────
        public AuditLogPlugin()
            : base(typeof(AuditLogPlugin)) { }

        public AuditLogPlugin(string unsecure, string secure)
            : base(typeof(AuditLogPlugin), unsecure, secure) { }

        // ── Core Logic ───────────────────────────────────────────────────────
        protected override void ExecutePlugin(PluginContext context)
        {
            // ── Parse configuration ────────────────────────────────────────
            var config       = new SecureConfigHelper(context.UnsecureConfig, context.SecureConfig);
            var entityName   = config.GetUnsecure("entity",     context.EntityName);
            var fieldsConfig = config.GetUnsecure("fields",     string.Empty);
            var maxBatch     = config.GetInt("maxbatch",         50);

            if (string.IsNullOrWhiteSpace(fieldsConfig))
            {
                context.Trace("No fields configured for audit. " +
                    "Set unsecureConfig: entity=account;fields=name,revenue,...");
                return;
            }

            var auditFields = fieldsConfig
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);

            // ── Get entities ───────────────────────────────────────────────
            var target   = context.GetTarget();
            var preImage = context.GetPreImage();

            if (target == null || preImage == null)
            {
                context.Trace("Target or PreImage missing — cannot compute field changes.");
                return;
            }

            context.Trace("AuditLogPlugin: Checking {0} fields on {1}({2})",
                auditFields.Length, entityName, context.RecordId);

            // ── Detect field changes ───────────────────────────────────────
            var auditRecords = new List<Entity>();

            foreach (var field in auditFields)
            {
                var fieldTrimmed = field.Trim().ToLowerInvariant();

                // Skip if not in the current update Target
                if (!target.Contains(fieldTrimmed))
                    continue;

                var oldValue = GetFormattedValue(preImage, fieldTrimmed);
                var newValue = GetFormattedValue(target,   fieldTrimmed);

                // Skip if values are identical
                if (string.Equals(oldValue, newValue, StringComparison.Ordinal))
                {
                    context.Trace("Field '{0}': no change ('{1}')", fieldTrimmed, oldValue);
                    continue;
                }

                context.Trace("Field '{0}' changed: '{1}' → '{2}'",
                    fieldTrimmed, oldValue, newValue);

                // Build audit record
                var auditRecord = BuildAuditRecord(
                    context, entityName, fieldTrimmed, oldValue, newValue);

                auditRecords.Add(auditRecord);

                // Safety cap — don't create more than maxBatch audit records
                if (auditRecords.Count >= maxBatch)
                {
                    context.Trace("Max batch size ({0}) reached — stopping field scan.", maxBatch);
                    break;
                }
            }

            if (auditRecords.Count == 0)
            {
                context.Trace("No auditable field changes detected.");
                return;
            }

            // ── Batch insert all audit records in one call ─────────────────
            BatchCreateAuditRecords(context, auditRecords);

            context.Trace("AuditLogPlugin: Created {0} audit record(s).",
                auditRecords.Count);
        }

        // ── Audit Record Builder ──────────────────────────────────────────────

        /// <summary>
        /// Builds a single new_auditlog entity record for one field change.
        /// </summary>
        private Entity BuildAuditRecord(PluginContext context,
            string entityName, string fieldName, string oldValue, string newValue)
        {
            var audit = new Entity(Entities.AuditLog)
            {
                // What changed
                ["new_entityname"]     = entityName,
                ["new_recordid"]       = context.RecordId.ToString(),
                ["new_fieldname"]      = fieldName,
                ["new_oldvalue"]       = oldValue ?? "(empty)",
                ["new_newvalue"]       = newValue ?? "(empty)",

                // Who changed it
                ["new_changedby"]      = new EntityReference(Entities.SystemUser, context.UserId),
                ["new_changedon"]      = DateTime.UtcNow,

                // Record reference (for drill-through in Power BI reports)
                ["new_regardingid"]    = context.RecordId.ToString(),
                ["new_regardingname"]  = entityName,

                // Auto-name for the audit record
                ["new_name"]           = $"{entityName}.{fieldName} — {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC",
            };

            return audit;
        }

        // ── Batch Create via ExecuteMultiple ──────────────────────────────────

        /// <summary>
        /// Inserts all audit records in a single ExecuteMultiple request.
        /// Far more efficient than individual Create calls in a loop.
        /// ExecuteMultiple is limited to 1000 requests per call by Dataverse.
        /// </summary>
        private void BatchCreateAuditRecords(PluginContext context,
            List<Entity> auditRecords)
        {
            try
            {
                var multipleRequest = new ExecuteMultipleRequest
                {
                    Settings = new ExecuteMultipleSettings
                    {
                        ContinueOnError  = true,   // Don't fail on individual record errors
                        ReturnResponses  = false,  // Don't return responses (faster)
                    },
                    Requests = new OrganizationRequestCollection()
                };

                foreach (var record in auditRecords)
                {
                    multipleRequest.Requests.Add(new CreateRequest { Target = record });
                }

                var response = (ExecuteMultipleResponse)
                    context.AdminService.Execute(multipleRequest);

                // Log any individual failures
                if (response.IsFaulted && response.Responses != null)
                {
                    foreach (var r in response.Responses)
                    {
                        if (r.Fault != null)
                        {
                            context.Trace("Audit record {0} failed: {1}",
                                r.RequestIndex, r.Fault.Message);
                        }
                    }
                }

                context.Trace("ExecuteMultiple completed: {0} audit records submitted.",
                    auditRecords.Count);
            }
            catch (Exception ex)
            {
                // Audit failures must NEVER block the original operation
                // Log and swallow — do not rethrow
                context.Trace("AUDIT BATCH FAILED (non-blocking): {0}", ex.Message);
            }
        }

        // ── Value Formatter ───────────────────────────────────────────────────

        /// <summary>
        /// Extracts and formats an attribute value to a human-readable string.
        /// Handles all Dataverse attribute types: string, int, decimal, Money,
        /// DateTime, OptionSetValue, EntityReference, bool.
        /// </summary>
        private static string GetFormattedValue(Entity entity, string attributeName)
        {
            if (entity == null || !entity.Contains(attributeName))
                return null;

            var value = entity[attributeName];
            if (value == null) return "(null)";

            return value switch
            {
                string s              => s,
                int i                 => i.ToString(),
                decimal d             => d.ToString("G"),
                double dbl            => dbl.ToString("G"),
                bool b                => b ? "Yes" : "No",
                Money m               => m.Value.ToString("C"),
                DateTime dt           => dt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss") + " UTC",
                DateTimeOffset dto    => dto.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss") + " UTC",
                OptionSetValue osv    => GetOptionSetLabel(entity, attributeName, osv.Value),
                EntityReference er    => $"{er.LogicalName}({er.Id}) [{er.Name}]",
                _                     => value.ToString()
            };
        }

        /// <summary>
        /// Gets the formatted/display value of an OptionSet from entity attributes.
        /// Falls back to the integer value if no formatted value is available.
        /// </summary>
        private static string GetOptionSetLabel(Entity entity, string attributeName, int value)
        {
            // Dataverse stores formatted values in FormattedValues dictionary
            var formattedKey = attributeName;
            if (entity.FormattedValues.Contains(formattedKey))
            {
                return $"{entity.FormattedValues[formattedKey]} ({value})";
            }
            return value.ToString();
        }
    }
}

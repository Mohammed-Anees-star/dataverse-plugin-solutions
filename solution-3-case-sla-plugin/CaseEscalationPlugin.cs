// ============================================================================
// SOLUTION 3: Case Escalation Plugin (Post-Operation)
// ============================================================================
// PURPOSE:
// Post-Operation companion to CaseSlaPlugin.
// Creates escalation records and sends in-app notifications AFTER the case
// is saved. Runs in Post-Operation so the case record exists with its new ID.
//
// PLUGIN REGISTRATION:
//   Entity:  incident
//   Message: Update
//   Stage:   Post-Operation (40)
//   Mode:    Synchronous
//   Filtering Attributes: new_slabreached, new_escalationtier
//
// PRE-IMAGE:
//   Alias: PreImage
//   Attributes: new_slabreached, new_escalationtier, title, ownerid
// ============================================================================

using System;
using Microsoft.Xrm.Sdk;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins
{
    /// <summary>
    /// Creates escalation records and notifications after SLA breach or
    /// escalation tier changes on Case records.
    /// </summary>
    public class CaseEscalationPlugin : PluginBase
    {
        // Allow depth 2 — this plugin may be triggered by CaseSlaPlugin updates
        protected override int MaxDepth => 2;

        public CaseEscalationPlugin()
            : base(typeof(CaseEscalationPlugin)) { }

        public CaseEscalationPlugin(string unsecure, string secure)
            : base(typeof(CaseEscalationPlugin), unsecure, secure) { }

        protected override void ExecutePlugin(PluginContext context)
        {
            if (context.EntityName != Entities.Case) return;

            var target   = context.GetTarget();
            var preImage = context.GetPreImage();
            if (target == null) return;

            // ── Check if SLA breach flag just turned true ──────────────────
            var wasBreached = preImage?.GetBool(CaseFields.SlaBreached) ?? false;
            var nowBreached = target.Contains(CaseFields.SlaBreached)
                ? target.GetBool(CaseFields.SlaBreached)
                : wasBreached;

            if (nowBreached && !wasBreached)
            {
                context.Trace("SLA breach detected — creating escalation record.");
                CreateEscalationRecord(context, target, preImage,
                    OptionSets.EscalationTier.Executive, "SLA Breach Auto-Escalation");
                SendEscalationNotification(context, target, preImage,
                    OptionSets.EscalationTier.Executive);
            }

            // ── Check if escalation tier was manually increased ────────────
            var prevTier = preImage?.GetOptionSet(CaseFields.EscalationTier) ?? -1;
            var newTier  = target.Contains(CaseFields.EscalationTier)
                ? target.GetOptionSet(CaseFields.EscalationTier)
                : prevTier;

            if (newTier > prevTier && newTier > 0 && !nowBreached)
            {
                context.Trace("Escalation tier increased from {0} to {1}.", prevTier, newTier);
                CreateEscalationRecord(context, target, preImage,
                    newTier, "Manual Escalation");
            }
        }

        // ── Create Escalation Record ──────────────────────────────────────────

        /// <summary>
        /// Creates a new_caseescalation record for audit trail.
        /// This provides a full history of all escalation events for the case.
        /// </summary>
        private void CreateEscalationRecord(PluginContext context,
            Entity target, Entity preImage, int tierLevel, string reason)
        {
            try
            {
                var caseId    = context.RecordId;
                var caseTitle = preImage?.GetString(CaseFields.Title)
                    ?? target.GetString(CaseFields.Title) ?? "Unknown Case";

                var escalation = new Entity(Entities.CaseEscalation)
                {
                    ["new_caseid@odata.bind"]   = $"/incidents({caseId})",
                    ["new_escalationtier"]       = new OptionSetValue(tierLevel),
                    ["new_escalationreason"]     = reason,
                    ["new_escalatedon"]          = DateTime.UtcNow,
                    ["new_casetitle"]            = caseTitle,
                    ["subject"]                  = $"[T{tierLevel} Escalation] {caseTitle}",
                };

                // Use EntityReference binding for case
                escalation["new_caseid"] = new EntityReference(Entities.Case, caseId);

                var escalationId = context.AdminService.Create(escalation);

                context.Trace("Escalation record created: {0} (Tier {1})",
                    escalationId, tierLevel);
            }
            catch (Exception ex)
            {
                // Non-blocking — log but don't fail the parent operation
                context.Trace("WARNING: Failed to create escalation record: {0}", ex.Message);
            }
        }

        // ── Send In-App Notification ──────────────────────────────────────────

        /// <summary>
        /// Sends a Dataverse in-app notification to the case owner.
        /// Uses the appnotification entity (available in v9.2+).
        /// </summary>
        private void SendEscalationNotification(PluginContext context,
            Entity target, Entity preImage, int tierLevel)
        {
            try
            {
                var ownerId = preImage?.GetLookupId(CaseFields.OwnerId)
                    ?? Guid.Empty;

                if (ownerId == Guid.Empty)
                {
                    context.Trace("No owner found — skipping notification.");
                    return;
                }

                var tierLabel = tierLevel switch
                {
                    1 => "Tier 1 (Front-line)",
                    2 => "Tier 2 (Specialist)",
                    3 => "Tier 3 (Senior Engineer)",
                    4 => "Executive Escalation",
                    _ => $"Tier {tierLevel}"
                };

                var caseTitle = preImage?.GetString(CaseFields.Title)
                    ?? "Case";

                var notification = new Entity("appnotification")
                {
                    ["regardingobjectownerid"] = new EntityReference(Entities.SystemUser, ownerId),
                    ["title"]   = $"🚨 SLA Breach — {tierLabel}",
                    ["body"]    = $"Case \"{caseTitle}\" has breached its SLA and been escalated to {tierLabel}. Immediate action required.",
                    ["icontype"]= new OptionSetValue(100000003), // Warning icon
                    ["toasttype"]= new OptionSetValue(200000000), // Timed toast
                };

                context.AdminService.Create(notification);
                context.Trace("In-app notification sent to user: {0}", ownerId);
            }
            catch (Exception ex)
            {
                context.Trace("WARNING: Notification failed: {0}", ex.Message);
            }
        }
    }
}

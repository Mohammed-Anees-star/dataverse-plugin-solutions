// ============================================================================
// SOLUTION 3: Case SLA Engine Plugin
// ============================================================================
// Organization:   Halyse Technologies
// Author:         Mohammed Anees (Senior D365 Architect)
// Version:        3.0.0
// Platform:       Microsoft Dataverse / Dynamics 365 Customer Service (v9.x+)
//
// BUSINESS REQUIREMENT:
// SLA deadlines and escalation logic must be enforced at the platform level —
// not just in the UI. When cases are created via email-to-case, API, or
// imported in bulk, SLA deadlines must still be calculated and set correctly.
//
// THIS PLUGIN HANDLES:
//   1. SLA Deadline Calculation    — sets new_sladeadline on Create/priority change
//   2. Priority Matrix Enforcement — account tier × severity → correct priority
//   3. Overdue Detection           — flags cases exceeding SLA
//   4. Resolution Validation       — blocks close without required fields
//   5. Escalation Tier Tracking    — updates escalation tier on status changes
//   6. Reopen Logic                — when case is reopened, resets SLA clock
//
// PLUGIN REGISTRATION:
//   Step 1: incident Create  (Pre-Operation, Sync)
//   Step 2: incident Update  (Pre-Operation, Sync)
//     Filtering: prioritycode, new_severitycode, customerid, statecode
//   Step 3: incident SetStateDynamicEntity (Pre-Operation, Sync)
//
// PRE-IMAGE (Update + SetState steps):
//   Alias: PreImage
//   Attributes: prioritycode, statecode, statuscode, new_sladeadline,
//               new_slabreached, new_escalationtier, customerid,
//               new_resolutionsummary, new_rootcause, new_resolutiontypecode,
//               createdon
// ============================================================================

using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins
{
    /// <summary>
    /// Manages SLA deadlines, priority enforcement, and case lifecycle rules
    /// for the Case (Incident) entity at the server pipeline level.
    /// </summary>
    public class CaseSlaPlugin : PluginBase
    {
        // ── Priority Matrix: AccountTier (rows) × Severity (cols) → Priority
        // AccountTier: 1=Enterprise, 2=MidMarket, 3=SMB
        // Severity:    1=Critical, 2=High, 3=Medium, 4=Low
        private static readonly int[,] PriorityMatrix =
        {
            //  Sev1  Sev2  Sev3  Sev4
            {     1,    1,    2,    3 },  // Enterprise
            {     1,    2,    3,    4 },  // Mid-Market
            {     2,    3,    4,    4 },  // SMB
        };

        // ── Constructors ────────────────────────────────────────────────────
        public CaseSlaPlugin()
            : base(typeof(CaseSlaPlugin)) { }

        public CaseSlaPlugin(string unsecure, string secure)
            : base(typeof(CaseSlaPlugin), unsecure, secure) { }

        // ── Core Logic ───────────────────────────────────────────────────────
        protected override void ExecutePlugin(PluginContext context)
        {
            if (context.EntityName != Entities.Case) return;

            var target   = context.GetTarget();
            var preImage = context.GetPreImage();

            if (target == null) return;

            context.Trace("CaseSlaPlugin: {0}", context.MessageName);

            // ── Handle SetState (case resolution / reopen) ─────────────────
            if (context.IsSetState)
            {
                HandleStateChange(context, target, preImage);
                return;
            }

            // ── Step 1: Enforce priority matrix ────────────────────────────
            EnforcePriorityMatrix(context, target, preImage);

            // ── Step 2: Calculate SLA deadline ─────────────────────────────
            CalculateSlaDeadline(context, target, preImage);

            // ── Step 3: Check if SLA is already breached ───────────────────
            CheckSlaBreachStatus(context, target, preImage);

            // ── Step 4: Validate resolution fields on close ────────────────
            if (context.IsUpdate)
                ValidateResolutionFields(context, target, preImage);

            context.Trace("CaseSlaPlugin completed.");
        }

        // ── Priority Matrix Enforcement ──────────────────────────────────────

        /// <summary>
        /// Looks up the account tier for the case customer,
        /// then applies the priority matrix to determine the correct priority.
        /// This ensures Priority is always consistent with Account Tier × Severity.
        /// </summary>
        private void EnforcePriorityMatrix(PluginContext context,
            Entity target, Entity preImage)
        {
            var severityChanged  = target.Contains(CaseFields.SeverityCode);
            var customerChanged  = target.Contains(CaseFields.CustomerId);

            // Only recalculate if severity or customer changed
            if (!severityChanged && !customerChanged && context.IsUpdate)
                return;

            var severity = target.GetEffective(preImage, CaseFields.SeverityCode, 3); // Default Medium
            var customerRef = target.GetEffective<EntityReference>(preImage,
                CaseFields.CustomerId, null);

            if (customerRef == null) return;

            // Resolve account tier
            int accountTier = ResolveAccountTier(context, customerRef.Id);

            // Apply matrix (convert to 0-based indices)
            var tierIndex     = Math.Clamp(accountTier - 1, 0, 2);
            var severityIndex = Math.Clamp(severity - 1, 0, 3);
            var newPriority   = PriorityMatrix[tierIndex, severityIndex];

            var currentPriority = target.GetEffective(preImage,
                CaseFields.PriorityCode, -1);

            if (currentPriority != newPriority)
            {
                target[CaseFields.PriorityCode] = new OptionSetValue(newPriority);
                target[CaseFields.AccountTier]  = new OptionSetValue(accountTier);

                context.Trace("Priority matrix: Tier={0}, Severity={1} → Priority={2}",
                    accountTier, severity, newPriority);
            }
        }

        private int ResolveAccountTier(PluginContext context, Guid accountId)
        {
            try
            {
                var account = context.Retrieve(
                    Entities.Account, accountId, AccountFields.Segment);

                var segment = account.GetOptionSet(AccountFields.Segment);
                return segment switch
                {
                    OptionSets.Segment.Enterprise => 1,
                    OptionSets.Segment.MidMarket  => 2,
                    _                             => 3,  // SMB default
                };
            }
            catch (Exception ex)
            {
                context.Trace("Could not resolve account tier: {0}. Using SMB default.", ex.Message);
                return 3;
            }
        }

        // ── SLA Deadline Calculation ──────────────────────────────────────────

        /// <summary>
        /// Calculates the SLA deadline based on priority and case creation time.
        /// Sets new_sladeadline on the Target entity.
        ///
        /// NOTE: This is a simplified calculation using calendar hours.
        /// For production, integrate with Dataverse's built-in SLA KPI entities
        /// or use a business calendar entity for business-hours-only SLAs.
        /// </summary>
        private void CalculateSlaDeadline(PluginContext context,
            Entity target, Entity preImage)
        {
            var priorityChanged  = target.Contains(CaseFields.PriorityCode);
            var isCreate         = context.IsCreate;

            if (!isCreate && !priorityChanged) return;

            var priority    = target.GetEffective(preImage, CaseFields.PriorityCode,
                OptionSets.Priority.Normal);

            // Use createdon for existing records, UtcNow for new records
            var baseTime = isCreate
                ? DateTime.UtcNow
                : preImage?.GetDateTime(CaseFields.CreatedOn) ?? DateTime.UtcNow;

            if (baseTime == DateTime.MinValue)
                baseTime = DateTime.UtcNow;

            var slaHours = SlaHours.GetHours(priority);
            var deadline = baseTime.AddHours(slaHours);

            target[CaseFields.SlaDeadline]  = deadline;
            target[CaseFields.SlaBreached]  = false; // Reset on priority change

            context.Trace("SLA deadline calculated: {0} (Priority: {1}, Hours: {2})",
                deadline, priority, slaHours);
        }

        // ── SLA Breach Status Check ───────────────────────────────────────────

        /// <summary>
        /// Checks if the current time has exceeded the SLA deadline.
        /// Sets new_slabreached flag. Also triggers escalation if first breach.
        /// </summary>
        private void CheckSlaBreachStatus(PluginContext context,
            Entity target, Entity preImage)
        {
            var slaDeadline = target.Contains(CaseFields.SlaDeadline)
                ? target.GetDateTime(CaseFields.SlaDeadline)
                : preImage?.GetDateTime(CaseFields.SlaDeadline) ?? DateTime.MinValue;

            if (slaDeadline == DateTime.MinValue) return;

            var alreadyBreached = target.GetEffective(preImage, CaseFields.SlaBreached, false);
            var nowBreached     = DateTime.UtcNow > slaDeadline;

            if (nowBreached && !alreadyBreached)
            {
                // First breach detected — flag it and set to highest escalation
                target[CaseFields.SlaBreached]    = true;
                target[CaseFields.EscalationTier] =
                    new OptionSetValue(OptionSets.EscalationTier.Executive);

                context.Trace("SLA BREACH detected at {0}. Deadline was: {1}",
                    DateTime.UtcNow, slaDeadline);

                // The actual escalation notification is handled by
                // CaseEscalationPlugin (Post-Operation) to ensure record exists
            }
        }

        // ── Resolution Validation ─────────────────────────────────────────────

        /// <summary>
        /// Validates required fields when a case is being resolved/closed.
        /// Blocks the save if resolution summary or root cause is missing.
        /// </summary>
        private void ValidateResolutionFields(PluginContext context,
            Entity target, Entity preImage)
        {
            // Check if state is changing to Resolved
            if (!target.Contains("statecode")) return;

            var newStateCode = target.GetOptionSet("statecode");
            if (newStateCode != OptionSets.StateCode.Resolved) return;

            var errors = new System.Collections.Generic.List<string>();

            // Resolution summary must be at least 20 characters
            var resolution = target.GetEffective(preImage,
                CaseFields.ResolutionSummary, string.Empty);

            if (string.IsNullOrWhiteSpace(resolution) || resolution.Trim().Length < 20)
                errors.Add("Resolution Summary must be at least 20 characters.");

            // Root cause is mandatory
            var rootCause = target.GetEffective(preImage, CaseFields.RootCause, -1);
            if (rootCause <= 0)
                errors.Add("Root Cause must be identified before closing the case.");

            if (errors.Count > 0)
            {
                context.Block(
                    "Case cannot be resolved — required fields missing:\n• " +
                    string.Join("\n• ", errors)
                );
            }

            context.Trace("Resolution validation passed.");
        }

        // ── State Change Handler ──────────────────────────────────────────────

        /// <summary>
        /// Handles SetStateDynamicEntity — triggered when case state changes.
        /// Used for: case reopen logic (resets SLA), and close validation.
        /// </summary>
        private void HandleStateChange(PluginContext context,
            Entity target, Entity preImage)
        {
            if (!context.ExecutionContext.InputParameters.Contains("State"))
                return;

            var newState = context.ExecutionContext.InputParameters["State"]
                as OptionSetValue;

            if (newState == null) return;

            context.Trace("State change to: {0}", newState.Value);

            // Case being REOPENED (from Resolved back to Active)
            var currentState = preImage?.GetOptionSet("statecode") ?? -1;

            if (currentState == OptionSets.StateCode.Resolved &&
                newState.Value == OptionSets.StateCode.Active)
            {
                // Reset SLA clock on reopen
                var priority    = preImage?.GetOptionSet(CaseFields.PriorityCode)
                    ?? OptionSets.Priority.Normal;
                var slaHours    = SlaHours.GetHours(priority);
                var newDeadline = DateTime.UtcNow.AddHours(slaHours);

                target[CaseFields.SlaDeadline] = newDeadline;
                target[CaseFields.SlaBreached] = false;

                context.Trace("Case reopened — SLA clock reset. New deadline: {0}",
                    newDeadline);
            }
        }
    }
}

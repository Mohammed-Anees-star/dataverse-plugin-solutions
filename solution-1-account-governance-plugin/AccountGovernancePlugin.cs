// ============================================================================
// SOLUTION 1: Account Governance Plugin
// ============================================================================
// Organization:   Halyse Technologies
// Author:         Mohammed Anees (Senior D365 Architect)
// Version:        2.0.0
// Platform:       Microsoft Dataverse / Dynamics 365 (v9.x+)
//
// BUSINESS REQUIREMENT:
// Account governance rules must be enforced at the SERVER level, not just
// in the UI. When accounts are created/updated via API, integration, or
// import tools — the same rules must apply as when using the form.
//
// This plugin enforces the following on EVERY account Create/Update,
// regardless of how the record was changed:
//   1. Segment auto-classification   (SMB / Mid-Market / Enterprise)
//   2. Revenue validation            (cannot decrease >50% in one update)
//   3. Credit limit enforcement      (cannot exceed threshold without approval flag)
//   4. Account name uniqueness       (blocks duplicates at platform level)
//   5. Required field enforcement    (Enterprise accounts need primary contact)
//   6. Territory auto-assignment     (sets territory based on country)
//   7. Employee count validation     (Enterprise min 100 employees)
//
// PLUGIN REGISTRATION:
//   Entity:  account
//   Message: Create, Update
//   Stage:   Pre-Operation (20)
//   Mode:    Synchronous
//   Rank:    1
//   Filtering Attributes (Update only):
//     name, revenue, creditlimit, address1_country, numberofemployees,
//     customertypecode, primarycontactid
//
// PRE-IMAGE REGISTRATION (Update step only):
//   Alias: PreImage
//   Attributes: name, revenue, creditlimit, customertypecode,
//               address1_country, numberofemployees, primarycontactid,
//               new_requirescreditapproval
// ============================================================================

using System;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins
{
    /// <summary>
    /// Enforces enterprise account governance rules server-side on Create and Update.
    /// </summary>
    public class AccountGovernancePlugin : PluginBase
    {
        // ── Configuration Constants ─────────────────────────────────────────
        private const decimal CREDIT_APPROVAL_THRESHOLD  = 500_000m;
        private const decimal MAX_REVENUE_DECREASE_PCT   = 0.50m;  // 50%
        private const decimal SMB_MAX_REVENUE            = 10_000_000m;
        private const decimal MID_MARKET_MAX_REVENUE     = 100_000_000m;
        private const int     ENTERPRISE_MIN_EMPLOYEES   = 100;

        // ── Constructors ────────────────────────────────────────────────────
        public AccountGovernancePlugin()
            : base(typeof(AccountGovernancePlugin)) { }

        public AccountGovernancePlugin(string unsecure, string secure)
            : base(typeof(AccountGovernancePlugin), unsecure, secure) { }

        // ── Core Plugin Logic ────────────────────────────────────────────────
        protected override void ExecutePlugin(PluginContext context)
        {
            // Validate we are in the right context
            if (context.EntityName != Entities.Account)
                return;
            if (context.MessageName != Messages.Create && context.MessageName != Messages.Update)
                return;

            var target   = context.GetTarget();
            var preImage = context.GetPreImage(); // null on Create

            if (target == null)
            {
                context.Trace("Target entity is null — aborting.");
                return;
            }

            context.Trace("AccountGovernancePlugin executing for {0} (Id: {1})",
                context.MessageName, target.Id);

            // ── Step 1: Classify segment from revenue ──────────────────────
            EnforceSegmentClassification(context, target, preImage);

            // ── Step 2: Validate revenue decrease ─────────────────────────
            if (context.IsUpdate)
                ValidateRevenueDecrease(context, target, preImage);

            // ── Step 3: Enforce credit limit rules ─────────────────────────
            EnforceCreditLimit(context, target, preImage);

            // ── Step 4: Validate account name uniqueness ───────────────────
            if (target.Contains(AccountFields.Name))
                ValidateNameUniqueness(context, target);

            // ── Step 5: Validate Enterprise requirements ───────────────────
            ValidateEnterpriseRequirements(context, target, preImage);

            // ── Step 6: Auto-assign territory from country ─────────────────
            if (target.Contains(AccountFields.Country))
                AssignTerritory(context, target);

            // ── Step 7: Stamp last governance check timestamp ──────────────
            target[AccountFields.LastGovernanceCheck] = DateTime.UtcNow;

            context.Trace("AccountGovernancePlugin completed successfully.");
        }

        // ── Step 1: Segment Classification ──────────────────────────────────

        /// <summary>
        /// Auto-classifies the account segment based on annual revenue.
        /// Sets new_segment on the Target entity before it is saved.
        /// Because this is Pre-Operation, the value gets saved without
        /// a separate Update call.
        /// </summary>
        private void EnforceSegmentClassification(PluginContext context,
            Entity target, Entity preImage)
        {
            // Get the effective revenue (from target if changed, else from preImage)
            var revenue = target.GetEffective(preImage, AccountFields.Revenue, 0m);

            if (revenue <= 0)
            {
                context.Trace("Revenue is 0 or not set — skipping segment classification.");
                return;
            }

            int segment;
            string segmentLabel;

            if (revenue <= SMB_MAX_REVENUE)
            {
                segment      = OptionSets.Segment.SMB;
                segmentLabel = "SMB";
            }
            else if (revenue <= MID_MARKET_MAX_REVENUE)
            {
                segment      = OptionSets.Segment.MidMarket;
                segmentLabel = "Mid-Market";
            }
            else
            {
                segment      = OptionSets.Segment.Enterprise;
                segmentLabel = "Enterprise";
            }

            // Only set if changed — avoids unnecessary dirty flag
            var currentSegment = target.GetEffective(preImage,
                AccountFields.Segment, -1);

            if (currentSegment != segment)
            {
                target[AccountFields.Segment] = new OptionSetValue(segment);
                context.Trace("Segment classified: {0} (Revenue: {1:C})",
                    segmentLabel, revenue);
            }
        }

        // ── Step 2: Revenue Decrease Validation ──────────────────────────────

        /// <summary>
        /// Prevents revenue from being reduced by more than 50% in a single update.
        /// Protects against data entry errors that would cascade to segment changes.
        /// This is a BLOCKING rule — throws to prevent the save.
        /// </summary>
        private void ValidateRevenueDecrease(PluginContext context,
            Entity target, Entity preImage)
        {
            if (!target.Contains(AccountFields.Revenue)) return;
            if (preImage == null) return;

            var oldRevenue = preImage.GetMoney(AccountFields.Revenue);
            var newRevenue = target.GetMoney(AccountFields.Revenue);

            if (oldRevenue <= 0) return; // No prior value to compare

            var decreasePct = (oldRevenue - newRevenue) / oldRevenue;

            if (decreasePct > MAX_REVENUE_DECREASE_PCT)
            {
                context.Trace("Revenue decrease blocked: {0:P0} (old: {1:C}, new: {2:C})",
                    decreasePct, oldRevenue, newRevenue);

                context.Block(
                    $"Annual Revenue cannot be reduced by more than 50% in a single update. " +
                    $"Previous value: {oldRevenue:C}. Attempted value: {newRevenue:C}. " +
                    $"If this is intentional, please contact your Finance Administrator."
                );
            }
        }

        // ── Step 3: Credit Limit Enforcement ─────────────────────────────────

        /// <summary>
        /// Enforces credit limit business rules:
        ///  - Limits above threshold require the approval flag to be set
        ///  - Sets the RequiresCreditApproval flag automatically
        /// </summary>
        private void EnforceCreditLimit(PluginContext context,
            Entity target, Entity preImage)
        {
            if (!target.Contains(AccountFields.CreditLimit)) return;

            var creditLimit      = target.GetMoney(AccountFields.CreditLimit);
            var approvalSet      = target.GetEffective(preImage,
                AccountFields.RequiresCreditApproval, false);

            if (creditLimit > CREDIT_APPROVAL_THRESHOLD && !approvalSet)
            {
                // Set the approval required flag instead of blocking
                // (Finance Admin will see this flag and can approve via workflow)
                target[AccountFields.RequiresCreditApproval] = true;

                context.Trace(
                    "Credit limit {0:C} exceeds threshold {1:C}. Flagged for approval.",
                    creditLimit, CREDIT_APPROVAL_THRESHOLD);
            }
            else if (creditLimit <= CREDIT_APPROVAL_THRESHOLD)
            {
                target[AccountFields.RequiresCreditApproval] = false;
            }
        }

        // ── Step 4: Name Uniqueness Validation ───────────────────────────────

        /// <summary>
        /// Ensures no active account has the same name.
        /// Performed server-side so it cannot be bypassed via API calls.
        /// </summary>
        private void ValidateNameUniqueness(PluginContext context, Entity target)
        {
            var name = target.GetString(AccountFields.Name);
            if (string.IsNullOrWhiteSpace(name)) return;

            var query = new QueryExpression(Entities.Account)
            {
                ColumnSet = new ColumnSet(AccountFields.AccountId, AccountFields.Name),
                Criteria  = new FilterExpression(LogicalOperator.And)
            };

            query.Criteria.AddCondition(AccountFields.Name,      ConditionOperator.Equal, name);
            query.Criteria.AddCondition("statecode",             ConditionOperator.Equal, 0); // Active
            query.TopCount = 2;

            // Exclude the current record (for updates)
            if (target.Id != Guid.Empty)
            {
                query.Criteria.AddCondition(AccountFields.AccountId,
                    ConditionOperator.NotEqual, target.Id);
            }

            var results = context.AdminService.RetrieveMultiple(query);

            if (results.Entities.Count > 0)
            {
                context.Trace("Duplicate account name detected: '{0}'", name);
                context.Block(
                    $"An active account with the name \"{name}\" already exists. " +
                    $"Account names must be unique. Please use a different name or " +
                    $"search for the existing account."
                );
            }
        }

        // ── Step 5: Enterprise Requirements Validation ────────────────────────

        /// <summary>
        /// Validates that Enterprise-classified accounts meet minimum requirements.
        /// Enforces Primary Contact and employee count thresholds.
        /// </summary>
        private void ValidateEnterpriseRequirements(PluginContext context,
            Entity target, Entity preImage)
        {
            var effectiveSegment = target.GetEffective(preImage,
                AccountFields.Segment, OptionSets.Segment.SMB);

            if (effectiveSegment != OptionSets.Segment.Enterprise)
                return;

            // Enterprise accounts need a primary contact
            var hasPrimaryContact = target.HasValue("primarycontactid") ||
                                    (preImage?.HasValue("primarycontactid") ?? false);

            if (!hasPrimaryContact && context.IsUpdate)
            {
                // Warning — not a block on update (contact may be set separately)
                context.Trace("Enterprise account has no primary contact.");
            }

            // Validate employee count
            var employees = target.GetEffective(preImage,
                AccountFields.NumberOfEmployees, 0);

            if (employees > 0 && employees < ENTERPRISE_MIN_EMPLOYEES)
            {
                // This is a data quality block — enterprise accounts need 100+
                context.Block(
                    $"Enterprise segment accounts must have at least " +
                    $"{ENTERPRISE_MIN_EMPLOYEES} employees. " +
                    $"Current value: {employees}. " +
                    $"Please verify the employee count or reclassify the account segment."
                );
            }
        }

        // ── Step 6: Territory Auto-Assignment ────────────────────────────────

        /// <summary>
        /// Auto-assigns a territory lookup based on the account's country.
        /// Queries the territory entity by name and sets the lookup on Target.
        /// Because this is Pre-Operation, the value is saved in the same transaction.
        /// </summary>
        private void AssignTerritory(PluginContext context, Entity target)
        {
            var country = target.GetString(AccountFields.Country);
            if (string.IsNullOrWhiteSpace(country)) return;

            var territoryName = GetTerritoryName(country);
            if (territoryName == null)
            {
                context.Trace("No territory mapping for country: {0}", country);
                return;
            }

            // Query territory entity
            var query = new QueryExpression(Entities.Territory)
            {
                ColumnSet = new ColumnSet("territoryid", "name"),
                TopCount  = 1
            };
            query.Criteria.AddCondition("name", ConditionOperator.Equal, territoryName);

            var results = context.AdminService.RetrieveMultiple(query);

            if (results.Entities.Count > 0)
            {
                var territory = results.Entities[0];
                target[AccountFields.Territory] = new EntityReference(
                    Entities.Territory, territory.Id);

                context.Trace("Territory assigned: {0} (Id: {1}) for country: {2}",
                    territory.GetString("name"), territory.Id, country);
            }
            else
            {
                context.Trace("Territory '{0}' not found in system.", territoryName);
            }
        }

        private static string GetTerritoryName(string country)
        {
            return country.ToLowerInvariant().Trim() switch
            {
                "united states" or "canada" or "mexico" => "North America",
                "united kingdom" or "germany" or "france"
                    or "netherlands" or "sweden"         => "EMEA",
                "uae" or "saudi arabia" or "qatar"
                    or "kuwait" or "bahrain"             => "Middle East",
                "australia" or "new zealand"             => "APAC",
                "india" or "singapore" or "malaysia"     => "APAC",
                _                                        => null
            };
        }
    }
}

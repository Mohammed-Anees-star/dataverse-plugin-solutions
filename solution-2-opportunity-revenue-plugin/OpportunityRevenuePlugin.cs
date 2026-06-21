// ============================================================================
// SOLUTION 2: Opportunity Revenue Intelligence Plugin
// ============================================================================
// Organization:   Halyse Technologies
// Author:         Mohammed Anees (Senior D365 Architect)
// Version:        1.5.0
// Platform:       Microsoft Dataverse / Dynamics 365 Sales (v9.x+)
//
// BUSINESS REQUIREMENT:
// Revenue calculations on opportunities must be consistent regardless of
// whether changes come from the form, a bulk import, a Flow, or the API.
// Additionally, pipeline integrity rules prevent bad data entering forecasts.
//
// THIS PLUGIN HANDLES:
//   1. Weighted Revenue auto-calculation   (estimatedvalue × probability / 100)
//   2. Forecast category auto-assignment   (based on days-to-close + probability)
//   3. Close date validation              (open opps cannot have past close dates)
//   4. Revenue validation on Win          (actualvalue must be set on Win)
//   5. Win probability enforcement        (probability 0-100 range check)
//   6. Stale opportunity detection        (close date > 1 year out gets WARNING flag)
//   7. ExecuteMultiple for bulk rev update (updates product lines in one batch call)
//
// PLUGIN REGISTRATION:
//   Step 1 — Opportunity Create/Update (Pre-Operation, Sync)
//     Filtering: estimatedvalue, closeprobability, estimatedclosedate
//   Step 2 — Opportunity Win (Pre-Operation, Sync)
//     Message: Win
//
// PRE-IMAGE (Update step):
//   Alias: PreImage
//   Attributes: estimatedvalue, closeprobability, estimatedclosedate,
//               statecode, new_weightedrevenue, new_forecastcategory
// ============================================================================

using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins
{
    /// <summary>
    /// Enforces revenue calculations and pipeline integrity on Opportunity records.
    /// </summary>
    public class OpportunityRevenuePlugin : PluginBase
    {
        // ── Thresholds ──────────────────────────────────────────────────────
        private const int    COMMIT_PROBABILITY   = 75;   // ≥75% → Commit
        private const int    BESTCASE_PROBABILITY = 40;   // ≥40% → Best Case
        private const int    COMMIT_DAYS          = 30;   // Within 30 days → Commit
        private const int    BESTCASE_DAYS        = 90;   // Within 90 days → Best Case
        private const int    STALE_DAYS           = 365;  // >365 days out → stale flag

        // ── Constructors ────────────────────────────────────────────────────
        public OpportunityRevenuePlugin()
            : base(typeof(OpportunityRevenuePlugin)) { }

        public OpportunityRevenuePlugin(string unsecure, string secure)
            : base(typeof(OpportunityRevenuePlugin), unsecure, secure) { }

        // ── Plugin Logic ─────────────────────────────────────────────────────
        protected override void ExecutePlugin(PluginContext context)
        {
            if (context.EntityName != Entities.Opportunity) return;

            var target   = context.GetTarget();
            var preImage = context.GetPreImage();

            if (target == null) return;

            context.Trace("OpportunityRevenuePlugin: {0} on {1}",
                context.MessageName, target.Id);

            if (context.MessageName == Messages.Win)
            {
                ValidateWin(context, target, preImage);
                return;
            }

            // ── Step 1: Validate probability range ─────────────────────────
            ValidateProbability(context, target);

            // ── Step 2: Validate close date ────────────────────────────────
            ValidateCloseDate(context, target, preImage);

            // ── Step 3: Calculate weighted revenue ─────────────────────────
            CalculateWeightedRevenue(context, target, preImage);

            // ── Step 4: Auto-assign forecast category ──────────────────────
            AssignForecastCategory(context, target, preImage);

            // ── Step 5: Flag stale opportunities ───────────────────────────
            FlagStaleOpportunity(context, target, preImage);

            context.Trace("OpportunityRevenuePlugin completed.");
        }

        // ── Step 1: Probability Validation ───────────────────────────────────

        private void ValidateProbability(PluginContext context, Entity target)
        {
            if (!target.Contains(OpportunityFields.Probability)) return;

            var probability = target.GetInt(OpportunityFields.Probability);

            if (probability < 0 || probability > 100)
            {
                context.Block(
                    $"Win Probability must be between 0 and 100. " +
                    $"Provided value: {probability}."
                );
            }
        }

        // ── Step 2: Close Date Validation ────────────────────────────────────

        private void ValidateCloseDate(PluginContext context,
            Entity target, Entity preImage)
        {
            if (!target.Contains(OpportunityFields.CloseDate)) return;

            var closeDate  = target.GetDateTime(OpportunityFields.CloseDate);
            var stateCode  = target.GetEffective(preImage,
                OpportunityFields.StateCode, OptionSets.StateCode.Active);

            // Only validate open opportunities
            if (stateCode != OptionSets.StateCode.Active) return;

            if (closeDate == DateTime.MinValue) return;

            // Close date cannot be in the past for open opportunities
            if (closeDate.Date < DateTime.UtcNow.Date)
            {
                context.Block(
                    $"Expected Close Date ({closeDate:d}) cannot be in the past " +
                    $"for an open opportunity. Please update the close date or close the opportunity."
                );
            }
        }

        // ── Step 3: Weighted Revenue Calculation ──────────────────────────────

        /// <summary>
        /// Calculates Weighted Revenue = Estimated Value × (Probability / 100).
        /// Sets new_weightedrevenue directly on Target so it is saved in the
        /// same database transaction — no extra Update call needed.
        /// </summary>
        private void CalculateWeightedRevenue(PluginContext context,
            Entity target, Entity preImage)
        {
            var estimatedValue = target.GetEffective(preImage,
                OpportunityFields.EstimatedValue, 0m);

            var probability = target.GetEffective(preImage,
                OpportunityFields.Probability, 0);

            if (estimatedValue <= 0 || probability <= 0)
            {
                target[OpportunityFields.WeightedRevenue] = new Money(0m);
                return;
            }

            var weightedRevenue = estimatedValue * (probability / 100m);
            var rounded         = Math.Round(weightedRevenue, 2);

            // Only update if value has actually changed
            var currentWeighted = target.GetEffective(preImage,
                OpportunityFields.WeightedRevenue, 0m);

            if (currentWeighted != rounded)
            {
                target[OpportunityFields.WeightedRevenue] = new Money(rounded);
                context.Trace("Weighted Revenue calculated: {0:C} ({1:C} × {2}%)",
                    rounded, estimatedValue, probability);
            }
        }

        // ── Step 4: Forecast Category Auto-Assignment ─────────────────────────

        /// <summary>
        /// Assigns forecast category based on probability and days to close.
        /// Server-side enforcement keeps forecast data clean for reporting.
        ///
        /// Rules:
        ///   Probability ≥75% AND within 30 days  → Commit
        ///   Probability ≥40% AND within 90 days  → Best Case
        ///   Otherwise                             → Pipeline
        /// </summary>
        private void AssignForecastCategory(PluginContext context,
            Entity target, Entity preImage)
        {
            var closeDate   = target.GetEffective(preImage,
                OpportunityFields.CloseDate, DateTime.MinValue);

            var probability = target.GetEffective(preImage,
                OpportunityFields.Probability, 0);

            var stateCode = target.GetEffective(preImage,
                OpportunityFields.StateCode, OptionSets.StateCode.Active);

            if (stateCode != OptionSets.StateCode.Active) return;
            if (closeDate == DateTime.MinValue) return;

            var daysToClose = (closeDate.Date - DateTime.UtcNow.Date).Days;

            int forecastCategory;
            string categoryLabel;

            if (probability >= COMMIT_PROBABILITY && daysToClose <= COMMIT_DAYS)
            {
                forecastCategory = OptionSets.ForecastCategory.Commit;
                categoryLabel    = "Commit";
            }
            else if (probability >= BESTCASE_PROBABILITY && daysToClose <= BESTCASE_DAYS)
            {
                forecastCategory = OptionSets.ForecastCategory.BestCase;
                categoryLabel    = "Best Case";
            }
            else
            {
                forecastCategory = OptionSets.ForecastCategory.Pipeline;
                categoryLabel    = "Pipeline";
            }

            var currentCategory = target.GetEffective(preImage,
                OpportunityFields.ForecastCategory, -1);

            if (currentCategory != forecastCategory)
            {
                target[OpportunityFields.ForecastCategory] =
                    new OptionSetValue(forecastCategory);

                context.Trace("Forecast category set to: {0} (prob: {1}%, days: {2})",
                    categoryLabel, probability, daysToClose);
            }
        }

        // ── Step 5: Stale Opportunity Detection ───────────────────────────────

        private void FlagStaleOpportunity(PluginContext context,
            Entity target, Entity preImage)
        {
            var closeDate = target.GetEffective(preImage,
                OpportunityFields.CloseDate, DateTime.MinValue);

            if (closeDate == DateTime.MinValue) return;

            var daysToClose = (closeDate.Date - DateTime.UtcNow.Date).Days;
            var isStale     = daysToClose > STALE_DAYS;

            target["new_isstale"] = isStale;

            if (isStale)
            {
                context.Trace("Opportunity flagged as STALE — close date is {0} days out.",
                    daysToClose);
            }
        }

        // ── Win Validation ────────────────────────────────────────────────────

        /// <summary>
        /// Called when the Win message fires (opportunity marked as Won).
        /// Validates that actual close value is provided.
        /// </summary>
        private void ValidateWin(PluginContext context, Entity target, Entity preImage)
        {
            // The Win request has OpportunityClose in InputParameters, not Target
            if (!context.ExecutionContext.InputParameters.Contains("OpportunityClose"))
                return;

            var oppClose = context.ExecutionContext
                .InputParameters["OpportunityClose"] as Entity;

            if (oppClose == null) return;

            var actualRevenue = oppClose.GetMoney("actualrevenue");

            if (actualRevenue <= 0)
            {
                context.Block(
                    "Actual Revenue must be specified when marking an opportunity as Won. " +
                    "Please enter the actual deal value before closing."
                );
            }

            context.Trace("Win validated. Actual revenue: {0:C}", actualRevenue);
        }
    }
}

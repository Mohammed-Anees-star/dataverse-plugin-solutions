// ============================================================================
// TESTS: OpportunityRevenuePlugin Unit Tests
// ============================================================================

using System;
using FakeXrmEasy;
using Microsoft.Xrm.Sdk;
using Xunit;
using Halyse.Dataverse.Plugins;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins.Tests
{
    public class OpportunityRevenuePluginTests
    {
        // ── Test 1: Weighted revenue calculation ──────────────────────────────

        [Theory]
        [InlineData(100_000,  75,  75_000)]  // $100K × 75% = $75K
        [InlineData(500_000,  50, 250_000)]  // $500K × 50% = $250K
        [InlineData(200_000, 100, 200_000)]  // $200K × 100% = $200K
        [InlineData(100_000,   0,       0)]  // Any × 0% = $0
        public void Create_CalculatesWeightedRevenue_Correctly(
            decimal estimatedValue, int probability, decimal expectedWeighted)
        {
            var fakeContext = new XrmFakedContext();
            var target = new Entity(Entities.Opportunity, Guid.NewGuid())
            {
                [OpportunityFields.EstimatedValue] = new Money(estimatedValue),
                [OpportunityFields.Probability]    = probability,
                [OpportunityFields.CloseDate]      = DateTime.UtcNow.AddDays(60),
                ["statecode"]                      = new OptionSetValue(0),
            };

            fakeContext.ExecutePluginWithTarget<OpportunityRevenuePlugin>(target);

            var weighted = target.GetAttributeValue<Money>(OpportunityFields.WeightedRevenue);
            Assert.NotNull(weighted);
            Assert.Equal(expectedWeighted, weighted.Value);
        }

        // ── Test 2: Forecast category — Commit ───────────────────────────────

        [Fact]
        public void Create_HighProbAndCloseIn20Days_SetsCommit()
        {
            var fakeContext = new XrmFakedContext();
            var target = new Entity(Entities.Opportunity, Guid.NewGuid())
            {
                [OpportunityFields.EstimatedValue] = new Money(100_000m),
                [OpportunityFields.Probability]    = 80, // ≥75%
                [OpportunityFields.CloseDate]      = DateTime.UtcNow.AddDays(20), // ≤30 days
                ["statecode"]                      = new OptionSetValue(0),
            };

            fakeContext.ExecutePluginWithTarget<OpportunityRevenuePlugin>(target);

            var forecast = target.GetAttributeValue<OptionSetValue>(
                OpportunityFields.ForecastCategory);
            Assert.Equal(OptionSets.ForecastCategory.Commit, forecast?.Value);
        }

        // ── Test 3: Close date in the past blocks save ────────────────────────

        [Fact]
        public void Update_PastCloseDate_ThrowsException()
        {
            var fakeContext = new XrmFakedContext();
            var target = new Entity(Entities.Opportunity, Guid.NewGuid())
            {
                [OpportunityFields.CloseDate] = DateTime.UtcNow.AddDays(-5), // Past!
                ["statecode"]                 = new OptionSetValue(0),
            };

            Assert.Throws<InvalidPluginExecutionException>(() =>
                fakeContext.ExecutePluginWithTarget<OpportunityRevenuePlugin>(target)
            );
        }

        // ── Test 4: Probability out of range blocks save ──────────────────────

        [Theory]
        [InlineData(-1)]
        [InlineData(101)]
        [InlineData(999)]
        public void Create_InvalidProbability_ThrowsException(int invalidProb)
        {
            var fakeContext = new XrmFakedContext();
            var target = new Entity(Entities.Opportunity, Guid.NewGuid())
            {
                [OpportunityFields.Probability] = invalidProb,
                [OpportunityFields.CloseDate]   = DateTime.UtcNow.AddDays(30),
                ["statecode"]                   = new OptionSetValue(0),
            };

            Assert.Throws<InvalidPluginExecutionException>(() =>
                fakeContext.ExecutePluginWithTarget<OpportunityRevenuePlugin>(target)
            );
        }
    }
}

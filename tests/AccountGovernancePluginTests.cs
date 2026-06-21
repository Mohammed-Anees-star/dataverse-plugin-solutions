// ============================================================================
// TESTS: AccountGovernancePlugin Unit Tests
// ============================================================================
// Framework: xUnit + FakeXrmEasy.9
//
// FakeXrmEasy simulates the Dataverse platform pipeline in memory —
// no real environment needed. It provides:
//   - FakeXrmEasy context with fake IOrganizationService
//   - Fake Plugin Execution Context (entity, message, stage, images)
//   - In-memory entity database (Create, Retrieve, Update, Delete)
//
// INSTALL:
//   dotnet add package FakeXrmEasy.9
//   dotnet add package xunit
//   dotnet add package Microsoft.NET.Test.Sdk
// ============================================================================

using System;
using System.Collections.Generic;
using FakeXrmEasy;
using Microsoft.Xrm.Sdk;
using Xunit;
using Halyse.Dataverse.Plugins;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins.Tests
{
    public class AccountGovernancePluginTests
    {
        // ── Helper: Create fake plugin execution context ─────────────────────

        private XrmFakedContext CreateFakeContext(out IOrganizationService service)
        {
            var ctx = new XrmFakedContext();
            service = ctx.GetOrganizationService();
            return ctx;
        }

        // ── Test 1: Segment classification — SMB ─────────────────────────────

        [Fact]
        public void Create_WithSmbRevenue_SetsSmb Segment()
        {
            // ARRANGE
            var fakeContext = new XrmFakedContext();
            var target = new Entity(Entities.Account, Guid.NewGuid())
            {
                [AccountFields.Name]    = "Test Corp",
                [AccountFields.Revenue] = new Money(5_000_000m), // $5M = SMB
            };

            var pluginContext = fakeContext.GetDefaultPluginContext();
            pluginContext.InputParameters    = new ParameterCollection
                { ["Target"] = target };
            pluginContext.PrimaryEntityName  = Entities.Account;
            pluginContext.MessageName        = Messages.Create;
            pluginContext.Stage              = Stages.PreOperation;

            // ACT
            fakeContext.ExecutePluginWithTarget<AccountGovernancePlugin>(target);

            // ASSERT — segment should be set to SMB (1) on the target
            Assert.True(target.Contains(AccountFields.Segment));
            var segment = target.GetAttributeValue<OptionSetValue>(AccountFields.Segment);
            Assert.Equal(OptionSets.Segment.SMB, segment.Value);
        }

        // ── Test 2: Segment classification — Enterprise ───────────────────────

        [Fact]
        public void Create_WithEnterpriseRevenue_SetsEnterpriseSegment()
        {
            var fakeContext = new XrmFakedContext();
            var target = new Entity(Entities.Account, Guid.NewGuid())
            {
                [AccountFields.Name]    = "Global Corp",
                [AccountFields.Revenue] = new Money(500_000_000m), // $500M = Enterprise
            };

            fakeContext.ExecutePluginWithTarget<AccountGovernancePlugin>(target);

            var segment = target.GetAttributeValue<OptionSetValue>(AccountFields.Segment);
            Assert.Equal(OptionSets.Segment.Enterprise, segment.Value);
        }

        // ── Test 3: Duplicate name blocking ───────────────────────────────────

        [Fact]
        public void Create_WithDuplicateName_ThrowsInvalidPluginExecutionException()
        {
            // ARRANGE — seed the fake DB with an existing account
            var fakeContext = new XrmFakedContext();
            var existingId  = Guid.NewGuid();

            fakeContext.Initialize(new List<Entity>
            {
                new Entity(Entities.Account, existingId)
                {
                    [AccountFields.Name] = "Duplicate Corp",
                    ["statecode"]        = new OptionSetValue(0), // Active
                }
            });

            var target = new Entity(Entities.Account, Guid.NewGuid())
            {
                [AccountFields.Name]    = "Duplicate Corp", // Same name
                [AccountFields.Revenue] = new Money(1_000_000m),
            };

            // ACT + ASSERT — expect InvalidPluginExecutionException
            Assert.Throws<InvalidPluginExecutionException>(() =>
                fakeContext.ExecutePluginWithTarget<AccountGovernancePlugin>(target)
            );
        }

        // ── Test 4: Credit limit — sets approval flag ─────────────────────────

        [Fact]
        public void Update_CreditLimitExceedsThreshold_SetsApprovalFlag()
        {
            var fakeContext = new XrmFakedContext();
            var accountId   = Guid.NewGuid();

            // Seed existing account
            fakeContext.Initialize(new List<Entity>
            {
                new Entity(Entities.Account, accountId)
                {
                    [AccountFields.Name]        = "Big Corp",
                    [AccountFields.CreditLimit] = new Money(100_000m),
                    ["statecode"]               = new OptionSetValue(0),
                }
            });

            // Build update target
            var target = new Entity(Entities.Account, accountId)
            {
                [AccountFields.CreditLimit] = new Money(750_000m), // > $500K threshold
            };

            // Build preImage
            var preImage = new Entity(Entities.Account, accountId)
            {
                [AccountFields.CreditLimit]            = new Money(100_000m),
                [AccountFields.RequiresCreditApproval] = false,
            };

            fakeContext.ExecutePluginWithTarget<AccountGovernancePlugin>(
                target, preImage);

            // Approval flag should be set to true
            Assert.True(target.GetAttributeValue<bool>(AccountFields.RequiresCreditApproval));
        }

        // ── Test 5: Revenue decrease >50% blocks save ─────────────────────────

        [Fact]
        public void Update_RevenueDecreaseOver50Pct_ThrowsException()
        {
            var fakeContext = new XrmFakedContext();
            var accountId   = Guid.NewGuid();

            var preImage = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Revenue] = new Money(1_000_000m), // $1M original
            };

            var target = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Revenue] = new Money(100_000m), // $100K — 90% decrease!
            };

            Assert.Throws<InvalidPluginExecutionException>(() =>
                fakeContext.ExecutePluginWithTarget<AccountGovernancePlugin>(
                    target, preImage, messageName: Messages.Update)
            );
        }

        // ── Test 6: Revenue decrease ≤50% is allowed ──────────────────────────

        [Fact]
        public void Update_RevenueDecreaseUnder50Pct_AllowsSave()
        {
            var fakeContext = new XrmFakedContext();
            var accountId   = Guid.NewGuid();

            var preImage = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Revenue] = new Money(1_000_000m),
            };

            var target = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Revenue] = new Money(600_000m), // 40% decrease — OK
            };

            // Should NOT throw
            var ex = Record.Exception(() =>
                fakeContext.ExecutePluginWithTarget<AccountGovernancePlugin>(
                    target, preImage, messageName: Messages.Update)
            );
            Assert.Null(ex);
        }
    }
}

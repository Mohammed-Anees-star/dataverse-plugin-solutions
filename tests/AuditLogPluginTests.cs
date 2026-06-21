// ============================================================================
// TESTS: AuditLogPlugin Unit Tests
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using FakeXrmEasy;
using Microsoft.Xrm.Sdk;
using Xunit;
using Halyse.Dataverse.Plugins;
using Halyse.Dataverse.Plugins.Shared;

namespace Halyse.Dataverse.Plugins.Tests
{
    public class AuditLogPluginTests
    {
        private const string UnsecureConfig =
            "entity=account;fields=name,revenue,creditlimit;maxbatch=50";

        // ── Test 1: Changed field creates audit record ─────────────────────

        [Fact]
        public void Update_WithFieldChange_CreatesAuditRecord()
        {
            var fakeContext = new XrmFakedContext();
            var accountId   = Guid.NewGuid();

            var preImage = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Name]    = "Old Corp",
                [AccountFields.Revenue] = new Money(1_000_000m),
            };

            var target = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Name] = "New Corp", // Changed
            };

            fakeContext.ExecutePluginWithTarget<AuditLogPlugin>(
                target, preImage,
                messageName: Messages.Update,
                unsecureConfig: UnsecureConfig
            );

            // Check that an audit log record was created
            var auditLogs = fakeContext.CreateQuery(Entities.AuditLog).ToList();
            Assert.Equal(1, auditLogs.Count);

            var log = auditLogs.First();
            Assert.Equal(AccountFields.Name, log.GetAttributeValue<string>("new_fieldname"));
            Assert.Equal("Old Corp", log.GetAttributeValue<string>("new_oldvalue"));
            Assert.Equal("New Corp", log.GetAttributeValue<string>("new_newvalue"));
        }

        // ── Test 2: Unchanged field does NOT create audit record ──────────────

        [Fact]
        public void Update_WithNoFieldChange_CreatesNoAuditRecord()
        {
            var fakeContext = new XrmFakedContext();
            var accountId   = Guid.NewGuid();

            var preImage = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Name]    = "Same Corp",
                [AccountFields.Revenue] = new Money(1_000_000m),
            };

            // Target has Revenue but value is the same
            var target = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Revenue] = new Money(1_000_000m), // Same value
            };

            fakeContext.ExecutePluginWithTarget<AuditLogPlugin>(
                target, preImage,
                messageName: Messages.Update,
                unsecureConfig: UnsecureConfig
            );

            var auditLogs = fakeContext.CreateQuery(Entities.AuditLog).ToList();
            Assert.Empty(auditLogs);
        }

        // ── Test 3: Multiple field changes — batch insert ─────────────────────

        [Fact]
        public void Update_MultipleFieldsChanged_CreatesBatchAuditRecords()
        {
            var fakeContext = new XrmFakedContext();
            var accountId   = Guid.NewGuid();

            var preImage = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Name]        = "Old Name",
                [AccountFields.Revenue]     = new Money(100_000m),
                [AccountFields.CreditLimit] = new Money(10_000m),
            };

            var target = new Entity(Entities.Account, accountId)
            {
                [AccountFields.Name]        = "New Name",     // Changed
                [AccountFields.Revenue]     = new Money(200_000m), // Changed
                [AccountFields.CreditLimit] = new Money(10_000m),  // Same
            };

            fakeContext.ExecutePluginWithTarget<AuditLogPlugin>(
                target, preImage,
                messageName: Messages.Update,
                unsecureConfig: UnsecureConfig
            );

            // 2 fields changed — should create 2 audit records
            var auditLogs = fakeContext.CreateQuery(Entities.AuditLog).ToList();
            Assert.Equal(2, auditLogs.Count);
        }

        // ── Test 4: No config — plugin does nothing safely ────────────────────

        [Fact]
        public void Update_NoFieldsConfigured_DoesNotThrow()
        {
            var fakeContext = new XrmFakedContext();
            var target = new Entity(Entities.Account, Guid.NewGuid())
            {
                [AccountFields.Name] = "Test",
            };

            // Should NOT throw even with missing config
            var ex = Record.Exception(() =>
                fakeContext.ExecutePluginWithTarget<AuditLogPlugin>(
                    target, messageName: Messages.Update, unsecureConfig: "")
            );
            Assert.Null(ex);
        }
    }
}

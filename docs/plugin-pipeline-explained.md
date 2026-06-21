# Plugin Pipeline — Deep Dive

## The Execution Pipeline

Every Dataverse operation (Create, Update, Delete, etc.) flows through a pipeline:

```
Client (UI / API / Flow / Another Plugin)
    │
    ▼
┌──────────────────────────────────────────────────────────────────┐
│  PRE-VALIDATION  (Stage 10)                                      │
│  • Runs BEFORE security checks                                   │
│  • Use for: blocking operations before the system checks perms   │
│  • NOT in a transaction — DB changes here won't rollback         │
│  • Rare in practice — most logic goes in Pre-Operation           │
└──────────────────────────────────────────────────────────────────┘
    │ (security check happens here)
    ▼
┌──────────────────────────────────────────────────────────────────┐
│  PRE-OPERATION   (Stage 20)  ← WHERE MOST BUSINESS LOGIC GOES   │
│  • Runs AFTER security, BEFORE the database write                │
│  • Target entity is in InputParameters — you can MODIFY it       │
│  • Changes to Target are saved automatically (no extra Update)   │
│  • Use for: validation, auto-populate fields, block operations   │
│  • Throw InvalidPluginExecutionException to BLOCK the operation  │
│  • In a transaction — all changes rollback if you throw          │
└──────────────────────────────────────────────────────────────────┘
    │
    ▼
══════════════════════ DATABASE WRITE ═══════════════════════════════
    │
    ▼
┌──────────────────────────────────────────────────────────────────┐
│  POST-OPERATION  (Stage 40)  ← FOR SIDE EFFECTS                 │
│  • Runs AFTER the database write                                 │
│  • Record is saved — its ID is available                         │
│  • Use for: creating related records, sending notifications      │
│  • Use for: audit logs, integration calls, workflow triggers     │
│  • Synchronous: still in transaction — throw = rollback          │
│  • Asynchronous: outside transaction — throw = system job error  │
└──────────────────────────────────────────────────────────────────┘
```

## Pre-Image vs Post-Image

| | Pre-Image | Post-Image |
|---|-----------|------------|
| **What it contains** | Record values BEFORE the operation | Record values AFTER the operation |
| **Available in** | Pre-Operation (Stage 20) | Post-Operation (Stage 40) only |
| **Registered in PRT** | Yes — specify attributes to include | Yes — specify attributes to include |
| **Use case** | "What did it used to be?" | "What is it now?" (full combined state) |
| **On Create** | Not available (record didn't exist) | Available |
| **On Delete** | Available | Not available (record deleted) |

### Key Rule About Target on Update

On an Update operation, the **Target only contains fields that were changed in that operation** — not all fields.

```csharp
// ❌ WRONG — attribute might not be in Target on Update
var name = target.GetAttributeValue<string>("name");

// ✅ CORRECT — check Target first, fall back to PreImage
var name = target.Contains("name")
    ? target.GetAttributeValue<string>("name")
    : preImage?.GetAttributeValue<string>("name");

// ✅ EVEN BETTER — use our EntityExtensions helper
var name = target.GetEffective(preImage, "name", string.Empty);
```

## Depth — The Infinite Loop Killer

Every plugin has a `Depth` property on the execution context.

- **Depth 1**: Triggered by a user action, API call, or Flow
- **Depth 2**: Triggered by a plugin at depth 1 (e.g., your plugin updates a record, triggering another plugin)
- **Depth 3**: Triggered by a plugin at depth 2

**Without a depth check, plugins can loop forever:**

```
User updates Account
  → AccountPlugin fires (depth 1)
    → AccountPlugin updates Account again
      → AccountPlugin fires again (depth 2)
        → AccountPlugin updates Account again
          → ... infinite loop → system kills it after N steps
```

**The fix in PluginBase:**
```csharp
if (executionContext.Depth > MaxDepth)
{
    return; // Skip — this was triggered by another plugin
}
```

## Filtering Attributes — Performance Optimization

For Update steps, always register **Filtering Attributes** in PRT.

Without them, your plugin fires on EVERY update of that entity — even if the fields you care about weren't changed. This wastes compute and slows every save.

```xml
<!-- Only fire this plugin when these fields change -->
filteringAttributes="name,revenue,creditlimit,address1_country"
```

## Synchronous vs Asynchronous Mode

| | Synchronous | Asynchronous |
|---|-------------|--------------|
| **When it runs** | Inline with the save operation | In a background System Job |
| **User experience** | Save is delayed until plugin finishes | Save returns immediately |
| **Transaction** | In the same transaction (can rollback) | Outside transaction |
| **Failure behavior** | Blocks the save, shows error to user | Creates a failed System Job |
| **Timeout limit** | 2 minutes max | 12 minutes max |
| **Use for** | Validation, field auto-populate | Notifications, integrations, heavy work |

## InvalidPluginExecutionException — The Right Way to Block

```csharp
// ✅ CORRECT — shows the message to the user in the form error dialog
throw new InvalidPluginExecutionException(
    "Credit limit cannot exceed $1,000,000 without Finance Admin approval."
);

// ❌ WRONG — generic error, message lost, confusing to user
throw new Exception("Something went wrong");

// ❌ WRONG — silent fail, operation proceeds unblocked
return;
```

## IOrganizationService — Two Instances

In `PluginContext`, there are two service instances:

```csharp
// Runs as SYSTEM — bypasses field-level security, all permissions
context.AdminService

// Runs as the INITIATING USER — respects their security roles
context.UserService
```

**Use AdminService for:**
- Reading configuration/reference data
- Creating audit records (user shouldn't need permission to be audited)
- Looking up related records that the user might not have access to

**Use UserService for:**
- Operations that should respect the user's security roles
- Updates that should be attributed to the user (owned records)

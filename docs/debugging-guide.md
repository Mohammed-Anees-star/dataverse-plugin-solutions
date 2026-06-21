# Plugin Debugging Guide

## Method 1: ITracingService (Always Use This)

Every plugin in this repo uses `context.Trace()`. Trace messages appear in:
- System Job error details (async plugins)
- Plugin Profiler captures
- Exception inner messages (when plugin throws)

```csharp
// In your plugin:
context.Trace("Processing account: {0} (Id: {1})", name, accountId);
context.Trace("Revenue before: {0:C}, after: {1:C}", oldRevenue, newRevenue);
```

**To see traces from synchronous plugins:**
1. Trigger the plugin to fail (throw)
2. Go to **Settings → System Jobs** (or the error dialog)
3. Click the failed job → **Details** tab → traces appear there

---

## Method 2: Plugin Profiler (Step-Through Debugging)

Plugin Profiler lets you capture a real plugin execution and replay it locally with Visual Studio attached.

### Setup:
1. In PRT: **Install Profiler** (adds a special plugin step)
2. Trigger the operation in Dataverse (it captures the context)
3. In PRT: **Start Profiling** on your plugin step
4. Trigger the operation again — execution is captured
5. In PRT: **Debug → Replay Plugin Execution**
6. Set the path to your local DLL
7. Attach Visual Studio debugger (Debug → Attach to Process → select PRT)
8. Set breakpoints in your plugin code
9. Click Replay — your breakpoints will hit!

---

## Method 3: Remote Debugging (ngrok + Spkl)

For direct attach debugging without the profiler:

```bash
# Using spkl (deployment tool for plugins)
dotnet tool install spkl -g
spkl deploy plugins
spkl debug plugins  # Waits for Visual Studio to attach
```

---

## Reading Plugin Errors in the UI

When a synchronous plugin throws `InvalidPluginExecutionException`:
- The error message appears in the **form notification area** (red banner)
- The full exception + traces appear in **Settings → System Jobs**
- Users see: your custom message from `context.Block(message)`

When an asynchronous plugin fails:
- It creates a **Failed System Job**
- Navigate to: **Settings → System → System Jobs** → filter by Status = Failed
- Click the job → **Details** → full trace log

---

## Common Plugin Errors and Fixes

| Error | Cause | Fix |
|-------|-------|-----|
| `Object reference not set` | Attribute not in entity, no null check | Use `entity.Contains()` before accessing |
| `The given key was not present` | InputParameter missing | Check `context.InputParameters.Contains()` |
| `Plugin execution timeout` | Plugin ran > 2 min (sync) or > 12 min (async) | Optimize queries, switch to async |
| `Sandbox violation` | Calling forbidden API (file system, registry) | Only use allowed APIs: WebService, HTTP |
| `Circular dependency` | Plugin triggers itself | Add depth check: `if (context.Depth > 1) return;` |
| `Assembly not found` | DLL not in Database isolation | Re-register with Location = Database |
| `Type not found` | Namespace/class name wrong in PRT | Match exactly: `Halyse.Dataverse.Plugins.AccountGovernancePlugin` |

---

## Tracing Best Practices

```csharp
// ✅ Log at entry and exit with timing (PluginBase does this for you)
context.Trace("START: Processing {0}", context.MessageName);

// ✅ Log before every significant operation
context.Trace("Querying territory for country: {0}", country);

// ✅ Log results
context.Trace("Found territory: {0} (Id: {1})", name, id);

// ✅ Log before throws — so you can see WHY it threw
context.Trace("Blocking: revenue decreased {0:P0}", decreasePct);
throw new InvalidPluginExecutionException("...");

// ❌ Don't log sensitive data (API keys, passwords, PII)
context.Trace("API Key: {0}", apiKey); // BAD — visible in system jobs
```

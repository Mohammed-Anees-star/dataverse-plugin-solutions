// ============================================================================
// SHARED: PluginBase.cs — Abstract Base Class for All Plugins
// ============================================================================
// Organization:   Halyse Technologies
// Author:         Mohammed Anees (Senior D365 Architect)
// Version:        2.0.0
//
// PURPOSE:
// Every plugin in this solution inherits from PluginBase instead of
// implementing IPlugin directly. This gives every plugin:
//   - Automatic context extraction (no boilerplate per plugin)
//   - Structured logging with method names and timing
//   - Centralized error handling (catch, log, rethrow correctly)
//   - Depth check to prevent infinite plugin loops
//   - Input validation (correct entity/message/stage)
//   - Secure + Unsecure config parsing
//
// USAGE:
//   public class MyPlugin : PluginBase
//   {
//       public MyPlugin() : base(typeof(MyPlugin)) { }
//       public MyPlugin(string unsecure, string secure)
//           : base(typeof(MyPlugin), unsecure, secure) { }
//
//       protected override void ExecutePlugin(PluginContext context)
//       {
//           // Your plugin logic here — context has everything you need
//       }
//   }
// ============================================================================

using System;
using System.Diagnostics;
using Microsoft.Xrm.Sdk;

namespace Halyse.Dataverse.Plugins.Shared
{
    /// <summary>
    /// Abstract base class for all Halyse Dataverse plugins.
    /// Provides structured execution, logging, error handling, and depth control.
    /// </summary>
    public abstract class PluginBase : IPlugin
    {
        // ── Configuration ───────────────────────────────────────────────────
        protected readonly string PluginName;
        protected readonly string UnsecureConfig;
        protected readonly string SecureConfig;

        /// <summary>
        /// Maximum plugin execution depth to prevent infinite loops.
        /// Depth 1 = triggered by user/API. Depth 2+ = triggered by another plugin.
        /// </summary>
        protected virtual int MaxDepth => 1;

        // ── Constructors ────────────────────────────────────────────────────

        protected PluginBase(Type pluginType)
        {
            PluginName     = pluginType?.Name ?? "UnknownPlugin";
            UnsecureConfig = string.Empty;
            SecureConfig   = string.Empty;
        }

        protected PluginBase(Type pluginType, string unsecureConfig, string secureConfig)
        {
            PluginName     = pluginType?.Name ?? "UnknownPlugin";
            UnsecureConfig = unsecureConfig ?? string.Empty;
            SecureConfig   = secureConfig   ?? string.Empty;
        }

        // ── IPlugin.Execute — Entry Point ───────────────────────────────────

        /// <summary>
        /// IPlugin entry point. Called by Dataverse for every registered step.
        /// Do NOT override this method. Override ExecutePlugin instead.
        /// </summary>
        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
                throw new ArgumentNullException(nameof(serviceProvider));

            // ── Extract services ──────────────────────────────────────────
            var tracingService = (ITracingService)serviceProvider
                .GetService(typeof(ITracingService));

            var executionContext = (IPluginExecutionContext)serviceProvider
                .GetService(typeof(IPluginExecutionContext));

            var serviceFactory = (IOrganizationServiceFactory)serviceProvider
                .GetService(typeof(IOrganizationServiceFactory));

            // ── Build plugin context ──────────────────────────────────────
            var pluginContext = new PluginContext(
                executionContext,
                serviceFactory,
                tracingService,
                UnsecureConfig,
                SecureConfig
            );

            var stopwatch = Stopwatch.StartNew();

            try
            {
                tracingService.Trace(
                    "[{0}] START | Entity: {1} | Message: {2} | Stage: {3} | Depth: {4} | UserId: {5}",
                    PluginName,
                    executionContext.PrimaryEntityName,
                    executionContext.MessageName,
                    executionContext.Stage,
                    executionContext.Depth,
                    executionContext.InitiatingUserId
                );

                // ── Depth guard — prevents infinite plugin trigger loops ───
                if (executionContext.Depth > MaxDepth)
                {
                    tracingService.Trace(
                        "[{0}] Skipping — depth {1} exceeds max {2}. This was triggered by another plugin.",
                        PluginName,
                        executionContext.Depth,
                        MaxDepth
                    );
                    return;
                }

                // ── Delegate to concrete plugin implementation ─────────────
                ExecutePlugin(pluginContext);

                stopwatch.Stop();
                tracingService.Trace(
                    "[{0}] END | Duration: {1}ms",
                    PluginName,
                    stopwatch.ElapsedMilliseconds
                );
            }
            catch (InvalidPluginExecutionException)
            {
                // These are intentional business rule violations — rethrow as-is
                // The message will be shown to the user
                tracingService.Trace(
                    "[{0}] InvalidPluginExecutionException thrown (business rule block). Duration: {1}ms",
                    PluginName,
                    stopwatch.ElapsedMilliseconds
                );
                throw;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                tracingService.Trace(
                    "[{0}] UNHANDLED EXCEPTION | {1}: {2}\nStack: {3}\nDuration: {4}ms",
                    PluginName,
                    ex.GetType().Name,
                    ex.Message,
                    ex.StackTrace,
                    stopwatch.ElapsedMilliseconds
                );

                // Wrap in InvalidPluginExecutionException with a user-friendly message
                throw new InvalidPluginExecutionException(
                    $"An unexpected error occurred in {PluginName}. " +
                    $"Please contact your administrator. Reference: [{ex.GetType().Name}]",
                    ex
                );
            }
        }

        // ── Abstract Method — Override in Each Plugin ───────────────────────

        /// <summary>
        /// Override this in each concrete plugin class.
        /// All infrastructure (logging, error handling, depth check) is handled by PluginBase.
        /// Throw <see cref="InvalidPluginExecutionException"/> to block the operation
        /// and show a message to the user.
        /// </summary>
        /// <param name="context">Strongly-typed plugin context with all services</param>
        protected abstract void ExecutePlugin(PluginContext context);
    }
}

// ============================================================================
// SHARED: PluginContext.cs — Strongly-Typed Plugin Context Wrapper
// ============================================================================
// PURPOSE:
// Wraps IPluginExecutionContext, IOrganizationService, and ITracingService
// into a single clean object. Plugins work with this instead of raw services.
//
// BENEFITS:
//  - No more 10 lines of boilerplate at the top of every plugin
//  - Type-safe access to Target, PreImage, PostImage
//  - Built-in helpers: GetTarget<T>, GetPreImage<T>, GetAttribute<T>
//  - Two service instances: AdminService (SYSTEM) + UserService (caller)
//  - Structured Trace() method with automatic formatting
// ============================================================================

using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Halyse.Dataverse.Plugins.Shared
{
    /// <summary>
    /// Strongly-typed context wrapper for all plugin execution data and services.
    /// </summary>
    public class PluginContext
    {
        // ── Raw platform objects (accessible if needed) ──────────────────
        public IPluginExecutionContext ExecutionContext { get; }
        public ITracingService         TracingService  { get; }

        // ── Organization Services ─────────────────────────────────────────
        /// <summary>
        /// Service running as the SYSTEM user — bypasses field-level security.
        /// Use for: creating audit records, reading config, cross-entity ops.
        /// </summary>
        public IOrganizationService AdminService { get; }

        /// <summary>
        /// Service running as the INITIATING user — respects security roles.
        /// Use for: operations that should respect user permissions.
        /// </summary>
        public IOrganizationService UserService { get; }

        // ── Execution Metadata ────────────────────────────────────────────
        public string  EntityName   => ExecutionContext.PrimaryEntityName;
        public string  MessageName  => ExecutionContext.MessageName;
        public int     Stage        => ExecutionContext.Stage;
        public int     Depth        => ExecutionContext.Depth;
        public Guid    UserId       => ExecutionContext.InitiatingUserId;
        public Guid    RecordId     => ExecutionContext.PrimaryEntityId;
        public bool    IsCreate     => MessageName.Equals("Create",     StringComparison.OrdinalIgnoreCase);
        public bool    IsUpdate     => MessageName.Equals("Update",     StringComparison.OrdinalIgnoreCase);
        public bool    IsDelete     => MessageName.Equals("Delete",     StringComparison.OrdinalIgnoreCase);
        public bool    IsAssign     => MessageName.Equals("Assign",     StringComparison.OrdinalIgnoreCase);
        public bool    IsSetState   => MessageName.Equals("SetStateDynamicEntity", StringComparison.OrdinalIgnoreCase)
                                    || MessageName.Equals("SetState",   StringComparison.OrdinalIgnoreCase);

        // ── Config ────────────────────────────────────────────────────────
        public string UnsecureConfig { get; }
        public string SecureConfig   { get; }

        // ── Constructor ───────────────────────────────────────────────────
        public PluginContext(
            IPluginExecutionContext executionContext,
            IOrganizationServiceFactory serviceFactory,
            ITracingService tracingService,
            string unsecureConfig,
            string secureConfig)
        {
            ExecutionContext = executionContext ?? throw new ArgumentNullException(nameof(executionContext));
            TracingService  = tracingService   ?? throw new ArgumentNullException(nameof(tracingService));
            UnsecureConfig  = unsecureConfig   ?? string.Empty;
            SecureConfig    = secureConfig     ?? string.Empty;

            // System-level service (runs as SYSTEM, bypasses security)
            AdminService = serviceFactory.CreateOrganizationService(null);

            // User-level service (runs as initiating user, respects security)
            UserService  = serviceFactory.CreateOrganizationService(executionContext.InitiatingUserId);
        }

        // ── Target Helpers ────────────────────────────────────────────────

        /// <summary>
        /// Gets the Target entity from InputParameters.
        /// For Create/Update: contains the entity being saved (late-bound).
        /// </summary>
        public Entity GetTarget()
        {
            if (ExecutionContext.InputParameters.Contains("Target") &&
                ExecutionContext.InputParameters["Target"] is Entity entity)
            {
                return entity;
            }
            return null;
        }

        /// <summary>
        /// Gets the Target as an EntityReference (for Delete/Assign messages).
        /// </summary>
        public EntityReference GetTargetReference()
        {
            if (ExecutionContext.InputParameters.Contains("Target") &&
                ExecutionContext.InputParameters["Target"] is EntityReference reference)
            {
                return reference;
            }
            return null;
        }

        // ── Image Helpers ─────────────────────────────────────────────────

        /// <summary>
        /// Gets the Pre-Image — snapshot of the record BEFORE the operation.
        /// Must be registered in Plugin Registration Tool with this exact name.
        /// </summary>
        /// <param name="imageName">Image alias as registered in PRT (default: "PreImage")</param>
        public Entity GetPreImage(string imageName = "PreImage")
        {
            if (ExecutionContext.PreEntityImages.Contains(imageName))
                return ExecutionContext.PreEntityImages[imageName];
            return null;
        }

        /// <summary>
        /// Gets the Post-Image — snapshot of the record AFTER the operation.
        /// Only available in Post-Operation stage.
        /// Must be registered in Plugin Registration Tool with this exact name.
        /// </summary>
        /// <param name="imageName">Image alias as registered in PRT (default: "PostImage")</param>
        public Entity GetPostImage(string imageName = "PostImage")
        {
            if (ExecutionContext.PostEntityImages.Contains(imageName))
                return ExecutionContext.PostEntityImages[imageName];
            return null;
        }

        // ── Attribute Helpers ─────────────────────────────────────────────

        /// <summary>
        /// Gets a typed attribute value from an entity with null safety.
        /// Checks the provided entity first, then falls back to a fallback entity.
        /// </summary>
        /// <typeparam name="T">Expected attribute type</typeparam>
        /// <param name="entity">Primary entity to check</param>
        /// <param name="attributeName">Logical name of the attribute</param>
        /// <param name="fallback">Fallback entity (e.g., PreImage) if not in primary</param>
        /// <param name="defaultValue">Default if not found anywhere</param>
        public T GetAttribute<T>(Entity entity, string attributeName,
            Entity fallback = null, T defaultValue = default)
        {
            // Check primary entity first
            if (entity != null && entity.Contains(attributeName) && entity[attributeName] != null)
            {
                try { return entity.GetAttributeValue<T>(attributeName); }
                catch { /* Type mismatch — fall through */ }
            }

            // Check fallback (e.g., PreImage for updates)
            if (fallback != null && fallback.Contains(attributeName) && fallback[attributeName] != null)
            {
                try { return fallback.GetAttributeValue<T>(attributeName); }
                catch { /* Type mismatch — fall through */ }
            }

            return defaultValue;
        }

        /// <summary>
        /// Checks if a specific attribute was included in the current update.
        /// Returns false if the attribute is not in the Target (not being changed).
        /// </summary>
        public bool IsAttributeChanged(string attributeName)
        {
            var target = GetTarget();
            return target != null && target.Contains(attributeName);
        }

        // ── Logging Helpers ───────────────────────────────────────────────

        /// <summary>
        /// Writes a formatted trace message using ITracingService.
        /// Visible in Plugin Profiler and System Job error details.
        /// </summary>
        public void Trace(string message, params object[] args)
        {
            try
            {
                TracingService.Trace(string.Format(message, args));
            }
            catch
            {
                // Trace failures should never crash the plugin
                TracingService.Trace(message);
            }
        }

        // ── Query Helpers ─────────────────────────────────────────────────

        /// <summary>
        /// Retrieves a single record by ID with selected columns.
        /// </summary>
        public Entity Retrieve(string entityName, Guid id, params string[] columns)
        {
            try
            {
                var columnSet = columns.Length > 0
                    ? new ColumnSet(columns)
                    : new ColumnSet(true);
                return AdminService.Retrieve(entityName, id, columnSet);
            }
            catch (Exception ex)
            {
                Trace("Retrieve failed for {0}({1}): {2}", entityName, id, ex.Message);
                throw;
            }
        }

        /// <summary>
        /// Throws an InvalidPluginExecutionException — blocks the operation
        /// and shows the message to the end user.
        /// </summary>
        /// <param name="userMessage">Message shown to the user in the form error dialog</param>
        public void Block(string userMessage)
        {
            Trace("Blocking operation: {0}", userMessage);
            throw new InvalidPluginExecutionException(userMessage);
        }
    }
}

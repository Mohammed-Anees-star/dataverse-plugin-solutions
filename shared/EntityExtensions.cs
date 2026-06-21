// ============================================================================
// SHARED: EntityExtensions.cs — Extension Methods for Entity Operations
// ============================================================================
// PURPOSE:
// Extension methods that make working with Dataverse Entity objects cleaner,
// more readable, and less error-prone throughout all plugin code.
//
// USAGE:
//   entity.GetString("name")
//   entity.GetMoney("revenue")
//   entity.GetOptionSet("statuscode")
//   entity.GetLookupId("parentaccountid")
//   entity.SafeSet("revenue", moneyValue)  // only sets if value changed
// ============================================================================

using System;
using Microsoft.Xrm.Sdk;

namespace Halyse.Dataverse.Plugins.Shared
{
    /// <summary>
    /// Extension methods for the Dataverse Entity class.
    /// Provides null-safe, typed attribute access across all plugin code.
    /// </summary>
    public static class EntityExtensions
    {
        // ── Typed Getters ─────────────────────────────────────────────────

        /// <summary>Gets a string attribute value, or empty string if not present.</summary>
        public static string GetString(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<string>(attributeName) ?? string.Empty;

        /// <summary>Gets a decimal money value, or 0 if not present.</summary>
        public static decimal GetMoney(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<Money>(attributeName)?.Value ?? 0m;

        /// <summary>Gets an integer attribute value, or 0 if not present.</summary>
        public static int GetInt(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<int>(attributeName) ?? 0;

        /// <summary>Gets a boolean attribute value, or false if not present.</summary>
        public static bool GetBool(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<bool>(attributeName) ?? false;

        /// <summary>Gets a DateTime value, or DateTime.MinValue if not present.</summary>
        public static DateTime GetDateTime(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<DateTime>(attributeName) ?? DateTime.MinValue;

        /// <summary>Gets a Guid from an EntityReference lookup attribute. Returns Guid.Empty if not set.</summary>
        public static Guid GetLookupId(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<EntityReference>(attributeName)?.Id ?? Guid.Empty;

        /// <summary>Gets the name portion of an EntityReference lookup.</summary>
        public static string GetLookupName(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<EntityReference>(attributeName)?.Name ?? string.Empty;

        /// <summary>Gets the entity logical name from an EntityReference lookup.</summary>
        public static string GetLookupEntityName(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<EntityReference>(attributeName)?.LogicalName ?? string.Empty;

        /// <summary>Gets the Value of an OptionSetValue (choice field). Returns -1 if not present.</summary>
        public static int GetOptionSet(this Entity entity, string attributeName)
            => entity?.GetAttributeValue<OptionSetValue>(attributeName)?.Value ?? -1;

        /// <summary>Checks whether an attribute exists and has a non-null value on the entity.</summary>
        public static bool HasValue(this Entity entity, string attributeName)
            => entity != null && entity.Contains(attributeName) && entity[attributeName] != null;

        // ── Smart Setters ─────────────────────────────────────────────────

        /// <summary>
        /// Sets a Money attribute only if the value has actually changed.
        /// Prevents unnecessary dirty flags on plugin-triggered updates.
        /// </summary>
        public static void SetIfChanged(this Entity target, Entity preImage,
            string attributeName, Money newValue)
        {
            var currentValue = preImage?.GetMoney(attributeName) ?? 0m;
            var newDecimal   = newValue?.Value ?? 0m;

            if (currentValue != newDecimal)
                target[attributeName] = newValue;
        }

        /// <summary>
        /// Sets a string attribute only if the value has actually changed.
        /// </summary>
        public static void SetIfChanged(this Entity target, Entity preImage,
            string attributeName, string newValue)
        {
            var currentValue = preImage?.GetString(attributeName) ?? string.Empty;
            if (!string.Equals(currentValue, newValue, StringComparison.Ordinal))
                target[attributeName] = newValue;
        }

        /// <summary>
        /// Sets an OptionSetValue only if the value has changed.
        /// </summary>
        public static void SetIfChanged(this Entity target, Entity preImage,
            string attributeName, int newOptionValue)
        {
            var currentValue = preImage?.GetOptionSet(attributeName) ?? -1;
            if (currentValue != newOptionValue)
                target[attributeName] = new OptionSetValue(newOptionValue);
        }

        // ── Merge Helper ──────────────────────────────────────────────────

        /// <summary>
        /// Returns the value from 'updated' entity if present,
        /// otherwise falls back to 'original' entity.
        /// Essential for plugins that need the "effective" value during updates.
        /// </summary>
        public static T GetEffective<T>(this Entity updated, Entity original,
            string attributeName, T defaultValue = default)
        {
            if (updated != null && updated.Contains(attributeName) && updated[attributeName] != null)
            {
                try { return updated.GetAttributeValue<T>(attributeName); }
                catch { /* type mismatch */ }
            }

            if (original != null && original.Contains(attributeName) && original[attributeName] != null)
            {
                try { return original.GetAttributeValue<T>(attributeName); }
                catch { /* type mismatch */ }
            }

            return defaultValue;
        }

        // ── EntityReference Helpers ───────────────────────────────────────

        /// <summary>Creates an EntityReference from an entity name and GUID string.</summary>
        public static EntityReference ToRef(string entityName, string guidString)
        {
            if (Guid.TryParse(guidString, out Guid id))
                return new EntityReference(entityName, id);
            throw new ArgumentException($"Invalid GUID format: {guidString}", nameof(guidString));
        }

        /// <summary>Creates a Money value from a decimal.</summary>
        public static Money ToMoney(decimal value) => new Money(value);

        /// <summary>Creates an OptionSetValue from an integer.</summary>
        public static OptionSetValue ToOptionSet(int value) => new OptionSetValue(value);
    }
}

// ============================================================================
// SHARED: SecureConfigHelper.cs — Plugin Configuration Parser
// ============================================================================
// PURPOSE:
// Plugins receive two optional configuration strings from PRT registration:
//   - UnsecureConfig: visible to anyone with access to the solution
//   - SecureConfig:   encrypted, only visible to system admins
//
// This helper parses both as key=value pairs (semicolon-separated).
//
// USAGE IN PRT:
//   Unsecure: endpoint=https://erp.example.com;timeout=30
//   Secure:   apikey=abc123;secret=xyz789
//
// USAGE IN PLUGIN:
//   var config = new SecureConfigHelper(context.UnsecureConfig, context.SecureConfig);
//   string endpoint = config.GetUnsecure("endpoint", "https://default.example.com");
//   string apiKey   = config.GetSecure("apikey");
// ============================================================================

using System;
using System.Collections.Generic;

namespace Halyse.Dataverse.Plugins.Shared
{
    /// <summary>
    /// Parses plugin unsecure and secure configuration strings.
    /// </summary>
    public class SecureConfigHelper
    {
        private readonly Dictionary<string, string> _unsecure;
        private readonly Dictionary<string, string> _secure;

        public SecureConfigHelper(string unsecureConfig, string secureConfig)
        {
            _unsecure = Parse(unsecureConfig);
            _secure   = Parse(secureConfig);
        }

        /// <summary>Gets a value from the unsecure config, or returns the default.</summary>
        public string GetUnsecure(string key, string defaultValue = "")
        {
            return _unsecure.TryGetValue(key.ToLowerInvariant(), out var val)
                ? val : defaultValue;
        }

        /// <summary>Gets a value from the secure (encrypted) config, or returns the default.</summary>
        public string GetSecure(string key, string defaultValue = "")
        {
            return _secure.TryGetValue(key.ToLowerInvariant(), out var val)
                ? val : defaultValue;
        }

        /// <summary>Gets an integer from unsecure config.</summary>
        public int GetInt(string key, int defaultValue = 0)
        {
            var val = GetUnsecure(key);
            return int.TryParse(val, out var result) ? result : defaultValue;
        }

        /// <summary>Gets a boolean from unsecure config.</summary>
        public bool GetBool(string key, bool defaultValue = false)
        {
            var val = GetUnsecure(key);
            return bool.TryParse(val, out var result) ? result : defaultValue;
        }

        /// <summary>
        /// Parses "key1=value1;key2=value2" into a dictionary.
        /// Keys are normalized to lowercase.
        /// </summary>
        private static Dictionary<string, string> Parse(string config)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(config))
                return dict;

            foreach (var pair in config.Split(';'))
            {
                var trimmed = pair.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                var eqIndex = trimmed.IndexOf('=');
                if (eqIndex <= 0) continue;

                var key   = trimmed.Substring(0, eqIndex).Trim().ToLowerInvariant();
                var value = trimmed.Substring(eqIndex + 1).Trim();
                dict[key] = value;
            }

            return dict;
        }
    }
}

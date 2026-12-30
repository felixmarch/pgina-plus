using System;
using System.Collections.Generic;

namespace pGina.Shared.Types
{
    /// <summary>
    /// Optional marker interface for plugins that report an unreachable server with
    /// <see cref="ServerAvailability.ReportUnavailable"/>.  Only such plugins take part
    /// in the optional offline logon.  The interface has no members and does not change
    /// the stages of a plugin.
    /// </summary>
    public interface IReportsServerAvailability
    {
    }

    /// <summary>
    /// Lets a plugin tell the difference between "the server rejected the user" and
    /// "the server could not be reached".  The reports are only evaluated if the
    /// optional offline logon is enabled; otherwise they have no effect.
    /// </summary>
    public static class ServerAvailability
    {
        private const string UnavailableKey = "pGina.ServerUnavailable";
        private const string OfflineKey = "pGina.OfflineLogon";

        /// <summary>
        /// Call this in AuthenticateUser, AuthorizeUser or AuthenticatedUserGateway when
        /// the server of the plugin could not be reached (DNS failure, refused connection,
        /// timeout).  Never call it when the server answered and rejected the user.
        /// </summary>
        public static void ReportUnavailable(SessionProperties properties, Guid pluginId)
        {
            if (properties == null)
                return;
            lock (properties)
            {
                HashSet<Guid> set = GetSet(properties);
                if (set == null)
                {
                    set = new HashSet<Guid>();
                    properties.AddTrackedObject(UnavailableKey, set);
                }
                set.Add(pluginId);
            }
        }

        /// <summary>
        /// true if the plugin reported its server as unreachable during this logon.
        /// </summary>
        public static bool IsUnavailable(SessionProperties properties, Guid pluginId)
        {
            if (properties == null)
                return false;
            lock (properties)
            {
                HashSet<Guid> set = GetSet(properties);
                return set != null && set.Contains(pluginId);
            }
        }

        /// <summary>
        /// true if this logon was accepted with cached credentials (offline logon).
        /// </summary>
        public static bool IsOfflineLogon(SessionProperties properties)
        {
            return properties != null && TryGet(properties, OfflineKey) is bool && (bool)TryGet(properties, OfflineKey);
        }

        /// <summary>
        /// Used by the pGina core to mark a logon as offline logon.
        /// </summary>
        public static void MarkOfflineLogon(SessionProperties properties)
        {
            properties.AddTrackedObject(OfflineKey, true);
        }

        private static HashSet<Guid> GetSet(SessionProperties properties)
        {
            return TryGet(properties, UnavailableKey) as HashSet<Guid>;
        }

        private static object TryGet(SessionProperties properties, string key)
        {
            try
            {
                return properties.GetTrackedObject(key);
            }
            catch (KeyNotFoundException)
            {
                return null;
            }
        }
    }
}

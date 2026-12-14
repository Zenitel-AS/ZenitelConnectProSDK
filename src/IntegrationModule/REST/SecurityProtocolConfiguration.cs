using System.Net;
using System.Threading;

namespace Zenitel.IntegrationModule.REST
{
    /// <summary>
    /// Enables the TLS versions used towards the Zenitel Connect server.
    /// ServicePointManager.SecurityProtocol is process-wide, so it is set once per process
    /// (adding to what the host already enabled) instead of being overwritten on every request.
    /// </summary>
    internal static class SecurityProtocolConfiguration
    {
        private static int _applied;

        internal static void EnsureApplied()
        {
            if (Interlocked.Exchange(ref _applied, 1) == 1)
                return;

#if NET48
            // .NET Framework 4.8: Use TLS 1.3, 1.2, 1.1, and 1.0
            ServicePointManager.SecurityProtocol |=
                SecurityProtocolType.Tls13 |
                SecurityProtocolType.Tls12 |
                SecurityProtocolType.Tls11 |
                SecurityProtocolType.Tls;
#else
            // Other frameworks: Use TLS 1.2, 1.1, and 1.0
            ServicePointManager.SecurityProtocol |=
                SecurityProtocolType.Tls12 |
                SecurityProtocolType.Tls11 |
                SecurityProtocolType.Tls;
#endif
        }
    }
}

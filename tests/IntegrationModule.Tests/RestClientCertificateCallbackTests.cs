using System;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Threading.Tasks;
using Xunit;
using Zenitel.IntegrationModule.REST;

namespace IntegrationModule.Tests
{
    /// <summary>
    /// Tests that touch the process-wide ServicePointManager state. Kept out of parallel execution.
    /// </summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class ServicePointManagerCollection
    {
        public const string Name = "ServicePointManager";
    }

    /// <summary>
    /// RestClient must not append to the static ServicePointManager.ServerCertificateValidationCallback
    /// on every request (the invocation list then grows for the lifetime of the process).
    /// </summary>
    [Collection(ServicePointManagerCollection.Name)]
    public class RestClientCertificateCallbackTests
    {
        private const int RequestCount = 300;

        private static int GlobalCallbackCount()
        {
            return ServicePointManager.ServerCertificateValidationCallback?.GetInvocationList().Length ?? 0;
        }

        /// <summary>
        /// Returns a loopback port with nothing listening on it.
        /// </summary>
        private static int GetClosedLoopbackPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        [Fact]
        public async Task GetAsync_DoesNotGrowGlobalCertificateValidationCallback()
        {
            RemoteCertificateValidationCallback original = ServicePointManager.ServerCertificateValidationCallback;
            SecurityProtocolType originalProtocol = ServicePointManager.SecurityProtocol;
            try
            {
                string port = GetClosedLoopbackPort().ToString();
                RestClient client = new RestClient
                {
                    ServerAddress = "127.0.0.1",
                    HttpEncryptedPort = port,
                    HttpUnencryptedPort = port,
                    UseEncryption = true,
                    UserName = "test",
                    Password = "test",
                    Timeout = 500
                };

                int before = GlobalCallbackCount();

                // Nothing is listening, so every request fails. The request is still built
                // (including the certificate callback setup) before the connection attempt.
                int failed = 0;
                Task[] requests = new Task[RequestCount];
                for (int i = 0; i < RequestCount; i++)
                {
                    requests[i] = Task.Run(async () =>
                    {
                        try
                        {
                            await client.GetAsync("/api/system/devices_accounts");
                        }
                        catch (Exception)
                        {
                            System.Threading.Interlocked.Increment(ref failed);
                        }
                    });
                }
                await Task.WhenAll(requests);

                Assert.Equal(RequestCount, failed);
                Assert.Equal(before, GlobalCallbackCount());
            }
            finally
            {
                ServicePointManager.ServerCertificateValidationCallback = original;
                ServicePointManager.SecurityProtocol = originalProtocol;
            }
        }
    }
}

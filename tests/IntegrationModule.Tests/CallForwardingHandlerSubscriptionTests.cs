using ConnectPro;
using ConnectPro.Handlers;
using Wamp.Client;
using Xunit;
using Zenitel.IntegrationModule.REST;

namespace IntegrationModule.Tests
{
    /// <summary>
    /// CallForwardingHandler must not stack up OnDeviceListChange subscriptions when the
    /// connected event is raised more than once without a disconnect in between.
    /// </summary>
    public class CallForwardingHandlerSubscriptionTests
    {
        [Fact]
        public void RepeatedConnect_SubscribesToDeviceListChangeOnce()
        {
            var collections = new Collections();
            var events = new Events();
            var wamp = new WampClient();
            var rest = new RestClient { ServerAddress = "127.0.0.1", UseEncryption = false, HttpUnencryptedPort = "1", UserName = "u", Password = "p", Timeout = 2000 };

            using (var handler = new CallForwardingHandler(ref collections, ref events, ref wamp, ref rest, "127.0.0.1"))
            {
                events.OnConnectionChanged.Invoke(this, true);
                events.OnConnectionChanged.Invoke(this, true);
                events.OnConnectionChanged.Invoke(this, true);

                Assert.Equal(1, events.OnDeviceListChange?.GetInvocationList().Length ?? 0);

                events.OnConnectionChanged.Invoke(this, false);

                Assert.Null(events.OnDeviceListChange);
            }
        }
    }
}

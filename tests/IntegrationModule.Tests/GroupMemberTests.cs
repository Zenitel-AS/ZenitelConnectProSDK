using ConnectPro;
using ConnectPro.Handlers;
using System.Threading.Tasks;
using Wamp.Client;
using Xunit;
using Zenitel.IntegrationModule.REST;
using static Wamp.Client.WampClient;

namespace IntegrationModule.Tests
{
    /// <summary>
    /// Group member add / remove must never throw, also when Zenitel Connect Pro is unreachable
    /// or does not support the request.
    /// </summary>
    public class GroupMemberTests
    {
        [Fact]
        public void WampPutAndDelete_NotConnected_ReturnNoResponseWithoutThrowing()
        {
            var wamp = new WampClient();

            var put = wamp.PutGroupMember("801", "101");
            var del = wamp.DeleteGroupMember("801", "alldirno");

            Assert.Equal(ResponseType.WampNoResponce, put.WampResponse);
            Assert.Equal(ResponseType.WampNoResponce, del.WampResponse);
            Assert.False(put.NotSupported);
        }

        [Theory]
        [InlineData(null, "101")]
        [InlineData("801", "")]
        [InlineData(" ", " ")]
        public void WampPut_MissingArguments_Fails(string group, string dirno)
        {
            var result = new WampClient().PutGroupMember(group, dirno);
            Assert.Equal(ResponseType.WampRequestFailed, result.WampResponse);
        }

        [Fact]
        public async Task Handler_ServerUnreachable_ReturnsFailedResultWithoutThrowing()
        {
            var collections = new Collections();
            var events = new Events();
            var wamp = new WampClient();
            // Nothing listens on this port: the REST fallback fails fast with connection refused.
            var rest = new RestClient { ServerAddress = "127.0.0.1", UseEncryption = false, HttpUnencryptedPort = "1", UserName = "u", Password = "p", Timeout = 2000 };

            using (var handler = new BroadcastingHandler(ref collections, ref events, ref wamp, ref rest, "127.0.0.1"))
            {
                var added = await handler.AddGroupMember("801", "101");
                var removed = await handler.RemoveGroupMember("801", "101");
                var cleared = await handler.RemoveAllGroupMembers("801");

                Assert.False(added.Success);
                Assert.False(removed.Success);
                Assert.False(cleared.Success);
                Assert.False(string.IsNullOrEmpty(added.Message));
            }
        }

        [Fact]
        public async Task Handler_MissingArguments_ReturnsFailedResult()
        {
            var collections = new Collections();
            var events = new Events();
            var wamp = new WampClient();
            RestClient rest = null;

            using (var handler = new BroadcastingHandler(ref collections, ref events, ref wamp, ref rest, "127.0.0.1"))
            {
                var result = await handler.AddGroupMember("", null);
                Assert.False(result.Success);
                Assert.False(result.NotSupported);
            }
        }
    }
}

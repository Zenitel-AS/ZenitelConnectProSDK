using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using WampSharp.Core.Serialization;
using WampSharp.V2.Core.Contracts;
using WampSharp.V2.Rpc;

namespace Wamp.Client
{
    public partial class WampClient
    {
        /***********************************************************************************************************************/
        /********************                         Group Members - PUT / DELETE                           *******************/
        /***********************************************************************************************************************/

        /// <summary>
        /// Result of a group member add (<see cref="PutGroupMember"/>) or remove (<see cref="DeleteGroupMember"/>) request.
        /// </summary>
        public class wamp_group_member_response : wamp_response
        {
            /// <summary>
            /// True when the connected Zenitel Connect Pro does not provide the group member API
            /// (the WAMP procedure is not registered). Older Connect Pro versions report this.
            /// </summary>
            public bool NotSupported { get; set; }

            /// <summary>
            /// Number of memberships changed: "added_cnt" for PUT (0 if already a member), "delete_cnt" for DELETE.
            /// </summary>
            public int Count { get; set; }

            /// <summary>
            /// Directory numbers that were added ("added") or removed ("deleted").
            /// </summary>
            public List<string> Members { get; set; } = new List<string>();

            /// <summary>
            /// Directory number of the group, as reported by the server.
            /// </summary>
            public string Group { get; set; }

            /// <summary>
            /// Raw JSON payload returned by the server (result on success, error details on failure), if any.
            /// </summary>
            public string RawPayload { get; set; }
        }

        /// <summary>
        /// Adds a member to a broadcast group (<c>com.zenitel.group.member.put</c>).
        /// This method never throws. If the connected Zenitel Connect Pro does not support the request,
        /// <see cref="wamp_group_member_response.NotSupported"/> is set and the request is reported as failed.
        /// </summary>
        /// <param name="groupDirno">Directory number of the group.</param>
        /// <param name="dirno">Directory number of the new group member.</param>
        /// <returns>The outcome of the request, including "added_cnt" as <see cref="wamp_group_member_response.Count"/>.</returns>
        /***********************************************************************************************************************/
        public wamp_group_member_response PutGroupMember(string groupDirno, string dirno)
        /***********************************************************************************************************************/
        {
            return InvokeGroupMemberRpc("PutGroupMember", PutWampGroupMember, groupDirno, dirno, "added_cnt", "added");
        }

        /// <summary>
        /// Removes a member, or all members, from a group (<c>com.zenitel.group.member.delete</c>).
        /// This method never throws. If the connected Zenitel Connect Pro does not support the request,
        /// <see cref="wamp_group_member_response.NotSupported"/> is set and the request is reported as failed.
        /// </summary>
        /// <param name="groupDirno">Directory number of the group.</param>
        /// <param name="dirno">Directory number of the member to remove. Use "alldirno" to remove all members of the group.</param>
        /// <returns>The outcome of the request, including "delete_cnt" as <see cref="wamp_group_member_response.Count"/>.</returns>
        /***********************************************************************************************************************/
        public wamp_group_member_response DeleteGroupMember(string groupDirno, string dirno)
        /***********************************************************************************************************************/
        {
            return InvokeGroupMemberRpc("DeleteGroupMember", DeleteWampGroupMember, groupDirno, dirno, "delete_cnt", "deleted");
        }

        /***********************************************************************************************************************/
        private wamp_group_member_response InvokeGroupMemberRpc(string operationName, string procedure, string groupDirno, string dirno,
                                                                string countField, string membersField)
        /***********************************************************************************************************************/
        {
            var wampResp = new wamp_group_member_response();

            try
            {
                if (string.IsNullOrWhiteSpace(groupDirno) || string.IsNullOrWhiteSpace(dirno))
                {
                    wampResp.WampResponse = ResponseType.WampRequestFailed;
                    wampResp.CompletionText = operationName + " failed: group_dirno and dirno are required.";
                    return wampResp;
                }

                if (!TryGetActiveRpcCatalog(out var realmProxy, out _, operationName))
                {
                    wampResp.WampResponse = ResponseType.WampNoResponce;
                    wampResp.CompletionText = operationName + ". Not connected to WAMP.";
                    return wampResp;
                }

                var payload = new Dictionary<string, object>
                {
                    ["group_dirno"] = groupDirno.Trim(),
                    ["dirno"] = dirno.Trim()
                };

                var rpcCallback = new PayloadRpcCallback();

                // Payload is sent both as the single positional argument and as kwargs, matching the other Connect Pro RPCs.
                realmProxy.RpcCatalog.Invoke(rpcCallback,
                                             new CallOptions(),
                                             procedure,
                                             new object[] { payload },
                                             payload);

                // Wait time limited for a reply from the WAMP-protocol (up to ~2 s)
                int loopCount = 0;
                const int sleepTime = 10;
                while (!rpcCallback.RespRecv && loopCount++ < 200)
                    Thread.Sleep(sleepTime);

                wampResp.RawPayload = rpcCallback.Payload;

                if (!rpcCallback.RespRecv)
                {
                    wampResp.WampResponse = ResponseType.WampNoResponce;
                    wampResp.CompletionText = operationName + ". No response from WAMP.";
                }
                else if (rpcCallback.CompletedSuccessfully)
                {
                    wampResp.WampResponse = ResponseType.WampRequestSucceeded;
                    wampResp.CompletionText = operationName + " successfully completed.";
                    ParseGroupMemberResult(wampResp, rpcCallback.Payload, countField, membersField);
                }
                else
                {
                    wampResp.WampResponse = ResponseType.WampRequestFailed;
                    wampResp.NotSupported = string.Equals(rpcCallback.ErrorUri, WampErrorNoSuchProcedure, StringComparison.OrdinalIgnoreCase);
                    wampResp.CompletionText = wampResp.NotSupported
                        ? operationName + " is not supported by the connected Zenitel Connect Pro (" + procedure + " not available)."
                        : operationName + " failed: " + rpcCallback.ErrorUri
                          + (string.IsNullOrEmpty(rpcCallback.Payload) ? string.Empty : " " + rpcCallback.Payload);
                }

                OnChildLogString?.Invoke(this, wampResp.CompletionText);
            }
            catch (Exception ex)
            {
                wampResp.WampResponse = ResponseType.WampRequestFailed;
                wampResp.CompletionText = operationName + " failed: " + ex.Message;
                HandleExpectedRpcFailure(operationName, ex);
            }

            return wampResp;
        }

        /***********************************************************************************************************************/
        private void ParseGroupMemberResult(wamp_group_member_response wampResp, string payload, string countField, string membersField)
        /***********************************************************************************************************************/
        {
            if (string.IsNullOrWhiteSpace(payload))
                return;

            try
            {
                JToken token = JToken.Parse(payload);

                // The result may arrive wrapped in a positional argument array.
                if (token is JArray arr && arr.Count > 0 && arr[0] is JObject)
                    token = arr[0];

                if (!(token is JObject obj))
                    return;

                JToken count = obj[countField];
                if (count != null && count.Type == JTokenType.Integer)
                    wampResp.Count = count.Value<int>();

                if (obj[membersField] is JArray members)
                    wampResp.Members = members.Select(m => m.ToString()).ToList();

                JToken group = obj["group"];
                if (group != null && group.Type != JTokenType.Null)
                    wampResp.Group = group.ToString();
            }
            catch (Exception ex)
            {
                // A response we can not parse does not change the outcome of the request.
                OnChildLogString?.Invoke(this, "Could not parse group member response: " + ex.Message);
            }
        }

        /// <summary>
        /// RPC callback that keeps the first result argument (or error details) as JSON text.
        /// </summary>
        private class PayloadRpcCallback : IWampRawRpcOperationClientCallback
        {
            public volatile bool RespRecv;
            public bool CompletedSuccessfully;
            public string ErrorUri = string.Empty;
            public string Payload;

            private static string ToJson<TMessage>(IWampFormatter<TMessage> formatter, TMessage message)
            {
                try
                {
                    object value = formatter.Deserialize<object>(message);
                    return value == null ? null : Newtonsoft.Json.JsonConvert.SerializeObject(value);
                }
                catch
                {
                    return message?.ToString();
                }
            }

            private void Succeeded(string payload)
            {
                Payload = payload;
                CompletedSuccessfully = true;
                RespRecv = true;
            }

            private void Failed(string error, string payload)
            {
                ErrorUri = error ?? string.Empty;
                Payload = payload;
                CompletedSuccessfully = false;
                RespRecv = true;
            }

            public void Result<TMessage>(IWampFormatter<TMessage> formatter, ResultDetails details)
                => Succeeded(null);

            public void Result<TMessage>(IWampFormatter<TMessage> formatter, ResultDetails details, TMessage[] arguments)
                => Succeeded(arguments != null && arguments.Length > 0 ? ToJson(formatter, arguments[0]) : null);

            public void Result<TMessage>(IWampFormatter<TMessage> formatter, ResultDetails details, TMessage[] arguments,
                                         IDictionary<string, TMessage> argumentsKeywords)
            {
                if (arguments != null && arguments.Length > 0)
                {
                    Succeeded(ToJson(formatter, arguments[0]));
                }
                else if (argumentsKeywords != null && argumentsKeywords.Count > 0)
                {
                    var dict = argumentsKeywords.ToDictionary(kv => kv.Key, kv => formatter.Deserialize<object>(kv.Value));
                    Succeeded(Newtonsoft.Json.JsonConvert.SerializeObject(dict));
                }
                else
                {
                    Succeeded(null);
                }
            }

            public void Error<TMessage>(IWampFormatter<TMessage> formatter, TMessage details, string error)
                => Failed(error, null);

            public void Error<TMessage>(IWampFormatter<TMessage> formatter, TMessage details, string error, TMessage[] arguments)
                => Failed(error, arguments != null && arguments.Length > 0 ? ToJson(formatter, arguments[0]) : null);

            public void Error<TMessage>(IWampFormatter<TMessage> formatter, TMessage details, string error, TMessage[] arguments,
                                        TMessage argumentsKeywords)
                => Failed(error, arguments != null && arguments.Length > 0 ? ToJson(formatter, arguments[0]) : ToJson(formatter, argumentsKeywords));
        }
    }
}

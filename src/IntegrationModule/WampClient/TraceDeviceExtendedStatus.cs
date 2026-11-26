using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WampSharp.Core.Serialization;
using WampSharp.V2.Client;
using WampSharp.V2.Core.Contracts;
using WampSharp.V2.PubSub;

namespace Wamp.Client
{

    public partial class WampClient
    {
        private readonly object _traceDeviceExtendedStatusEventGate = new object();

        private TracerDeviceExtendedStatusEvent tracerDeviceExtendedStatusEvent;
        private IAsyncDisposable tracerDeviceExtendedStatusEventDisposable;

        /// <summary>
        /// Occurs when extended device test status information is published by the WAMP backend.
        /// </summary>
        public event EventHandler<wamp_device_extended_status> OnWampDeviceExtendedStatusEvent;

        /// <summary>
        /// Subscribes to device extended status notifications from the active WAMP realm.
        /// </summary>
        public async void TraceDeviceExtendedStatusEvent()
        {
            await TraceDeviceExtendedStatusEventAsync().ConfigureAwait(false);
        }

        internal async Task TraceDeviceExtendedStatusEventAsync()
        {
            try
            {
                lock (_traceDeviceExtendedStatusEventGate)
                {
                    if (tracerDeviceExtendedStatusEventDisposable != null)
                        return;
                }

                if (_wampRealmProxy == null)
                {
                    OnChildLogString?.Invoke(this, "TraceDeviceExtendedStatusEvent skipped. WAMP realm proxy is not available.");
                    return;
                }

                OnChildLogString?.Invoke(this,
                    "TraceDeviceExtendedStatusEvent starting subscription on current realm. " + GetConnectionDebugStateForRealm(_wampRealmProxy));

                IWampTopicProxy topicProxy = _wampRealmProxy.TopicContainer.GetTopicByUri(TraceDeviceExtendedStatus);

                var tracer = new TracerDeviceExtendedStatusEvent();
                tracer.OnDeviceExtendedStatusEvent += TracerDeviceExtendedStatusEvent_OnRegistrationEvent;
                tracer.OnDebugString += TracerDeviceExtendedStatusEvent_OnDebugString;

                IAsyncDisposable subscription = await topicProxy
                    .Subscribe(tracer, new SubscribeOptions())
                    .ConfigureAwait(false);

                lock (_traceDeviceExtendedStatusEventGate)
                {
                    if (tracerDeviceExtendedStatusEventDisposable != null)
                    {
                        tracer.OnDeviceExtendedStatusEvent -= TracerDeviceExtendedStatusEvent_OnRegistrationEvent;
                        tracer.OnDebugString -= TracerDeviceExtendedStatusEvent_OnDebugString;
                        subscription.DisposeAsync().AsTask().GetAwaiter().GetResult();
                        return;
                    }

                    tracerDeviceExtendedStatusEvent = tracer;
                    tracerDeviceExtendedStatusEventDisposable = subscription;

                    OnChildLogString?.Invoke(this,
                        "TraceDeviceExtendedStatusEvent subscription established. " + GetConnectionDebugStateForRealm(_wampRealmProxy));
                }
            }
            catch (Exception ex)
            {
                OnChildLogString?.Invoke(this, "Exception in TraceDeviceExtendedStatusEvent: " + ex);
            }
        }

        private void TracerDeviceExtendedStatusEvent_OnDebugString(object sender, string e)
        {
            OnChildLogString?.Invoke(this, "Device Extended Status Event: " + e);
        }

        private void TracerDeviceExtendedStatusEvent_OnRegistrationEvent(object sender, wamp_device_extended_status deviceStat)
        {
            OnWampDeviceExtendedStatusEvent?.Invoke(this, deviceStat);
        }

        /// <summary>
        /// Disposes the device extended status subscription and detaches the internal tracer handlers.
        /// </summary>
        public void TraceDeviceExtendedStatusEventDispose()
        {
            TracerDeviceExtendedStatusEvent tracer = null;
            IAsyncDisposable subscription = null;

            lock (_traceDeviceExtendedStatusEventGate)
            {
                tracer = tracerDeviceExtendedStatusEvent;
                subscription = tracerDeviceExtendedStatusEventDisposable;

                tracerDeviceExtendedStatusEvent = null;
                tracerDeviceExtendedStatusEventDisposable = null;
            }

            if (tracer != null)
            {
                tracer.OnDeviceExtendedStatusEvent -= TracerDeviceExtendedStatusEvent_OnRegistrationEvent;
                tracer.OnDebugString -= TracerDeviceExtendedStatusEvent_OnDebugString;
            }

            if (subscription == null)
                return;

            try
            {
                subscription.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                OnChildLogString?.Invoke(this, "Exception disposing TraceDeviceExtendedStatusEvent subscription: " + ex);
            }
        }

        /// <summary>
        /// Determines whether the device extended status subscription is currently active.
        /// </summary>
        /// <returns><see langword="true"/> when the subscription is active; otherwise, <see langword="false"/>.</returns>
        public bool TraceDeviceExtendedStatusIsEnabled()
        {
            lock (_traceDeviceExtendedStatusEventGate)
            {
                return tracerDeviceExtendedStatusEventDisposable != null;
            }
        }

        internal class TracerDeviceExtendedStatusEvent : IWampRawTopicClientSubscriber
        {
            public event EventHandler<wamp_device_extended_status> OnDeviceExtendedStatusEvent;
            public event EventHandler<string> OnDebugString;

            public void Event<TMessage>(
                IWampFormatter<TMessage> formatter,
                long publicationId,
                EventDetails details)
            {
                OnDebugString?.Invoke(this, "Got event with publication id: " + publicationId);
            }

            public void Event<TMessage>(
                IWampFormatter<TMessage> formatter,
                long publicationId,
                EventDetails details,
                TMessage[] arguments)
            {
                if (arguments == null || arguments.Length == 0 || arguments[0] == null)
                    return;

                try
                {
                    JToken token = arguments[0] as JToken ?? JToken.Parse(arguments[0].ToString());
                    OnDebugString?.Invoke(this, token.ToString(Formatting.None));

                    wamp_device_extended_status deviceStatus = Parse(token);

                    if (deviceStatus != null)
                        OnDeviceExtendedStatusEvent?.Invoke(this, deviceStatus);
                }
                catch (Exception ex)
                {
                    OnDebugString?.Invoke(this, "Failed to parse device extended status: " + ex);
                }
            }

            /// <summary>
            /// Converts an extended status payload to <see cref="wamp_device_extended_status"/>, keeping the
            /// values in the form Connect Pro publishes them.
            /// </summary>
            /// <remarks>
            /// The WAMP transport parses JSON with default reader settings, so ISO 8601 strings arrive as
            /// local-time <see cref="DateTime"/> values. Deserializing those into string properties would yield
            /// timestamps with the machine's local offset instead of the UTC text Connect Pro sent. They are
            /// normalized here to UTC ISO 8601 text. Booleans are written as lowercase "true"/"false".
            /// </remarks>
            internal static wamp_device_extended_status Parse(JToken token)
            {
                if (!(token is JObject obj))
                    return null;

                obj = (JObject)obj.DeepClone();

                foreach (JProperty property in obj.Properties())
                {
                    if (!(property.Value is JValue value))
                        continue;

                    switch (value.Type)
                    {
                        case JTokenType.Date:
                            property.Value = FormatUtc(value.Value);
                            break;
                        case JTokenType.Boolean:
                            property.Value = (bool)value.Value ? "true" : "false";
                            break;
                    }
                }

                return obj.ToObject<wamp_device_extended_status>();
            }

            private static string FormatUtc(object value)
            {
                DateTime utc;
                if (value is DateTimeOffset dto)
                    utc = dto.UtcDateTime;
                else if (value is DateTime dt)
                    utc = dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : dt.ToUniversalTime();
                else
                    return Convert.ToString(value, CultureInfo.InvariantCulture);

                return utc.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture) + "+00:00";
            }

            public void Event<TMessage>(
                IWampFormatter<TMessage> formatter,
                long publicationId,
                EventDetails details,
                TMessage[] arguments,
                IDictionary<string, TMessage> argumentsKeywords)
            {
                OnDebugString?.Invoke(this, "Event with argumentsKeywords is not supported.");
            }
        }
    }
}

using ConnectPro;
using ConnectPro.Debug;
using ConnectPro.Enums;
using ConnectPro.Handlers;
using ConnectPro.Models;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Wamp.Client;
using Xunit;
using static Wamp.Client.WampClient;

namespace IntegrationModule.Tests
{
    /// <summary>
    /// ZEN-3281: call events from callers that are not registered devices
    /// (for example SIP trunk caller "4242@01").
    /// </summary>
    public class UnregisteredCallerTests
    {
        private const string OperatorDirno = "9999";
        private const string TrunkCaller = "4242@01";

        private int _callId = 100;

        /// <summary>
        /// Raises WampClient.OnWampCallStatusEvent the same way TraceCallStatusEvent does when a WAMP event arrives.
        /// </summary>
        private static void RaiseCallStatus(WampClient wamp, wamp_call_element element)
        {
            FieldInfo field = typeof(WampClient).GetField("OnWampCallStatusEvent", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field);
            var handler = (EventHandler<wamp_call_element>)field.GetValue(wamp);
            Assert.NotNull(handler);
            handler(wamp, element);
        }

        private wamp_call_element Call(string from, string to, string state, string toCurrent = null)
        {
            return new wamp_call_element
            {
                call_id = _callId.ToString(),
                call_type = "normal",
                from_dirno = from,
                from_leg_id = "1",
                priority = "40",
                reason = "none",
                state = state,
                to_dirno = to,
                to_dirno_current = toCurrent ?? to,
            };
        }

        private sealed class Fixture
        {
            public Collections Collections = new Collections();
            public Events Events = new Events();
            public WampClient Wamp = new WampClient();
            public ConnectPro.Configuration Configuration = new ConnectPro.Configuration { OperatorDirNo = OperatorDirno };
            public CallHandler CallHandler;
            public DeviceHandler DeviceHandler;
            public Log Log;

            public Device AddDevice(string dirno)
            {
                var device = new Device { dirno = dirno, name = "Device " + dirno, location = "Lobby" };
                device.CallState = CallState.reachable;
                Collections.RegisteredDevices.Add(device);
                return device;
            }

            public static Fixture WithDeviceHandler()
            {
                var f = new Fixture();
                f.CallHandler = new CallHandler(ref f.Collections, ref f.Events, ref f.Wamp, ref f.Configuration, "");
                f.DeviceHandler = new DeviceHandler(ref f.Collections, ref f.Events, ref f.Wamp, null);
                return f;
            }

            public static Fixture WithLog()
            {
                var f = new Fixture();
                f.CallHandler = new CallHandler(ref f.Collections, ref f.Events, ref f.Wamp, ref f.Configuration, "");
                f.Log = new Log(f.Collections, f.Events);
                return f;
            }
        }

        [Fact]
        public void UnregisteredCaller_UpdatesCalledDeviceCallState()
        {
            var f = Fixture.WithDeviceHandler();
            Device called = f.AddDevice("1001");

            var raised = new List<CallState>();
            called.OnCallStateChange += (s, state) => raised.Add(state);

            RaiseCallStatus(f.Wamp, Call(TrunkCaller, "1001", "ringing"));
            Assert.Equal(CallState.ringing, called.CallState);
            Assert.Equal(new[] { CallState.ringing }, raised);

            RaiseCallStatus(f.Wamp, Call(TrunkCaller, "1001", "in_call"));
            Assert.Equal(CallState.in_call, called.CallState);

            RaiseCallStatus(f.Wamp, Call(TrunkCaller, "1001", "ended"));
            Assert.Equal(CallState.reachable, called.CallState);

            Assert.Equal(new[] { CallState.ringing, CallState.in_call, CallState.reachable }, raised);
        }

        [Fact]
        public void RegisteredDevices_CallBetweenThem_BehavesAsBefore()
        {
            var f = Fixture.WithDeviceHandler();
            Device caller = f.AddDevice("1001");
            Device called = f.AddDevice("1002");

            RaiseCallStatus(f.Wamp, Call("1001", "1002", "ringing"));
            Assert.Equal(CallState.ringing, caller.CallState);
            Assert.Equal(CallState.ringing, called.CallState);

            RaiseCallStatus(f.Wamp, Call("1001", "1002", "in_call"));
            Assert.Equal(CallState.in_call, caller.CallState);
            Assert.Equal(CallState.in_call, called.CallState);

            RaiseCallStatus(f.Wamp, Call("1001", "1002", "ended"));
            Assert.Equal(CallState.reachable, caller.CallState);
            Assert.Equal(CallState.reachable, called.CallState);
            Assert.Empty(f.Collections.ActiveCalls);
        }

        [Fact]
        public void UnregisteredCaller_WritesCallLog_WithoutException()
        {
            var f = Fixture.WithLog();
            f.AddDevice("1001");
            f.Events.OnDeviceRetrievalEnd?.Invoke(this, EventArgs.Empty); // fills the Log device lookup

            var exceptions = new List<Exception>();
            CallLog logged = null;
            using (var added = new ManualResetEventSlim(false))
            {
                f.Events.OnExceptionThrown += (s, ex) => { lock (exceptions) exceptions.Add(ex); };
                f.Events.OnCallLogEntryAdded += (s, entry) => { logged = entry; added.Set(); };

                RaiseCallStatus(f.Wamp, Call(TrunkCaller, "1001", "ringing"));

                Assert.True(added.Wait(TimeSpan.FromSeconds(5)),
                    "No call log entry was added. Exceptions: " + string.Join(" | ", exceptions));
            }

            Thread.Sleep(200); // give a late OnExceptionThrown a chance to show up
            lock (exceptions) Assert.Empty(exceptions);

            Assert.Equal(TrunkCaller, logged.FromDirno);
            Assert.Equal("1001", logged.ToDirno);
            Assert.Equal(TrunkCaller, logged.DeviceName);
            Assert.Equal("External", logged.Location);
            Assert.Equal("Ringing", logged.State);
        }
    }
}

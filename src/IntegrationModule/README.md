# Zenitel Connect Pro SDK

A .NET SDK for integrating third-party applications with **Zenitel Connect Pro** intercom and public-address systems. It connects to the Zenitel Connect Platform over WAMP (WebSocket) and REST, keeps a live, event-driven view of devices, calls, queues, groups and audio messages, and exposes operations for calls, door access, broadcasting, GPIO, call forwarding and audio analytics.

- **Package:** `Zenitel.ConnectPro.SDK`
- **Targets:** `netstandard2.1`, `net48`
- **Namespaces:** see [Namespaces](#namespaces)
- **Source:** https://github.com/Zenitel-AS/ZenitelConnectProSDK

---

## Contents

1. [Installation](#installation) · [Namespaces](#namespaces)
2. [Quick start](#quick-start)
3. [Connection lifecycle](#connection-lifecycle)
4. [Configuration](#configuration)
5. [Devices](#devices)
6. [Calls and queues](#calls-and-queues)
7. [Groups and audio messages](#groups-and-audio-messages)
8. [Door access](#door-access)
9. [GPIO](#gpio)
10. [Call forwarding](#call-forwarding)
11. [Audio analytics](#audio-analytics)
12. [Errors and logging](#errors-and-logging)
13. [Event reference](#event-reference)
14. [Collections reference](#collections-reference)
15. [Versioning](#versioning)
16. [What's new in 1.2.10](#whats-new-in-1210)
17. [What's new in 1.2.9](#whats-new-in-129)
18. [What's new in 1.2.8](#whats-new-in-128)
19. [What's new in 1.2.7](#whats-new-in-127)
20. [License](#license)

---

## Installation

```bash
dotnet add package Zenitel.ConnectPro.SDK
```

Dependencies (Newtonsoft.Json, System.Reactive, WebSocket4Net, …) are installed automatically.

Full API documentation is shipped in the package as XML doc comments, so IntelliSense shows the documentation for every public type and member.

### Namespaces

| Namespace | Contains |
|---|---|
| `ConnectPro` | `Core`, `Configuration`, `Events`, `Collections` |
| `ConnectPro.Models` | `Device`, `CallElement`, `CallLegElement`, `Group`, `AudioMessage`, `CallLog`, `CallForwardingRule`, `GpioPoint`, … |
| `ConnectPro.Models.Responses` | `CallResponse` |
| `ConnectPro.Models.AccessControl` | `OpenDoorEventData` |
| `ConnectPro.Models.AudioAnalytics` | `AudioEventDetected`, `DataReceived`, `Heartbeat` |
| `ConnectPro.Models.GPIO` | `DeviceGpio` |
| `ConnectPro.Enums` | `DeviceState`, `CallState`, `CallType`, … |

> **Note:** `ConnectPro.Configuration` derives from `ConnectPro.Models.Configuration`. If you import both `ConnectPro` and `ConnectPro.Models`, the name `Configuration` is ambiguous. Use `ConnectPro.Configuration` explicitly, as in the samples below, which is the type `Core.Configuration` expects.

---

## Quick start

```csharp
using System;
using ConnectPro;

var core = new Core
{
    // Set the configuration BEFORE calling Start(); handlers read it when they are created.
    Configuration = new ConnectPro.Configuration
    {
        ServerAddr    = "192.168.1.5",
        Port          = "8086",          // 8086 = encrypted WebSocket (wss), 8087 = unencrypted
        Realm         = "zenitel",
        UserName      = "admin",
        Password      = "password",      // plain text; the SDK does not decrypt it
        OperatorDirNo = "1001",          // directory number of the operator station
        MachineName   = Environment.MachineName
    }
};

// Subscribe to events before connecting so you don't miss the initial ones.
core.Events.OnConnectionChanged += (s, connected) =>
    Console.WriteLine(connected ? "Connected" : "Disconnected");

core.Events.OnDeviceRetrievalEnd += (s, e) =>
    Console.WriteLine($"{core.Collection.RegisteredDevices.Count} devices registered");

core.Events.OnExceptionThrown += (s, ex) =>
    Console.WriteLine($"SDK error: {ex.Message}");

core.Start();                               // creates all handlers
core.ConnectionHandler.OpenConnection();    // connects to the server

// ... run your application ...

core.Dispose();                             // disconnects and releases all handlers
```

`Core` is the single entry point. Create one instance, keep it for the lifetime of your connection, and dispose it on shutdown. After `Start()` it exposes:

| Member | Purpose |
|---|---|
| `Configuration` | Connection and operator settings |
| `Events` | All SDK events (see [Event reference](#event-reference)) |
| `Collection` | Live collections of devices, calls, queues, groups, messages (see [Collections reference](#collections-reference)) |
| `ConnectionHandler` | Open, reconnect, connection state |
| `DeviceHandler` | Device retrieval, key simulation, tone test |
| `CallHandler` | Make, answer and end calls; queues |
| `BroadcastingHandler` | Groups and audio messages |
| `AccessControlHandler` | Door opening |
| `CallForwardingHandler` | Call forwarding rules |
| `AudioEventHandler` | Audio analytics events |
| `Log` | Records call logs and door events (raises `OnCallLogEntryAdded`) |
| `Wamp`, `Rest` | Low-level WAMP and REST clients, for advanced use |
| `IsRunning` | `true` after `Start()` until `Dispose()` |

> **Threading:** events are raised from background threads. In a UI application, marshal to the UI thread (e.g. `Dispatcher.Invoke` in WPF, `Dispatcher.UIThread.Post` in Avalonia) before touching UI objects.

---

## Connection lifecycle

1. `core.Start()` creates the handlers. It does not connect.
2. `core.ConnectionHandler.OpenConnection()` starts the WAMP connection and authenticates the REST client.
3. Once the WAMP session is up, the SDK subscribes to all realtime topics (calls, call legs, device registration, door events, extended status, audio analytics). Only after that does it raise `OnConnectionChanged(true)`.
4. It then raises `OnDeviceRetrievalStart`, retrieves the registered devices and raises `OnDeviceRetrievalEnd`. Groups, audio messages, queues and call forwarding rules are retrieved in the background.
5. If the connection drops, the SDK raises `OnConnectionChanged(false)` and reconnects automatically. On reconnect the realtime subscriptions are re-armed and the sequence above repeats.

Connection state can be read at any time from `core.ConnectionHandler.IsConnected` and `core.ConnectionHandler.IsReconnecting`.

Automatic reconnection is attempted a limited number of times. The counter is reset on every successful connection. To force a reconnect yourself, for example after changing the configuration, call:

```csharp
await core.ConnectionHandler.RecoonectAsync();
```

---

## Configuration

`ConnectPro.Configuration` properties (most are inherited from `ConnectPro.Models.Configuration`):

| Property | Type | Description |
|---|---|---|
| `ServerAddr` | `string` | IP address or host name of the Zenitel Connect Platform |
| `Port` | `string` | `"8086"` for encrypted WebSocket (wss), `"8087"` for unencrypted |
| `Realm` | `string` | WAMP realm, normally `"zenitel"` |
| `UserName` / `Password` | `string` | Credentials. `Password` is excluded from JSON serialization. |
| `OperatorDirNo` | `string` | Directory number of the operator station used for calls and door opening |
| `MachineName` | `string` | Name of the machine running the integration |
| `ErrorLogFilePath` | `string` | Defaults to `%LOCALAPPDATA%\Zenitel Connect Pro\Errors.log` |

`ConnectPro.Configuration.GetDefaultConfiguration()` returns a configuration with `ServerAddr = "192.168.1.5"`, `Port = "8086"`, `Realm = "zenitel"` and empty credentials.

### Changing the configuration while running

Assigning `core.Configuration` updates the server address and credentials on the WAMP and REST clients, but not every handler. To apply a new configuration to a running `Core`, raise `OnConfigurationChanged` and reconnect:

```csharp
core.Configuration = newConfig;
core.Events.OnConfigurationChanged?.Invoke(this, newConfig);
await core.ConnectionHandler.RecoonectAsync();
```

### Changing the operator

`CallHandler` caches the operator directory number. To change the operator at runtime, raise `OnOperatorDirNoChange` rather than only assigning the property:

```csharp
core.Configuration.OperatorDirNo = "1002";
core.Events.OnOperatorDirNoChange?.Invoke(this, "1002");
```

---

## Devices

Registered devices are kept in `core.Collection.RegisteredDevices` (`List<Device>`) and updated automatically from realtime registration events.

```csharp
using System.Linq;

var device = core.Collection.RegisteredDevices.FirstOrDefault(d => d.dirno == "1001");
if (device != null)
    Console.WriteLine($"{device.name} ({device.device_ip}) state={device.DeviceState} call={device.CallState}");
```

Key `Device` properties: `dirno`, `name`, `device_ip`, `device_type`, `location`, `DeviceState` (`reachable`, `unreachable`, `unknown`), `CallState`, and `Gpio` (see [GPIO](#gpio)).

Events: `OnDeviceRetrievalStart`, `OnDeviceRetrievalEnd`, `OnDeviceListChange`, `OnDeviceAdded`, `OnDeviceRemoved`, `OnDeviceCallStateChange`.

`DeviceHandler` operations:

```csharp
// Force a fresh device retrieval (raises OnDeviceRetrievalStart / OnDeviceRetrievalEnd)
core.DeviceHandler.RetrieveRegisteredDevices();

// Simulate a key press on a device; edge is "press" or "release"
bool ok = core.DeviceHandler.SimulateKeyPress("1001", "m", "press");

// Start a tone test; the result is reported via Events.OnDeviceTest (ExtendedStatus)
bool started = core.DeviceHandler.InitiateToneTest("1001", "3");

// Start a button test; the result is also reported via Events.OnDeviceTest (ExtendedStatus)
bool buttonTestStarted = core.DeviceHandler.InitiateButtonTest("1001");
```

---

## Calls and queues

All call operations return `Task<CallResponse>`. Check `Success` and `CompletionText`.

```csharp
using ConnectPro.Models.Responses;

// Call from the operator to a device. By default the operator's current active call is hung up first;
// pass hangUpCurrent: false to keep it.
CallResponse response = await core.CallHandler.PostCall(core.Configuration.OperatorDirNo, "1002", "setup");
if (!response.Success)
    Console.WriteLine($"Call failed: {response.CompletionText}");

// End calls
await core.CallHandler.DeleteCall("1002");   // by directory number
await core.CallHandler.DeleteCall(callId);   // by call id (int)
await core.CallHandler.DeleteAllCall();
```

### Queued calls

Calls waiting in a queue are in `core.Collection.CallQueue` (`List<CallLegElement>`):

```csharp
var queued = core.Collection.CallQueue.FirstOrDefault();
if (queued != null)
    await core.CallHandler.AnswerQueuedCall(queued);
```

### Active calls and call details

- `core.Collection.ActiveCalls` (`List<Device>`) holds devices in an active call.
- `core.Collection.CallList` (`List<CallElement>`) holds the calls themselves (`CallId`, `FromDirno`, `ToDirno`, `CallState`, `CallType`, `StartTime`, `CallLegs`, …).
- `await core.CallHandler.GetAllCalls(dirno, callid, state)` queries the server directly; all parameters are optional.

Events: `OnCallEvent`, `OnMakeCallEvent`, `OnActiveCallAdded`, `OnActiveCallRemoved`, `OnCallDeleted`, `OnQueuedCallAdded`, `OnQueuedCallRemoved`, `OnCallAnswered`, `OnActiveCallListValueChange`, `OnCallQueueListValueChange`, `OnQueuesAndCallsSync`.

---

## Groups and audio messages

Groups are in `core.Collection.Groups` (`Group`: `Dirno`, `DisplayName`, `Priority`, `Members`, `IsBusy`) and audio messages in `core.Collection.AudioMessages`. Both are retrieved automatically after connecting. `RetrieveGroups()` and `RetrieveAudioMessages()` on `BroadcastingHandler` force a refresh.

To make a group call, call the group's directory number:

```csharp
await core.CallHandler.PostCall(core.Configuration.OperatorDirNo, group.Dirno, "setup");
```

To play a pre-recorded audio message to a group:

```csharp
// repeatCount: number of plays; 0 = repeat until stopped
core.BroadcastingHandler.PlayAudioMessage(message, group.Dirno, "setup", repeatCount: 1);

// Stop playback
core.BroadcastingHandler.StopAudioMessage(message);
```

`PlayAudioMessage` is fire-and-forget. Playback state is reported through `AudioMessage.IsPlaying` and the `OnAudioMessagesChange` event (`sender` is the message, the argument is `true` while playing).

### Group members

> Group member changes need a Zenitel Connect Pro version that supports them. At the time of 1.2.9 they are only in R&D builds. On other versions the methods do not throw; they return `NotSupported = true`.

```csharp
GroupMembershipResult result = await core.BroadcastingHandler.AddGroupMember("801", "101");

if (result.NotSupported)
    Console.WriteLine("This Zenitel Connect Pro does not support group member changes.");
else if (!result.Success)
    Console.WriteLine(result.Message);           // includes Connect Pro's error_reason when given
else if (result.Count == 0)
    Console.WriteLine("101 was already a member of 801.");

await core.BroadcastingHandler.RemoveGroupMember("801", "101");
await core.BroadcastingHandler.RemoveAllGroupMembers("801");   // same as RemoveGroupMember("801", "alldirno")
```

| `GroupMembershipResult` | Description |
|---|---|
| `Success` | Connect Pro accepted the request. |
| `NotSupported` | The connected Connect Pro does not have group member changes. `Success` is then false. |
| `Count` | Add: 1 if added, 0 if already a member. Remove: number of memberships removed. |
| `Members` | Directory numbers that were added or removed. |
| `GroupDirno` | Directory number of the group. |
| `Message` | Describes the outcome, and the reason when it failed. |

The methods never throw. Failures are reported in the result and logged through `OnDebugChanged`, not through `OnExceptionThrown`. After a successful change the groups are re-read, so `core.Collection.Groups` gets the new member list and `OnGroupsListChange` is raised.

The request goes over WAMP (`com.zenitel.group.member.put` / `com.zenitel.group.member.delete`). If WAMP is not connected or does not reply, the SDK uses REST (`PUT` / `DELETE /api/group;{group_dirno}/member;{dirno}`). The low-level calls are `WampClient.PutGroupMember(groupDirno, dirno)` and `WampClient.DeleteGroupMember(groupDirno, dirno)`.

The SDK re-reads the audio message list every 5 seconds. When a message's settings change in Zenitel Connect (for example its repetitions, display name or duration), the existing `AudioMessage` object in `core.Collection.AudioMessages` is updated in place, `IsPlaying` is kept, and `OnAudioMessageUpdated` is raised with that object. `AudioMessage` also raises `PropertyChanged` for each property that changed, so data bindings refresh on their own.

```csharp
core.Events.OnAudioMessageUpdated += (sender, message) =>
{
    // Same instance you received from OnAudioMessageAdded; it already holds the new values.
    Console.WriteLine($"{message.DisplayName}: repetitions = {message.Repetitions}");
};
```

Events: `OnGroupsListChange`, `OnGroupAdded`, `OnGroupRemoved`, `OnAudioMessagesChange`, `OnAudioMessageAdded`, `OnAudioMessageRemoved`, `OnAudioMessageUpdated`.

---

## Door access

```csharp
core.Events.OnDoorOpen += (s, e) =>
    Console.WriteLine(e.IsSuccess
        ? $"Door {e.DoorDirno} opened by {e.FromDirno}"
        : $"Door {e.DoorDirno} failed: {e.EventInformationMessage}");

core.AccessControlHandler.OpenDoor(device, core.Configuration.OperatorDirNo);
```

`OpenDoor` returns immediately. The result, success or failure, is always reported through `Events.OnDoorOpen` with an `OpenDoorEventData` (`IsSuccess`, `FromDirno`, `DoorDirno`, `EventInformationMessage`, `EventTime`). Door openings performed elsewhere in the system are reported through the same event.

---

## GPIO

Each `Device` exposes its GPIO lines through `device.Gpio` (`DeviceGpio`): **GPI** inputs such as door sensors and buttons, and **GPO** outputs such as relays and LEDs. The snapshot is loaded over REST when devices are retrieved, and live changes arrive over WAMP. Setting an output uses WAMP, falling back to REST.

```csharp
if (device.Gpio != null)
{
    await device.Gpio.WhenInitializedAsync();   // wait for the initial snapshot

    foreach (var input in device.Gpio.Inputs)
        Console.WriteLine($"GPI {input.Id}: {input.State}");

    foreach (var output in device.Gpio.Outputs)
        Console.WriteLine($"GPO {output.Id}: {output.State}");
}
```

Listen for changes on one device, or on all devices:

```csharp
device.Gpio.Changed += (s, e) =>
    Console.WriteLine($"{e.Dirno} {e.Point.Id} ({e.Point.Direction}) = {e.Point.State}");

core.Events.OnGpioEvent += (s, e) =>
    Console.WriteLine($"{e.Dirno}: {e.Element.id} = {e.Element.state}");
```

Control outputs:

```csharp
await device.Gpio.ActivateAsync("relay1", timeSeconds: null, CancellationToken.None); // until deactivated
await device.Gpio.ActivateAsync("relay1", timeSeconds: 5, CancellationToken.None);    // auto-off after 5 s
await device.Gpio.DeactivateAsync("relay1", CancellationToken.None);
await device.Gpio.RefreshAsync(CancellationToken.None);                               // reload snapshot
```

| Type | Members |
|---|---|
| `DeviceGpio` | `Dirno`, `Inputs`, `Outputs`, `Changed`, `ActivateAsync`, `DeactivateAsync`, `RefreshAsync`, `WhenInitializedAsync` |
| `GpioPoint` | `Id` (e.g. `"relay1"`, `"gpi4"`), `Direction` (`Gpi`/`Gpo`), `State` (`Unknown`/`Inactive`/`Active`), `UpdatedUtc`, `RawState` |
| `GpioChangedEventArgs` | `Dirno`, `Point` |

---

## Call forwarding

Rules are kept in `core.Collection.CallForwardingRules` (`CallForwardingRule`: `Dirno`, `FwdType`, `FwdTo`, `Enabled`). `FwdType` is `"unconditional"`, `"on_busy"` or `"on_timeout"`.

```csharp
await core.CallForwardingHandler.RetrieveCallForwardingRules();

var rules = core.CallForwardingHandler.GetRulesForDirno("1001");

await core.CallForwardingHandler.AddOrUpdateCallForwardingRule(new CallForwardingRule
{
    Dirno = "1001", FwdType = "on_busy", FwdTo = "1002", Enabled = true
});

await core.CallForwardingHandler.DeleteCallForwardingRules("1001", "on_busy");  // "all" deletes every type
```

All methods return `Task<bool>`. Changes are reported through `OnCallForwardingRulesChange`.

---

## Audio analytics

Audio analytics events from devices with audio event detection are exposed under `core.Events.AudioAnalytics`:

```csharp
core.Events.AudioAnalytics.AudioEventDetected += (s, e) =>
    Console.WriteLine($"{e.EventType} at {e.FromDirno} ({e.FromName}), probability {e.Probability}");

core.Events.AudioAnalytics.DataReceived += (s, e) => { /* raw analytics data */ };
core.Events.AudioAnalytics.Heartbeat    += (s, e) => { /* detector alive */ };
```

---

## Errors and logging

- **`OnExceptionThrown`** (`Exception`): the SDK catches exceptions internally and reports them here instead of throwing. Always subscribe to it.
- **`OnDebugChanged`** (`(string, object)`): non-fatal errors during background retrieval of devices, groups and audio messages.
- **`OnChildLogEntry`** (`string`): diagnostic messages from the WAMP client, such as skipped malformed records.
- **`OnCallLogEntryAdded`** (`CallLog`): a call log entry has been recorded.

---

## Event reference

All events are properties of `core.Events` of type `EventHandler` or `EventHandler<T>`; subscribe with `+=`.

**Raised by the SDK**

| Event | Argument | When |
|---|---|---|
| `OnConnectionChanged` | `bool` | Connected (after realtime subscriptions are ready) or disconnected |
| `OnExceptionThrown` | `Exception` | An error occurred inside the SDK |
| `OnDeviceRetrievalStart` / `OnDeviceRetrievalEnd` | — | Device retrieval started / finished |
| `OnDeviceListChange` | — | The registered device list changed |
| `OnDeviceAdded` / `OnDeviceRemoved` | `Device` | A device registered / unregistered |
| `OnDeviceCallStateChange` | `Device` | A device's call state changed |
| `OnDeviceStateChange` | `CallElement` | Device state changed as a result of a call event |
| `OnGpioEvent` | `WampGpioEventArgs` | A GPI or GPO changed on any device |
| `OnDeviceTest` | `ExtendedStatus` | Tone test, button test or broadcast call result; see `StatusType` |
| `OnCallEvent` | `CallElement` | Any call event |
| `OnMakeCallEvent` | `CallElement` | A call made with `PostCall` was set up |
| `OnActiveCallAdded` / `OnActiveCallRemoved` | `CallElement` / `Device` | A call became active / ended |
| `OnCallDeleted` | `CallElement` | A call was deleted |
| `OnActiveCallListValueChange` | — | The active call list changed |
| `OnQueuedCallAdded` / `OnQueuedCallRemoved` | `CallLegElement` | A call entered / left a queue |
| `OnCallAnswered` | `CallLegElement` | A queued call was answered |
| `OnCallQueueListValueChange` | — | The call queue changed |
| `OnQueueMemberAdded` / `OnQueueMemberRemoved` | `CallQueue` | Queue membership changed |
| `OnQueuesAndCallsSync` | — | Queues and calls were re-synchronized |
| `OnGroupsListChange` | — | The group list changed |
| `OnGroupAdded` / `OnGroupRemoved` | `Group` | A group was added / removed |
| `OnAudioMessagesChange` | `bool` | Audio message playback started (`true`) / stopped (`false`), or the audio message list changed (`false`, sender is the `BroadcastingHandler`) |
| `OnAudioMessageAdded` / `OnAudioMessageRemoved` | `AudioMessage` | An audio message was added / removed |
| `OnAudioMessageUpdated` | `AudioMessage` | An existing audio message's settings changed; the argument is the same instance, updated in place |
| `OnDoorOpen` | `OpenDoorEventData` | A door open request completed or failed |
| `OnCallForwardingRulesChange` | — | Call forwarding rules changed |
| `OnCallLogEntryRequested` | `object` | A call ended or changed and a call log entry is about to be built (handled by `core.Log`) |
| `OnCallLogEntryAdded` | `CallLog` | A call log entry was recorded |
| `OnActiveVideoFeedChange` | — | The active call changed, so a camera view bound to it should switch |
| `CallHandlerPopupRequested` | `bool` | A call UI should be shown (`true`) or hidden (`false`) |
| `OnDebugChanged` | `(string, object)` | Non-fatal retrieval error: message and exception |
| `OnChildLogEntry` | `string` | Diagnostic message from the WAMP client |
| `AudioAnalytics.AudioEventDetected` | `AudioEventDetected` | An audio event was detected |
| `AudioAnalytics.DataReceived` | `DataReceived` | Audio analytics data received |
| `AudioAnalytics.Heartbeat` | `Heartbeat` | Audio detector heartbeat |

**Raised by your application** (the SDK listens to these)

| Event | Argument | Effect |
|---|---|---|
| `OnConfigurationChanged` | `Configuration` | Applies new connection settings to the WAMP and REST clients |
| `OnOperatorDirNoChange` | `string` | Updates the operator used by `CallHandler` |

`OnManualVideoFeedChange` and `OnGroupsMsgUpdate` are not raised by the SDK. Applications can use them for their own signalling.

---

## Collections reference

`core.Collection` exposes live lists maintained by the SDK. Treat them as read-only and use the handler methods to make changes.

| Property | Type | Contents |
|---|---|---|
| `RegisteredDevices` | `List<Device>` | All registered devices |
| `ActiveCalls` | `List<Device>` | Devices currently in a call |
| `CallList` | `List<CallElement>` | Current calls |
| `CallQueue` | `List<CallLegElement>` | Queued call legs |
| `Groups` | `List<Group>` | Groups |
| `AudioMessages` | `List<AudioMessage>` | Pre-recorded audio messages |
| `CallForwardingRules` | `List<CallForwardingRule>` | Call forwarding rules |

---

## Versioning

The NuGet package version (for example `1.2.7`) is the release number. The assembly's **`AssemblyVersion` is intentionally fixed at `1.1.0.0`** for the entire 1.1.x–1.2.x line, so integrations compiled against an earlier package keep loading without binding redirects. This matters for hosts that load integrations as plugins. The release number is in `AssemblyFileVersion` and `AssemblyInformationalVersion`.

---

## What's new in 1.2.10

- **Memory leak fixed:** every REST request added one more entry to the process-wide `ServicePointManager.ServerCertificateValidationCallback` and never removed it, so memory grew for as long as the process ran (about 1.2 MB per day per registered device with the default call forwarding polling), and HTTPS certificate checks got slower over time. The SDK now sets the callback on its own requests instead.
- **Call forwarding:** `CallForwardingHandler` no longer adds an extra `OnDeviceListChange` subscription each time a connected event is raised without a disconnect in between.
- **No more process-wide certificate callback:** while a `WampClient` was connected, earlier versions accepted any certificate for every `HttpWebRequest` in the process, also the host application's own requests. If your application makes its own HTTPS requests to a server with a self-signed certificate and relied on this, set `ServerCertificateValidationCallback` on those requests. The SDK's own connections still accept the Connect Pro server's self-signed certificate as before.
- **TLS setting applied once:** `ServicePointManager.SecurityProtocol` is now set once per process and the SDK adds its TLS versions to the ones your application already enabled, instead of overwriting the setting on every request.
- **Compatibility:** no public API was removed or changed. `AssemblyVersion` stays `1.1.0.0`.

## What's new in 1.2.9

- **Group members:** new `BroadcastingHandler.AddGroupMember(groupDirno, dirno)`, `RemoveGroupMember(groupDirno, dirno)` and `RemoveAllGroupMembers(groupDirno)` return a `GroupMembershipResult` and never throw. They need a Connect Pro version that supports group member changes (currently R&D builds only); on other versions the result has `NotSupported = true`. See [Group members](#group-members).
- **Button test:** new `DeviceHandler.InitiateButtonTest(dirno)` starts a button test on a device (Connect Pro `com.zenitel.system.devices.test.button.post`). The result is reported through `OnDeviceTest`, like a tone test.
- **Extended status timestamps are now UTC:** `LastPass`, `LastFail` and `LastQueued` on `ExtendedStatus` (and `last_pass`, `last_fail`, `last_queued` on `WampClient.wamp_device_extended_status`) are now passed on exactly as Connect Pro sends them, for example `2024-10-29T15:12:23.70557+00:00`. Before, they were converted to the local time zone of the machine running the SDK, for example `2024-10-29T16:12:23.70557+01:00`. It is the same point in time, but code that compares or displays the text will see a different value.
- **`ExtendedStatus.IsTestPending`:** new `bool?` with the pending-test flag. `PendingTest` still holds the same value as `"true"` / `"false"`.
- **Constants for extended status values:** `ExtendedStatusTypes` (`ToneTest`, `ButtonTest`, `BroadcastCall`) and `ExtendedStatusResults` (`Passed`, `Failed`, `Busy`).
- **`OnDeviceTest` also reports broadcast calls:** this was already the case, but was not documented. Connect Pro publishes a status on every failed broadcast call to a device, but only on the first passed call. Check `StatusType` if you only want test results.
- **More robust extended status handling:** a malformed extended status payload is now logged instead of throwing inside the WAMP event callback.
- **Compatibility:** no public API was removed or changed. `AssemblyVersion` stays `1.1.0.0`.

## What's new in 1.2.8

- **Audio message changes are now detected:** before, a change to an existing message in Zenitel Connect (for example its repetitions) was only picked up after a reconnect. The SDK now updates the existing `AudioMessage` object in place, keeps `IsPlaying`, raises the new `OnAudioMessageUpdated` event once per changed message, and raises `OnAudioMessagesChange`. See [Groups and audio messages](#groups-and-audio-messages).
- **`AudioMessage` raises `PropertyChanged` for every property,** not only `IsPlaying`. It is raised only when a value actually changes.
- **Stable audio message objects:** when messages are added or removed, the messages that did not change keep their existing objects (and their `IsPlaying` state) instead of being replaced.
- **Compatibility:** no public API was removed or changed. If you persist `AudioMessage` with `BinaryFormatter` or another serializer that uses field names, data saved by an older version will not load. JSON is not affected.

## What's new in 1.2.7

- **More robust audio message retrieval:** null or malformed fields from the server no longer cause the whole list to be lost. Bad fields are skipped and reported through `OnChildLogEntry`, and nulls in numeric fields become `0`. The low-level `WampClient.wamp_audio_messages_element` numeric fields are now `int?`. The `AudioMessage` model is unchanged.
- **Reconnect fixes:** realtime subscriptions are reset on disconnect and re-armed on reconnect. `OnConnectionChanged(false)` is now raised when the connection drops.
- **Door access:** `OnDoorOpen` is now always raised when a request fails, including when the server does not respond. `EventInformationMessage` contains the server's reason.
- **Versioning:** `AssemblyVersion` is fixed at `1.1.0.0` (see [Versioning](#versioning)).

---

## License

Licensed under the [MIT License](https://opensource.org/licenses/MIT).

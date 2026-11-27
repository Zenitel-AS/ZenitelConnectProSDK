# Zenitel Connect Pro SDK – Reference

This is the reference for the public types of the SDK: components, events, collections, models and handlers. For a step-by-step guide (quick start, connection lifecycle, configuration, calls, GPIO, call forwarding, release notes), see the [package README](../README.md).

---

## Table of Contents
1. [Description](#1-description)
2. [Core Components](#2-core-components)
3. [Getting Started](#3-getting-started)
4. [Usage](#4-usage)
    - [Event Handlers](#event-handlers)
    - [Collections](#collections)
    - [Models](#models)
    - [Handlers](#handlers)
5. [Authors and Acknowledgment](#5-authors-and-acknowledgment)
6. [License](#6-license)

---

## 1. Description
The **Zenitel Connect Pro SDK** integrates Zenitel Connect Pro (intercom, public address and critical communication) into .NET applications. It connects to the Zenitel Connect Platform over WAMP and REST, keeps live collections of devices, calls, queues, groups and audio messages, and reports changes through events.

---

## 2. Core Components

The SDK is a single assembly, `Zenitel.ConnectPro.SDK.dll`, built for **.NET Framework 4.8** and **.NET Standard 2.1**. It is made of three parts.

### SharedComponents

The shared code that most of the public API lives in.

| Area | Contents |
|---|---|
| **Collections** | `Collections`: live lists of devices, calls, queues, groups, audio messages, directory numbers and call forwarding rules. |
| **Events** | `Events`: every SDK event, as `EventHandler` / `EventHandler<T>` properties. |
| **Enums** | `DeviceState`, `CallState`, `CallType`, `Reason`, `LegRole`, `GpioState`, `GpioDirection`. |
| **Interfaces** | `ICamera`: a camera associated with devices. |
| **Models** | Devices, calls, call legs, groups, audio messages, call logs, GPIO, door events and audio analytics (see [Models](#models)). |
| **Handlers** | The handlers exposed on `Core` (see [Handlers](#handlers)). |
| **Debug** | `Log` records call logs and door events. `SystemMonitor` handles reported exceptions and WAMP client log messages. |
| **Tools** | `AssemblyChecker` (lists the assemblies in a folder), `Cryptography` (AES encryption and decryption), `ErrorLogger` (thread-safe error log file with rotation), `IconManager` (maps device types to icons), `ObjectConverter` (converts WAMP elements to SDK models), `CollectionReconciler` (diffs two collections by key), `CallStateMapper`, `ProcessManager` (process shutdown helpers). |

### WampClient

The WAMP communication layer, built on a fork of **WampSharp** that is compiled into the SDK. It handles the realtime subscriptions (calls, call legs, device registration, door events, extended status, GPIO, audio analytics) and the WAMP RPC calls the handlers use. It is exposed as `Core.Wamp` for advanced use. A REST client for the parts of the API that are only available over REST is exposed as `Core.Rest`.

### Integration features

| Feature | Handler | What it does |
|---|---|---|
| Device management | `DeviceHandler` | Device retrieval, key press simulation, tone test |
| Call management | `CallHandler` | Make, answer and end calls; queues |
| Broadcasting | `BroadcastingHandler` | Groups and audio messages; play and stop audio messages |
| Access control | `AccessControlHandler` | Door opening |
| Call forwarding | `CallForwardingHandler` | Read, add, update and delete call forwarding rules |
| Audio analytics | `AudioEventHandler` | Audio event detection, data and heartbeat events |
| GPIO | `Device.Gpio` (`DeviceGpio`) | Read GPI/GPO state, receive changes, control outputs |
| Connection | `ConnectionHandler` | Connect, reconnect, connection state |

---

## 3. Getting Started

### Requirements
- **.NET Framework 4.8**, or any runtime that supports **.NET Standard 2.1** (.NET Core 3.0 or later, .NET 5 or later).
- A Zenitel Connect Platform reachable over WAMP (port `8086` encrypted, `8087` unencrypted) with a user that can access the API.

All dependencies, including WampSharp, are either compiled into the SDK or installed automatically from NuGet.

### Installation

**NuGet (recommended):**
```bash
dotnet add package Zenitel.ConnectPro.SDK
```
or, in the Package Manager Console:
```powershell
Install-Package Zenitel.ConnectPro.SDK
```

**From source:** see below, then reference `src/IntegrationModule/bin/<Configuration>/<TargetFramework>/Zenitel.ConnectPro.SDK.dll`.

### Build Instructions
1. Clone the repository:
   ```bash
   git clone https://github.com/Zenitel-AS/ZenitelConnectProSDK.git
   cd ZenitelConnectProSDK
   ```
2. Build the SDK project for both target frameworks:
   ```bash
   dotnet build src/IntegrationModule/IntegrationModule.csproj -c Release
   ```
   Or open `ZenitelConnectProSDK.sln` in Visual Studio and build `IntegrationModule`.
3. To produce the NuGet package, use `src/IntegrationModule/PackCommand.ps1`.

### Basic Configuration

Create one `Core` per Zenitel Connect connection, set its configuration **before** calling `Start()`, subscribe to events, then open the connection.

```csharp
using System;
using ConnectPro;

var core = new Core
{
    Configuration = new ConnectPro.Configuration
    {
        ServerAddr    = "192.168.1.5",
        Port          = "8086",          // 8086 = encrypted (wss), 8087 = unencrypted
        Realm         = "zenitel",
        UserName      = "admin",
        Password      = "password",
        OperatorDirNo = "1001",          // the operator station used for calls and door opening
        MachineName   = Environment.MachineName
    }
};

core.Events.OnConnectionChanged += (s, connected) => Console.WriteLine(connected ? "Connected" : "Disconnected");
core.Events.OnExceptionThrown   += (s, ex) => Console.WriteLine($"SDK error: {ex.Message}");

core.Start();                               // creates the handlers; does not connect
core.ConnectionHandler.OpenConnection();    // connects to the server

// ...

core.Dispose();                             // disconnects and releases all handlers
```

Replace the example address and credentials with your own. `ConnectPro.Configuration.GetDefaultConfiguration()` returns a configuration with `ServerAddr = "192.168.1.5"`, `Port = "8086"`, `Realm = "zenitel"` and empty credentials.

> **Note:** `ConnectPro.Configuration` derives from `ConnectPro.Models.Configuration`. If you import both namespaces, write `ConnectPro.Configuration` explicitly.

### Important Note on Core Usage
- Use **one `Core` instance per Zenitel Connect connection** and keep it for the lifetime of the connection. Creating several instances for the same connection leads to duplicate events and connection problems.
- `Core` is a normal class, not a static singleton. If your application needs global access, keep the instance in your own singleton or dependency injection container.
- Events are raised on background threads. Marshal to the UI thread before touching UI objects.

---

## 4. Usage

The examples below use a `core` variable holding your `Core` instance.

### 1. The Core Object

`Core` is the single entry point. After `Start()` it exposes:

| Member | Purpose |
|---|---|
| `Configuration` | Connection and operator settings |
| `Events` | All SDK events (see [Event Handlers](#event-handlers)) |
| `Collection` | Live collections (see [Collections](#collections)) |
| `ConnectionHandler` | Open the connection, reconnect, connection state |
| `DeviceHandler` | Device retrieval, key simulation, tone test |
| `CallHandler` | Make, answer and end calls; queues |
| `BroadcastingHandler` | Groups and audio messages |
| `AccessControlHandler` | Door opening |
| `CallForwardingHandler` | Call forwarding rules |
| `AudioEventHandler` | Audio analytics events |
| `DatabaseHandler` | Placeholder; not implemented yet |
| `Log` | Records call logs and door events (raises `OnCallLogEntryAdded`) |
| `SystemMonitor` | Handles exceptions reported through `OnExceptionThrown` and WAMP client log messages |
| `Wamp`, `Rest` | Low-level WAMP and REST clients |
| `IsRunning` | `true` after `Start()` until `Dispose()` |

```csharp
var activeCalls = core.Collection.ActiveCalls;
bool isConnected = core.ConnectionHandler.IsConnected;

var response = await core.CallHandler.PostCall(core.Configuration.OperatorDirNo, "1002", "setup");
core.AccessControlHandler.OpenDoor(selectedDevice, core.Configuration.OperatorDirNo);
```

### 2. Set the Operator Directory Number

Calls and door opening are made from the operator station in `Configuration.OperatorDirNo`. Set it in the configuration before `Start()`.

`CallHandler` caches the operator directory number, so to change the operator while running, update the configuration **and** raise `OnOperatorDirNoChange`:

```csharp
core.Configuration.OperatorDirNo = "1002";
core.Events.OnOperatorDirNoChange?.Invoke(this, "1002");
```

### 3. Collections Are Updated Automatically

When the connection is established, the SDK retrieves the registered devices (raising `OnDeviceRetrievalStart` and `OnDeviceRetrievalEnd`), then groups, audio messages, queues and call forwarding rules in the background. After that, collections are kept up to date from realtime events and periodic refreshes:

- **Devices**: added, removed and state changes from device registration events.
- **Active calls, call list and queued calls**: from call and call leg events.
- **Groups and audio messages**: refreshed every 5 seconds while connected. Changed audio messages are updated in place (see [Broadcasting Messages](#d-broadcasting-messages)).
- **Call forwarding rules**: refreshed periodically while connected, and after changes made through `CallForwardingHandler`. Changes raise `OnCallForwardingRulesChange`.

```csharp
var devices = core.Collection.RegisteredDevices;
```

On disconnect, groups and audio messages are cleared, and they are retrieved again on reconnect.

### 4. Exception Handling with `OnExceptionThrown`

The SDK catches exceptions inside its handlers and reports them through `OnExceptionThrown` instead of throwing them to your code. Always subscribe to it. Non-fatal errors during background retrieval are also reported through `OnDebugChanged`.

```csharp
core.Events.OnExceptionThrown += (sender, ex) =>
{
    Console.WriteLine($"Error: {ex.Message}");
};
```

### 5. Core Functionalities

#### A. Device Management

```csharp
// Devices are populated automatically after connecting.
var devices = core.Collection.RegisteredDevices;

// Call a device from the operator station
var response = await core.CallHandler.PostCall(core.Configuration.OperatorDirNo, selectedDevice.dirno, "setup");

// Tone test; the result is reported through Events.OnDeviceTest (ExtendedStatus)
bool started = core.DeviceHandler.InitiateToneTest(selectedDevice.dirno, "3");

// Button test; the result is also reported through Events.OnDeviceTest (ExtendedStatus)
bool buttonTestStarted = core.DeviceHandler.InitiateButtonTest(selectedDevice.dirno);

// Simulate a key press; edge is "press" or "release"
bool ok = core.DeviceHandler.SimulateKeyPress(selectedDevice.dirno, "m", "press");
```

#### B. Call Handling

All call operations return `Task<CallResponse>`. Check `Success` and `CompletionText`.

```csharp
// Make a call. By default the operator's current call is hung up first; pass hangUpCurrent: false to keep it.
var response = await core.CallHandler.PostCall("1001", "1002", "setup", hangUpCurrent: true);
if (!response.Success)
    Console.WriteLine($"Call failed: {response.CompletionText}");

// Listen for active call changes
core.Events.OnActiveCallListValueChange += (s, e) => { /* core.Collection.ActiveCalls changed */ };

// End calls
await core.CallHandler.DeleteCall(device.dirno);   // by directory number
await core.CallHandler.DeleteCall(callId);         // by call id (int)
await core.CallHandler.DeleteAllCall();

// Answer a queued call
var queued = core.Collection.CallQueue.FirstOrDefault();
if (queued != null)
    await core.CallHandler.AnswerQueuedCall(queued);
```

#### C. Audio Analytics

```csharp
core.Events.AudioAnalytics.AudioEventDetected += HandleAudioEventDetection;

void HandleAudioEventDetection(object sender, AudioEventDetected audioEvent)
{
    Console.WriteLine($"Audio event detected: {audioEvent.EventType} at {audioEvent.Time}");
}
```

`core.Events.AudioAnalytics` also has `DataReceived` and `Heartbeat`.

#### D. Broadcasting Messages

Groups and audio messages are retrieved automatically after connecting. To force a refresh:

```csharp
await core.BroadcastingHandler.RetrieveGroups();
await core.BroadcastingHandler.RetrieveAudioMessages();
```

##### Play an Audio Message
```csharp
// action is normally "setup"; repeatCount is the number of plays, 0 = repeat until stopped
core.BroadcastingHandler.PlayAudioMessage(audioMessage, targetGroup.Dirno, "setup", repeatCount: 1);
```

`PlayAudioMessage` returns immediately. Playback state is reported through `AudioMessage.IsPlaying` and `OnAudioMessagesChange` (sender is the message, the argument is `true` while playing).

##### Add and Remove Group Members
Needs a Zenitel Connect Pro version that supports group member changes (at the time of 1.2.9, R&D builds only). The methods never throw; on a version without the feature they return `NotSupported = true`.

```csharp
var result = await core.BroadcastingHandler.AddGroupMember(targetGroup.Dirno, "101");
if (result.NotSupported)
{
    // Hide or disable group member editing for this Connect Pro
}
else if (!result.Success)
{
    Console.WriteLine(result.Message);
}

await core.BroadcastingHandler.RemoveGroupMember(targetGroup.Dirno, "101");
await core.BroadcastingHandler.RemoveAllGroupMembers(targetGroup.Dirno);
```

`Count` is 1 if the member was added and 0 if it was already a member; for a remove it is the number of memberships removed. After a successful change `Collection.Groups` is refreshed and `OnGroupsListChange` is raised.

##### Stop an Audio Message
```csharp
core.BroadcastingHandler.StopAudioMessage(audioMessage);
```

##### React to Audio Message Changes
While connected, the SDK re-reads the audio message list every 5 seconds. When a message's settings change in Zenitel Connect (for example its repetitions, display name or duration), the existing `AudioMessage` object in `core.Collection.AudioMessages` is updated in place, `IsPlaying` is kept, and `OnAudioMessageUpdated` is raised once for that message. `AudioMessage` also raises `PropertyChanged` for each property that changed, so data bindings refresh on their own.
```csharp
core.Events.OnAudioMessageAdded   += (s, msg) => Console.WriteLine($"Added: {msg.DisplayName}");
core.Events.OnAudioMessageRemoved += (s, msg) => Console.WriteLine($"Removed: {msg.DisplayName}");
core.Events.OnAudioMessageUpdated += (s, msg) =>
{
    // Same instance you received from OnAudioMessageAdded; it already holds the new values.
    Console.WriteLine($"Updated: {msg.DisplayName}, repetitions = {msg.Repetitions}");
};
```

#### E. Access Control Management

```csharp
core.Events.OnDoorOpen += (s, e) =>
    Console.WriteLine(e.IsSuccess
        ? $"Door {e.DoorDirno} opened by {e.FromDirno}"
        : $"Door {e.DoorDirno} failed: {e.EventInformationMessage}");

core.AccessControlHandler.OpenDoor(selectedDevice, core.Configuration.OperatorDirNo);
```

`OpenDoor` returns immediately. The result, success or failure, is always reported through `OnDoorOpen`. Door openings made elsewhere in the system are reported through the same event.

#### F. GPIO (General Purpose Input/Output) Management

Each `Device` exposes its GPIO lines through `device.Gpio` (`DeviceGpio`): **GPI** inputs such as door sensors and buttons, and **GPO** outputs such as relays and LEDs. The `DeviceGpio` model:
- Loads a snapshot of all GPIO points over REST when the device is retrieved.
- Receives live GPI/GPO changes over WAMP.
- Activates and deactivates outputs over WAMP, falling back to REST.

##### Accessing GPIO State for a Device

```csharp
var device = core.Collection.RegisteredDevices.FirstOrDefault(d => d.dirno == "1001");

if (device?.Gpio != null)
{
    await device.Gpio.WhenInitializedAsync();   // wait for the initial snapshot

    foreach (var input in device.Gpio.Inputs)
        Console.WriteLine($"GPI {input.Id}: {input.State}");

    foreach (var output in device.Gpio.Outputs)
        Console.WriteLine($"GPO {output.Id}: {output.State}");
}
```

##### Listening for GPIO Changes

Per device, through `DeviceGpio.Changed`:
```csharp
device.Gpio.Changed += (sender, args) =>
    Console.WriteLine($"Device {args.Dirno} - GPIO {args.Point.Id} ({args.Point.Direction}): {args.Point.State}");
```

For all devices, through `Events.OnGpioEvent`:
```csharp
core.Events.OnGpioEvent += (sender, gpioEventArgs) =>
    Console.WriteLine($"GPIO event on device {gpioEventArgs.Dirno}: {gpioEventArgs.Element.id} = {gpioEventArgs.Element.state}");
```

##### Controlling GPO Outputs
```csharp
await device.Gpio.ActivateAsync("relay1", timeSeconds: null, CancellationToken.None); // until deactivated
await device.Gpio.ActivateAsync("relay1", timeSeconds: 5, CancellationToken.None);    // auto-off after 5 s
await device.Gpio.DeactivateAsync("relay1", CancellationToken.None);
```

##### Refreshing GPIO State
```csharp
await device.Gpio.RefreshAsync(CancellationToken.None);
```

#### G. Call Forwarding

```csharp
await core.CallForwardingHandler.RetrieveCallForwardingRules();

var rules = core.CallForwardingHandler.GetRulesForDirno("1001");

await core.CallForwardingHandler.AddOrUpdateCallForwardingRule(new CallForwardingRule
{
    Dirno = "1001", FwdType = "on_busy", FwdTo = "1002", Enabled = true
});

await core.CallForwardingHandler.DeleteCallForwardingRules("1001", "on_busy");  // "all" deletes every type
```

`FwdType` is `"unconditional"`, `"on_busy"` or `"on_timeout"`. Changes are reported through `OnCallForwardingRulesChange`.

#### H. Event Handling

```csharp
core.Events.OnDeviceListChange    += HandleDeviceListChange;     // EventHandler
core.Events.OnOperatorDirNoChange += HandleOperatorDirnoChange;  // EventHandler<string>
core.Events.OnConnectionChanged   += HandleConnectionChange;     // EventHandler<bool>
```

### 6. Summary

The SDK provides one event-driven entry point, `Core`, for:
- **Devices** (populated automatically)
- **Calls** (active and queued)
- **Broadcasting** (groups and audio messages)
- **Access control**
- **Call forwarding**
- **Audio analytics**
- **GPIO**: read inputs and outputs, control outputs, receive state changes

### Important Notes
✅ **Collections are populated and updated automatically**; use the `Retrieve…` methods only to force a refresh.  
✅ **Set `OperatorDirNo` in the configuration before `Start()`**; raise `OnOperatorDirNoChange` when changing it at runtime.  
✅ **Subscribe to `OnExceptionThrown`** for central error handling.  
✅ **Events arrive on background threads**; marshal to the UI thread.  
✅ **GPIO state is loaded per device**; use `Device.Gpio` to read inputs and outputs and subscribe to changes.

---

### Event Handlers
All events are properties of `core.Events` of type `EventHandler` or `EventHandler<T>`; subscribe with `+=`.

**Connection and configuration**

| Event | Argument | Description |
|---|---|---|
| `OnConnectionChanged` | `bool` | Connected (after realtime subscriptions are ready) or disconnected. |
| `OnConfigurationChanged` | `Configuration` | Raise it to apply new connection settings to the WAMP and REST clients. |
| `OnOperatorDirNoChange` | `string` | Raise it to change the operator used by `CallHandler`. |

**Devices and GPIO**

| Event | Argument | Description |
|---|---|---|
| `OnDeviceRetrievalStart` / `OnDeviceRetrievalEnd` | — | Device retrieval started / finished. |
| `OnDeviceListChange` | — | The device list changed. |
| `OnDeviceAdded` / `OnDeviceRemoved` | `Device` | A device registered / unregistered. |
| `OnDeviceStateChange` | `CallElement` | A call event changed the state of a device. |
| `OnDeviceCallStateChange` | `Device` | A device's call state changed. |
| `OnDeviceTest` | `ExtendedStatus` | Result of a tone test, button test or broadcast call. Check `StatusType` against `ExtendedStatusTypes` and `CurrentStatus` against `ExtendedStatusResults`. |
| `OnGpioEvent` | `WampGpioEventArgs` | A GPI/GPO state change was received for any device. |

**Calls and queues**

| Event | Argument | Description |
|---|---|---|
| `OnCallEvent` | `CallElement` | A call status event was received. |
| `OnMakeCallEvent` | `CallElement` | A call was initiated. |
| `OnActiveCallAdded` | `CallElement` | A call became active. |
| `OnActiveCallRemoved` | `Device` | A device left an active call. |
| `OnCallDeleted` | `CallElement` | A call was deleted. |
| `OnActiveCallListValueChange` | — | The active call list changed. |
| `OnQueuedCallAdded` / `OnQueuedCallRemoved` | `CallLegElement` | A call entered / left a queue. |
| `OnCallAnswered` | `CallLegElement` | A queued call was answered. |
| `OnCallQueueListValueChange` | — | The call queue changed. |
| `OnQueueMemberAdded` / `OnQueueMemberRemoved` | `CallQueue` | Queue membership changed. |
| `OnQueuesAndCallsSync` | — | Queues and calls were re-synchronized. |

**Groups, audio messages, doors, call forwarding**

| Event | Argument | Description |
|---|---|---|
| `OnGroupsListChange` | — | The group list changed. |
| `OnGroupAdded` / `OnGroupRemoved` | `Group` | A group was added / removed. |
| `OnAudioMessagesChange` | `bool` | Audio message playback started (`true`) or stopped (`false`), and `false` when the audio message list changes (added, removed or updated). |
| `OnAudioMessageAdded` | `AudioMessage` | An audio message was added. |
| `OnAudioMessageRemoved` | `AudioMessage` | An audio message was removed. |
| `OnAudioMessageUpdated` | `AudioMessage` | An existing audio message's settings changed. Raised once per message; the argument is the same instance, already updated in place. |
| `OnDoorOpen` | `OpenDoorEventData` | A door open request completed or failed, or a door was opened elsewhere. |
| `OnCallForwardingRulesChange` | — | Call forwarding rules changed. |

**Logging and diagnostics**

| Event | Argument | Description |
|---|---|---|
| `OnExceptionThrown` | `Exception` | An exception was caught inside the SDK. |
| `OnDebugChanged` | `(string, object)` | Non-fatal error during background retrieval: message and exception. |
| `OnChildLogEntry` | `string` | Diagnostic message from the WAMP client. |
| `OnCallLogEntryRequested` | `object` | A call ended or changed and a call log entry is about to be built (handled by `core.Log`). |
| `OnCallLogEntryAdded` | `CallLog` | A call log entry was recorded. |

**UI signalling**

| Event | Argument | Description |
|---|---|---|
| `OnActiveVideoFeedChange` | — | The active call changed, so a camera view bound to it should switch. |
| `CallHandlerPopupRequested` | `bool` | A call UI should be shown (`true`) or hidden (`false`). |
| `OnManualVideoFeedChange` | `object` | Not raised by the SDK; available for your own signalling. |
| `OnGroupsMsgUpdate` | `object` | Not raised by the SDK; available for your own signalling. |

#### Audio Analytics Events
Available under `core.Events.AudioAnalytics`:

| Event | Argument | Description |
|---|---|---|
| `DataReceived` | `DataReceived` | The audio event detector sent data. |
| `Heartbeat` | `Heartbeat` | The audio event detector is alive (sent periodically). |
| `AudioEventDetected` | `AudioEventDetected` | An audio event was detected (e.g. gunshot, aggression, glass break). |

---

### Collections
`core.Collection` exposes live lists maintained by the SDK. Treat them as read-only and use the handler methods to make changes. Each list is created on first access.

| Collection | Type | Contents |
|---|---|---|
| `RegisteredDevices` | `List<Device>` | All devices registered with Zenitel Connect. |
| `ActiveCalls` | `List<Device>` | Devices currently in a call. |
| `CallList` | `List<CallElement>` | Current calls. |
| `CallQueue` | `List<CallLegElement>` | Queued call legs waiting to be answered. |
| `Groups` | `List<Group>` | Groups defined in Zenitel Connect. |
| `AudioMessages` | `List<AudioMessage>` | Pre-recorded audio messages uploaded to Zenitel Connect. |
| `DirectoryNumbers` | `List<DirectoryNumber>` | Directory numbers. |
| `CallForwardingRules` | `List<CallForwardingRule>` | Call forwarding rules. |

---

### Models
All models are in the `ConnectPro.Models` namespace unless noted. Several models also have `ToDto()` / `FromDto()` methods for persistence, and `NewXFromSdkElement` / `SetValuesFromSDK` methods that the SDK uses to convert WAMP elements.

#### AudioEventDetected
`ConnectPro.Models.AudioAnalytics`

| Property | Type | Description |
|---|---|---|
| FromDirno | string | Directory number of the device that detected the event. |
| FromName | string | Name of the device that detected the event. |
| EventType | string | Type of audio event (e.g. gunshot, glass break). |
| Probability | string | Probability of the event. |
| Time | DateTime | Time the event was detected. |

#### DataReceived
`ConnectPro.Models.AudioAnalytics`

| Property | Type | Description |
|---|---|---|
| FromDirno | string | Directory number of the device that sent the data. |
| FromName | string | Name of the device that sent the data. |
| Status | string | Status reported by the detector. |
| UCT_time | string | Timestamp reported by the detector. |

#### Heartbeat
`ConnectPro.Models.AudioAnalytics`

| Property | Type | Description |
|---|---|---|
| FromDirno | string | Directory number of the device that sent the heartbeat. |
| FromName | string | Name of the device that sent the heartbeat. |
| UCT_time | string | Timestamp reported by the detector. |

#### AudioMessage

| Property | Type | Description |
|---|---|---|
| Id | int | Local identifier (e.g. a database key). Not sent by Zenitel Connect. |
| MessageId | int | Message identifier in Zenitel Connect. |
| Dirno | string | Directory number associated with the message. |
| DirnoId | int | Directory number identifier. |
| DisplayName | string | Display name of the message. |
| Description | string | Description of the message. |
| FeatureType | string | Feature type of the message. |
| FileName | string | Name of the audio file. |
| FilePath | string | Path to the stored file. |
| FileSize | int | Size of the file in bytes. |
| Duration | int? | Duration of the audio message in seconds. |
| Repetitions | int | Number of repetitions configured in Zenitel Connect. |
| IsPlaying | bool | Whether the message is currently playing. Set by the SDK during playback; never changed by list updates. |

`AudioMessage` implements `INotifyPropertyChanged` and raises `PropertyChanged` for every property above, only when the value actually changes. Related: `AudioMessageWrapper` (`AudioMessages`, `AvailableSpace`, `UsedSpace`) is returned by `BroadcastingHandler.GetAudioMessages()`.

| Method | Description |
|---|---|
| `SetValuesFromSDK(wamp_audio_messages_element)` | Updates the instance from a WAMP element. |
| `NewDeviceFromSdkElement(wamp_audio_messages_element)` | Creates a new `AudioMessage` from a WAMP element. |
| `ToDto()` / `FromDto(AudioMessageDto)` | Converts to and from `AudioMessageDto`. |

#### CallElement

| Property | Type | Description |
|---|---|---|
| CallId | int | Call identifier. |
| CallType | CallType | Type of call. |
| CallState | CallState | Current state of the call. |
| FromDirno | string | Directory number of the caller. |
| FromLegId | string | Leg id of the caller. |
| ToDirno | string | Directory number that was called. |
| ToDirnoCurrent | string | Directory number currently handling the call (e.g. after forwarding). |
| Groups | List&lt;string&gt; | Groups involved in the call. |
| Priority | int | Priority of the call. |
| QueuePos | int | Position in the queue. |
| Reason | Reason | Reason for the current state. |
| StartTime | DateTime | Time the call started. |
| CallLegs | List&lt;CallLegElement&gt; | The call's legs. |

| Method | Description |
|---|---|
| `NewCallElementFromSdkCallElement(wamp_call_element)` | Creates a new `CallElement` from a WAMP element. |

#### CallLegElement
Property names follow the server's field names.

| Property | Type | Description |
|---|---|---|
| call_id | string | Call identifier. |
| leg_id | string | Leg identifier. |
| call_type | CallType? | Type of call. |
| state | CallState? | State of the leg. |
| reason | Reason? | Reason for the current state. |
| leg_role | string | Role of the leg. |
| dirno | string | Directory number of the leg. |
| name | string | Name of the leg's device. |
| from_dirno | string | Directory number of the caller. |
| to_dirno | string | Directory number that was called. |
| channel | string | Channel. |
| priority | string | Priority of the leg. |
| Cameras | List&lt;ICamera&gt; | Cameras associated with the leg. |

| Method | Description |
|---|---|
| `NewCallLegElementFromSdkElement(wamp_call_leg_element)` | Creates a new `CallLegElement` from a WAMP element. |

#### CallLog

| Property | Type | Description |
|---|---|---|
| Id | int | Local identifier. |
| Time | DateTime | Time of the entry. |
| DeviceName | string | Name of the device. |
| Location | string | Location of the device. |
| FromDirno | string | Directory number of the caller. |
| ToDirno | string | Directory number that was called. |
| AnsweredByDirno | string | Directory number that answered. |
| CallType | string | Type of call. |
| Reason | string | Reason. |
| State | string | Call state. |
| sender | object | Source of the entry. |

Methods: `ToDto()` / `FromDto(CallLogDto)`.

#### CallQueue

| Property | Type | Description |
|---|---|---|
| queue_dirno | string | Directory number of the queue. |
| calls | List&lt;CallElement&gt; | Calls in the queue. |
| operators | List&lt;string&gt; | Operators serving the queue. |

#### CallForwardingRule
Implements `INotifyPropertyChanged`.

| Property | Type | Description |
|---|---|---|
| Dirno | string | Directory number the rule applies to. |
| FwdType | string | `"unconditional"`, `"on_busy"` or `"on_timeout"`. |
| FwdTo | string | Directory number calls are forwarded to. |
| Enabled | bool | Whether the rule is active. |

#### Camera

| Property | Type | Description |
|---|---|---|
| Id | int | Identifier. |
| FQID | string | Fully qualified identifier of the camera. |
| Name | string | Name of the camera. |
| AssociatedDevices | ICollection&lt;Device&gt; | Devices associated with the camera. |
| DeviceCameras | ICollection&lt;DeviceCamera&gt; | Device–camera links. |

Methods: `ToDto()` / `FromDto(CameraDto)`.

#### Configuration
`ConnectPro.Configuration` (used by `Core`) derives from `ConnectPro.Models.Configuration`.

| Property | Type | Description |
|---|---|---|
| ServerAddr | string | IP address or host name of the Zenitel Connect Platform. |
| Port | string | `"8086"` encrypted (wss), `"8087"` unencrypted. |
| Realm | string | WAMP realm, normally `"zenitel"`. |
| UserName / Password | string | Credentials. |
| OperatorDirNo | string | Directory number of the operator station. |
| MachineName | string | Name of the machine running the integration. |
| Operator | Operator | Operator details. |
| ControllerName | string | Name of the controller. |
| DisplayConfigurationInSmartClient | bool | Whether the configuration is shown in the Smart Client. |
| EnablePopupWindow | bool | Whether popup windows are enabled. |
| ID | int | Local identifier. |
| ErrorLogFilePath | string | `ConnectPro.Configuration` only. Defaults to `%LOCALAPPDATA%\Zenitel Connect Pro\Errors.log`. |

| Method | Description |
|---|---|
| `ConnectPro.Configuration.GetDefaultConfiguration()` | Returns a default configuration (see [Basic Configuration](#basic-configuration)). |
| `FillEmptyValuesWithDefaults()` | Fills empty properties with default values. |
| `ToDto()` / `FromDto(ConfigurationDto)` | Converts to and from `ConfigurationDto`. |

#### Device

| Property | Type | Description |
|---|---|---|
| dirno | string | Directory number. |
| name | string | Name of the device. |
| device_ip | string | IP address. |
| device_type | string | Device type. |
| location | string | Location. |
| DeviceState | DeviceState? | `reachable`, `unreachable` or `unknown`. |
| CallState | CallState? | Current call state. |
| Gpio | DeviceGpio | GPIO lines of the device (see [GPIO](#f-gpio-general-purpose-inputoutput-management)). |
| Cameras | ICollection&lt;ICamera&gt; | Associated cameras. |
| DeviceCameras | ICollection&lt;DeviceCamera&gt; | Device–camera links. |
| DeviceId | int | Local identifier. |
| NodeNumber | byte | Node number. |
| Username / Password / ServerIP | string | Device credentials and server address, if used. |
| OnCallStateChange | EventHandler&lt;CallState&gt; | Raised when this device's call state changes. |

| Method | Description |
|---|---|
| `NewDeviceFromSdkElement(wamp_device_registration_element[, IGpioTransport])` | Creates a new `Device` from a WAMP element. |
| `SetValuesFromSDK(wamp_device_registration_element)` | Updates the instance from a WAMP element. |
| `ToDto()` / `FromDto(DeviceDto)` | Converts to and from `DeviceDto`. |

#### DeviceGpio, GpioPoint, GpioChangedEventArgs
`DeviceGpio` is in `ConnectPro.Models.GPIO`; `GpioPoint` and `GpioChangedEventArgs` are in `ConnectPro.Models`.

| Type | Members |
|---|---|
| `DeviceGpio` | `Dirno`, `Inputs`, `Outputs`, `Changed`, `ActivateAsync`, `DeactivateAsync`, `RefreshAsync`, `WhenInitializedAsync` |
| `GpioPoint` | `Id` (e.g. `"relay1"`, `"gpi4"`), `Direction` (`Gpi`/`Gpo`), `State` (`Unknown`/`Inactive`/`Active`), `UpdatedUtc`, `RawState` |
| `GpioChangedEventArgs` | `Dirno`, `Point` |

#### DeviceCamera

| Property | Type | Description |
|---|---|---|
| DeviceId | int | Device identifier. |
| CameraId | int | Camera identifier. |
| Device | Device | The device. |
| Camera | Camera | The camera. |

Methods: `ToDto()` / `FromDto(DeviceCameraDto)`.

#### DeviceSettings
Abstract base class for device-specific settings.

| Property | Type | Description |
|---|---|---|
| DeviceId | int | Device identifier. |
| Device | Device | The device. |

#### DirectoryNumber

| Property | Type | Description |
|---|---|---|
| Id | int | Local identifier. |
| Dirno | string | Directory number. |
| DisplayName | string | Display name. |

#### ExceptionLog

| Property | Type | Description |
|---|---|---|
| Id | string | Identifier. |
| Type | string | Exception type. |
| Sender | string | Source of the exception. |
| Message | string | Exception message. |
| DateTime | DateTime | When the exception occurred. |

#### Group
Implements `INotifyPropertyChanged`.

| Property | Type | Description |
|---|---|---|
| Dirno | string | Directory number of the group. |
| DisplayName | string | Name of the group. |
| Priority | string | Priority of the group. |
| Members | string[] | Directory numbers of the members. |
| IsBusy | bool | Whether the group is in a call. |
| BroadcastedMessageName | string | Name of the message being broadcast to the group. |
| Id | string | Local identifier. |
| OnBussyStateChange | EventHandler&lt;bool&gt; | Raised when `IsBusy` changes. |

Methods: `NewGroupFromSdkElement`, `SetValuesFromSDK`, `ToDto()` / `FromDto(GroupDto)`.

#### OpenDoorEventData
`ConnectPro.Models.AccessControl`

| Property | Type | Description |
|---|---|---|
| IsSuccess | bool | Whether the door was opened. |
| FromDirno | string | Directory number that requested the opening. |
| DoorDirno | string | Directory number of the door station. |
| EventInformationMessage | string | Server's reason when the request failed. |
| EventTime | DateTime | Time of the event. |

#### Operator

| Property | Type | Description |
|---|---|---|
| MachineName | string | Machine the operator runs on. |
| DirectoryNumber | string | Operator's directory number. |

Methods: `ToDto()` / `FromDto(OperatorDto)`.

#### PrerecordedMessage

| Property | Type | Description |
|---|---|---|
| Id | int | Identifier. |
| Name | string | Name of the message. |
| Dirno | string | Directory number of the message. |
| GroupNo | string | Group the message is played to. |

#### CallResponse
`ConnectPro.Models.Responses`. Returned by all `CallHandler` call operations; check `Success` and `CompletionText`.

---

### Handlers
All handlers are created by `Core.Start()` and released by `Core.Dispose()`. Use them through `core.<HandlerName>`; you don't need to construct them yourself. Every handler also has a `ParentIpAddress` property and implements `IDisposable`, except `DatabaseHandler`.

#### AccessControlHandler
Opens doors.

| Member | Returns | Description |
|---|---|---|
| `OpenDoor(Device ele, string operatorDirNo)` | void | Requests the door of the given device to open. The result is reported through `OnDoorOpen`. |
| `OpenDoorEventData` | OpenDoorEventData | The last door event. |

#### AudioEventHandler
Subscribes to audio analytics events from the WAMP client and raises `Events.AudioAnalytics.DataReceived`, `Heartbeat` and `AudioEventDetected`. It has no public methods besides `Dispose()`.

#### BroadcastingHandler
Manages groups and audio messages, and plays and stops audio messages.

| Member | Returns | Description |
|---|---|---|
| `RetrieveGroups()` | Task | Fetches groups (members from REST) and reconciles `Collection.Groups`. Also runs every 5 seconds while connected. |
| `GetGroups()` | IEnumerable&lt;Group&gt; | Fetches groups from the server without updating the collection. |
| `AddGroupMember(string groupDirno, string dirno)` | Task&lt;GroupMembershipResult&gt; | Adds a member to a group. `Count` is 1 if added, 0 if already a member. Never throws; `NotSupported` is true on Connect Pro versions without group member changes. |
| `RemoveGroupMember(string groupDirno, string dirno)` | Task&lt;GroupMembershipResult&gt; | Removes a member from a group (`dirno = "alldirno"` removes all). `Count` is the number removed. Never throws; see `NotSupported`. |
| `RemoveAllGroupMembers(string groupDirno)` | Task&lt;GroupMembershipResult&gt; | Removes all members from a group. Never throws; see `NotSupported`. |
| `RetrieveAudioMessages()` | Task | Fetches audio messages and reconciles `Collection.AudioMessages`: raises `OnAudioMessageAdded` / `OnAudioMessageRemoved`, and updates changed messages in place with `OnAudioMessageUpdated`. Also runs every 5 seconds while connected. |
| `GetAudioMessages()` | AudioMessageWrapper | Fetches audio messages from the server without updating the collection. |
| `PlayAudioMessage(AudioMessage audioMessage, string groupDirno, string action, int repeatCount)` | void | Plays the message to a group. `repeatCount` is the number of plays; `0` repeats until stopped. Returns immediately. |
| `StopAudioMessage(AudioMessage msg)` | void | Stops playback of the message. |

#### CallForwardingHandler
Manages call forwarding rules in `Collection.CallForwardingRules`.

| Member | Returns | Description |
|---|---|---|
| `RetrieveCallForwardingRules()` | Task&lt;bool&gt; | Fetches all rules. |
| `RetrieveCallForwardingRules(string dirno, string fwdType)` | Task&lt;bool&gt; | Fetches the rules for one directory number and type. |
| `AddOrUpdateCallForwardingRule(CallForwardingRule rule)` | Task&lt;bool&gt; | Adds or updates one rule. |
| `AddOrUpdateCallForwardingRules(List<CallForwardingRule> rules)` | Task&lt;bool&gt; | Adds or updates several rules. |
| `DeleteCallForwardingRules(string dirno, string fwdType)` | Task&lt;bool&gt; | Deletes rules; `fwdType = "all"` deletes every type. |
| `GetRulesForDirno(string dirno)` | List&lt;CallForwardingRule&gt; | Returns the cached rules for a directory number. |
| `IsExecutingRetrieval` | bool | Whether a retrieval is in progress. |

#### CallHandler
Makes, answers and ends calls, and keeps active calls and queues up to date.

| Member | Returns | Description |
|---|---|---|
| `PostCall(string from_dir, string to_dir, string action, bool hangUpCurrent = true)` | Task&lt;CallResponse&gt; | Makes a call. |
| `AnswerQueuedCall(CallLegElement queuedDevice)` | Task&lt;CallResponse&gt; | Answers a queued call. |
| `DeleteCall(string dirno)` / `DeleteCall(int callId)` | Task&lt;CallResponse&gt; | Ends a call by directory number or call id. |
| `DeleteAllCall()` | Task&lt;CallResponse&gt; | Ends all calls. |
| `GetAllCalls(string dirno = null, string callid = null, string state = null)` | Task&lt;List&lt;CallElement&gt;&gt; | Queries calls from the server. |
| `GetAllQueues(string dirno = "", string fromDirno = "", string callid = "")` | List&lt;CallLegElement&gt; | Queries queued call legs from the server. |
| `GetAllDefinedQueues(string queueDirno = "")` | List&lt;CallQueue&gt; | Queries the defined queues. |
| `RetrieveQueues()` | Task | Refreshes `Collection.CallQueue`. |
| `AddToActiveCalls(Device)` / `RemoveFromActiveCall(Device)` | Task / void | Updates `Collection.ActiveCalls`. Used internally. |
| `AddToQueuedCalls(CallLegElement)` / `RemoveFromQueuedCalls(...)` | Task | Updates `Collection.CallQueue`. Used internally. |
| `ActiveDevice` | Device | The device in the operator's current call. |
| `IsExecutingQueueRetrieval` | bool | Whether a queue retrieval is in progress. |

#### ConnectionHandler
Manages the connection to the Zenitel Connect Platform. Reconnects automatically a limited number of times; the counter is reset on every successful connection.

| Member | Returns | Description |
|---|---|---|
| `OpenConnection()` | void | Opens the WAMP connection and authenticates the REST client. |
| `RecoonectAsync()` | Task | Reconnects, e.g. after changing the configuration. |
| `Recconect()` | void | Synchronous reconnect. |
| `ResetRecconectionCounter()` | void | Resets the automatic reconnection counter. |
| `IsConnected` | bool | Whether the connection is up. |
| `IsReconnecting` | bool | Whether a reconnect is in progress. |

#### DatabaseHandler
Placeholder for synchronizing collections with a database. **Not implemented yet**; it has no public methods.

#### DeviceHandler
Retrieves registered devices and routes device events.

| Member | Returns | Description |
|---|---|---|
| `RetrieveRegisteredDevices()` | void | Fetches the registered devices and updates `Collection.RegisteredDevices`. Raises `OnDeviceRetrievalStart` / `OnDeviceRetrievalEnd`. |
| `GetRegisteredDevices()` | IEnumerable&lt;Device&gt; | Fetches the registered devices without updating the collection. |
| `SimulateKeyPress(string dirno, string key, string edge)` | bool | Simulates a key press; `edge` is `"press"` or `"release"`. |
| `InitiateToneTest(string dirno, string toneGroup)` | bool | Starts a tone test. The result is reported through `OnDeviceTest`. |
| `InitiateButtonTest(string dirno)` | bool | Starts a button test. The result is reported through `OnDeviceTest`. |
| `IsExecutingDeviceRetrieval` | bool | Whether a device retrieval is in progress. |

---

## 5. Authors and Acknowledgment
- **Toni Gregov**: Project Lead
- **WampClient Fork**: Erik Mortensen

---

## 6. License
Licensed under the [MIT License](https://opensource.org/licenses/MIT).

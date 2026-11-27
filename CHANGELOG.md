# Changelog

All notable changes to `Zenitel.ConnectPro.SDK` are listed here. `AssemblyVersion` is fixed at `1.1.0.0` for the whole 1.1.x–1.2.x line; the release number is the NuGet package version.

## 1.2.9

### Added
- `DeviceHandler.InitiateButtonTest(dirno)` starts a button test on a device (Connect Pro `com.zenitel.system.devices.test.button.post`). The result is reported through `Events.OnDeviceTest`, like a tone test.
- Low-level `WampClient.ButtonTest(dirNo)` and the `WampClient.PostWampButtonTest` URI constant.
- `ExtendedStatus.IsTestPending` (`bool?`) with the pending-test flag.
- `ExtendedStatusTypes` (`ToneTest`, `ButtonTest`, `BroadcastCall`) and `ExtendedStatusResults` (`Passed`, `Failed`, `Busy`) constants for the values of `ExtendedStatus.StatusType` and `ExtendedStatus.CurrentStatus`.

### Changed
- Extended status timestamps (`LastPass`, `LastFail`, `LastQueued`, and the matching `wamp_device_extended_status` fields) are now passed on in UTC exactly as Connect Pro sends them, for example `2024-10-29T15:12:23.70557+00:00`. Before, they were converted to the local time zone of the machine running the SDK. The point in time is the same, but the text differs.
- A malformed extended status payload is now logged through `OnChildLogString` instead of throwing inside the WAMP event callback.

### Fixed
- Calls from a caller that is not a registered device, for example a SIP trunk caller such as `4242@01`, now update the called device's `CallState` (ringing, in call, back to reachable) and raise `OnDeviceStateChange`. Before, these call events were ignored. (ZEN-3281)
- These calls no longer raise `InvalidOperationException: Object with dirno ... not found` through `OnExceptionThrown` on every call event. A call log entry is now written for them, with the caller's directory number as `DeviceName` and `External` as `Location`.

### Documentation
- `OnDeviceTest` is documented as reporting tone tests, button tests and broadcast calls. Connect Pro publishes a broadcast call status on every failed broadcast call to a device, but only on the first passed call.
- Documented all possible `current_status` (`passed`, `failed`, `busy`) and `status_type` (`tonetest`, `buttontest`, `broadcast_call`) values.
- New "Handling Test Results" section in `docs/usage-instructions.md`.

## 1.2.8

### Added
- `Events.OnAudioMessageUpdated`, raised once per audio message that changed in Zenitel Connect.

### Changed
- Changes to existing audio messages (for example their repetitions) are now detected. Before, they were only picked up after a reconnect. The existing `AudioMessage` object is updated in place, keeps `IsPlaying`, and `OnAudioMessagesChange` is raised.
- `AudioMessage` raises `PropertyChanged` for every property, not only `IsPlaying`, and only when a value actually changes.
- When audio messages are added or removed, unchanged messages keep their existing objects and `IsPlaying` state.

### Compatibility
- No public API was removed or changed. `AudioMessage` data persisted with `BinaryFormatter` or another field-name-based serializer by an older version will not load. JSON is not affected.

## 1.2.7

### Changed
- More robust audio message retrieval: null or malformed fields from the server no longer cause the whole list to be lost. Bad fields are skipped and reported through `OnChildLogEntry`, and nulls in numeric fields become `0`. The low-level `WampClient.wamp_audio_messages_element` numeric fields are now `int?`.
- Realtime subscriptions are reset on disconnect and re-armed on reconnect. `OnConnectionChanged(false)` is now raised when the connection drops.
- `OnDoorOpen` is now always raised when a request fails, including when the server does not respond. `EventInformationMessage` contains the server's reason.
- `AssemblyVersion` is fixed at `1.1.0.0`.

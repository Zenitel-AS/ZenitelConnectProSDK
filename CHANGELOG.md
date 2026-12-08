# Changelog

All notable changes to `Zenitel.ConnectPro.SDK` are listed here. `AssemblyVersion` is fixed at `1.1.0.0` for the whole 1.1.x–1.2.x line; the release number is the NuGet package version.

## 1.2.10

### Fixed
- Memory leak in `RestClient`: every REST request added one more entry to the process-wide `ServicePointManager.ServerCertificateValidationCallback` and never removed it. The list grew for as long as the process ran, at about 1.2 MB per day per registered device with the default call forwarding polling, and every HTTPS certificate check became slower as it grew. The callback is now set on each request instead.
- `CallForwardingHandler` no longer subscribes to `OnDeviceListChange` once more each time `OnConnectionChanged(true)` is raised without a disconnect in between. Before, each extra subscription started another retrieval of the call forwarding rules on every device list change.

### Changed
- The SDK no longer registers a certificate validation callback on `ServicePointManager`. `RestClient` and the `WampClient` login requests set it on their own requests. Certificate validation itself is unchanged: the SDK still accepts any certificate from the Zenitel Connect Pro server, including self-signed ones.
- `ServicePointManager.SecurityProtocol` is now set once per process, at the first REST or login request, and the SDK adds its TLS versions to the ones the host already enabled. Before, the SDK overwrote the setting on every request. The TLS versions are the same as before: 1.2, 1.1 and 1.0, plus 1.3 on .NET Framework 4.8.

### Compatibility
- No public API was removed or changed.
- While a `WampClient` was connected, earlier versions accepted any certificate for every `HttpWebRequest` in the process, also requests made by the host application itself. This is no longer the case. A host that makes its own HTTPS requests to a server with a self-signed certificate, and relied on the SDK for this, must now set `ServerCertificateValidationCallback` on those requests.
- A host that changes `ServicePointManager.SecurityProtocol` after the SDK's first request now keeps its own setting. If it disables the TLS version the Zenitel Connect Pro server uses, the SDK can no longer connect.

## 1.2.9

### Added
- `DeviceHandler.InitiateButtonTest(dirno)` starts a button test on a device (Connect Pro `com.zenitel.system.devices.test.button.post`). The result is reported through `Events.OnDeviceTest`, like a tone test.
- Low-level `WampClient.ButtonTest(dirNo)` and the `WampClient.PostWampButtonTest` URI constant.
- Group member management in `BroadcastingHandler`:
  - `AddGroupMember(groupDirno, dirno)` adds a member to a broadcast group. `Count` is 1 if the member was added and 0 if it was already a member.
  - `RemoveGroupMember(groupDirno, dirno)` removes a member from a group. Pass `BroadcastingHandler.AllGroupMembers` (`"alldirno"`) as `dirno` to remove every member.
  - `RemoveAllGroupMembers(groupDirno)` removes every member of a group.
  - All three are async (`Task<GroupMembershipResult>`) and never throw. A missing argument, a lost connection, a rejected request or a Connect Pro version without the feature all come back as a result with `Success = false` and the reason in `Message`.
  - After a successful change, `RetrieveGroups()` runs. `Collection.Groups` gets the new member list and `OnGroupsListChange` is raised.
  - The outcome is also logged through `OnDebugChanged`. Failures are not raised through `OnExceptionThrown`.
- `GroupMembershipResult` model with `Success`, `NotSupported`, `Count`, `Members` (the directory numbers added or removed), `GroupDirno` and `Message`.
- Low-level `WampClient.PutGroupMember(groupDirno, dirno)` and `WampClient.DeleteGroupMember(groupDirno, dirno)`. They return a `wamp_group_member_response`, which extends `wamp_response` with `NotSupported`, `Count`, `Members`, `Group` and `RawPayload`. They do not throw and wait up to about 2 seconds for a reply.
- WAMP URI constants `WampClient.PutWampGroupMember` (`com.zenitel.group.member.put`) and `WampClient.DeleteWampGroupMember` (`com.zenitel.group.member.delete`), and `WampClient.WampErrorNoSuchProcedure` (`wamp.error.no_such_procedure`).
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
- `AddGroupMember`, `RemoveGroupMember` and `RemoveAllGroupMembers` added to the `BroadcastingHandler` table in `docs/README.md`.

### Compatibility
- No public API was removed or changed.
- Group member changes need a Zenitel Connect Pro version that provides `com.zenitel.group.member.put` / `.delete` (REST `PUT` / `DELETE /api/group;{group_dirno}/member;{dirno}`). At the time of this release they are only in R&D builds of Connect Pro. Integrations that run against older versions keep working: the new methods are only called when you call them, and on those versions they return `NotSupported = true` instead of throwing.
- How support is detected: the SDK sends the request over WAMP first. If Connect Pro answers with `wamp.error.no_such_procedure`, the result is marked `NotSupported`. If WAMP is not connected or does not reply, the SDK retries over REST, and HTTP 404, 405 or 501 is marked `NotSupported`. On HTTP 400, Connect Pro's `error_reason` is included in `Message`.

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

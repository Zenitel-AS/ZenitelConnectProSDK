using System;
using Wamp.Client;

namespace ConnectPro.Models
{
    /// <summary>
    /// Represents the extended status of a WAMP device: results of tone tests, button tests and broadcast calls.
    /// </summary>
    /// <remarks>
    /// Connect Pro publishes a broadcast call status on every failed broadcast call to a device, but only on the
    /// first passed call. Use <see cref="StatusType"/> to tell the kinds of status apart.
    /// </remarks>
    public class ExtendedStatus
    {
        /// <summary>
        /// The current status of the test.
        /// Possible values are listed in <see cref="ExtendedStatusResults"/>: "passed", "failed" or "busy".
        /// </summary>
        public string CurrentStatus { get; set; }

        /// <summary>
        /// The unique identifier of the device.
        /// </summary>
        public int DeviceId { get; set; }

        /// <summary>
        /// The directory number of the device.
        /// </summary>
        public string Dirno { get; set; }

        /// <summary>
        /// A message detailing test results.
        /// Contains diagnostic information such as silence and tone levels.
        /// Example: "Test PASSED, silence: -91 tone: -130"
        /// </summary>
        public string ErrorMessage { get; set; }

        /// <summary>
        /// The timestamp of the last failed test in ISO 8601 format (UTC).
        /// Example: "2024-10-29T15:12:30.710373+00:00"
        /// </summary>
        public string LastFail { get; set; }

        /// <summary>
        /// The timestamp of the last successful test in ISO 8601 format (UTC).
        /// Example: "2024-10-29T15:12:23.70557+00:00"
        /// </summary>
        public string LastPass { get; set; }

        /// <summary>
        /// The timestamp when the test was last queued in ISO 8601 format (UTC).
        /// Example: "2024-10-29T15:12:22.062465+00:00"
        /// </summary>
        public string LastQueued { get; set; }

        /// <summary>
        /// Indicates whether there is a pending test, as text.
        /// Possible values: "true" or "false". Prefer <see cref="IsTestPending"/>.
        /// </summary>
        public string PendingTest { get; set; }

        /// <summary>
        /// Indicates whether there is a pending test.
        /// <see langword="null"/> when Connect Pro did not report it.
        /// </summary>
        public bool? IsTestPending { get; set; }

        /// <summary>
        /// The type of status being reported.
        /// Possible values are listed in <see cref="ExtendedStatusTypes"/>: "tonetest", "buttontest" or "broadcast_call".
        /// </summary>
        public string StatusType { get; set; }

        /// <summary>
        /// Initializes a new instance of the ExtendedStatus class.
        /// </summary>
        /// <param name="wamp_Device_Extended_Status">wamp class</param>
        public ExtendedStatus(WampClient.wamp_device_extended_status wamp_Device_Extended_Status)
        {
            CurrentStatus   = wamp_Device_Extended_Status.current_status;
            DeviceId        = wamp_Device_Extended_Status.device_id;
            Dirno           = wamp_Device_Extended_Status.dirno;
            ErrorMessage    = wamp_Device_Extended_Status.error_message;
            LastFail        = wamp_Device_Extended_Status.last_fail;
            LastPass        = wamp_Device_Extended_Status.last_pass;
            LastQueued      = wamp_Device_Extended_Status.last_queued;
            PendingTest     = wamp_Device_Extended_Status.pending_test;
            IsTestPending   = bool.TryParse(wamp_Device_Extended_Status.pending_test, out bool pending) ? pending : (bool?)null;
            StatusType      = wamp_Device_Extended_Status.status_type;
        }
    }

    /// <summary>
    /// Values of <see cref="ExtendedStatus.StatusType"/>.
    /// </summary>
    public static class ExtendedStatusTypes
    {
        /// <summary>Result of a tone test.</summary>
        public const string ToneTest = "tonetest";

        /// <summary>Result of a button test.</summary>
        public const string ButtonTest = "buttontest";

        /// <summary>Result of a broadcast call to the device.</summary>
        public const string BroadcastCall = "broadcast_call";
    }

    /// <summary>
    /// Values of <see cref="ExtendedStatus.CurrentStatus"/>.
    /// </summary>
    public static class ExtendedStatusResults
    {
        /// <summary>The test passed.</summary>
        public const string Passed = "passed";

        /// <summary>The test failed.</summary>
        public const string Failed = "failed";

        /// <summary>The device was busy.</summary>
        public const string Busy = "busy";
    }
}

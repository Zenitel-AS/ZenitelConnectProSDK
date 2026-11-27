using System.Collections.Generic;

namespace ConnectPro.Models
{
    /// <summary>
    /// Outcome of adding a member to, or removing members from, a group.
    /// Returned by <see cref="ConnectPro.Handlers.BroadcastingHandler.AddGroupMember"/>,
    /// <see cref="ConnectPro.Handlers.BroadcastingHandler.RemoveGroupMember"/> and
    /// <see cref="ConnectPro.Handlers.BroadcastingHandler.RemoveAllGroupMembers"/>.
    /// </summary>
    public class GroupMembershipResult
    {
        /// <summary>
        /// True when Zenitel Connect Pro accepted the request.
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// True when the connected Zenitel Connect Pro does not support group member changes.
        /// <see cref="Success"/> is then false.
        /// </summary>
        public bool NotSupported { get; set; }

        /// <summary>
        /// Number of memberships changed. For an add, 1 if the member was added and 0 if it was already a member.
        /// For a remove, the number of memberships removed.
        /// </summary>
        public int Count { get; set; }

        /// <summary>
        /// Directory numbers that were added or removed.
        /// </summary>
        public List<string> Members { get; set; } = new List<string>();

        /// <summary>
        /// Directory number of the group.
        /// </summary>
        public string GroupDirno { get; set; }

        /// <summary>
        /// Describes the outcome, including the reason when the request failed.
        /// </summary>
        public string Message { get; set; }
    }
}

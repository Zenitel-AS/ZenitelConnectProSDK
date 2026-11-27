using ConnectPro.Enums;
using ConnectPro.Models;
using ConnectPro.Tools;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Wamp.Client;
using Zenitel.IntegrationModule.REST;
using Timer = System.Timers.Timer;

namespace ConnectPro.Handlers
{
    /// <summary>
    /// Handles broadcasting operations, including retrieving groups and audio messages, and playing or stopping audio messages.
    /// </summary>
    public class BroadcastingHandler : IDisposable
    {
        private Collections _collections;
        private Events _events;
        private WampClient _wamp;
        private RestClient _rest;
        private object _lockObj = new object();
        private CancellationTokenSource _playbackCancellationTokenSource;
        private readonly SemaphoreSlim _groupsRetrievalGate = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim _audioMessagesRetrievalGate = new SemaphoreSlim(1, 1);
        private const double GroupReconcileIntervalMs = 5000;
        private const double AudioMessageReconcileIntervalMs = 5000;
        private Timer GroupsRetrievalTimer { get; set; }
        private Timer AudioMessagesRetrievalTimer { get; set; }

        /// <summary>
        /// Gets or sets the IP address of the parent device.
        /// </summary>
        public string ParentIpAddress { get; set; } = "";

        /// <summary>
        /// Initializes a new instance of the <see cref="BroadcastingHandler"/> class.
        /// </summary>
        /// <param name="collections">Reference to the collections object for managing groups and audio messages.</param>
        /// <param name="events">Reference to the events object for triggering broadcasting-related events.</param>
        /// <param name="wamp">Reference to the WAMP client for communication.</param>
        /// <param name="rest">Reference to the REST client for fetching group members.</param>
        /// <param name="parentIpAddress">The IP address of the parent device.</param>
        public BroadcastingHandler(ref Collections collections,
                                   ref Events events,
                                   ref WampClient wamp,
                                   ref RestClient rest,
                                   string parentIpAddress)
        {
            _collections = collections;
            _events = events;
            _wamp = wamp;
            _rest = rest;
            ParentIpAddress = parentIpAddress;

            _events.OnConnectionChanged += HandleConnectionChange;
            _events.OnCallEvent += HandleGroupCall;
            InitializeGroupsRetrievalTimer();
            InitializeAudioMessagesRetrievalTimer();
        }

        /// <summary>
        /// Handles connection status changes and retrieves groups and audio messages when connected.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="isConnected">Indicates whether the connection is established.</param>
        private void HandleConnectionChange(object sender, bool isConnected)
        {
            if (isConnected)
            {
                StartGroupsRetrievalTimer();
                StartAudioMessagesRetrievalTimer();

                if (_collections.Groups.Count == 0)
                    _ = RetrieveGroups();
                if (_collections.AudioMessages.Count == 0)
                    _ = RetrieveAudioMessages();
            }
            else
            {
                StopGroupsRetrievalTimer();
                StopAudioMessagesRetrievalTimer();

                var removedGroups = _collections.Groups.ToList();
                _collections.Groups.Clear();

                var removedMessages = _collections.AudioMessages.ToList();
                _collections.AudioMessages.Clear();

                foreach (var removedMessage in removedMessages)
                    _events.OnAudioMessageRemoved?.Invoke(this, removedMessage);

                if (removedGroups.Count > 0)
                    _events.OnGroupsListChange?.Invoke(this, new EventArgs());

                if (removedMessages.Count > 0)
                    _events.OnAudioMessagesChange?.Invoke(this, false);
            }
        }

        private void HandleGroupCall(object sender, CallElement callElement)
        {
            if (_disposed || callElement == null)
                return;

            Group matchedGroup;

            lock (_lockObj)
            {
                matchedGroup = _collections.Groups?.FirstOrDefault(x => x.Dirno == callElement.FromDirno
                                                                     || x.Dirno == callElement.ToDirno
                                                                     || x.Dirno == callElement.ToDirnoCurrent);
            }

            if (matchedGroup != null)
                matchedGroup.IsBusy = CallStateMapper.IsBusy(callElement.CallState);

        }

        private static bool TryEnterGate(SemaphoreSlim gate)
        {
            try
            {
                return gate.Wait(0);
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        private static void ReleaseGate(SemaphoreSlim gate)
        {
            try
            {
                gate.Release();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SemaphoreFullException)
            {
            }
        }

        private async void OnGroupsRetrievalTimerElapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            if (_disposed || !_wamp.IsConnected)
                return;

            await RetrieveGroups().ConfigureAwait(false);
        }

        private async void OnAudioMessagesRetrievalTimerElapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            if (_disposed || !_wamp.IsConnected)
                return;

            await RetrieveAudioMessages().ConfigureAwait(false);
        }

        /// <summary>
        /// Retrieves groups from the server and updates the groups collection.
        /// Uses WAMP for the initial group list, then REST to fill in members.
        /// </summary>
        public async Task RetrieveGroups()
        {
            if (_disposed || !TryEnterGate(_groupsRetrievalGate))
                return;

            try
            {
                if (!_wamp.IsConnected)
                    return;

                var groups = GetGroups().ToList();
                await FillGroupMembersFromRestAsync(groups).ConfigureAwait(false);

                bool listChanged;
                List<Group> addedGroups;
                List<Group> removedGroups;

                lock (_lockObj)
                {
                    var existingGroups = _collections.Groups ?? new List<Group>();
                    addedGroups = new List<Group>();
                    removedGroups = new List<Group>();

                    var latestByKey = groups
                        .Where(g => g != null)
                        .GroupBy(GetGroupKey, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                    var existingByKey = existingGroups
                        .Where(g => g != null)
                        .GroupBy(GetGroupKey, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                    var updated = false;

                    foreach (var latest in groups)
                    {
                        if (latest == null)
                            continue;

                        var key = GetGroupKey(latest);
                        Group existing;

                        if (existingByKey.TryGetValue(key, out existing))
                        {
                            if (HasGroupChanged(existing, latest))
                            {
                                existing.DisplayName = latest.DisplayName;
                                existing.Priority = latest.Priority;
                                existing.Members = latest.Members;
                                updated = true;
                            }
                        }
                        else
                        {
                            existingGroups.Add(latest);
                            existingByKey[key] = latest;
                            addedGroups.Add(latest);
                        }
                    }

                    for (int i = existingGroups.Count - 1; i >= 0; i--)
                    {
                        var existing = existingGroups[i];
                        if (existing == null)
                            continue;

                        var key = GetGroupKey(existing);
                        if (!latestByKey.ContainsKey(key))
                        {
                            existingGroups.RemoveAt(i);
                            removedGroups.Add(existing);
                        }
                    }

                    listChanged = addedGroups.Count > 0 || removedGroups.Count > 0 || updated;

                    if (_collections.Groups == null)
                        _collections.Groups = existingGroups;
                }

                if (listChanged)
                {
                    foreach (var addedGroup in addedGroups)
                        _events.OnGroupAdded?.Invoke(this, addedGroup);

                    foreach (var removedGroup in removedGroups)
                        _events.OnGroupRemoved?.Invoke(this, removedGroup);

                    _events.OnGroupsListChange?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception exe)
            {
                _events.OnDebugChanged?.Invoke(this, (exe.Message, exe));
                _events.OnExceptionThrown?.Invoke(this, exe);
            }
            finally
            {
                ReleaseGate(_groupsRetrievalGate);
            }
        }

        /// <summary>
        /// Retrieves groups from the server via WAMP.
        /// </summary>
        /// <returns>A collection of <see cref="Group"/> objects.</returns>
        public IEnumerable<Group> GetGroups()
        {
            return ObjectConverter.ConvertSdkGroupElementList(_wamp.requestGroups("", true).ToList());
        }

        /// <summary>
        /// REST response model matching the /api/groups endpoint JSON shape.
        /// </summary>
        private class RestGroupResponse
        {
            [JsonProperty("call_timeout")]
            public int CallTimeout { get; set; }

            [JsonProperty("dirno")]
            public string Dirno { get; set; }

            [JsonProperty("displayname")]
            public string DisplayName { get; set; }

            [JsonProperty("members")]
            public string[] Members { get; set; }

            [JsonProperty("priority")]
            public int Priority { get; set; }
        }

        /// <summary>
        /// Fills in group members using the REST API for groups that have no members after WAMP retrieval.
        /// </summary>
        /// <param name="groups">The list of groups to fill members for.</param>
        private async Task FillGroupMembersFromRestAsync(List<Group> groups)
        {
            if (_rest == null || groups == null || groups.Count == 0)
                return;

            try
            {
                string response = await _rest.GetAsync("/api/groups?verbose=true").ConfigureAwait(false);
                if (string.IsNullOrEmpty(response))
                    return;

                var restGroups = JsonConvert.DeserializeObject<List<RestGroupResponse>>(response);
                if (restGroups == null)
                    return;

                // Build a lookup by dirno for quick matching
                var memberLookup = new Dictionary<string, string[]>();
                foreach (var rg in restGroups)
                {
                    if (rg.Dirno != null && rg.Members != null && rg.Members.Length > 0)
                    {
                        memberLookup[rg.Dirno] = rg.Members;
                    }
                }

                // Fill in members for groups that are missing them
                foreach (var group in groups)
                {
                    string[] members;
                    if ((group.Members == null || group.Members.Length == 0)
                        && memberLookup.TryGetValue(group.Dirno, out members))
                    {
                        group.Members = members;
                    }
                }
            }
            catch (Exception ex)
            {
                // Log but don't fail - groups will just have no members
                _events.OnDebugChanged?.Invoke(this, ("REST group members retrieval failed: " + ex.Message, ex));
            }
        }

        #region Group Members

        /// <summary>Value of <c>dirno</c> that removes every member of a group.</summary>
        public const string AllGroupMembers = "alldirno";

        /// <summary>
        /// Adds a member to a broadcast group.
        /// <para>
        /// Requires a Zenitel Connect Pro version that supports group member changes. On older versions
        /// the call does not throw: it returns a result with <see cref="GroupMembershipResult.NotSupported"/> set.
        /// This method never throws.
        /// </para>
        /// </summary>
        /// <param name="groupDirno">Directory number of the group, for example "801".</param>
        /// <param name="dirno">Directory number of the new member, for example "101".</param>
        /// <returns>The outcome. <see cref="GroupMembershipResult.Count"/> is 1 if the member was added and 0 if it was already a member.</returns>
        public Task<GroupMembershipResult> AddGroupMember(string groupDirno, string dirno)
        {
            return ChangeGroupMembershipAsync(groupDirno, dirno, add: true);
        }

        /// <summary>
        /// Removes a member from a group.
        /// <para>
        /// Requires a Zenitel Connect Pro version that supports group member changes. On older versions
        /// the call does not throw: it returns a result with <see cref="GroupMembershipResult.NotSupported"/> set.
        /// This method never throws.
        /// </para>
        /// </summary>
        /// <param name="groupDirno">Directory number of the group, for example "801".</param>
        /// <param name="dirno">Directory number of the member to remove, or <see cref="AllGroupMembers"/> to remove all members.</param>
        /// <returns>The outcome. <see cref="GroupMembershipResult.Count"/> is the number of memberships removed.</returns>
        public Task<GroupMembershipResult> RemoveGroupMember(string groupDirno, string dirno)
        {
            return ChangeGroupMembershipAsync(groupDirno, dirno, add: false);
        }

        /// <summary>
        /// Removes all members from a group. Same as <see cref="RemoveGroupMember"/> with <see cref="AllGroupMembers"/>.
        /// This method never throws.
        /// </summary>
        /// <param name="groupDirno">Directory number of the group, for example "801".</param>
        /// <returns>The outcome. <see cref="GroupMembershipResult.Count"/> is the number of memberships removed.</returns>
        public Task<GroupMembershipResult> RemoveAllGroupMembers(string groupDirno)
        {
            return ChangeGroupMembershipAsync(groupDirno, AllGroupMembers, add: false);
        }

        private async Task<GroupMembershipResult> ChangeGroupMembershipAsync(string groupDirno, string dirno, bool add)
        {
            string operation = add ? "AddGroupMember" : "RemoveGroupMember";
            var result = new GroupMembershipResult { GroupDirno = groupDirno };

            try
            {
                if (_disposed)
                {
                    result.Message = operation + " failed: handler is disposed.";
                    return result;
                }

                if (string.IsNullOrWhiteSpace(groupDirno) || string.IsNullOrWhiteSpace(dirno))
                {
                    result.Message = operation + " failed: group dirno and member dirno are required.";
                    return result;
                }

                groupDirno = groupDirno.Trim();
                dirno = dirno.Trim();

                // WAMP first. The WAMP call blocks while it waits for the reply, so keep it off the caller's thread.
                WampClient.wamp_group_member_response wampResult = null;
                if (_wamp != null && _wamp.IsConnected)
                {
                    wampResult = await Task.Run(() => add
                        ? _wamp.PutGroupMember(groupDirno, dirno)
                        : _wamp.DeleteGroupMember(groupDirno, dirno)).ConfigureAwait(false);
                }

                if (wampResult != null && wampResult.WampResponse != WampClient.ResponseType.WampNoResponce)
                {
                    result.Success = wampResult.WampResponse == WampClient.ResponseType.WampRequestSucceeded;
                    result.NotSupported = wampResult.NotSupported;
                    result.Count = wampResult.Count;
                    result.Members = wampResult.Members ?? new List<string>();
                    result.GroupDirno = string.IsNullOrEmpty(wampResult.Group) ? groupDirno : wampResult.Group;
                    result.Message = wampResult.CompletionText;
                }
                else
                {
                    // No WAMP connection or no WAMP reply: fall back to REST.
                    await ChangeGroupMembershipViaRestAsync(result, groupDirno, dirno, add, operation).ConfigureAwait(false);
                }

                _events.OnDebugChanged?.Invoke(this, (result.Message, null));

                if (result.Success)
                    await RetrieveGroups().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = operation + " failed: " + ex.Message;
                _events?.OnDebugChanged?.Invoke(this, (result.Message, ex));
            }

            return result;
        }

        /// <summary>
        /// REST response model for PUT / DELETE /api/group;{group_dirno}/member;{dirno}.
        /// </summary>
        private class RestGroupMemberResponse
        {
            [JsonProperty("added_cnt")]
            public int? AddedCount { get; set; }

            [JsonProperty("added")]
            public string[] Added { get; set; }

            [JsonProperty("delete_cnt")]
            public int? DeleteCount { get; set; }

            [JsonProperty("deleted")]
            public string[] Deleted { get; set; }

            [JsonProperty("group")]
            public string Group { get; set; }
        }

        private async Task ChangeGroupMembershipViaRestAsync(GroupMembershipResult result, string groupDirno, string dirno, bool add, string operation)
        {
            if (_rest == null)
            {
                result.Message = operation + " failed: not connected.";
                return;
            }

            string endpoint = "/api/group;group_dirno=" + Uri.EscapeDataString(groupDirno)
                            + "/member;dirno=" + Uri.EscapeDataString(dirno);

            try
            {
                string response = add
                    ? await _rest.PutAsync(endpoint, null).ConfigureAwait(false)
                    : await _rest.DeleteAsync(endpoint).ConfigureAwait(false);

                result.Success = true;
                result.Message = operation + " successfully completed.";

                if (!string.IsNullOrWhiteSpace(response))
                {
                    try
                    {
                        var parsed = JsonConvert.DeserializeObject<RestGroupMemberResponse>(response);
                        if (parsed != null)
                        {
                            result.Count = (add ? parsed.AddedCount : parsed.DeleteCount) ?? 0;
                            result.Members = (add ? parsed.Added : parsed.Deleted)?.ToList() ?? new List<string>();
                            if (!string.IsNullOrEmpty(parsed.Group))
                                result.GroupDirno = parsed.Group;
                        }
                    }
                    catch (JsonException)
                    {
                        // Unexpected body: the request itself succeeded.
                    }
                }
            }
            catch (System.Net.WebException wex) when (wex.Response is System.Net.HttpWebResponse http)
            {
                string body = ReadResponseBody(http);
                int status = (int)http.StatusCode;

                // 404 / 405 / 501: this Connect Pro version does not have the endpoint.
                result.NotSupported = status == 404 || status == 405 || status == 501;
                result.Message = result.NotSupported
                    ? operation + " is not supported by the connected Zenitel Connect Pro (HTTP " + status + ")."
                    : operation + " failed: HTTP " + status + (string.IsNullOrEmpty(body) ? string.Empty : " " + body);
            }
        }

        private static string ReadResponseBody(System.Net.HttpWebResponse response)
        {
            try
            {
                using (var reader = new System.IO.StreamReader(response.GetResponseStream()))
                    return reader.ReadToEnd();
            }
            catch
            {
                return null;
            }
        }

        #endregion

        /// <summary>
        /// Retrieves audio messages from the server and updates the audio messages collection.
        /// </summary>
        public Task RetrieveAudioMessages()
        {
            if (_disposed || !TryEnterGate(_audioMessagesRetrievalGate))
                return Task.CompletedTask;

            try
            {
                if (!_wamp.IsConnected)
                    return Task.CompletedTask;

                var latestMessages = GetAudioMessages().AudioMessages?.ToList() ?? new List<AudioMessage>();
                ReconcileAudioMessages(latestMessages);
            }
            catch (Exception exe)
            {
                _events.OnDebugChanged?.Invoke(this, (exe.Message, exe));
                _events.OnExceptionThrown?.Invoke(this, exe);
            }
            finally
            {
                ReleaseGate(_audioMessagesRetrievalGate);
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// Reconciles the cached audio message list with a fresh snapshot from the server and raises
        /// the add / remove / update events. Existing instances are kept (and updated in place when
        /// their configuration changed) so consumer references and <see cref="AudioMessage.IsPlaying"/> survive.
        /// </summary>
        /// <param name="latestMessages">The latest audio messages reported by the server.</param>
        private void ReconcileAudioMessages(List<AudioMessage> latestMessages)
        {
            var addedMessages = new List<AudioMessage>();
            var removedMessages = new List<AudioMessage>();
            var updatedMessages = new List<KeyValuePair<AudioMessage, AudioMessage>>(); // existing -> latest

            lock (_lockObj)
            {
                var existingMessages = _collections.AudioMessages ?? new List<AudioMessage>();

                // First occurrence of a key wins, matching CollectionReconciler.DiffByKey.
                var existingByKey = new Dictionary<string, AudioMessage>(StringComparer.OrdinalIgnoreCase);
                foreach (var existing in existingMessages)
                {
                    if (existing == null)
                        continue;

                    var key = GetAudioMessageKey(existing);
                    if (!existingByKey.ContainsKey(key))
                        existingByKey.Add(key, existing);
                }

                var mergedMessages = new List<AudioMessage>(latestMessages.Count);
                var latestSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var latest in latestMessages)
                {
                    if (latest == null)
                        continue;

                    var key = GetAudioMessageKey(latest);
                    if (!latestSeen.Add(key))
                        continue;

                    AudioMessage existing;
                    if (existingByKey.TryGetValue(key, out existing))
                    {
                        if (HasAudioMessageChanged(existing, latest))
                            updatedMessages.Add(new KeyValuePair<AudioMessage, AudioMessage>(existing, latest));

                        mergedMessages.Add(existing);
                        existingByKey.Remove(key);
                    }
                    else
                    {
                        mergedMessages.Add(latest);
                        addedMessages.Add(latest);
                    }
                }

                removedMessages.AddRange(existingByKey.Values);

                // Swap the list only when membership changed; updates are applied to the existing instances.
                if (addedMessages.Count > 0 || removedMessages.Count > 0)
                    _collections.AudioMessages = mergedMessages;
            }

            foreach (var addedMessage in addedMessages)
                _events.OnAudioMessageAdded?.Invoke(this, addedMessage);

            foreach (var removedMessage in removedMessages)
                _events.OnAudioMessageRemoved?.Invoke(this, removedMessage);

            // Applied outside _lockObj: the setters raise PropertyChanged, which runs consumer code.
            // Concurrent reconciles are already excluded by _audioMessagesRetrievalGate.
            foreach (var pair in updatedMessages)
            {
                CopyAudioMessageConfig(pair.Value, pair.Key);
                _events.OnAudioMessageUpdated?.Invoke(this, pair.Key);
            }

            if (addedMessages.Count > 0 || removedMessages.Count > 0 || updatedMessages.Count > 0)
                _events.OnAudioMessagesChange?.Invoke(this, false);
        }

        /// <summary>
        /// Returns <c>true</c> when any server-provided configuration field differs.
        /// <see cref="AudioMessage.IsPlaying"/> (local runtime state) and <see cref="AudioMessage.Id"/>
        /// (local persistence key, never sent by Zenitel Connect) are intentionally not compared.
        /// </summary>
        private static bool HasAudioMessageChanged(AudioMessage existing, AudioMessage latest)
        {
            if (existing == null || latest == null)
                return true;

            return !string.Equals(existing.Description, latest.Description, StringComparison.Ordinal)
                || !string.Equals(existing.Dirno, latest.Dirno, StringComparison.Ordinal)
                || existing.DirnoId != latest.DirnoId
                || !string.Equals(existing.DisplayName, latest.DisplayName, StringComparison.Ordinal)
                || existing.Duration != latest.Duration
                || !string.Equals(existing.FeatureType, latest.FeatureType, StringComparison.Ordinal)
                || !string.Equals(existing.FileName, latest.FileName, StringComparison.Ordinal)
                || !string.Equals(existing.FilePath, latest.FilePath, StringComparison.Ordinal)
                || existing.FileSize != latest.FileSize
                || existing.MessageId != latest.MessageId
                || existing.Repetitions != latest.Repetitions;
        }

        /// <summary>
        /// Copies the server-provided configuration fields from <paramref name="source"/> onto
        /// <paramref name="target"/>, leaving <see cref="AudioMessage.IsPlaying"/> and <see cref="AudioMessage.Id"/> untouched.
        /// </summary>
        private static void CopyAudioMessageConfig(AudioMessage source, AudioMessage target)
        {
            target.Description = source.Description;
            target.Dirno = source.Dirno;
            target.DirnoId = source.DirnoId;
            target.DisplayName = source.DisplayName;
            target.Duration = source.Duration;
            target.FeatureType = source.FeatureType;
            target.FileName = source.FileName;
            target.FilePath = source.FilePath;
            target.FileSize = source.FileSize;
            target.MessageId = source.MessageId;
            target.Repetitions = source.Repetitions;
        }

        private static string GetAudioMessageKey(AudioMessage audioMessage)
        {
            if (audioMessage == null)
                return string.Empty;

            return audioMessage.MessageId.ToString() + "|"
                + (audioMessage.Dirno ?? string.Empty) + "|"
                + (audioMessage.FilePath ?? string.Empty) + "|"
                + (audioMessage.FileName ?? string.Empty);
        }

        private static string GetGroupKey(Group group)
        {
            if (group == null)
                return string.Empty;

            return group.Dirno ?? string.Empty;
        }

        private static bool HasGroupChanged(Group existing, Group latest)
        {
            if (existing == null || latest == null)
                return true;

            if (!string.Equals(existing.Dirno, latest.Dirno, StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.Equals(existing.DisplayName, latest.DisplayName, StringComparison.Ordinal))
                return true;

            if (!string.Equals(existing.Priority, latest.Priority, StringComparison.Ordinal))
                return true;

            var existingMembers = existing.Members ?? Array.Empty<string>();
            var latestMembers = latest.Members ?? Array.Empty<string>();

            if (existingMembers.Length != latestMembers.Length)
                return true;

            return !existingMembers.SequenceEqual(latestMembers, StringComparer.OrdinalIgnoreCase);
        }

        private void InitializeGroupsRetrievalTimer()
        {
            if (GroupsRetrievalTimer != null)
                return;

            GroupsRetrievalTimer = new Timer(GroupReconcileIntervalMs);
            GroupsRetrievalTimer.AutoReset = true;
            GroupsRetrievalTimer.Elapsed += OnGroupsRetrievalTimerElapsed;
        }

        private void StartGroupsRetrievalTimer()
        {
            if (GroupsRetrievalTimer == null)
                InitializeGroupsRetrievalTimer();

            if (GroupsRetrievalTimer != null && !GroupsRetrievalTimer.Enabled)
                GroupsRetrievalTimer.Start();
        }

        private void StopGroupsRetrievalTimer()
        {
            if (GroupsRetrievalTimer != null && GroupsRetrievalTimer.Enabled)
                GroupsRetrievalTimer.Stop();
        }

        private void InitializeAudioMessagesRetrievalTimer()
        {
            if (AudioMessagesRetrievalTimer != null)
                return;

            AudioMessagesRetrievalTimer = new Timer(AudioMessageReconcileIntervalMs);
            AudioMessagesRetrievalTimer.AutoReset = true;
            AudioMessagesRetrievalTimer.Elapsed += OnAudioMessagesRetrievalTimerElapsed;
        }

        private void StartAudioMessagesRetrievalTimer()
        {
            if (AudioMessagesRetrievalTimer == null)
                InitializeAudioMessagesRetrievalTimer();

            if (AudioMessagesRetrievalTimer != null && !AudioMessagesRetrievalTimer.Enabled)
                AudioMessagesRetrievalTimer.Start();
        }

        private void StopAudioMessagesRetrievalTimer()
        {
            if (AudioMessagesRetrievalTimer != null && AudioMessagesRetrievalTimer.Enabled)
                AudioMessagesRetrievalTimer.Stop();
        }

        /// <summary>
        /// Retrieves audio messages from the server.
        /// </summary>
        /// <returns>An <see cref="AudioMessageWrapper"/> containing audio messages.</returns>
        public AudioMessageWrapper GetAudioMessages()
        {
            return ObjectConverter.ConvertSdkAudioMessageWrapper(_wamp.requestAudioMessages());
        }

        /// <summary>
        /// Stops the playback of the specified audio message.
        /// </summary>
        /// <param name="msg">The audio message to stop.</param>
        public void StopAudioMessage(AudioMessage msg)
        {
            var oldCts = _playbackCancellationTokenSource;
            _playbackCancellationTokenSource = null;

            oldCts?.Cancel();
            oldCts?.Dispose();
            _wamp.DeleteCalls(msg.Dirno);
            msg.IsPlaying = false;
            _events.OnAudioMessagesChange?.Invoke(msg, false);
        }

        /// <summary>
        /// Plays the specified audio message for a given group with optional repeat count.
        /// </summary>
        /// <param name="audioMessage">The audio message to play.</param>
        /// <param name="groupDirno">The directory number of the group.</param>
        /// <param name="action">The action to perform (e.g., \"play\").</param>
        /// <param name="repeatCount">The number of times to repeat the playback. Set to 0 for infinite repeat.</param>
        public async void PlayAudioMessage(AudioMessage audioMessage, string groupDirno, string action, int repeatCount)
        {
            if (audioMessage == null) return;

            var oldCts = _playbackCancellationTokenSource;
            oldCts?.Cancel();
            oldCts?.Dispose();

            _playbackCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _playbackCancellationTokenSource.Token;

            _events.OnAudioMessagesChange?.Invoke(audioMessage, true);
            audioMessage.IsPlaying = true;

            try
            {
                do
                {
                    _wamp.PostCalls(audioMessage.Dirno, groupDirno, action);
                    await WaitForMessageDuration(audioMessage, cancellationToken);

                    if (repeatCount > 0) repeatCount--;
                }
                while (repeatCount != 0 && !cancellationToken.IsCancellationRequested);
            }
            catch (OperationCanceledException)
            {
                // Handle cancellation gracefully
            }
            finally
            {
                audioMessage.IsPlaying = false;
                _events.OnAudioMessagesChange?.Invoke(audioMessage, false);
            }
        }

        /// <summary>
        /// Waits for the duration of the specified audio message before continuing.
        /// </summary>
        /// <param name="msg">The audio message.</param>
        /// <param name="cancellationToken">The cancellation token to monitor for cancellation requests.</param>
        private async Task WaitForMessageDuration(AudioMessage msg, CancellationToken cancellationToken)
        {
            if (msg.Duration.HasValue)
            {
                TimeSpan duration = TimeSpan.FromSeconds(msg.Duration.Value + 2);
                await Task.Delay(duration, cancellationToken);
            }
        }

        #region IDisposable Implementation

        private bool _disposed = false;

        /// <summary>
        /// Disposes resources and unsubscribes from events.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
        /// <summary>
        /// Releases the unmanaged resources used by the object and optionally releases the managed resources.
        /// </summary>
        /// <remarks>This method is called by public <c>Dispose()</c> methods and the finalizer, if
        /// implemented. Override this method to release resources specific to derived classes. Always call the base
        /// class implementation when overriding.</remarks>
        /// <param name="disposing"><see langword="true"/> to release both managed and unmanaged resources; <see langword="false"/> to release
        /// only unmanaged resources.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
                return;

            _disposed = true;

            if (disposing)
            {
                // Unsubscribe from events
                if (_events != null)
                {
                    _events.OnConnectionChanged -= HandleConnectionChange;
                    _events.OnCallEvent -= HandleGroupCall;
                }

                if (AudioMessagesRetrievalTimer != null)
                {
                    StopAudioMessagesRetrievalTimer();
                    AudioMessagesRetrievalTimer.Elapsed -= OnAudioMessagesRetrievalTimerElapsed;
                    AudioMessagesRetrievalTimer.Dispose();
                    AudioMessagesRetrievalTimer = null;
                }

                if (GroupsRetrievalTimer != null)
                {
                    StopGroupsRetrievalTimer();
                    GroupsRetrievalTimer.Elapsed -= OnGroupsRetrievalTimerElapsed;
                    GroupsRetrievalTimer.Dispose();
                    GroupsRetrievalTimer = null;
                }

                // Dispose CancellationTokenSource
                if (_playbackCancellationTokenSource != null)
                {
                    _playbackCancellationTokenSource.Cancel();
                    _playbackCancellationTokenSource.Dispose();
                    _playbackCancellationTokenSource = null;
                }

                try { _groupsRetrievalGate.Dispose(); } catch { }
                try { _audioMessagesRetrievalGate.Dispose(); } catch { }
            }
        }

        #endregion

       

    }
}

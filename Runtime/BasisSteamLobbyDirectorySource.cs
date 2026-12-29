using Basis.BasisUI;
using Basis.Network.Core;
using Basis.Scripts.Networking;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Network.Steam
{
    [AutoStaticsCleanup]
    public sealed partial class BasisSteamLobbyDirectorySource : IServerDirectorySourceView
    {
        public const string Id = "steamlobby";
        public const string EntryIdPrefix = "steamlobby:";
        public const int StaleAfterMs = 30000;
        private static readonly long StaleAfterTicks = (long)(StaleAfterMs / 1000.0 * Stopwatch.Frequency);
        public static BasisSteamLobbyDirectorySource Instance;
        private readonly List<ServerDirectoryEntry> entries = new List<ServerDirectoryEntry>();
        private long searchedTicks;
        private bool searching, searched, tried;
        private string sessionStatus = string.Empty;
        public string SourceId => Id;
        public string DisplayName => BasisLocalization.Get("steam.lobbies.source");
        public bool SupportsAdd => false;
        public event Action SourceChanged;
        public event Action ViewChanged;
        public string IconAddress => AddressableAssets.Sprites.People;
        public string Tooltip => BasisLocalization.Get("steam.lobbies.browse.description");
        public string StatusTitle => BasisSteamLobbyService.Current == null ? string.Empty : BasisLocalization.Get("steam.lobbies.session.titleNamed", NameOf(BasisSteamLobbyService.Current));
        public string StatusText
        {
            get
            {
                if (BasisSteamSession.Busy)
                {
                    return sessionStatus;
                }
                if (BasisSteamLobbyService.Current != null)
                {
                    return Describe(BasisSteamLobbyService.Current);
                }
                if (NotReadyText != null)
                {
                    return string.Empty;
                }
                return BasisLocalization.Get("steam.lobbies.status.ready", SteamClient.Name);
            }
        }
        public string EmptyText => NotReadyText ?? BasisLocalization.Get(searching ? "steam.lobbies.browse.searching" : "steam.lobbies.browse.emptyHint");
        private string NotReadyText
        {
            get
            {
                if (!SteamClient.IsValid)
                {
                    return BasisLocalization.Get(tried ? "steam.source.unavailable" : "steam.source.notStarted");
                }
                return SteamClient.IsLoggedOn ? null : BasisLocalization.Get("steam.error.loggedOut");
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Boot()
        {
            if (Instance != null)
            {
                return;
            }
            Instance = new BasisSteamLobbyDirectorySource();
            BasisServerDirectoryRegistry.Register(Instance);
            BasisSteamClient.Initialized -= OnSteamInitialized;
            BasisSteamClient.Initialized += OnSteamInitialized;
            BasisSteamLobbyService.LobbyChanged -= OnLobbyChanged;
            BasisSteamLobbyService.LobbyChanged += OnLobbyChanged;
            BasisSteamSession.StatusChanged -= OnSessionStatus;
            BasisSteamSession.StatusChanged += OnSessionStatus;
        }
        private static void OnLobbyChanged(BasisSteamLobbyState state)
        {
            Instance?.RaiseViewChanged();
        }
        private static void OnSessionStatus(string message)
        {
            if (Instance != null)
            {
                Instance.sessionStatus = message ?? string.Empty;
                Instance.RaiseViewChanged();
            }
        }
        private void RaiseViewChanged()
        {
            try
            {
                ViewChanged?.Invoke();
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"Steam lobby ViewChanged handler threw: {ex.Message}", BasisDebug.LogTag.Networking);
            }
        }
        /// <summary>Steam starts here and not before, so whoever never asks for the lobbies is never shown as playing.</summary>
        public void Opened()
        {
            tried = true;
            if (BasisSteamLobbyService.EnsureReady() && (!searched || Stopwatch.GetTimestamp() - searchedTicks > StaleAfterTicks))
            {
                Search();
            }
            RaiseViewChanged();
        }
        public void GetActions(List<ServerSourceAction> actions)
        {
            if (BasisSteamLobbyService.Current == null)
            {
                actions.Add(new ServerSourceAction
                {
                    Id = "host",
                    Title = BasisLocalization.Get("steam.lobbies.host.short"),
                    Tooltip = BasisLocalization.Get("steam.lobbies.host.description"),
                    IconAddress = AddressableAssets.Sprites.Add,
                    Enabled = SteamReady() && !BasisSteamSession.Busy,
                    DisabledReason = NotReadyText ?? StatusText,
                    Run = panel => _ = HostAsync(panel),
                });
                return;
            }
            actions.Add(new ServerSourceAction
            {
                Id = "invite",
                Title = BasisLocalization.Get("steam.lobbies.session.invite"),
                Tooltip = BasisLocalization.Get("steam.lobbies.session.sendInvite"),
                IconAddress = AddressableAssets.Sprites.People,
                Run = panel => _ = SteamInviteDialog.ShowAsync(panel),
            });
            actions.Add(new ServerSourceAction
            {
                Id = "leave",
                Title = BasisLocalization.Get("steam.lobbies.session.leaveShort"),
                Tooltip = BasisLocalization.Get("steam.lobbies.session.leave"),
                IconAddress = AddressableAssets.Sprites.Exit,
                ExactClick = true,
                Always = true,
                Enabled = !BasisSteamSession.Busy,
                DisabledReason = StatusText,
                Run = panel => _ = LeaveAsync(),
            });
        }
        private async Task HostAsync(BasisMenuPanel panel)
        {
            BasisSteamHostRequest request = await SteamHostDialog.ShowAsync(panel);
            if (request == null)
            {
                return;
            }
            await BasisSteamSession.HostAsync(request, null);
            RaiseViewChanged();
        }
        private async Task LeaveAsync()
        {
            await BasisSteamSession.LeaveAsync();
            RaiseViewChanged();
            Search();
        }
        private static void OnSteamInitialized()
        {
            Instance?.Search();
        }
        public Task<IReadOnlyList<ServerDirectoryEntry>> ListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!SteamReady())
            {
                return Task.FromResult<IReadOnlyList<ServerDirectoryEntry>>(Array.Empty<ServerDirectoryEntry>());
            }
            if (!searched || Stopwatch.GetTimestamp() - searchedTicks > StaleAfterTicks)
            {
                Search();
            }
            return Task.FromResult<IReadOnlyList<ServerDirectoryEntry>>(entries.ToArray());
        }
        public Task RefreshAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Search();
            return Task.CompletedTask;
        }
        private static bool SteamReady()
        {
            return SteamClient.IsValid && SteamClient.IsLoggedOn && BasisSteamClient.IsMainThread;
        }
        private void Search()
        {
            if (searching || !SteamReady())
            {
                return;
            }
            _ = SearchAsync();
        }
        private async Task SearchAsync()
        {
            searching = true;
            searchedTicks = Stopwatch.GetTimestamp();
            RaiseViewChanged();
            List<BasisSteamLobbyState> found;
            try
            {
                found = await BasisSteamLobbyService.SearchAsync();
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"Steam lobby search for the server list failed: {ex.Message}", BasisDebug.LogTag.Networking);
                searching = false;
                RaiseViewChanged();
                return;
            }
            searching = false;
            if (Instance != this)
            {
                return;
            }
            searched = true;
            searchedTicks = Stopwatch.GetTimestamp();
            ulong self = SteamClient.IsValid ? SteamClient.SteamId.Value : 0;
            entries.Clear();
            for (int index = 0; index < found.Count; index++)
            {
                BasisSteamLobbyState lobby = found[index];
                if (lobby.HostSteamId == 0 || lobby.HostSteamId == self)
                {
                    continue;
                }
                entries.Add(BuildEntry(lobby));
            }
            try
            {
                SourceChanged?.Invoke();
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"Steam lobby SourceChanged handler threw: {ex.Message}", BasisDebug.LogTag.Networking);
            }
        }
        private static string NameOf(BasisSteamLobbyState lobby)
        {
            return string.IsNullOrWhiteSpace(lobby.LobbyName) ? BasisLocalization.Get("steam.lobby.defaultName", lobby.HostName) : lobby.LobbyName;
        }
        private static string Describe(BasisSteamLobbyState lobby)
        {
            string world = string.IsNullOrWhiteSpace(lobby.WorldName) ? BasisLocalization.Get("steam.lobbies.details.noWorld") : lobby.WorldName;
            return BasisLocalization.Get("steam.lobbies.details", lobby.HostName, world, lobby.MemberCount, lobby.MaxMembers);
        }
        private static ServerDirectoryEntry BuildEntry(BasisSteamLobbyState lobby)
        {
            string host = lobby.HostSteamId.ToString(CultureInfo.InvariantCulture);
            string port = lobby.VirtualPort.ToString(CultureInfo.InvariantCulture);
            ConnectionTarget target = new ConnectionTarget(BasisSteamTransport.StackId, BasisSteamConnectionTargetParser.Format(lobby.HostSteamId, lobby.VirtualPort));
            target.Set(ConnectionTarget.Keys.Address, host);
            target.Set(ConnectionTarget.Keys.Port, port);
            string world = string.IsNullOrWhiteSpace(lobby.WorldName) ? BasisLocalization.Get("steam.lobbies.details.noWorld") : lobby.WorldName;
            string label = BasisLocalization.Get("steam.lobbies.servers.address", lobby.HostName, world);
            string blocked = lobby.IsCompatible ? null : BasisLocalization.Get("steam.lobbies.details.incompatible", lobby.Version, BasisNetworkVersion.ServerVersion);
            if (blocked != null)
            {
                label += "\n" + blocked;
            }
            ulong lobbyId = lobby.LobbyId;
            return new ServerDirectoryEntry
            {
                Id = EntryIdPrefix + lobbyId.ToString(CultureInfo.InvariantCulture),
                SourceId = Id,
                DisplayName = NameOf(lobby),
                Description = label,
                AddressLabel = label,
                HasPassword = false,
                Password = string.Empty,
                Target = target,
                CanEdit = false,
                CanRemove = false,
                CanAutoConnect = false,
                Players = lobby.MemberCount,
                MaxPlayers = lobby.MaxMembers,
                Listed = true,
                BlockedReason = blocked,
                Join = userName => BasisSteamSession.JoinAsync(lobbyId, userName),
            };
        }
    }
}

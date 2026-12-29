using Basis.BasisUI;
using Basis.Network.Core;
using Basis.Scripts.Common;
using Basis.Scripts.UI.UI_Panels;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;

namespace Basis.Network.Steam
{
    /// <summary>What to host: the lobby's name, its world, who may come in and how many.</summary>
    internal sealed class SteamHostDialog
    {
        private static readonly int[] memberChoices = { 4, 8, 16, 32, 64 };
        private readonly List<string> visibilityEntries = new List<string> { nameof(BasisSteamLobbyVisibility.FriendsOnly), nameof(BasisSteamLobbyVisibility.Public), nameof(BasisSteamLobbyVisibility.Private) };
        private readonly List<string> visibilityKeys = new List<string> { "steam.lobbies.visibility.friendsOnly", "steam.lobbies.visibility.public", "steam.lobbies.visibility.private" };
        private readonly List<BasisDataStoreItemKeys.ItemKey> worlds = new List<BasisDataStoreItemKeys.ItemKey>();
        private PanelTextField lobbyNameField;
        private PanelDropdown worldDropdown, visibilityDropdown, membersDropdown;
        /// <summary>What the player chose, or null when the dialog was closed.</summary>
        public static Task<BasisSteamHostRequest> ShowAsync(BasisMenuPanel panel)
        {
            return new SteamHostDialog().OpenAsync(panel);
        }
        private async Task<BasisSteamHostRequest> OpenAsync(BasisMenuPanel panel)
        {
            DialogBox<BasisSteamHostRequest> dialog = DialogBox<BasisSteamHostRequest>.Create(panel, new Vector2(1170, 640), BasisLocalization.Get("steam.lobbies.host.title"), BasisLocalization.Get("steam.lobbies.host.description"), AddressableAssets.Sprites.Add);
            if (dialog.Descriptor == null)
            {
                return null;
            }
            SteamLobbyDialogs.AddExit(dialog.Descriptor, () => dialog.Cancel());
            RectTransform content = dialog.Descriptor.ContentParent;
            lobbyNameField = PanelTextField.CreateNewEntry(content);
            lobbyNameField.Descriptor.SetTitle(BasisLocalization.Get("steam.lobbies.host.name"));
            lobbyNameField.SetValueWithoutNotify(SteamClient.IsValid ? SteamClient.Name : string.Empty);
            worldDropdown = PanelDropdown.CreateNewEntry(content);
            worldDropdown.Descriptor.SetTitle(BasisLocalization.Get("steam.lobbies.host.world"));
            FillWorlds();
            _ = LoadWorldsAsync();
            visibilityDropdown = PanelDropdown.CreateNewEntry(content);
            visibilityDropdown.Descriptor.SetTitle(BasisLocalization.Get("steam.lobbies.host.visibility"));
            visibilityDropdown.AssignLocalizedEntries(visibilityEntries, visibilityKeys);
            visibilityDropdown.SetValueWithoutNotify(visibilityEntries[0]);
            membersDropdown = PanelDropdown.CreateNewEntry(content);
            membersDropdown.Descriptor.SetTitle(BasisLocalization.Get("steam.lobbies.host.members"));
            List<string> members = new List<string>(memberChoices.Length);
            for (int index = 0; index < memberChoices.Length; index++)
            {
                members.Add(memberChoices[index].ToString(CultureInfo.InvariantCulture));
            }
            membersDropdown.AssignEntries(members);
            membersDropdown.SetValueWithoutNotify(BasisSteamSession.DefaultMaxMembers.ToString(CultureInfo.InvariantCulture));
            PanelTabGroup actionRow = PanelTabGroup.CreateNew(content, LayoutDirection.HorizontalNoBackground);
            actionRow.Descriptor.SetHeight(60);
            PanelButton hostButton = SteamLobbyDialogs.AddButton(actionRow, PanelButton.ButtonStyles.AcceptButton, "steam.lobbies.host.button");
            hostButton.OnClicked += () => Close(dialog, BuildHostRequest());
            PanelButton cancelButton = SteamLobbyDialogs.AddButton(actionRow, PanelButton.ButtonStyles.CancelButton, "steam.lobbies.host.cancel");
            cancelButton.OnClicked += () => Close(dialog, null);
            dialog.Descriptor.ForceRebuild();
            BasisSteamHostRequest request = await dialog.WaitAsync();
            worldDropdown = null;
            return request;
        }
        private static void Close(DialogBox<BasisSteamHostRequest> dialog, BasisSteamHostRequest request)
        {
            if (dialog.IsBusy)
            {
                return;
            }
            dialog.IsBusy = true;
            dialog.CloseWithResult(request);
        }
        private static string Text(PanelTextField field)
        {
            if (field == null)
            {
                return string.Empty;
            }
            return field._inputField != null ? field._inputField.text : field.Value ?? string.Empty;
        }
        private BasisSteamHostRequest BuildHostRequest()
        {
            BasisDataStoreItemKeys.ItemKey world = SelectedWorld();
            return new BasisSteamHostRequest
            {
                LobbyName = Text(lobbyNameField),
                WorldUrl = world?.Url ?? string.Empty,
                WorldPassword = world?.Pass ?? string.Empty,
                Visibility = Enum.TryParse(visibilityDropdown.Value, out BasisSteamLobbyVisibility visibility) ? visibility : BasisSteamLobbyVisibility.FriendsOnly,
                MaxMembers = int.TryParse(membersDropdown.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxMembers) ? maxMembers : BasisSteamSession.DefaultMaxMembers,
            };
        }
        private async Task LoadWorldsAsync()
        {
            try
            {
                await BasisDataStoreItemKeys.EnsureLoaded();
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"Steam lobby could not read the library for worlds: {ex.Message}", BasisDebug.LogTag.Networking);
                return;
            }
            if (worldDropdown != null)
            {
                FillWorlds();
            }
        }
        private void FillWorlds()
        {
            string previous = worldDropdown.Value;
            worlds.Clear();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            BasisDataStoreItemKeys.ItemKey[] keys = BasisDataStoreItemKeys.DisplayKeys();
            for (int index = 0; index < keys.Length; index++)
            {
                BasisDataStoreItemKeys.ItemKey key = keys[index];
                if (key == null || key.Mode != BundledContentHolder.Mode.World || key.EmbeddedSettings.IsEmbedded || !IsRemote(key.Url) || !seen.Add(key.Url))
                {
                    continue;
                }
                worlds.Add(key);
            }
            List<string> entries = new List<string>(worlds.Count + 1) { string.Empty };
            List<string> labels = new List<string>(worlds.Count + 1) { BasisLocalization.Get("steam.lobbies.host.world.none") };
            for (int index = 0; index < worlds.Count; index++)
            {
                entries.Add(worlds[index].Url);
                labels.Add(WorldName(worlds[index]));
            }
            worldDropdown.AssignEntries(entries, labels);
            worldDropdown.SetValueWithoutNotify(entries.Contains(previous) ? previous : entries[0]);
        }
        private BasisDataStoreItemKeys.ItemKey SelectedWorld()
        {
            string url = worldDropdown?.Value;
            if (string.IsNullOrEmpty(url))
            {
                return null;
            }
            for (int index = 0; index < worlds.Count; index++)
            {
                if (string.Equals(worlds[index].Url, url, StringComparison.OrdinalIgnoreCase))
                {
                    return worlds[index];
                }
            }
            return null;
        }
        private static bool IsRemote(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }
        private static string WorldName(BasisDataStoreItemKeys.ItemKey key)
        {
            if (CachedMetaData.TryGetMeta(key.Url, out CachedMetaData.CachedContent meta) && !string.IsNullOrWhiteSpace(meta.Name))
            {
                return meta.Name;
            }
            Uri uri = new Uri(key.Url);
            string last = uri.Segments.Length > 0 ? Uri.UnescapeDataString(uri.Segments[uri.Segments.Length - 1]) : string.Empty;
            return string.IsNullOrWhiteSpace(last) ? key.Url : last;
        }
    }
}

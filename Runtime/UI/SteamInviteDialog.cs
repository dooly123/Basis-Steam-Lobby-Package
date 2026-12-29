using Basis.BasisUI;
using Steamworks;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;

namespace Basis.Network.Steam
{
    /// <summary>Steam's own invite window, and a friend list for where that window cannot be seen, such as in VR.</summary>
    internal static class SteamInviteDialog
    {
        public static async Task ShowAsync(BasisMenuPanel panel)
        {
            DialogBox<bool> dialog = DialogBox<bool>.Create(panel, new Vector2(900, 420), BasisLocalization.Get("steam.lobbies.session.invite"), null, AddressableAssets.Sprites.People);
            if (dialog.Descriptor == null)
            {
                return;
            }
            dialog.Descriptor.DisableRichText();
            SteamLobbyDialogs.AddExit(dialog.Descriptor, () => dialog.Cancel());
            RectTransform content = dialog.Descriptor.ContentParent;
            PanelButton overlayButton = PanelButton.CreateNew(content);
            overlayButton.Descriptor.SetTitle(BasisLocalization.Get("steam.lobbies.session.overlay"));
            overlayButton.OnClicked += () =>
            {
                if (!BasisSteamLobbyService.OpenInviteOverlay())
                {
                    dialog.Descriptor.SetDescription(BasisLocalization.Get("steam.error.overlay"));
                }
            };
            List<Friend> friends = BasisSteamLobbyService.OnlineFriends();
            PanelDropdown friendDropdown = PanelDropdown.CreateNewEntry(content);
            friendDropdown.Descriptor.SetTitle(BasisLocalization.Get("steam.lobbies.session.friend"));
            List<string> entries = new List<string>(friends.Count);
            List<string> labels = new List<string>(friends.Count);
            for (int index = 0; index < friends.Count; index++)
            {
                entries.Add(friends[index].Id.Value.ToString(CultureInfo.InvariantCulture));
                labels.Add(friends[index].Name);
            }
            if (entries.Count == 0)
            {
                entries.Add(string.Empty);
                labels.Add(BasisLocalization.Get("steam.lobbies.session.noFriends"));
            }
            friendDropdown.AssignEntries(entries, labels);
            friendDropdown.SetValueWithoutNotify(entries[0]);
            PanelButton inviteButton = PanelButton.CreateNew(content);
            Basis.Scripts.UI.BasisExactClick.Mark(inviteButton);
            inviteButton.Descriptor.SetTitle(BasisLocalization.Get("steam.lobbies.session.sendInvite"));
            inviteButton.SetInteractable(friends.Count > 0, BasisLocalization.Get("steam.lobbies.session.noFriends"));
            inviteButton.OnClicked += () =>
            {
                int chosen = entries.IndexOf(friendDropdown.Value);
                if (chosen < 0 || chosen >= friends.Count)
                {
                    return;
                }
                dialog.Descriptor.SetDescription(BasisSteamLobbyService.Invite(friends[chosen].Id.Value) ? BasisLocalization.Get("steam.lobbies.session.invited", friends[chosen].Name) : BasisLocalization.Get("steam.error.invite"));
            };
            dialog.Descriptor.ForceRebuild();
            await dialog.WaitAsync();
        }
    }
}

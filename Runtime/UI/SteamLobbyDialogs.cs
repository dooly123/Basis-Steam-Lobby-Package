using Basis.BasisUI;
using System;
using UnityEngine;

namespace Basis.Network.Steam
{
    internal static class SteamLobbyDialogs
    {
        public static void AddExit(PanelElementDescriptor dialog, Action close)
        {
            PanelButton exitButton = PanelButton.CreateNew(PanelButton.ButtonStyles.ExitButton, dialog.Header);
            exitButton.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 125);
            exitButton.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 50);
            exitButton.OnClicked += close;
        }
        public static PanelButton AddButton(PanelTabGroup row, string style, string titleKey)
        {
            PanelButton button = PanelButton.CreateNew(style, row.TabButtonParent);
            button.Descriptor.SetTitle(BasisLocalization.Get(titleKey));
            button.Descriptor.SetWidth(200);
            button.Descriptor.SetHeight(60);
            return button;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Steamworks;

namespace TaskBoard;

// Small pieces of text straight to another player's copy of the game, by Steam ID. This is Steam's
// networking for games and has nothing to do with Steam Chat: a game that is not listening shows nothing.
internal static class SteamLink
{
    // The game uses none of these itself. A number of our own keeps clear of other mods.
    private const int Channel = 7462;
    private const int Batch = 16, MaxPerRead = 64;

    internal static event Action<ulong> Requested, Failed;

    private static readonly IntPtr[] Received = new IntPtr[Batch];
    private static Callback<SteamNetworkingMessagesSessionRequest_t> _requested;
    private static Callback<SteamNetworkingMessagesSessionFailed_t> _failed;

    internal static bool Ready
    {
        get
        {
            if (!SteamManager.ClientInitialized) return false;
            _requested ??= Callback<SteamNetworkingMessagesSessionRequest_t>.Create(r => Requested?.Invoke(r.m_identityRemote.GetSteamID64()));
            _failed ??= Callback<SteamNetworkingMessagesSessionFailed_t>.Create(f => Failed?.Invoke(f.m_info.m_identityRemote.GetSteamID64()));
            return true;
        }
    }

    internal static bool Send(ulong to, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        GCHandle pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            return RelayOnly(() =>
            {
                SteamNetworkingIdentity identity = Identity(to);
                return SteamNetworkingMessages.SendMessageToUser(ref identity, pin.AddrOfPinnedObject(), (uint)bytes.Length,
                    Constants.k_nSteamNetworkingSend_Reliable | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession, Channel) == EResult.k_EResultOK;
            });
        }
        finally { pin.Free(); }
    }

    internal static void Accept(ulong from) => RelayOnly(() =>
    {
        SteamNetworkingIdentity identity = Identity(from);
        return SteamNetworkingMessages.AcceptSessionWithUser(ref identity);
    });

    internal static void Close(ulong with)
    {
        SteamNetworkingIdentity identity = Identity(with);
        SteamNetworkingMessages.CloseChannelWithUser(ref identity, Channel);
    }

    internal static void Read(List<(ulong from, string text)> messages)
    {
        for (int total = 0; total < MaxPerRead; total += Batch)
        {
            int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, Received, Batch);
            for (int i = 0; i < count; i++)
            {
                try
                {
                    SteamNetworkingMessage_t message = SteamNetworkingMessage_t.FromIntPtr(Received[i]);
                    if (message.m_cbSize is <= 0 or > TaskMessage.MaxLength) continue;
                    var bytes = new byte[message.m_cbSize];
                    Marshal.Copy(message.m_pData, bytes, 0, bytes.Length);
                    messages.Add((message.m_identityPeer.GetSteamID64(), Encoding.ASCII.GetString(bytes)));
                }
                finally { SteamNetworkingMessage_t.Release(Received[i]); }
            }
            if (count < Batch) return;
        }
    }

    // Null while there is no connection; otherwise whether it goes through Steam's relays.
    internal static bool? Relayed(ulong with)
    {
        SteamNetworkingIdentity identity = Identity(with);
        return SteamNetworkingMessages.GetSessionConnectionInfo(ref identity, out SteamNetConnectionInfo_t info, out _)
            == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected
            ? (info.m_nFlags & Constants.k_nSteamNetworkConnectionInfoFlags_Relayed) != 0 : null;
    }

    private static SteamNetworkingIdentity Identity(ulong id)
    {
        var identity = new SteamNetworkingIdentity();
        identity.SetSteamID64(id);
        return identity;
    }

    // Players must not learn each other's IP address from this. Steam decides whether a connection may go
    // direct when it is opened or accepted, and never again, so direct is turned off for just that call.
    // The setting is shared with the game, whose own connections have to find it as it was. If it cannot be
    // turned off, nothing is sent.
    private static bool RelayOnly(Func<bool> action)
    {
        IntPtr value = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            ulong size = sizeof(int);
            ESteamNetworkingGetConfigValueResult read = SteamNetworkingUtils.GetConfigValue(Direct, Global, IntPtr.Zero, out _, value, ref size);
            if (read is not (ESteamNetworkingGetConfigValueResult.k_ESteamNetworkingGetConfigValue_OK
                or ESteamNetworkingGetConfigValueResult.k_ESteamNetworkingGetConfigValue_OKInherited)) return false;
            int before = Marshal.ReadInt32(value);
            if (!SetDirect(value, Constants.k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Disable)) return false;
            try { return action(); }
            finally { SetDirect(value, before); }
        }
        finally { Marshal.FreeHGlobal(value); }
    }

    private const ESteamNetworkingConfigValue Direct = ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable;
    private const ESteamNetworkingConfigScope Global = ESteamNetworkingConfigScope.k_ESteamNetworkingConfig_Global;

    private static bool SetDirect(IntPtr memory, int value)
    {
        Marshal.WriteInt32(memory, value);
        return SteamNetworkingUtils.SetConfigValue(Direct, Global, IntPtr.Zero,
            ESteamNetworkingConfigDataType.k_ESteamNetworkingConfig_Int32, memory);
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Craft;
using Assets.Scripts.Flight;
using Assets.Scripts.Flight.UI;
using Assets.Scripts.Multiplayer;
using HarmonyLib;
using UnityEngine;

namespace SP2CockpitFX;

/// <summary>
/// 联机手部同步：切换手部目标时通过一条隐藏标记的聊天消息广播，
/// 其他安装了本插件的客户端解析后把对应玩家的手部切换到同一个 IK 目标。
/// </summary>
internal static class NetworkHandSync
{
	private const string Marker = "\u200BSP2FXH";
	private static readonly MethodInfo SendChatToAll = typeof(FlightSceneNetworkScript).GetMethod("SendChatMessageToAllClients", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	internal static void Send(bool rightHand, int index)
	{
		try
		{
			if (CockpitFxPlugin.HandSyncEnabled != null && !CockpitFxPlugin.HandSyncEnabled.Value) return;
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightSceneNetworkScript network = ((scene != null) ? scene.FlightSceneNetwork : null);
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			if (network == null || local == null || local.NetworkPlayer == null) return;
			string message = Marker + (rightHand ? "R" : "L") + index.ToString();
			if (SendChatToAll != null)
			{
				SendChatToAll.Invoke(network, new object[] { local.NetworkPlayer.PlayerId, message });
			}
			else
			{
				network.SendChatMessageToAllClients(local.NetworkPlayer.PlayerId, message);
			}
		}
		catch
		{
		}
	}

	internal static bool IsSyncMessage(string messageText)
	{
		if (string.IsNullOrEmpty(messageText)) return false;
		string text = messageText.TrimStart('\u200B', '\uFEFF', ' ');
		return text.StartsWith("SP2FXH", StringComparison.Ordinal);
	}

	[HarmonyPatch(typeof(ChatMessages), "RaiseMessageReceived")]
	internal static class PatchChatReceive
	{
		[HarmonyPrefix]
		private static bool Prefix(int? ownerId, string messageText)
		{
			try
			{
				if (!IsSyncMessage(messageText)) return true;
				if (CockpitFxPlugin.HandSyncEnabled != null && !CockpitFxPlugin.HandSyncEnabled.Value) return false;
				string body = messageText.Substring(Marker.Length);
				bool right = body.StartsWith("R", StringComparison.Ordinal);
				int index;
				if (!int.TryParse(body.Substring(1), out index)) return false;
				FlightSceneScript scene = FlightSceneScript.Instance;
				if (scene == null || scene.AllPlayers == null) return false;
				for (int i = 0; i < scene.AllPlayers.Count; i++)
				{
					FlightScenePlayer player = scene.AllPlayers[i];
					if (player == null || player.NetworkPlayer == null) continue;
					if (!ownerId.HasValue || player.NetworkPlayer.PlayerId != ownerId.Value) continue;
					AircraftScript craft = player.Aircraft;
					if (craft == null) continue;
					CockpitHandSwitch.ApplyToCraft(craft, index, right);
					break;
				}
				return false;
			}
			catch
			{
				return false;
			}
		}
	}

	[HarmonyPatch(typeof(MultiplayerChatScript), "OnChatMessageReceived")]
	internal static class PatchChatPreview
	{
		[HarmonyPrefix]
		private static bool Prefix(ChatMessages.ChatMessageEventArgs e)
		{
			try
			{
				if (e != null && e.Message != null && IsSyncMessage(e.Message.MessageText)) return false;
			}
			catch
			{
			}
			return true;
		}
	}

}

using Assets.Scripts;
using Assets.Scripts.Craft;
using Assets.Scripts.Craft.Parts.Modifiers;
using Assets.Scripts.Flight;
using Assets.Scripts.Flight.Cameras;
using HarmonyLib;
using UnityEngine;

namespace SP2CockpitFX;

/// <summary>
/// 头瞄：座舱/第一人称视角下，把头部视线（相机前方射线）传给瞄准吊舱，
/// 让吊舱目标点跟随头部转动。
/// </summary>
[HarmonyPatch(typeof(CameraManagerScript), "LateUpdate")]
internal static class HeadAimPodPatch
{
	[HarmonyPostfix]
	private static void Postfix(CameraManagerScript __instance)
	{
		Apply();
	}

	internal static void Apply()
	{
		try
		{
			CameraManagerScript __instance = CameraManagerScript.Instance;
			if (__instance == null || !CockpitFxPlugin.HeadAimActive || CockpitFxPlugin.HeadAimPodEnabled == null || !CockpitFxPlugin.HeadAimPodEnabled.Value || CockpitFxPlugin.HeadAimPodFollow == null || !CockpitFxPlugin.HeadAimPodFollow.Value)
			{
				return;
			}
			CameraController controller = __instance.Controller;
			if (controller == null || controller is TargetingPodCameraController)
			{
				return;
			}
			if (!(controller is CockpitCameraController) && !controller.IsFirstPerson)
			{
				return;
			}
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			AircraftScript craft = ((local != null) ? local.Aircraft : null);
			if (craft == null)
			{
				return;
			}
			TargetingPodScript pod = craft.TargetingPod;
			if (pod == null || pod.Data == null)
			{
				return;
			}
			Transform cameraTransform = __instance.CameraTransform;
			if (cameraTransform == null)
			{
				return;
			}
			Ray headAim = new Ray(cameraTransform.position, cameraTransform.forward);
			float laserRange = Mathf.Clamp(CockpitFxPlugin.HeadAimLaserRange != null ? CockpitFxPlugin.HeadAimLaserRange.Value : 30000f, 1000f, 50000f);
			int layerMask = 76558336;
			float seaLevel = GameWorld.Instance.FloatingOriginSeaLevel.GetValueOrDefault();
			Vector3? hit = Utility.GetTerrainOrSeaIntersection(headAim, seaLevel, laserRange, layerMask);
			Vector3 point = hit.HasValue ? hit.Value : headAim.GetPoint(laserRange);
			pod.SetLaserTargetPosition(point);
			if (pod.Target != null)
			{
				pod.Target.IsActive = true;
			}
		}
		catch
		{
		}
	}
}

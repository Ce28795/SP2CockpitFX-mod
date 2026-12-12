using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Craft;
using Assets.Scripts.Craft.Parts;
using Assets.Scripts.Craft.Parts.Modifiers;
using Assets.Scripts.Craft.Parts.Modifiers.Character;
using Assets.Scripts.Flight;
using HarmonyLib;
using UnityEngine;

namespace SP2CockpitFX;

/// <summary>
/// 飞行中把手从主操纵杆换到副操纵杆：按切换键在带匹配 IKTarget 的部件之间
/// 循环右手/左手目标，并用 IK 权重过渡让手臂平滑移到新位置。
/// </summary>
[HarmonyPatch(typeof(IKSeatScript), "OnUpdate")]
internal static class CockpitHandSwitch
{
	internal static float SkipSnapUntil;

	private static object _effector;
	private static GameObject _proxy;
	private static Transform _proxyEnd;
	private static Vector3 _proxyStart;
	private static Quaternion _proxyStartRotation;
	private static Transform _proxyParent;
	private static Vector3 _proxyStartLocal;
	private static Quaternion _proxyStartLocalRotation;
	private static IKSeatScript _transitionSeat;
	private static readonly List<Collider> _savedColliders = new List<Collider>();
	private static float _blendStart;
	private static float _blendDuration = 0.8f;
	private static bool _blending;

	[HarmonyPrefix]
	private static bool Prefix()
	{
		return Time.unscaledTime >= SkipSnapUntil;
	}

	internal static void Tick()
	{
		try
		{
			if (!_blending || _effector == null)
			{
				return;
			}
			float t = Mathf.Clamp01((Time.unscaledTime - _blendStart) / Mathf.Max(0.2f, _blendDuration));
			float eased = t * t * (3f - 2f * t);
			if (_proxy != null && _proxyEnd != null)
			{
				Transform parent = _proxyParent;
				Vector3 endLocal = parent != null ? parent.InverseTransformPoint(_proxyEnd.position) : _proxyEnd.position;
				Quaternion endLocalRot = parent != null ? Quaternion.Inverse(parent.rotation) * _proxyEnd.rotation : _proxyEnd.rotation;
				_proxy.transform.localPosition = Vector3.Lerp(_proxyStartLocal, endLocal, eased);
				_proxy.transform.localRotation = Quaternion.Slerp(_proxyStartLocalRotation, endLocalRot, eased);
			}
			if (t >= 1f)
			{
				if (_transitionSeat != null)
				{
					InvokeSetExtremities(_transitionSeat);
					RestoreCharacterColliders();
				}
				SetWeight(_effector, "rotationWeight", 1f);
				SetWeight(_effector, "positionWeight", 1f);
				if (_proxy != null) UnityEngine.Object.Destroy(_proxy);
				_proxy = null;
				_proxyEnd = null;
				_transitionSeat = null;
				_blending = false;
				_effector = null;
			}
		}
		catch
		{
			if (_proxy != null) UnityEngine.Object.Destroy(_proxy);
			_proxy = null;
			_proxyEnd = null;
			_blending = false;
			_effector = null;
			RestoreCharacterColliders();
		}
	}

	private static void DisableCharacterColliders(IKSeatScript seat)
	{
		try
		{
			RestoreCharacterColliders();
			GameObject model = seat.CharacterModel;
			if (model == null) return;
			Collider[] colliders = model.GetComponentsInChildren<Collider>(true);
			for (int i = 0; i < colliders.Length; i++)
			{
				if (colliders[i] != null && colliders[i].enabled)
				{
					colliders[i].enabled = false;
					_savedColliders.Add(colliders[i]);
				}
			}
		}
		catch
		{
		}
	}

	private static void RestoreCharacterColliders()
	{
		for (int i = 0; i < _savedColliders.Count; i++)
		{
			if (_savedColliders[i] != null) _savedColliders[i].enabled = true;
		}
		_savedColliders.Clear();
	}

	private static void SetWeight(object effector, string name, float value)
	{
		PropertyInfo property = effector.GetType().GetProperty(name);
		if (property != null && property.CanWrite)
		{
			property.SetValue(effector, value);
			return;
		}
		FieldInfo field = effector.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (field != null)
		{
			field.SetValue(effector, value);
		}
	}

	internal static List<PartData> GetTargetsForCraft(AircraftScript craft, bool rightHand)
	{
		try
		{
			if (craft == null || craft.Parts == null) return null;
			IKTargetType handType = rightHand ? IKTargetType.RightHand : IKTargetType.LeftHand;
			List<PartData> targets = new List<PartData>();
			for (int i = 0; i < craft.Parts.Count; i++)
			{
				PartData part = craft.Parts[i];
				if (part == null || part.PartScript == null) continue;
				List<IKTargetData> list = part.GetModifiers<IKTargetData>();
				for (int j = 0; j < list.Count; j++)
				{
					if (list[j] != null && list[j].Type == handType)
					{
						if (!targets.Contains(part)) targets.Add(part);
						break;
					}
				}
			}
			return targets;
		}
		catch
		{
			return null;
		}
	}

	internal static void ApplyToCraft(AircraftScript craft, int index, bool rightHand)
	{
		try
		{
			List<PartData> targets = GetTargetsForCraft(craft, rightHand);
			if (targets == null || targets.Count == 0) return;
			index = ((index % targets.Count) + targets.Count) % targets.Count;
			IKSeatScript seat = FindSeat(craft);
			if (seat == null) return;
			PartData target = targets[index];
			if (rightHand) seat.Data.RightHandTarget = target.Id;
			else seat.Data.LeftHandTarget = target.Id;
			FieldInfo field = typeof(IKSeatScript).GetField(rightHand ? "_rightHandTarget" : "_leftHandTarget", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field != null) field.SetValue(seat, target);
			InvokeSetExtremities(seat);
		}
		catch
		{
		}
	}

	internal static IKSeatScript FindSeat(AircraftScript craft)
	{
		try
		{
			if (craft == null || craft.Parts == null) return null;
			for (int i = 0; i < craft.Parts.Count; i++)
			{
				PartData part = craft.Parts[i];
				if (part == null || part.PartScript == null) continue;
				IKSeatScript candidate = part.PartScript.GetModifier<IKSeatScript>();
				if (candidate != null) return candidate;
			}
		}
		catch
		{
		}
		return null;
	}

	internal static List<PartData> GetTargets(bool rightHand)
	{
		try
		{
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			AircraftScript craft = ((local != null) ? local.Aircraft : null);
			if (craft == null || craft.Parts == null) return null;
			IKTargetType handType = rightHand ? IKTargetType.RightHand : IKTargetType.LeftHand;
			List<PartData> targets = new List<PartData>();
			for (int i = 0; i < craft.Parts.Count; i++)
			{
				PartData part = craft.Parts[i];
				if (part == null || part.PartScript == null) continue;
				List<IKTargetData> list = part.GetModifiers<IKTargetData>();
				for (int j = 0; j < list.Count; j++)
				{
					if (list[j] != null && list[j].Type == handType)
					{
						if (!targets.Contains(part)) targets.Add(part);
						break;
					}
				}
			}
			return targets;
		}
		catch
		{
			return null;
		}
	}

	internal static int GetCurrentIndex(bool rightHand, List<PartData> targets)
	{
		try
		{
			if (targets == null || targets.Count == 0) return 0;
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			AircraftScript craft = ((local != null) ? local.Aircraft : null);
			IKSeatScript seat = FindSeat(craft);
			if (seat == null) return 0;
			int currentId = rightHand ? seat.Data.RightHandTarget : seat.Data.LeftHandTarget;
			for (int i = 0; i < targets.Count; i++)
			{
				if (targets[i].Id == currentId) return i;
			}
		}
		catch
		{
		}
		return 0;
	}

	internal static void Switch(bool rightHand)
	{
		List<PartData> targets = GetTargets(rightHand);
		if (targets == null || targets.Count < 2)
		{
			CockpitFxPlugin.ShowNotice("手部切换：没有第二个 IK 手部目标（请给副操纵杆加 IKTarget 修改器）");
			return;
		}
		int current = GetCurrentIndex(rightHand, targets);
		SwitchToIndex((current + 1) % targets.Count, rightHand);
	}

	internal static void SwitchToIndex(int index, bool rightHand)
	{
		try
		{
			List<PartData> targets = GetTargets(rightHand);
			if (targets == null || targets.Count == 0)
			{
				CockpitFxPlugin.ShowNotice("手部切换：没有可用的 IK 手部目标");
				return;
			}
			index = ((index % targets.Count) + targets.Count) % targets.Count;
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			AircraftScript craft = ((local != null) ? local.Aircraft : null);
			IKSeatScript seat = FindSeat(craft);
			if (seat == null)
			{
				CockpitFxPlugin.ShowNotice("手部切换：飞机上没有 IK 座椅（Seat 部件 + IKSeat）");
				return;
			}
			PartData target = targets[index];
			int oldTargetId = rightHand ? seat.Data.RightHandTarget : seat.Data.LeftHandTarget;
			if (rightHand) seat.Data.RightHandTarget = target.Id;
			else seat.Data.LeftHandTarget = target.Id;
			FieldInfo field = typeof(IKSeatScript).GetField(rightHand ? "_rightHandTarget" : "_leftHandTarget", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field != null) field.SetValue(seat, target);
			if (CockpitFxPlugin.HandSwitchSmooth != null && !CockpitFxPlugin.HandSwitchSmooth.Value)
			{
				InvokeSetExtremities(seat);
				SkipSnapUntil = Time.unscaledTime + 2f;
				CockpitFxPlugin.ShowNotice("手部切换：" + ((rightHand) ? "右手" : "左手") + " → IK 目标 " + (index + 1));
				return;
			}
			InvokeSetExtremities(seat);
			object effectorNow = FindEffector(seat, rightHand);
			IKTargetType handType = rightHand ? IKTargetType.RightHand : IKTargetType.LeftHand;
			Transform oldPose = FindTargetTransform(craft, oldTargetId, handType);
			Transform newPose = FindTargetTransform(craft, target.Id, handType);
			float duration = Mathf.Clamp(CockpitFxPlugin.HandSwitchDuration != null ? CockpitFxPlugin.HandSwitchDuration.Value : 0.8f, 0.2f, 2f);
			if (effectorNow != null && oldPose != null && newPose != null)
			{
				if (_proxy != null) UnityEngine.Object.Destroy(_proxy);
				_proxy = new GameObject("SP2FX_HandSwitchProxy");
				_proxy.transform.position = oldPose.position;
				_proxy.transform.rotation = oldPose.rotation;
				_proxy.transform.SetParent(oldPose.parent != null ? oldPose.parent : seat.transform, true);
				_proxyParent = _proxy.transform.parent;
				_proxyStart = oldPose.position;
				_proxyStartRotation = oldPose.rotation;
				_proxyStartLocal = _proxy.transform.localPosition;
				_proxyStartLocalRotation = _proxy.transform.localRotation;
				_transitionSeat = seat;
				DisableCharacterColliders(seat);
				SetEffectorTarget(effectorNow, _proxy.transform);
				SetWeight(effectorNow, "positionWeight", 1f);
				SetWeight(effectorNow, "rotationWeight", 1f);
				_effector = effectorNow;
				_proxyEnd = newPose;
				_blendStart = Time.unscaledTime;
				_blendDuration = duration;
				_blending = true;
			}
			else
			{
				// 没有可用的 IK 末端时直接吸附，避免手停在旧杆。
				InvokeSetExtremities(seat);
				_effector = null;
				_blending = false;
			}
			SkipSnapUntil = Time.unscaledTime + duration + 1f;
			CockpitFxPlugin.ShowNotice("手部切换：" + ((rightHand) ? "右手" : "左手") + " → IK 目标 " + (index + 1));
		}
		catch (Exception ex)
		{
			Debug.LogError("[SP2 Cockpit FX] 手部切换失败: " + ex);
		}
	}

	private static Transform FindTargetTransform(AircraftScript craft, int previousId, IKTargetType handType)
	{
		try
		{
			if (craft == null || craft.Parts == null) return null;
			for (int i = 0; i < craft.Parts.Count; i++)
			{
				PartData part = craft.Parts[i];
				if (part == null || part.PartScript == null) continue;
				List<IKTargetData> list = part.GetModifiers<IKTargetData>();
				for (int j = 0; j < list.Count; j++)
				{
					if (list[j] != null && list[j].Type == handType && list[j].Script != null)
					{
						if (previousId == 0 || part.Id == previousId)
						{
							return list[j].Script.transform;
						}
					}
				}
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	private static void SetEffectorTarget(object effector, Transform target)
	{
		try
		{
			PropertyInfo property = effector.GetType().GetProperty("target");
			if (property != null && property.CanWrite)
			{
				property.SetValue(effector, target);
				return;
			}
			FieldInfo field = effector.GetType().GetField("target", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null) field.SetValue(effector, target);
		}
		catch
		{
		}
	}

	private static object FindEffector(IKSeatScript seat, bool rightHand)
	{
		try
		{
			object biped = typeof(IKSeatScript).GetField("_bipedIk", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(seat);
			if (biped == null) return null;
			object solver = biped.GetType().GetProperty("solver")?.GetValue(biped) ?? biped.GetType().GetField("solver", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(biped);
			if (solver == null) return null;
			string name = rightHand ? "rightHandEffector" : "leftHandEffector";
			return solver.GetType().GetProperty(name)?.GetValue(solver) ?? solver.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(solver);
		}
		catch
		{
			return null;
		}
	}

	private static void InvokeSetExtremities(IKSeatScript seat)
	{
		MethodInfo method = typeof(IKSeatScript).GetMethod("SetExtemities", BindingFlags.Instance | BindingFlags.NonPublic);
		if (method == null)
		{
			method = typeof(IKSeatScript).GetMethod("SetExtremities", BindingFlags.Instance | BindingFlags.NonPublic);
		}
		if (method != null) method.Invoke(seat, null);
	}
}

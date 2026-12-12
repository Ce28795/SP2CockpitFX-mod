using Assets.Scripts.Craft;
using Assets.Scripts.Flight;
using Assets.Scripts.Flight.Cameras;
using System;
using HarmonyLib;
using UnityEngine;

namespace SP2CockpitFX;

/// <summary>
/// 座舱过载效果：G 力抖动（位置/频率随 G 增大）、黑视、红视。
/// 数据在相机管理器 LateUpdate 后计算，画面偏移在 Camera.onPreCull 应用，
/// 渲染后立即还原，避免影响游戏相机逻辑。
/// </summary>
[HarmonyPatch(typeof(CameraManagerScript), "LateUpdate")]
internal static class CockpitCameraFxPatch
{
	internal static bool IsFirstPersonView;
	internal static bool EffectsActive;
	internal static float CurrentLoad = 1f;
	internal static float CurrentBlackout;
	internal static float CurrentRedout;
	internal static float CurrentShakeFrequency;
	internal static float CurrentTiltDeg;
	internal static float CurrentShakeAmplitude;

	private static Transform _craftTransform;
	private static Vector3 _lastVelocity;
	private static float _lastTime = -1f;
	private static float _smoothedLoad = 1f;
	private static float _smoothedLoadShake = 1f;
	private static float _smoothedRoll;
	private static float _rollTilt;
	private static float _lateralSway;
	private static float _rollHeadSway;
	private static float _rollHeadLift;
	private static float _yawViewOffset;
	private static float _yawViewVelocity;
	private static float _yawSwayVelocity;
	private static float _yawRoll;
	private static float _yawRollVelocity;
	private static float _yawSway;
	private static float _smoothedBlackout;
	private static float _smoothedRedout;

	private static Camera MainCamera;
	private static float _nextDebugLog;
	private static float _shakeAmplitude;
	private static float _shakeFrequency = 18f;
	private static float _headOffset;
	private static float _gViewDrop;
	private static float _launchEnvelope;
	private static float _launchLongSmoothed;
	private static float _launchAccelTime;
	private static float _launchSuppressUntil;
	private static Vector3 _lastCraftPosition;
	private static bool _hasLastPosition;
	private static float _launchPush;
	private static int _appliedFrame = -1;
	private static Camera _appliedCamera;
	private static Vector3 _originalPosition;
	private static Quaternion _originalRotation;

	[HarmonyPostfix]
	private static void Postfix(CameraManagerScript __instance)
	{
		try
		{
			IsFirstPersonView = false;
			EffectsActive = false;
			MainCamera = null;
			CurrentLoad = 1f;
			CurrentBlackout = 0f;
			CurrentRedout = 0f;
			_shakeAmplitude = 0f;
			_headOffset = 0f;
			if (!CockpitFxPlugin.Enabled.Value || __instance == null)
			{
				return;
			}
			CameraController controller = __instance.Controller;
			if (controller == null)
			{
				return;
			}
			string controllerType = controller.GetType().Name;
			bool firstPerson = controller is CockpitCameraController
				|| controller.IsFirstPerson
				|| (controller.Name != null && controller.Name.IndexOf("Cockpit", StringComparison.OrdinalIgnoreCase) >= 0)
				|| controllerType.IndexOf("Cockpit", StringComparison.OrdinalIgnoreCase) >= 0
				|| controllerType.IndexOf("FirstPerson", StringComparison.OrdinalIgnoreCase) >= 0;
			if (CockpitFxPlugin.DebugLog != null && CockpitFxPlugin.DebugLog.Value && Time.unscaledTime >= _nextDebugLog)
			{
				_nextDebugLog = Time.unscaledTime + 1f;
				Debug.Log("[SP2 Cockpit FX] 视角=" + controllerType + " 名称=" + controller.Name + " firstPerson=" + firstPerson);
			}
			// 「仅限第一人称」只限制过载抖动和头部位移；黑视/红视在所有视角生效。
			bool shakeHeadAllowed = firstPerson || (CockpitFxPlugin.ThirdPersonEffects != null && CockpitFxPlugin.ThirdPersonEffects.Value);
			IsFirstPersonView = firstPerson;
			MainCamera = __instance.MainCamera;
			if (MainCamera == null)
			{
				return;
			}
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			AircraftScript craft = ((local != null) ? local.Aircraft : null);
			if (craft == null || craft.MainCockpit == null || craft.MainCockpit.Body == null)
			{
				return;
			}
			IRigidBody body = craft.MainCockpit.Body.RigidBody;
			if (body == null || body.PhysxRigidBody == null)
			{
				return;
			}

			float now = Time.unscaledTime;
			float dt = ((_lastTime < 0f) ? 0f : Mathf.Clamp(now - _lastTime, 0.0001f, 0.1f));
			_lastTime = now;

			Vector3 velocity = body.velocity;
			// 传送/切换载具（例如直接切到航母上的飞机）会造成速度和位置突变，忽略这种尖峰。
			Vector3 craftPosition = body.PhysxRigidBody.transform.position;
			if (_hasLastPosition)
			{
				float jumped = (craftPosition - _lastCraftPosition).magnitude;
				if (jumped > 40f)
				{
					_lastCraftPosition = craftPosition;
					_lastVelocity = velocity;
					_launchEnvelope = 0f;
					_launchPush = 0f;
					_launchLongSmoothed = 0f;
					_launchAccelTime = 0f;
					_launchSuppressUntil = Time.unscaledTime + 1.5f;
					return;
				}
			}
			_lastCraftPosition = craftPosition;
			_hasLastPosition = true;
			if (_craftTransform != body.PhysxRigidBody.transform || dt <= 0f)
			{
				_craftTransform = body.PhysxRigidBody.transform;
				_lastVelocity = velocity;
				_rollTilt = 0f;
				return;
			}
			Vector3 specificForce = (velocity - _lastVelocity) / dt - Physics.gravity;
			_lastVelocity = velocity;
			Vector3 craftLocal = body.PhysxRigidBody.transform.InverseTransformDirection(specificForce);
			float loadFactor = craftLocal.y / 9.80665f;
			float longitudinalG = craftLocal.z / 9.80665f;

			float smoothing = Mathf.Clamp(CockpitFxPlugin.Smoothing.Value, 1f, 30f);
			float lerp = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
			_smoothedLoad = Mathf.Lerp(_smoothedLoad, Mathf.Clamp(loadFactor, -4f, 12f), lerp);
			CurrentLoad = _smoothedLoad;
			// 抖动用的过载单独做更慢的滤波，避免快速滚转时的加速度尖峰造成短暂“鬼畜”。
			float shakeLerp = 1f - Mathf.Exp(-4f * Time.deltaTime);
			_smoothedLoadShake = Mathf.Lerp(_smoothedLoadShake, Mathf.Clamp(loadFactor, -4f, 12f), shakeLerp);
			float rollRate = body.PhysxRigidBody.transform.InverseTransformDirection(body.angularVelocity).z * Mathf.Rad2Deg;
			float groundCut = CockpitFxPlugin.GroundFxMinAgl != null ? Mathf.Clamp(CockpitFxPlugin.GroundFxMinAgl.Value, 0f, 10f) : 2.5f;
			bool onGroundOrDeck = craft.AltitudeAgl < groundCut && body.velocity.magnitude < 30f;
			float rollSuppress = 1f - Mathf.Clamp01((Mathf.Abs(rollRate) - 60f) / 60f);
			// 偏航视角：偏航角速度产生左右转动 + 横向移动，停止偏航后自动回正。
			float yawRate = body.PhysxRigidBody.transform.InverseTransformDirection(body.angularVelocity).y * Mathf.Rad2Deg;
			float yawTarget = Mathf.Clamp(yawRate * Mathf.Clamp(CockpitFxPlugin.YawViewGain.Value, 0f, 4f), -12f, 12f);
			float yawSwayTarget = Mathf.Clamp(-yawRate / 90f * Mathf.Clamp(CockpitFxPlugin.YawSwayAmount.Value, 0f, 0.2f), -0.2f, 0.2f);
			// 偏航头部：用弹簧-阻尼模拟脖子惯性，而不是直接跟随，产生滞后、甩动和回弹。
			float yawInertia = CockpitFxPlugin.YawHeadInertia != null ? Mathf.Clamp01(CockpitFxPlugin.YawHeadInertia.Value) : 0.65f;
			float yawStiffness = Mathf.Lerp(70f, 18f, yawInertia);
			float yawDampingCoef = Mathf.Lerp(20f, 7f, yawInertia);
			float yawDt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
			_yawViewVelocity += ((yawTarget - _yawViewOffset) * yawStiffness - _yawViewVelocity * yawDampingCoef) * yawDt;
			_yawViewOffset += _yawViewVelocity * yawDt;
			_yawSwayVelocity += ((yawSwayTarget - _yawSway) * yawStiffness - _yawSwayVelocity * yawDampingCoef) * yawDt;
			_yawSway += _yawSwayVelocity * yawDt;
			float yawTiltTarget = Mathf.Clamp(yawRate * 0.02f * (CockpitFxPlugin.YawHeadTilt != null ? CockpitFxPlugin.YawHeadTilt.Value : 1.5f), -6f, 6f);
			_yawRollVelocity += ((yawTiltTarget - _yawRoll) * yawStiffness - _yawRollVelocity * yawDampingCoef) * yawDt;
			_yawRoll += _yawRollVelocity * yawDt;

			Vector3 craftUp = body.PhysxRigidBody.transform.up;
			Vector3 craftRight = body.PhysxRigidBody.transform.right;
			// 用机体右轴与世界上的点积的反正弦表示滚转：范围 ±90°、倒飞处平滑归零，不会在 ±180° 跳变。
			float bankSin = Mathf.Asin(Mathf.Clamp(Vector3.Dot(craftRight, Vector3.up), -1f, 1f)) * Mathf.Rad2Deg;
			float tiltFactor = Mathf.Clamp(CockpitFxPlugin.RollTiltFactor.Value, -1.5f, 1.5f);
			float tiltTarget = Mathf.Clamp(bankSin * tiltFactor, -35f, 35f);
			if (CockpitFxPlugin.TiltOnlyWhileRolling != null && CockpitFxPlugin.TiltOnlyWhileRolling.Value)
			{
				float activity = Mathf.Clamp01((Mathf.Abs(rollRate) - 3f) / 30f);
				tiltTarget *= activity;
			}
			float tiltLerp = 1f - Mathf.Exp(-Mathf.Clamp(CockpitFxPlugin.RollTiltDamping.Value, 0.2f, 10f) * Time.deltaTime);
			_rollTilt = Mathf.Lerp(_rollTilt, tiltTarget, tiltLerp);
			float swayAmt = Mathf.Clamp(CockpitFxPlugin.RollSwayAmount.Value, 0f, 0.3f);
			_lateralSway = Mathf.Clamp(-_rollTilt / 35f * swayAmt, -swayAmt, swayAmt);
			CurrentTiltDeg = _rollTilt;
			// 滚转甩头：滚转率越大，头部越向滚转反方向甩出，并向上抬起，模拟惯性。
			if (CockpitFxPlugin.RollHeadSwingEnabled != null && CockpitFxPlugin.RollHeadSwingEnabled.Value)
			{
				float swingAmt = Mathf.Clamp(CockpitFxPlugin.RollHeadSwingAmount != null ? CockpitFxPlugin.RollHeadSwingAmount.Value : 0.12f, 0f, 0.3f);
				float liftAmt = Mathf.Clamp(CockpitFxPlugin.RollHeadLiftAmount != null ? CockpitFxPlugin.RollHeadLiftAmount.Value : 0.06f, 0f, 0.2f);
				float swingDamp = Mathf.Clamp(CockpitFxPlugin.RollHeadSwingDamping != null ? CockpitFxPlugin.RollHeadSwingDamping.Value : 3f, 0.5f, 12f);
				float rollActivity = Mathf.Clamp01((Mathf.Abs(rollRate) - 5f) / 110f);
				float direction = Mathf.Sign(rollRate);
				float swayTarget = -direction * swingAmt * rollActivity;
				float liftTarget = liftAmt * rollActivity;
				float swingLerp = 1f - Mathf.Exp(-swingDamp * Time.deltaTime);
				_rollHeadSway = Mathf.Lerp(_rollHeadSway, swayTarget, swingLerp);
				_rollHeadLift = Mathf.Lerp(_rollHeadLift, liftTarget, swingLerp);
			}
			else
			{
				_rollHeadSway = 0f;
				_rollHeadLift = 0f;
			}

			// 黑视：正过载超过起始值后逐渐加深；红视：负过载超过起始值后逐渐加深。
			float overlayLerp = 1f - Mathf.Exp(-Mathf.Clamp(CockpitFxPlugin.OverlaySmoothing.Value, 1f, 15f) * Time.deltaTime);
			float blackTarget = 0f;
			if (CockpitFxPlugin.BlackoutEnabled != null && CockpitFxPlugin.BlackoutEnabled.Value
				&& (firstPerson || (CockpitFxPlugin.ThirdPersonBlackout != null && CockpitFxPlugin.ThirdPersonBlackout.Value)))
			{
				float start = CockpitFxPlugin.BlackoutStartG.Value;
				float full = Mathf.Max(start + 0.1f, CockpitFxPlugin.BlackoutFullG.Value);
				blackTarget = Mathf.Clamp01((_smoothedLoad - start) / (full - start)) * Mathf.Clamp01(CockpitFxPlugin.BlackoutAlpha.Value);
			}
			float redTarget = 0f;
			if (CockpitFxPlugin.RedoutEnabled != null && CockpitFxPlugin.RedoutEnabled.Value
				&& (firstPerson || (CockpitFxPlugin.ThirdPersonRedout != null && CockpitFxPlugin.ThirdPersonRedout.Value)))
			{
				float start = CockpitFxPlugin.RedoutStartG.Value;
				float full = Mathf.Max(start + 0.1f, CockpitFxPlugin.RedoutFullG.Value);
				redTarget = Mathf.Clamp01((- _smoothedLoad - start) / (full - start)) * Mathf.Clamp01(CockpitFxPlugin.RedoutAlpha.Value);
			}
			_smoothedBlackout = Mathf.Lerp(_smoothedBlackout, blackTarget, overlayLerp);
			_smoothedRedout = Mathf.Lerp(_smoothedRedout, redTarget, overlayLerp);
			CurrentBlackout = _smoothedBlackout;
			CurrentRedout = _smoothedRedout;

			// 抖动幅度/频率随 G 力增大（正负过载按绝对值）。
			float startG = Mathf.Clamp(CockpitFxPlugin.ShakeStartG.Value, 1f, 10f);
			float fullG = Mathf.Max(startG + 0.5f, Mathf.Clamp(CockpitFxPlugin.ShakeFullG.Value, 3f, 15f));
			float loadAbs = Mathf.Abs(_smoothedLoadShake);
			float gExcess = Mathf.Clamp01((loadAbs - startG) / (fullG - startG));
			float maxOffset = Mathf.Clamp(CockpitFxPlugin.MaxShakeOffset.Value, 0.02f, 0.3f);
			_shakeAmplitude = Mathf.Clamp(gExcess * CockpitFxPlugin.ShakeStrength.Value * CockpitFxPlugin.MaxShake.Value, 0f, maxOffset) * rollSuppress;
			CurrentShakeAmplitude = _shakeAmplitude;
			float baseFreq = Mathf.Clamp(CockpitFxPlugin.ShakeBaseFrequency.Value, 4f, 30f);
			float maxFreq = Mathf.Clamp(CockpitFxPlugin.ShakeMaxFrequency.Value, 10f, 60f);
			_shakeFrequency = Mathf.Lerp(baseFreq, Mathf.Max(baseFreq, maxFreq), gExcess);
			CurrentShakeFrequency = _shakeFrequency;

			float gHead = 0f;
			if (_smoothedLoadShake > 2.5f)
			{
				gHead = Mathf.Clamp(_smoothedLoadShake - 2.5f, 0f, 6f) / 8f;
			}
			else if (_smoothedLoadShake < -0.5f)
			{
				gHead = Mathf.Clamp(_smoothedLoadShake + 0.5f, -3f, 0f) / 8f;
			}
			_headOffset = Mathf.Clamp(-(gHead * CockpitFxPlugin.HeadOffset.Value), -0.05f, 0.05f) * rollSuppress;
			// 正过载时头部/视角整体向下移动（不是低头旋转）。
			float gDropMax = CockpitFxPlugin.GViewDrop != null ? Mathf.Clamp(CockpitFxPlugin.GViewDrop.Value, 0f, 0.3f) : 0.08f;
			float gDropTarget = 0f;
			if (_smoothedLoadShake > 2.5f)
			{
				gDropTarget = Mathf.Clamp01((_smoothedLoadShake - 2.5f) / 7f) * gDropMax;
			}
			_gViewDrop = Mathf.Lerp(_gViewDrop, gDropTarget, 1f - Mathf.Exp(-6f * Time.deltaTime));
			// 弹射/起飞推背：前向加速度超过阈值时触发抖动 + 头部向后位移，之后逐渐衰减。
			if (CockpitFxPlugin.LaunchEffectsEnabled != null && CockpitFxPlugin.LaunchEffectsEnabled.Value)
			{
				float launchStart = Mathf.Clamp(CockpitFxPlugin.LaunchStartG != null ? CockpitFxPlugin.LaunchStartG.Value : 2.5f, 1f, 8f);
				float launchFull = Mathf.Max(launchStart + 0.3f, CockpitFxPlugin.LaunchFullG != null ? CockpitFxPlugin.LaunchFullG.Value : 4.5f);
				// 静止/滑行时的物理抖动会产生瞬时加速度尖峰，先平滑并排除低速状态。
				float launchLerp = 1f - Mathf.Exp(-10f * Time.deltaTime);
				_launchLongSmoothed = Mathf.Lerp(_launchLongSmoothed, longitudinalG, launchLerp);
				float speed = body.velocity.magnitude;
				float launchTarget = 0f;
				bool suppressing = Time.unscaledTime < _launchSuppressUntil;
				if (!suppressing && speed > 3f && _launchLongSmoothed > launchStart)
				{
					// 必须持续加速一小段时间，过滤单帧物理尖峰。
					_launchAccelTime += Time.deltaTime;
					if (_launchAccelTime >= 0.15f)
					{
						launchTarget = Mathf.Clamp01((_launchLongSmoothed - launchStart) / (launchFull - launchStart));
					}
				}
				else
				{
					_launchAccelTime = 0f;
				}
				float decay = Mathf.Clamp(CockpitFxPlugin.LaunchDecay != null ? CockpitFxPlugin.LaunchDecay.Value : 1.6f, 0.2f, 5f);
				float decayLerp = 1f - Mathf.Exp(-(1f / decay) * Time.deltaTime);
				_launchEnvelope = Mathf.Max(Mathf.Lerp(_launchEnvelope, 0f, decayLerp), launchTarget);
				float pushMax = Mathf.Clamp(CockpitFxPlugin.LaunchPushback != null ? CockpitFxPlugin.LaunchPushback.Value : 0.07f, 0f, 0.2f);
				_launchPush = _launchEnvelope * pushMax;
				float launchShake = _launchEnvelope * Mathf.Clamp(CockpitFxPlugin.LaunchShakeStrength != null ? CockpitFxPlugin.LaunchShakeStrength.Value : 1.2f, 0f, 4f) * 0.12f;
				_shakeAmplitude = Mathf.Clamp(_shakeAmplitude + launchShake, 0f, maxOffset);
			}
			else
			{
				_launchEnvelope = 0f;
				_launchPush = 0f;
				_launchLongSmoothed = 0f;
				_launchAccelTime = 0f;
			}
			if (onGroundOrDeck)
			{
				_rollTilt = 0f;
				_lateralSway = 0f;
				_rollHeadSway = 0f;
				_rollHeadLift = 0f;
				_yawViewOffset = 0f;
				_yawViewVelocity = 0f;
				_yawSway = 0f;
				_yawSwayVelocity = 0f;
				_yawRoll = 0f;
				_yawRollVelocity = 0f;
			}
			if (!shakeHeadAllowed)
			{
				_shakeAmplitude = 0f;
				_headOffset = 0f;
				_gViewDrop = 0f;
				_launchEnvelope = 0f;
				_launchPush = 0f;
				_rollTilt = 0f;
				_lateralSway = 0f;
				_rollHeadSway = 0f;
				_rollHeadLift = 0f;
				_yawViewOffset = 0f;
				_yawViewVelocity = 0f;
				_yawSway = 0f;
				_yawSwayVelocity = 0f;
				_yawRoll = 0f;
				_yawRollVelocity = 0f;
			}
			EffectsActive = true;
		}
		catch
		{
		}
	}

	/// <summary>在所有相机更新完成后、渲染之前应用抖动。</summary>
	internal static void OnPreCull(Camera camera)
	{
		try
		{
			if (!EffectsActive || camera == null || camera != MainCamera)
			{
				return;
			}
			if (_appliedFrame == Time.frameCount)
			{
				return;
			}
			_appliedFrame = Time.frameCount;
			_appliedCamera = camera;
			Transform transform = camera.transform;
			_originalPosition = transform.position;
			_originalRotation = transform.rotation;

			float t = Time.unscaledTime * Mathf.Max(1f, _shakeFrequency);
			float nx = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f;
			float ny = (Mathf.PerlinNoise(0.73f, t) - 0.5f) * 2f;
			float nz = (Mathf.PerlinNoise(t * 1.3f, t * 1.1f) - 0.5f) * 2f;

			Vector3 offset = (transform.right * nx + transform.up * ny + transform.forward * nz) * _shakeAmplitude;
			offset += transform.up * (_headOffset + _rollHeadLift - _gViewDrop);
			offset += transform.forward * (0f - _launchPush);
			offset += transform.right * (_lateralSway + _yawSway + _rollHeadSway);
			transform.position += offset;

			float pitchShake = 0f;
			float yawShake = 0f;
			if (CockpitFxPlugin.RotationShakeEnabled != null && CockpitFxPlugin.RotationShakeEnabled.Value)
			{
				pitchShake = Mathf.Clamp(ny * _shakeAmplitude * 25f, -0.8f, 0.8f);
				yawShake = Mathf.Clamp(nx * _shakeAmplitude * 25f, -0.8f, 0.8f);
			}
			transform.rotation *= Quaternion.Euler(pitchShake, yawShake + _yawViewOffset, _rollTilt + _yawRoll);
		}
		catch
		{
		}
	}

	/// <summary>渲染完成后恢复相机原始变换。</summary>
	internal static void OnPostRender(Camera camera)
	{
		try
		{
			if (_appliedCamera == null || camera != _appliedCamera)
			{
				return;
			}
			Transform transform = _appliedCamera.transform;
			transform.position = _originalPosition;
			transform.rotation = _originalRotation;
			_appliedCamera = null;
		}
		catch
		{
		}
	}
}

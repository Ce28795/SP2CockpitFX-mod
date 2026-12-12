using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Craft;
using Assets.Scripts.Craft.Parts;
using Assets.Scripts.Flight;
using Assets.Scripts.Flight.Cameras;
using Assets.Scripts.Craft.Parts.Modifiers;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace SP2CockpitFX;

[BepInPlugin("local.sp2.cockpitfx", "SP2 Cockpit FX", "1.28.3")]
public class CockpitFxPlugin : BaseUnityPlugin
{
	internal static CockpitFxPlugin Instance;

	/// <summary>Gravy Mod Menu 通过这个静态字段发现并生成“座舱效果”标签页。</summary>
	public static string GravyMenuTab = "座舱效果";

	/// <summary>Gravy Mod Menu 状态行（面板打开时实时刷新）。</summary>
	public static Func<IEnumerable<(string, string)>> GravyMenuStatus = StatusRows;

	/// <summary>Gravy Mod Menu 操作按钮。</summary>
	public static IEnumerable<(string, Action)> GravyMenuActions = ActionRows();

	internal static ConfigEntry<bool> Enabled;
	internal static ConfigEntry<float> ShakeStrength;
	internal static ConfigEntry<float> HeadOffset;
	internal static ConfigEntry<float> GViewDrop;
	internal static ConfigEntry<float> Smoothing;
	internal static ConfigEntry<float> MaxShake;
	internal static ConfigEntry<bool> RotationShakeEnabled;
	internal static ConfigEntry<bool> LaunchEffectsEnabled;
	internal static ConfigEntry<float> LaunchStartG;
	internal static ConfigEntry<float> LaunchFullG;
	internal static ConfigEntry<float> LaunchShakeStrength;
	internal static ConfigEntry<float> LaunchPushback;
	internal static ConfigEntry<float> LaunchDecay;
	internal static ConfigEntry<bool> DebugLog;
	internal static ConfigEntry<bool> ThirdPersonEffects;
	internal static ConfigEntry<bool> ThirdPersonBlackout;
	internal static ConfigEntry<bool> ThirdPersonRedout;
	internal static ConfigEntry<float> ShakeBaseFrequency;
	internal static ConfigEntry<float> ShakeMaxFrequency;
	internal static ConfigEntry<float> ShakeStartG;
	internal static ConfigEntry<float> ShakeFullG;
	internal static ConfigEntry<float> MaxShakeOffset;
	internal static ConfigEntry<float> RollTiltFactor;
	internal static ConfigEntry<float> RollSwayAmount;
	internal static ConfigEntry<bool> RollHeadSwingEnabled;
	internal static ConfigEntry<float> RollHeadSwingAmount;
	internal static ConfigEntry<float> RollHeadLiftAmount;
	internal static ConfigEntry<float> RollHeadSwingDamping;
	internal static ConfigEntry<float> GroundFxMinAgl;
	internal static ConfigEntry<float> RollTiltSmooth;
	internal static ConfigEntry<float> RollTiltDamping;
	internal static ConfigEntry<bool> TiltOnlyWhileRolling;
	internal static ConfigEntry<float> YawViewGain;
	internal static ConfigEntry<float> YawSwayAmount;
	internal static ConfigEntry<float> YawDamping;
	internal static ConfigEntry<float> YawHeadInertia;
	internal static ConfigEntry<float> YawHeadTilt;
	internal static ConfigEntry<bool> HeadAimPodEnabled;
	internal static ConfigEntry<bool> HeadAimPodFollow;
	internal static ConfigEntry<string> HeadAimPodFollowKey;
	internal static ConfigEntry<bool> HmdHudEnabled;
	internal static ConfigEntry<float> HmdCrosshairSize;
	internal static ConfigEntry<bool> HmdDataEnabled;
	internal static ConfigEntry<string> HeadAimToggleKey;
	internal static ConfigEntry<float> HeadAimConeAngle;
	internal static ConfigEntry<float> HeadAimLaserRange;
	internal static ConfigEntry<string> HandSwitchKey;
	internal static ConfigEntry<bool> HandSwitchRight;
	internal static ConfigEntry<float> HandSwitchDuration;
	internal static ConfigEntry<bool> HandSwitchSmooth;
	internal static ConfigEntry<float> HandSwitchHoldDelay;
	internal static ConfigEntry<bool> HandSyncEnabled;

	/// <summary>头瞄是否处于开启状态（鼠标中键切换）。</summary>
	internal static bool HeadAimActive = true;

	internal static ConfigEntry<bool> BlackoutEnabled;
	internal static ConfigEntry<float> BlackoutStartG;
	internal static ConfigEntry<float> BlackoutFullG;
	internal static ConfigEntry<float> BlackoutAlpha;
	internal static ConfigEntry<bool> RedoutEnabled;
	internal static ConfigEntry<float> RedoutStartG;
	internal static ConfigEntry<float> RedoutFullG;
	internal static ConfigEntry<float> RedoutAlpha;
	internal static ConfigEntry<float> BlackoutOcclusion;
	internal static ConfigEntry<float> RedoutOcclusion;
	internal static ConfigEntry<float> OverlaySmoothing;

	private Harmony _harmony;
	private Texture2D _blackoutTexture;
	private Texture2D _redoutTexture;
	private Texture2D _solidTexture;
	private GUIStyle _hmdStyle;
	private KeyCode _headAimKey = KeyCode.Mouse2;
	private KeyCode _podFollowKey = KeyCode.Mouse4;
	private KeyCode _handSwitchKey = KeyCode.H;
	private string _handSwitchKeyText;
	private bool _handPanelOpen;
	private int _handPanelIndex;
	private System.Collections.Generic.List<PartData> _handPanelTargets;
	private float _handHoldStart;
	private string _podFollowKeyText;
	private string _headAimKeyText;
	internal static string _headAimNotice;
	private static float _headAimNoticeUntilStatic;


	private const string TabTag = "gravy:section=座舱效果";

	private static ConfigDescription Desc(string text, string label, string unit = null, string step = null)
	{
		List<object> tags = new List<object> { TabTag, "gravy:label=" + label };
		if (!string.IsNullOrEmpty(unit)) tags.Add("gravy:unit=" + unit);
		if (!string.IsNullOrEmpty(step)) tags.Add("gravy:step=" + step);
		return new ConfigDescription(text, null, tags.ToArray());
	}

	private static ConfigDescription Range(float min, float max, string text, string label, string unit = null, string step = null)
	{
		List<object> tags = new List<object> { TabTag, "gravy:label=" + label };
		if (!string.IsNullOrEmpty(unit)) tags.Add("gravy:unit=" + unit);
		if (!string.IsNullOrEmpty(step)) tags.Add("gravy:step=" + step);
		return new ConfigDescription(text, new AcceptableValueRange<float>(min, max), tags.ToArray());
	}

	private static IEnumerable<(string, string)> StatusRows()
	{
		yield return ("视角", CockpitCameraFxPatch.IsFirstPersonView ? "座舱/第一人称" : "其他视角");
		yield return ("当前过载", CockpitCameraFxPatch.CurrentLoad.ToString("0.00") + " G");
		yield return ("倾斜角度", CockpitCameraFxPatch.CurrentTiltDeg.ToString("0.0") + "°");
		yield return ("抖动频率", CockpitCameraFxPatch.CurrentShakeFrequency.ToString("0") + " Hz");
		yield return ("抖动幅度", (CockpitCameraFxPatch.CurrentShakeAmplitude * 1000f).ToString("0.0") + " mm");
		yield return ("黑视", (CockpitCameraFxPatch.CurrentBlackout * 100f).ToString("0") + "%");
		yield return ("红视", (CockpitCameraFxPatch.CurrentRedout * 100f).ToString("0") + "%");
		yield return ("状态", (Enabled != null && Enabled.Value) ? "已启用" : "已关闭");
	}

	private static IEnumerable<(string, Action)> ActionRows()
	{
		yield return ("恢复默认", delegate
		{
			if (Enabled != null) Enabled.Value = true;
			if (ShakeStrength != null) ShakeStrength.Value = 1f;
			if (HeadOffset != null) HeadOffset.Value = 0.05f;
			if (GViewDrop != null) GViewDrop.Value = 0.08f;
			if (Smoothing != null) Smoothing.Value = 8f;
			if (MaxShake != null) MaxShake.Value = 0.12f;
			if (RotationShakeEnabled != null) RotationShakeEnabled.Value = false;
			if (LaunchEffectsEnabled != null) LaunchEffectsEnabled.Value = true;
			if (LaunchStartG != null) LaunchStartG.Value = 2.5f;
			if (LaunchFullG != null) LaunchFullG.Value = 4.5f;
			if (LaunchShakeStrength != null) LaunchShakeStrength.Value = 1.2f;
			if (LaunchPushback != null) LaunchPushback.Value = 0.07f;
			if (LaunchDecay != null) LaunchDecay.Value = 1.6f;
			if (DebugLog != null) DebugLog.Value = false;
			if (ThirdPersonEffects != null) ThirdPersonEffects.Value = false;
			if (ThirdPersonBlackout != null) ThirdPersonBlackout.Value = true;
			if (ThirdPersonRedout != null) ThirdPersonRedout.Value = true;
			if (ShakeBaseFrequency != null) ShakeBaseFrequency.Value = 12f;
			if (ShakeMaxFrequency != null) ShakeMaxFrequency.Value = 34f;
			if (ShakeStartG != null) ShakeStartG.Value = 4f;
			if (ShakeFullG != null) ShakeFullG.Value = 9f;
			if (MaxShakeOffset != null) MaxShakeOffset.Value = 0.1f;
			if (RollTiltFactor != null) RollTiltFactor.Value = -0.6f;
			if (RollSwayAmount != null) RollSwayAmount.Value = 0.1f;
			if (RollHeadSwingEnabled != null) RollHeadSwingEnabled.Value = true;
			if (RollHeadSwingAmount != null) RollHeadSwingAmount.Value = 0.12f;
			if (RollHeadLiftAmount != null) RollHeadLiftAmount.Value = 0.06f;
			if (RollHeadSwingDamping != null) RollHeadSwingDamping.Value = 3f;
			if (GroundFxMinAgl != null) GroundFxMinAgl.Value = 2.5f;
			if (RollTiltSmooth != null) RollTiltSmooth.Value = 6f;
			if (RollTiltDamping != null) RollTiltDamping.Value = 1.2f;
			if (TiltOnlyWhileRolling != null) TiltOnlyWhileRolling.Value = true;
			if (YawViewGain != null) YawViewGain.Value = 1.2f;
			if (YawSwayAmount != null) YawSwayAmount.Value = 0.06f;
			if (YawDamping != null) YawDamping.Value = 2f;
			if (YawHeadInertia != null) YawHeadInertia.Value = 0.65f;
			if (YawHeadTilt != null) YawHeadTilt.Value = 1.5f;
			if (HeadAimPodEnabled != null) HeadAimPodEnabled.Value = true;
			if (HeadAimPodFollow != null) HeadAimPodFollow.Value = true;
			if (HeadAimPodFollowKey != null) HeadAimPodFollowKey.Value = "CapsLock";
			if (HmdHudEnabled != null) HmdHudEnabled.Value = true;
			if (HmdCrosshairSize != null) HmdCrosshairSize.Value = 16f;
			if (HmdDataEnabled != null) HmdDataEnabled.Value = true;
			if (HeadAimToggleKey != null) HeadAimToggleKey.Value = "Mouse2";
			if (HeadAimConeAngle != null) HeadAimConeAngle.Value = 25f;
			if (HeadAimLaserRange != null) HeadAimLaserRange.Value = 30000f;
			if (HandSwitchKey != null) HandSwitchKey.Value = "H";
			if (HandSwitchRight != null) HandSwitchRight.Value = true;
			if (HandSwitchDuration != null) HandSwitchDuration.Value = 0.8f;
			if (HandSwitchSmooth != null) HandSwitchSmooth.Value = true;
			if (HandSwitchHoldDelay != null) HandSwitchHoldDelay.Value = 0.35f;
			if (HandSyncEnabled != null) HandSyncEnabled.Value = true;
			HeadAimActive = true;
			if (BlackoutEnabled != null) BlackoutEnabled.Value = true;
			if (BlackoutStartG != null) BlackoutStartG.Value = 7f;
			if (BlackoutFullG != null) BlackoutFullG.Value = 10f;
			if (BlackoutAlpha != null) BlackoutAlpha.Value = 0.85f;
			if (BlackoutOcclusion != null) BlackoutOcclusion.Value = 0.9f;
			if (RedoutEnabled != null) RedoutEnabled.Value = true;
			if (RedoutStartG != null) RedoutStartG.Value = 2.5f;
			if (RedoutFullG != null) RedoutFullG.Value = 4.5f;
			if (RedoutAlpha != null) RedoutAlpha.Value = 0.75f;
			if (RedoutOcclusion != null) RedoutOcclusion.Value = 0.85f;
			if (OverlaySmoothing != null) OverlaySmoothing.Value = 6f;
			Instance?.Config.Save();
		});
	}

	private void Awake()
	{
		Instance = this;
		Enabled = Config.Bind<bool>("Effects", "Enabled", true, Desc("启用座舱过载抖动效果。", "启用座舱效果"));
		ThirdPersonEffects = Config.Bind<bool>("Effects", "ThirdPersonEffects", false, Desc("在第三人称/外部视角也启用座舱过载效果（默认只在第一人称）。", "第三人称座舱效果"));
		ThirdPersonBlackout = Config.Bind<bool>("Effects", "ThirdPersonBlackout", true, Desc("第三人称/外部视角也显示黑视（第一人称始终显示）。", "第三人称黑视"));
		ThirdPersonRedout = Config.Bind<bool>("Effects", "ThirdPersonRedout", true, Desc("第三人称/外部视角也显示红视（第一人称始终显示）。", "第三人称红视"));
		ShakeStrength = Config.Bind<float>("Effects", "ShakeStrength", 1f, Range(0f, 3f, "过载抖动强度（0-3）。", "过载抖动强度", step: "0.05"));
		HeadOffset = Config.Bind<float>("Effects", "HeadOffset", 0.05f, Range(0f, 0.3f, "过载时头部上下位移（米，0-0.3）。", "过载头部位移", "米", "0.01"));
		GViewDrop = Config.Bind<float>("Effects", "GViewDrop", 0.08f, Range(0f, 0.3f, "正过载时视角向下移动的距离（米）。", "过载视角下移", "米", "0.005"));
		Smoothing = Config.Bind<float>("Effects", "Smoothing", 8f, Range(1f, 30f, "平滑速度（1-30，越大越跟手）。", "平滑速度", step: "0.5"));
		MaxShake = Config.Bind<float>("Effects", "MaxShake", 0.12f, Range(0.01f, 0.5f, "最大抖动幅度（米，0.01-0.5）。", "最大抖动幅度", "米", "0.01"));
		RotationShakeEnabled = Config.Bind<bool>("Effects", "RotationShakeEnabled", false, Desc("旋转抖动（俯仰/偏航晃动），默认关闭只保留位置抖动。", "旋转抖动"));
		LaunchEffectsEnabled = Config.Bind<bool>("Effects", "LaunchEffectsEnabled", true, Desc("弹射/起飞加速时增加抖动和向后推背感。", "弹射推背效果"));
		LaunchStartG = Config.Bind<float>("Effects", "LaunchStartG", 2.5f, Range(1f, 8f, "前向加速度达到多少 G 开始弹射效果。", "弹射起始过载", "G", "0.1"));
		LaunchFullG = Config.Bind<float>("Effects", "LaunchFullG", 4.5f, Range(2f, 10f, "前向加速度达到多少 G 时弹射效果满幅。", "弹射满幅过载", "G", "0.1"));
		LaunchShakeStrength = Config.Bind<float>("Effects", "LaunchShakeStrength", 1.2f, Range(0f, 4f, "弹射抖动强度倍数。", "弹射抖动强度"));
		LaunchPushback = Config.Bind<float>("Effects", "LaunchPushback", 0.07f, Range(0f, 0.2f, "弹射时头部向后（推背）的最大位移（米）。", "弹射推背位移", "米", "0.005"));
		LaunchDecay = Config.Bind<float>("Effects", "LaunchDecay", 1.6f, Range(0.2f, 5f, "弹射效果衰减时间（秒）。", "弹射效果持续时间", "秒", "0.1"));
		DebugLog = Config.Bind<bool>("Effects", "DebugLog", false, Desc("调试日志：每秒输出当前视角类型和是否被识别为第一人称。", "调试日志"));
		ShakeBaseFrequency = Config.Bind<float>("Effects", "ShakeBaseFrequency", 12f, Range(4f, 30f, "低过载时的抖动频率（Hz）。", "抖动基础频率", "Hz", "0.5"));
		ShakeMaxFrequency = Config.Bind<float>("Effects", "ShakeMaxFrequency", 34f, Range(10f, 60f, "高过载时的抖动频率（Hz，正负过载都生效）。", "抖动最大频率", "Hz", "0.5"));
		ShakeStartG = Config.Bind<float>("Effects", "ShakeStartG", 4f, Range(1f, 10f, "开始出现抖动的过载（G，绝对值；低于它完全不抖）。", "抖动起始过载", "G", "0.5"));
		ShakeFullG = Config.Bind<float>("Effects", "ShakeFullG", 9f, Range(3f, 15f, "抖动达到最大幅度的过载（G，绝对值）。", "抖动满幅过载", "G", "0.5"));
		MaxShakeOffset = Config.Bind<float>("Effects", "MaxShakeOffset", 0.1f, Range(0.02f, 0.3f, "抖动位置偏移上限（米，防止把镜头甩出座舱）。", "抖动位移上限", "米", "0.01"));
		RollTiltFactor = Config.Bind<float>("Effects", "RollTiltFactor", -0.6f, Range(-1.5f, 1.5f, "滚转倾斜方向/幅度：负=反向补偿保持地平线更稳，正=同向倾斜；绝对值越大越明显。", "滚转倾斜系数", step: "0.05"));
		RollSwayAmount = Config.Bind<float>("Effects", "RollSwayAmount", 0.1f, Range(0f, 0.3f, "滚转时镜头向转弯一侧的横向移动（米）。", "滚转横向移动", "米", "0.01"));
		RollHeadSwingEnabled = Config.Bind<bool>("Effects", "RollHeadSwingEnabled", true, Desc("滚转时头部向滚转反方向甩出并抬高，像被惯性甩过去。", "滚转甩头效果"));
		RollHeadSwingAmount = Config.Bind<float>("Effects", "RollHeadSwingAmount", 0.12f, Range(0f, 0.3f, "滚转甩头的横向位移（米）。", "滚转甩头幅度", "米", "0.01"));
		RollHeadLiftAmount = Config.Bind<float>("Effects", "RollHeadLiftAmount", 0.06f, Range(0f, 0.2f, "滚转甩头时头部向上抬起的位移（米）。", "滚转抬头幅度", "米", "0.01"));
		RollHeadSwingDamping = Config.Bind<float>("Effects", "RollHeadSwingDamping", 3f, Range(0.5f, 12f, "滚转甩头的跟随/回正速度。", "滚转甩头平滑", "", "0.1"));
		GroundFxMinAgl = Config.Bind<float>("Effects", "GroundFxMinAgl", 2.5f, Range(0f, 10f, "离地低于该高度时屏蔽滚转/偏航/甩头等头部效果（航母甲板用）。", "地面效果屏蔽高度", "米", "0.5"));
		RollTiltSmooth = Config.Bind<float>("Effects", "RollTiltSmooth", 6f, Range(1f, 20f, "滚转倾斜跟随平滑速度。", "滚转倾斜平滑", step: "0.5"));
		RollTiltDamping = Config.Bind<float>("Effects", "RollTiltDamping", 1.2f, Range(0.2f, 10f, "滚转倾斜过渡速度：越小变化越慢（1.2 ≈ 1–2 秒过渡）。", "倾斜过渡速度", step: "0.1"));
		TiltOnlyWhileRolling = Config.Bind<bool>("Effects", "TiltOnlyWhileRolling", true, Desc("只在滚转时倾斜，过载/盘旋时头部保持水平。", "仅在滚转时倾斜"));
		YawViewGain = Config.Bind<float>("Effects", "YawViewGain", 1.2f, Range(0f, 4f, "偏航时镜头左右转动的幅度（越大越明显）。", "偏航视角转动", step: "0.1"));
		YawSwayAmount = Config.Bind<float>("Effects", "YawSwayAmount", 0.06f, Range(0f, 0.2f, "偏航时镜头左右移动的幅度（米）。", "偏航横向移动", "米", "0.01"));
		YawDamping = Config.Bind<float>("Effects", "YawDamping", 2f, Range(0.5f, 15f, "偏航视角移动的跟随/回正速度。", "偏航过渡速度", step: "0.5"));
		YawHeadInertia = Config.Bind<float>("Effects", "YawHeadInertia", 0.65f, Range(0f, 1f, "偏航时头部的惯性（越大越软、越有甩动和回弹）。", "偏航头部惯性", step: "0.05"));
		YawHeadTilt = Config.Bind<float>("Effects", "YawHeadTilt", 1.5f, Range(0f, 6f, "偏航时头部顺势倾斜的幅度（度）。", "偏航头部倾斜", "°", "0.1"));
		HeadAimPodEnabled = Config.Bind<bool>("HeadAim", "Enabled", true, Desc("头瞄：座舱视角下，如果飞机有瞄准吊舱，吊舱目标点跟着头部视线走。", "头瞄控制吊舱"));
		HeadAimPodFollow = Config.Bind<bool>("HeadAim", "PodFollow", true, Desc("吊舱目标点是否跟随头瞄（关闭后头瞄准星仍显示，但吊舱不动）。", "吊舱跟随头瞄"));
		HeadAimPodFollowKey = Config.Bind<string>("HeadAim", "PodFollowKey", "CapsLock", Desc("吊舱跟随开关按键（Unity KeyCode，默认 CapsLock 大小写切换键）。", "吊舱跟随开关按键"));
		HmdHudEnabled = Config.Bind<bool>("HeadAim", "HudEnabled", true, Desc("座舱第一人称显示头瞄准星和数据。", "头瞄准星"));
		HmdCrosshairSize = Config.Bind<float>("HeadAim", "CrosshairSize", 16f, Range(6f, 40f, "准星大小（像素）。", "准星大小", "px", "1"));
		HmdDataEnabled = Config.Bind<bool>("HeadAim", "ShowData", true, Desc("在准星下方显示速度/高度/过载/航向/吊舱距离。", "头瞄数据"));
		HeadAimToggleKey = Config.Bind<string>("HeadAim", "ToggleKey", "Mouse2", Desc("头瞄开关按键（Unity KeyCode 名称，默认 Mouse2 = 鼠标中键）。", "头瞄开关按键"));
		HeadAimLaserRange = Config.Bind<float>("HeadAim", "LaserRange", 30000f, Range(1000f, 50000f, "头瞄激光目标点最大距离（米）。", "头瞄激光距离", "米", "500"));
		HandSwitchKey = Config.Bind<string>("HandSwitch", "Key", "H", Desc("飞行中切换手部操纵杆的按键（Unity KeyCode，默认 H）。", "手部切换按键"));
		HandSwitchRight = Config.Bind<bool>("HandSwitch", "RightHand", true, Desc("切换哪只手：true=右手，false=左手。", "切换右手"));
		HandSwitchDuration = Config.Bind<float>("HandSwitch", "Duration", 0.8f, Range(0.2f, 2f, "手缓慢移动到新操纵杆的时间（秒）。", "手部移动时间", "s", "0.1"));
		HandSwitchSmooth = Config.Bind<bool>("HandSwitch", "Smooth", true, Desc("手部平滑移动；关闭后为瞬间切换。", "手部平滑移动"));
		HandSwitchHoldDelay = Config.Bind<float>("HandSwitch", "HoldDelay", 0.35f, Range(0.15f, 2f, "长按 H 多久后弹出目标选择面板（秒）。", "目标面板长按时间", "s", "0.05"));
		HandSyncEnabled = Config.Bind<bool>("HandSwitch", "SyncEnabled", true, Desc("联机时把换手动作广播给装了同版本插件的玩家（会发送隐藏聊天消息）。", "联机手部同步"));
		HeadAimConeAngle = Config.Bind<float>("HeadAim", "ConeAngle", 25f, Range(0f, 90f, "头瞄盲区半径（相对机头方向）：在这个圆内不显示头瞄准星、吊舱不跟随；圆外才生效。", "头瞄盲区半径", "°", "1"));

		BlackoutEnabled = Config.Bind<bool>("G-Effects", "BlackoutEnabled", true, Desc("正过载黑视（视野四周变黑）。", "启用黑视"));
		BlackoutStartG = Config.Bind<float>("G-Effects", "BlackoutStartG", 7f, Range(3f, 12f, "开始黑视的过载（G）。", "黑视起始过载", "G", "0.5"));
		BlackoutFullG = Config.Bind<float>("G-Effects", "BlackoutFullG", 10f, Range(4f, 15f, "完全黑视的过载（G）。", "黑视完全过载", "G", "0.5"));
		BlackoutAlpha = Config.Bind<float>("G-Effects", "BlackoutAlpha", 0.85f, Range(0f, 1f, "黑视最大暗度（0-1）。", "黑视最大暗度", step: "0.05"));
		BlackoutOcclusion = Config.Bind<float>("G-Effects", "BlackoutOcclusion", 0.9f, Range(0f, 1f, "完全黑视时中心额外遮挡（0-1，1=几乎全黑）。", "黑视完全遮挡", step: "0.05"));
		RedoutEnabled = Config.Bind<bool>("G-Effects", "RedoutEnabled", true, Desc("负过载红视（视野四周变红）。", "启用红视"));
		RedoutStartG = Config.Bind<float>("G-Effects", "RedoutStartG", 2.5f, Range(1f, 8f, "开始红视的负过载（G，取正值）。", "红视起始过载", "G", "0.5"));
		RedoutFullG = Config.Bind<float>("G-Effects", "RedoutFullG", 4.5f, Range(2f, 10f, "完全红视的负过载（G）。", "红视完全过载", "G", "0.5"));
		RedoutAlpha = Config.Bind<float>("G-Effects", "RedoutAlpha", 0.75f, Range(0f, 1f, "红视最大浓度（0-1）。", "红视最大浓度", step: "0.05"));
		RedoutOcclusion = Config.Bind<float>("G-Effects", "RedoutOcclusion", 0.85f, Range(0f, 1f, "完全红视时中心额外遮挡（0-1）。", "红视完全遮挡", step: "0.05"));
		OverlaySmoothing = Config.Bind<float>("G-Effects", "OverlaySmoothing", 6f, Range(1f, 15f, "黑视/红视渐隐渐显速度（1-15）。", "黑红视渐变速度", step: "0.5"));

		ConfigEntry<bool> podKeyMigration = Config.Bind<bool>("Internal", "PodFollowKeyMigration", false, "内部迁移标记，请勿修改。");
		if (!podKeyMigration.Value)
		{
			HeadAimPodFollowKey.Value = "CapsLock";
			podKeyMigration.Value = true;
			Config.Save();
		}
		ConfigEntry<bool> smoothMigration = Config.Bind<bool>("Internal", "SmoothOffMigration", false, "内部迁移标记，请勿修改。");
		if (!smoothMigration.Value)
		{
			HandSwitchSmooth.Value = true;
			smoothMigration.Value = true;
			Config.Save();
		}
		ConfigEntry<bool> smoothOnMigration = Config.Bind<bool>("Internal", "SmoothOnMigration", false, "内部迁移标记，请勿修改。");
		if (!smoothOnMigration.Value)
		{
			HandSwitchSmooth.Value = true;
			smoothOnMigration.Value = true;
			Config.Save();
		}
		_blackoutTexture = MakeVignetteTexture(new Color(0f, 0f, 0f, 1f));
		_redoutTexture = MakeVignetteTexture(new Color(0.72f, 0f, 0f, 1f));
		_solidTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
		_solidTexture.SetPixel(0, 0, Color.white);
		_solidTexture.Apply();

		_harmony = new Harmony("local.sp2.cockpitfx");
		_harmony.PatchAll();
		Camera.onPreCull += CockpitCameraFxPatch.OnPreCull;
		Camera.onPreCull += OnHeadAimPreCull;
		Camera.onPostRender += CockpitCameraFxPatch.OnPostRender;
		RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
		RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
		Logger.LogInfo("SP2 Cockpit FX 1.28.3 已加载（Gravy Mod Menu：座舱效果）。");
	}

	private static Texture2D MakeVignetteTexture(Color color)
	{
		const int size = 256;
		Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
		Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
		float radius = center.magnitude;
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				float d = Vector2.Distance(new Vector2(x, y), center) / radius;
				float a = Mathf.Clamp01((d - 0.06f) / 0.42f);
				a = Mathf.Pow(a, 1.25f);
				texture.SetPixel(x, y, new Color(color.r, color.g, color.b, a));
			}
		}
		texture.wrapMode = TextureWrapMode.Clamp;
		texture.Apply();
		return texture;
	}

	private void OnHeadAimPreCull(Camera camera)
	{
		HeadAimPodPatch.Apply();
	}

	private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
	{
		CockpitCameraFxPatch.OnPreCull(camera);
	}

	private void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
	{
		CockpitCameraFxPatch.OnPostRender(camera);
	}

	private void Update()
	{
		try
		{
			if (HeadAimToggleKey != null)
			{
				string toggleText = HeadAimToggleKey.Value ?? "";
				if (toggleText != _headAimKeyText)
				{
					_headAimKeyText = toggleText;
					_headAimKey = KeyCode.Mouse2;
					if (!string.IsNullOrEmpty(toggleText))
					{
						if (Enum.TryParse<KeyCode>(toggleText.Trim(), ignoreCase: true, out KeyCode parsed))
						{
							_headAimKey = parsed;
						}
					}
				}
				if (Input.GetKeyDown(_headAimKey))
				{
					HeadAimActive = !HeadAimActive;
					ShowNotice(HeadAimActive ? "头瞄：开" : "头瞄：关");
					Logger.LogInfo(HeadAimActive ? "头瞄：开" : "头瞄：关");
				}
			}
			if (HeadAimPodFollowKey != null && HeadAimPodFollow != null)
			{
				string followText = HeadAimPodFollowKey.Value ?? "";
				if (followText != _podFollowKeyText)
				{
					_podFollowKeyText = followText;
					_podFollowKey = KeyCode.CapsLock;
					if (!string.IsNullOrEmpty(followText))
					{
						if (Enum.TryParse<KeyCode>(followText.Trim(), ignoreCase: true, out KeyCode parsedFollow))
						{
							_podFollowKey = parsedFollow;
						}
					}
				}
				if (Input.GetKeyDown(_podFollowKey))
				{
					HeadAimPodFollow.Value = !HeadAimPodFollow.Value;
					Config.Save();
					ShowNotice(HeadAimPodFollow.Value ? "吊舱跟随：开" : "吊舱跟随：关");
					Logger.LogInfo(HeadAimPodFollow.Value ? "吊舱跟随：开" : "吊舱跟随：关");
				}
			}
			if (HandSwitchKey != null)
			{
				string handText = HandSwitchKey.Value ?? "";
				if (handText != _handSwitchKeyText)
				{
					_handSwitchKeyText = handText;
					_handSwitchKey = KeyCode.H;
					if (!string.IsNullOrEmpty(handText))
					{
						if (Enum.TryParse<KeyCode>(handText.Trim(), ignoreCase: true, out KeyCode handParsed))
						{
							_handSwitchKey = handParsed;
						}
					}
				}
				CockpitHandSwitch.Tick();
				bool handRight = HandSwitchRight == null || HandSwitchRight.Value;
				float holdDelay = HandSwitchHoldDelay != null ? Mathf.Clamp(HandSwitchHoldDelay.Value, 0.15f, 2f) : 0.35f;
				if (Input.GetKeyDown(_handSwitchKey))
				{
					_handHoldStart = Time.unscaledTime;
					_handPanelOpen = false;
					_handPanelTargets = null;
				}
				if (Input.GetKey(_handSwitchKey))
				{
					if (!_handPanelOpen && Time.unscaledTime - _handHoldStart >= holdDelay)
					{
						_handPanelTargets = CockpitHandSwitch.GetTargets(handRight);
						if (_handPanelTargets != null && _handPanelTargets.Count > 0)
						{
							_handPanelOpen = true;
							_handPanelIndex = CockpitHandSwitch.GetCurrentIndex(handRight, _handPanelTargets);
						}
					}
					if (_handPanelOpen && _handPanelTargets != null && _handPanelTargets.Count > 0)
					{
						float scroll = Input.mouseScrollDelta.y;
						if (scroll > 0.01f) _handPanelIndex--;
						else if (scroll < -0.01f) _handPanelIndex++;
						_handPanelIndex = ((_handPanelIndex % _handPanelTargets.Count) + _handPanelTargets.Count) % _handPanelTargets.Count;
					}
				}
				if (Input.GetKeyUp(_handSwitchKey))
				{
					if (_handPanelOpen)
					{
						CockpitHandSwitch.SwitchToIndex(_handPanelIndex, handRight);
						NetworkHandSync.Send(handRight, _handPanelIndex);
						_handPanelOpen = false;
						_handPanelTargets = null;
					}
					else if (Time.unscaledTime - _handHoldStart < holdDelay)
					{
						List<PartData> targets = CockpitHandSwitch.GetTargets(handRight);
						if (targets != null && targets.Count > 1)
						{
							int nextIndex = (CockpitHandSwitch.GetCurrentIndex(handRight, targets) + 1) % targets.Count;
							CockpitHandSwitch.SwitchToIndex(nextIndex, handRight);
							NetworkHandSync.Send(handRight, nextIndex);
						}
						else
						{
							CockpitHandSwitch.Switch(handRight);
						}
					}
				}
			}
		}
		catch
		{
		}
	}

	internal static void ShowNotice(string text)
	{
		_headAimNotice = text;
		_headAimNoticeUntilStatic = Time.unscaledTime + 1.5f;
	}

	private void DrawHandPanel()
	{
		try
		{
			if (!_handPanelOpen || _handPanelTargets == null || _handPanelTargets.Count == 0)
			{
				return;
			}
			float width = Mathf.Min(440f, Screen.width * 0.36f);
			float lineHeight = Mathf.Max(24f, Screen.height / 45f);
			float x = Screen.width - width - 40f;
			float y = Screen.height * 0.22f;
			float height = 48f + lineHeight * _handPanelTargets.Count;
			Rect box = new Rect(x, y, width, height);
			GUI.color = new Color(0f, 0f, 0f, 0.72f);
			GUI.DrawTexture(box, _solidTexture);
			GUI.color = Color.white;
			GUIStyle title = new GUIStyle(GUI.skin.label);
			title.fontSize = Mathf.RoundToInt(lineHeight * 0.62f);
			title.alignment = TextAnchor.MiddleCenter;
			title.normal.textColor = new Color(0.6f, 1f, 0.8f);
			GUI.Label(new Rect(box.x, box.y + 6f, box.width, lineHeight), "滚轮选择目标，松开 " + (HandSwitchKey != null ? HandSwitchKey.Value : "H") + " 应用", title);
			GUIStyle row = new GUIStyle(GUI.skin.label);
			row.fontSize = Mathf.RoundToInt(lineHeight * 0.55f);
			row.alignment = TextAnchor.MiddleLeft;
			for (int i = 0; i < _handPanelTargets.Count; i++)
			{
				PartData part = _handPanelTargets[i];
				string name = (part != null && part.PartType != null) ? (part.PartType.Name + " #" + part.Id) : ("目标 " + (i + 1));
				row.normal.textColor = (i == _handPanelIndex) ? new Color(1f, 0.85f, 0.2f) : new Color(0.85f, 0.9f, 0.9f);
				string prefix = (i == _handPanelIndex) ? "▶  " : "    ";
				GUI.Label(new Rect(box.x + 16f, box.y + 40f + i * lineHeight, box.width - 32f, lineHeight), prefix + name, row);
			}
		}
		catch
		{
		}
	}

	private void OnGUI()
	{
		if (Event.current == null || Event.current.type != EventType.Repaint)
		{
			return;
		}
		DrawHandPanel();
		if (!CockpitCameraFxPatch.EffectsActive)
		{
			return;
		}
		float black = CockpitCameraFxPatch.CurrentBlackout;
		if (black > 0.001f && _blackoutTexture != null)
		{
			GUI.color = new Color(1f, 1f, 1f, black);
			GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _blackoutTexture, ScaleMode.StretchToFill, true);
		}
		if (black > 0.001f && _solidTexture != null && BlackoutOcclusion != null)
		{
			GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(black * BlackoutOcclusion.Value));
			GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _solidTexture, ScaleMode.StretchToFill, true);
		}
		float red = CockpitCameraFxPatch.CurrentRedout;
		if (red > 0.001f && _redoutTexture != null)
		{
			GUI.color = new Color(1f, 1f, 1f, red);
			GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _redoutTexture, ScaleMode.StretchToFill, true);
		}
		if (red > 0.001f && _solidTexture != null && RedoutOcclusion != null)
		{
			GUI.color = new Color(0.55f, 0f, 0f, Mathf.Clamp01(red * RedoutOcclusion.Value));
			GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _solidTexture, ScaleMode.StretchToFill, true);
		}
		GUI.color = Color.white;
		DrawHmd();
	}

	private static bool IsHeadOutsideBlindZone()
	{
		try
		{
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			AircraftScript craft = ((local != null) ? local.Aircraft : null);
			CameraManagerScript manager = CameraManagerScript.Instance;
			if (craft == null || craft.MainCockpit == null || manager == null || manager.CameraTransform == null)
			{
				return false;
			}
			float blind = (HeadAimConeAngle != null) ? Mathf.Clamp(HeadAimConeAngle.Value, 0f, 90f) : 25f;
			float angle = Vector3.Angle(craft.MainCockpit.transform.forward, manager.CameraTransform.forward);
			return angle > blind;
		}
		catch
		{
			return false;
		}
	}

	private void DrawHmd()
	{
		try
		{
			if (_hmdStyle == null)
			{
				_hmdStyle = new GUIStyle(GUI.skin.label);
				_hmdStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(Screen.height / 72f));
				_hmdStyle.alignment = TextAnchor.UpperCenter;
				_hmdStyle.normal.textColor = new Color(0.3f, 1f, 0.5f, 0.95f);
			}
			if (!string.IsNullOrEmpty(_headAimNotice) && Time.unscaledTime < _headAimNoticeUntilStatic && CockpitCameraFxPatch.IsFirstPersonView)
			{
				GUI.Label(new Rect(0f, Screen.height * 0.28f, Screen.width, 40f), _headAimNotice, _hmdStyle);
			}
			if (!HeadAimActive || HmdHudEnabled == null || !HmdHudEnabled.Value || !CockpitCameraFxPatch.IsFirstPersonView)
			{
				return;
			}
			// 机头中心圆内为“不显示区”，只看圆外显示准星和数据。
			if (!IsHeadOutsideBlindZone())
			{
				return;
			}
			if (_hmdStyle == null)
			{
				_hmdStyle = new GUIStyle(GUI.skin.label);
				_hmdStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(Screen.height / 72f));
				_hmdStyle.alignment = TextAnchor.UpperCenter;
				_hmdStyle.normal.textColor = new Color(0.3f, 1f, 0.5f, 0.95f);
			}
			float cx = Screen.width * 0.5f;
			float cy = Screen.height * 0.5f;
			float scale = Mathf.Max(0.75f, Screen.height / 1080f);
			float size = HmdCrosshairSize.Value * scale;
			float gap = size * 0.35f;
			float thick = Mathf.Max(1f, 2f * scale);
			Color green = new Color(0.3f, 1f, 0.5f, 0.9f);
			GUI.color = green;
			GUI.DrawTexture(new Rect(cx - gap - size, cy - thick * 0.5f, size, thick), _solidTexture);
			GUI.DrawTexture(new Rect(cx + gap, cy - thick * 0.5f, size, thick), _solidTexture);
			GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy - gap - size, thick, size), _solidTexture);
			GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy + gap, thick, size), _solidTexture);
			GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy - thick * 0.5f, thick, thick), _solidTexture);
			GUI.color = Color.white;
			if (HmdDataEnabled == null || !HmdDataEnabled.Value)
			{
				return;
			}
			FlightSceneScript scene = FlightSceneScript.Instance;
			FlightScenePlayer local = ((scene != null) ? scene.LocalPlayer : null);
			AircraftScript craft = ((local != null) ? local.Aircraft : null);
			if (craft == null || craft.MainCockpit == null || craft.MainCockpit.Body == null || craft.MainCockpit.Body.RigidBody == null)
			{
				return;
			}
			IRigidBody rigidBody = craft.MainCockpit.Body.RigidBody;
			float speed = rigidBody.velocity.magnitude * 3.6f;
			float altitude = craft.MainCockpit.transform.position.y + GameWorld.Instance.FloatingOriginOffset.y;
			float heading = craft.MainCockpit.transform.eulerAngles.y;
			string podText = "POD --";
			TargetingPodScript pod = craft.TargetingPod;
			if (pod != null && pod.Target != null)
			{
				if (pod.Target.IsActive)
				{
					float distance = Vector3.Distance(craft.MainCockpit.transform.position, pod.Target.Position);
					podText = "POD " + distance.ToString("0.0") + " km".Replace("0.0", "0.0");
					podText = "POD " + (distance / 1000f).ToString("0.00") + " km";
				}
				else
				{
					podText = "POD NO TGT";
				}
			}
			string line1 = "SPD " + speed.ToString("0") + " km/h    ALT " + altitude.ToString("0") + " m";
			string line2 = "HDG " + heading.ToString("0") + "°    G " + CockpitCameraFxPatch.CurrentLoad.ToString("0.0");
			string line3 = podText;
			Rect rect = new Rect(cx - 220f * scale, cy + gap + size + 6f * scale, 440f * scale, 80f * scale);
			GUI.Label(rect, line1 + "\n" + line2 + "\n" + line3, _hmdStyle);
		}
		catch
		{
		}
	}

	private void OnDestroy()
	{
		Camera.onPreCull -= CockpitCameraFxPatch.OnPreCull;
		Camera.onPreCull -= OnHeadAimPreCull;
		Camera.onPostRender -= CockpitCameraFxPatch.OnPostRender;
		RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
		RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
		_harmony?.UnpatchSelf();
	}
}

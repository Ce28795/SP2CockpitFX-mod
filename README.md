# SP2 Cockpit FX

![version](https://img.shields.io/badge/version-1.28.3-2ea44f)
![platform](https://img.shields.io/badge/SimplePlanes%202-Steam-blue)
![license](https://img.shields.io/badge/license-MIT-green)

SimplePlanes 2 第一人称座舱真实感插件 / First-person cockpit immersion mod for SimplePlanes 2.

- 游戏 / Game: SimplePlanes 2 (Steam appid 2840470)
- BepInEx: 5.4.23.x x64
- 版本 / Version: 1.28.3
- GUID: `local.sp2.cockpitfx`

## 功能 / Features

### 中文
- 过载抖动：按真实法向过载产生镜头抖动
- 黑视 / 红视：正过载黑视、负过载红视，第三人称可单独开关
- 滚转倾斜 + 横向移动 + 滚转甩头/惯性抬头
- 偏航惯性：头部滞后、回弹、顺势倾斜
- 过载视角下移（垂直位移）
- 弹射推背：前向加速度触发抖动 + 头部后压
- 头瞄 HMD：准星、吊舱跟随、30 km 激光、盲区圆、速度/高度/航向/G/吊舱距离
- 手部操纵杆切换：短按 H 切下一个 IK 目标；长按 H 滚轮选择
- 联机手部同步（可关闭）
- 全部效果可在 Gravy Mod Menu → 座舱效果 中实时调节

### English
- G-force camera shake driven by real normal G-load
- Blackout / redout with separate third-person toggles
- Roll tilt, lateral sway and roll head swing (inertia lift)
- Yaw head inertia: lag, overshoot and natural lean
- Vertical G view drop
- Catapult / takeoff pushback: forward-acceleration shake + head pushed back
- Helmet-mounted display: crosshair, pod follow, 30 km laser, blind zone, speed/altitude/heading/G/pod range
- Cockpit hand switching: tap **H** for next IK target, hold **H** and scroll to select
- Optional multiplayer hand sync
- Every effect configurable in Gravy Mod Menu → Cockpit FX

## 按键 / Controls

| Key | Action |
|---|---|
| Mouse2 | 头瞄开关 / Head-aim toggle |
| CapsLock | 吊舱跟随开关 / Pod follow toggle |
| H | 手部切换（短按/长按）/ Hand switch (tap/hold) |
| Home | 重置滚转倾斜 / Reset roll tilt |

## 编译 / Build

需要 / Requirements:
- SimplePlanes 2 + BepInEx 5 x64 installed
- Roslyn `csc.exe` and netstandard2.1 reference assemblies

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GameDir "D:\Steam\steamapps\common\SimplePlanes 2" -CscPath "C:\path\to\csc.exe" -NetStandardRefDir "C:\path\to\netstandard2.1"
```

输出 / Output: `SP2CockpitFX.dll`，并复制到 `BepInEx\plugins\SP2CockpitFX\`。

## 安装 / Install

使用 Release 中的 `SP2CockpitFX-安装器.exe`（内置 BepInEx 5.4.23.6 与插件 DLL），或手动把 `SP2CockpitFX.dll` 放到：

```
BepInEx\plugins\SP2CockpitFX\SP2CockpitFX.dll
```

## 配置 / Config

`BepInEx\config\local.sp2.cockpitfx.cfg`，或在游戏内 Gravy Mod Menu → 座舱效果 调整。

## 说明 / Notes

- 头瞄需要飞机有瞄准吊舱。
- 手部切换需要座舱有 IKSeat，操纵杆部件有 IKTarget。
- 联机手部同步通过隐藏聊天消息广播，其他玩家需安装同版本插件；可在设置中关闭。
- 本项目为个人自制插件，与 Jundroo 官方无关。

## License

未指定许可证；如需开源发布请自行添加 LICENSE。

# Radio direction finder（vatSys 测向显示 / RX List）

[![English](https://img.shields.io/badge/lang-English-blue)](readme.en.md)

有人发话时在对应航空器处画圈，并把这些频率整理成一个 `RX List` 窗口：**单人发话白色圆圈，多机组冲麦全部变红**，一眼看出在说话的是谁。

* 目标框架：.NET Framework 4.7.2（与 vatSys 0.4.9305 一致，x86）
* 依赖：`lib\0Harmony.dll`（编译时引用，随产物分发，必须与插件 DLL 同目录）
* 无需 NuGet、无需 .NET Framework 目标包，全程离线编译
* 插件只有一个开关（Tools 菜单里的 `RDF`），**不写配置文件、不写日志**

## 显示规则

| 情况 | 显示 |
|---|---|
| 1 个机组发话 | 该机组位置画**白色**圆圈，半径 20 像素，线宽 1 像素 |
| 多个机组同时发话（冲麦） | 所有发话机组都画**红色**圆圈 |
| 机组停话 | 圆圈立即消失 |
| 只有飞行计划推算位置、没有雷达航迹 | 不画 |

圆圈**每帧都画在飞机当前位置**上，跟着飞机走；新一次发话绝不会留上一次按键的位置。

## RX List 窗口

`Windows ▸ RX List`。窗口宽度固定 220 像素，高度随内容变化。

```
                    RX List  —  ✕
────────────────────────────────
Selected: CCA174              T
─────────────────────────────
EGLL_DEL:   --
EGLL_3_GND: BAW12 ,  DLH766
EGLL_N_TWR: CCA174 ,  CES123
            EZY100
```

| 元素 | 行为 |
|---|---|
| 频率列表 | VSCS 里**打开了 RX 或 TX** 的频率各占一行，顺序与 VSCS 一致 |
| 呼号 | 该频率**最后一次**听到的机组；首个跟在冒号后，并排放不下才换行，并排时用 `,` 隔开 |
| 黄色呼号 | **正在**发话；发话结束只变色，呼号留在行上 |
| `--` | 该频率从没听到过发话 |
| 悬停 | 弹出浮动频率值，**跟随鼠标** |
| `Selected:` | 雷达屏上选中的航空器呼号；无选中时显示 `--` |
| `T` 按钮 | 切换"保持在 vatSys 窗口之上"，默认**关**；仅用颜色区分状态 |
| 标题栏 | 最小化 + 关闭按钮；窗口尺寸不可拖动调整 |

空状态提示（字号与频率一致，占一行）：

| 情况 | 提示 |
|---|---|
| VSCS 里没有频率 | `NO FREQ IN VSCS` |
| 有频率但都没打开 RX/TX | `NO RX/TX SWITCHED` |
| 读取失败 | `VSCS READ FAILED: <原因>` |

## 菜单

```
Tools   ▸ RDF          绘制总开关（勾选状态即时生效，仅本次运行）
Windows ▸ RX List      打开频率窗口
```

## 数据来源与实现依据（真源码）

* **发话数据**：vatSys 内置 AFV 客户端把"某发射台收到哪些呼号"写进
  `VSCSFrequency.ReceivingCallsigns`（`AFV.cs:503-517`）；vatSys 在这些列表变化时**不发事件**，只能轮询，
  间隔 100 ms；
* **`AFV.cs:508-516` 会用空数组覆盖 `ReceivingCallsigns`**——vatSys 自己不保留"刚才谁说过话"，所以
  "发话完毕保留呼号"必须由插件在内存里锁存（`FrequencyBoard.Row`），只有颜色跟着 `VSCSFrequency.Receiving` 走；
* **选中航空器**：`MMI.SelectedTrack` 是 public static（`MMI.cs:850`），`Track.GetFDR(bool)` 与
  `Track.GetLocation()` 也是 public，所以这一项**不需要反射**；
* **窗口字体**：`MMI.eurofont_winsml`（`MMI.cs:311`）＝ `Terminus (TTF) 16px Bold`；`BaseForm` 已在构造函数里
  设好背景、边框、标题与按钮颜色，插件不再自配色；
* **窗口类型**：继承 `vatsys.BaseForm`，用 `Show(main)` + `MMI.EnsureWindowVisible` 显示，与 vatSys 自己的
  工具窗口一致。

## 绘制实现

vatSys 插件 API 没有绘图接口，因此用 Harmony 给
`vatsys.ASDControlDX.PaintASDTracks` 与 `PaintTracksLabels` 挂后置补丁：这两个方法在 `Render()` 的
`BeginDraw/EndDraw` 之间、航迹与标牌绘制之后被调用。补丁里取出 Direct2D `DeviceContext1`，把变换设成雷达屏
中心平移，用 `DrawEllipse` 画完后恢复原变换与抗锯齿设置。坐标由控件自身的 `ConvertLLToScreen` 给出，所以
缩放、平移、旋转、多雷达屏都自动正确。

所有内部成员按名字反射解析，解析失败只关闭对应功能，不影响 vatSys 运行。

## 关于窗口"掉到主窗口下面"

vatSys 的窗口都是 WinForms 顶层窗口，纯看 z 序。三条经验（来自同类插件的实践）：

* **不设 `Owner`**：被拥有的窗口在 z 序里被绑在 owner 的窗口链上，vatSys 每次重排自己的窗口就会把它压到
  主窗口**及其子窗口**下面；
* 不设 owner 的情况下，"抬升"才有意义——`SetWindowPos(HWND_TOP)` 只能在所属的那条链里往上抬；
* 也不用 `TopMost`：那会盖住桌面上所有其它程序，而不只是盖住 vatSys。

所以插件让窗口保持普通顶层窗口，另有一个 200 ms 的轮询：沿 z 序往上找，一旦发现有**同进程**的窗口压在它
上面，就把它挪回普通 z 序段最前（`SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE`，不激活、不抢焦点）。
`T` 按钮就是开关这个轮询。

## 构建与安装

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"

# 自测：默认 97 项
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"
# 额外真实构造一次窗口（102 项）
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -SkipBuild -Form -VatSysExe "<vatSys>\bin\vatSys.exe"
```

产物在 `dist\`，整个目录就是要分发的插件目录：`Radio direction finder.dll`、`.pdb`、`0Harmony.dll`。

`build.ps1` 参数：

| 参数 | 说明 |
|---|---|
| `-VatSysExe` | 必填，指向要针对编译的 `vatSys.exe` |
| `-Configuration` | `Release`（默认）/ `Debug` |
| `-CompilerPath` | 指定 `csc.exe`；默认自动查找（先 `vswhere`，再扫各磁盘 Visual Studio，最后退回 .NET Framework 自带编译器） |
| `-Clean` | 编译前删除 `dist\` |

只在有 Roslyn 时才使用 `/langversion:7.3` 与 `/pathmap`，退回 .NET Framework 编译器时自动跳过。

## 已知行为（不是缺陷）

* 圆圈只在**带监视位置**的航迹上绘制；只有飞行计划推算位置的呼号不画；
* `RX List` 的高度随条目变化，宽度固定 220 像素，因此**拖动窗口边缘不会改变尺寸**（Windows 边框也不可拖）；
* 加频率时不会闪滚动条：面板关闭了 `AutoScroll`，布局在 `SuspendLayout/ResumeLayout` 内完成，且先定窗口
  尺寸再摆放条目；
* 插件在 vatSys 启动早期加载，此时 `Audio.VSCSFrequencies` 可能还是空的（频率由 AFV 异步取回），窗口每
  100 ms 重新读取，频率到齐后自动出现，不需要重开窗口。

## 目录

| 路径 | 内容 |
|---|---|
| `src\` | 源码：`RdfPlugin.cs`、`RdfRenderer.cs`、`RdfWindow.cs`、`RowView.cs`、`LineLabel.cs`、`FrequencyBoard.cs`、`FrequencyFormat.cs`、`VscsBridge.cs`、`VatSysBridge.cs`、`TransmissionTracker.cs`、`MainWindow.cs`、`MenuIntegration.cs`、`PluginInfo.cs`、`AssemblyResolver.cs`、`AssemblyInfo.cs` |
| `lib\` | `0Harmony.dll`（不入库） |
| `selftest\` | 自测：`run.ps1` 与 `SelfTest.cs`，两者放在一起；测试产物编译到系统临时目录，不写进仓库 |
| `dist\` | 构建产物（不入库） |
| `build.ps1` | 离线编译脚本 |

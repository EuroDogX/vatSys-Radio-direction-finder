# Radio direction finder

有人发话时在对应航空器处画圈，并把这些频率整理成一个 `RX List` 窗口：**单人发话白色圆圈，多机组冲麦全部变红**，一眼看出在说话的是谁。

[English](README.md) | 中文

![license](https://img.shields.io/badge/license-GPL--3.0-blue)
![platform](https://img.shields.io/badge/platform-vatSys-informational)
![.NET](https://img.shields.io/badge/.NET_Framework-4.7.2-informational)

RDF 是给管制员守语音频率用的 vatSys 插件。它读取内置 AFV 客户端为 VSCS 频率上报的数据，直接在雷达屏自己的绘制流程里画指示，因此不需要插件绘图接口。插件不写配置文件、不写日志；只有飞行计划推算位置的航空器不画，HF 关闭静噪时也不提供测向。

## 功能特性

- **白色圆圈**：单人发话时画在其位置上，半径 20 像素、线宽 1 像素，每帧按当前位置重算；多机组同时发话时全部变**红**。
- **`RX List` 窗口**：VSCS 里打开了 RX 或 TX 的频率各占一行，保留最近听到的呼号，正在发话的呼号显示为黄色。
- **悬停读数**：鼠标停在 ATC 名称上显示该频率数值，停在选中的呼号上显示飞行员 VATSIM RealName。
- **可选的 `!` 标签项**：最近发过话的机组显示白色 `!`，只在当前标牌定义包含 `RDF` 类型条目时出现。
- **两个菜单项**：`Tools ▸ RDF` 控制绘制，`Windows ▸ RX List` 打开窗口。
- **无需配置**：没有设置文件、没有设置窗口、没有日志。

## 环境要求

| 项目 | 要求 |
|---|---|
| 目标框架 | .NET Framework 4.7.2（与 vatSys 0.4.9305 一致，x86） |
| vatSys | 0.4.9305，x86；`VatSysBridge.cs` 记录的支持版本为 `0.4.9305.35667` |
| 依赖 | `lib\0Harmony.dll`（Harmony 2.3.x），编译时引用，随插件放在同一目录分发 |
| 编译 | 无需 NuGet、无需 .NET Framework 目标包，全程离线编译 |

## 安装

把 `dist\` 整个目录复制到某个 profile 的插件目录下，`Radio direction finder.dll` 与 `0Harmony.dll` 必须在同一目录：

```text
%USERPROFILE%\Documents\vatSys Files\Profiles\<profile>\Plugins\Radio direction finder\
├── Radio direction finder.dll
├── Radio direction finder.pdb   （可选）
└── 0Harmony.dll
```

vatSys 运行中 DLL 会被占用：先关闭 vatSys，或把旧文件改名成 `.old` 再复制。

## 使用

### 雷达屏显示

某频率在 VSCS 里打开了 RX，且有人在该频率上发话时，对应航空器处会画圈：

| 情况 | 显示 |
|---|---|
| 1 个机组发话 | 该机组位置画**白色**圆圈，半径 20 像素，线宽 1 像素 |
| 多个机组同时发话（冲麦） | 所有发话机组都画**红色**圆圈 |
| 机组停话 | 圆圈立即消失 |
| 只有飞行计划推算位置、没有监视航迹 | 不画 |

圆圈**每帧都按飞机当前位置重算**，跟着飞机走；新一次发话绝不会留在上一次按键的位置。

### RX List 窗口

`Windows ▸ RX List`。宽度固定 220 像素，高度随内容增减。

```text
                    RX List  —  ✕
────────────────────────────────
SELECTED: CCA174              T
─────────────────────────────
EGLL_DEL:   --
EGLL_3_GND: BAW12 ,  DLH766
EGLL_N_TWR: CCA174 ,  CES123
            EZY100
```

| 元素 | 行为 |
|---|---|
| 频率列表 | VSCS 里**打开了 RX 或 TX** 的频率各占一行，顺序与 VSCS 一致；关掉的频率不显示 |
| 呼号 | 该频率**最近一次**听到的机组。首个紧跟冒号（不加空格），并排放不下才换行，同行之间用 `,` 隔开 |
| 黄色呼号 | **正在**发话。发话结束只取消高亮，呼号仍留在行上 |
| `--` | 该频率从没听到过发话 |
| 悬停 ATC 名称 | **只有冒号左边那几个字符**才弹出该频率数值，跟随鼠标；冒号和呼号上不弹 |
| `SELECTED:` | 雷达屏上选中的航空器呼号；无选中时显示 `--`。**断开 VATSIM 连接后立即清空** |
| 悬停呼号 | **只有 `SELECTED:` 后面那几个字符**才弹出飞行员名字（VATSIM 的 RealName），跟随鼠标；`SELECTED:` 字样和右侧空白上不弹 |
| `T` 按钮 | 切换“保持在 vatSys 窗口之上”，默认**关**；仅用颜色区分状态 |
| 标题栏 | 最小化 + 关闭按钮；尺寸不可拖动调整 |

两个悬停提示都按**文字实际宽度**判定响应范围（`TextRenderer` 度量，不含内边距），不是按预留列宽，所以短名字右边不会留下空的触发区。

空状态提示（与频率同一字号，占一行、上下居中）：

| 情况 | 提示 |
|---|---|
| VSCS 里一个频率都没有 | `VSCS NO FREQ` |
| 有频率但都没打开 RX/TX | `NO RX/TX SWITCHED` |
| 读不到 VSCS | `VSCS NO DATA` |

### 菜单

```text
Tools   ▸ RDF        绘制总开关（勾选即时生效，仅本次运行）
Windows ▸ RX List    打开频率窗口
```

两个菜单项都**不带悬浮提示**。

### 可选的 `!` 标签项

插件同时实现了 `ILabelPlugin`，提供一个类型名为 `RDF` 的自定义标签项：**最近发过话的机组**显示一个白色 `!`。vatSys 不会自动显示它——只有当前生效的标牌定义里包含一个 `RDF` 类型的条目时才会出现。不需要的话忽略即可。

`!` 在最后一次发话后保留 1500 ms，不会每按一次 PTT 就闪一下。

### 插件 API（供其它插件调用）

最近 10 个发过话的机组——以及各自最后一次是在哪个频率发的——通过一组只读静态成员公开，其它 vatSys 插件
不需要编译期引用就能读取。程序集名 `Radio direction finder`，类型 `RDF.VatSys.Plugin.RdfApi`
（API 版本 1）。

| 成员 | 返回 |
|---|---|
| `GetRecentTransmissions()` | `TransmissionRecord[]`，每机组一条，最近的在前，最多 10 条 |
| `GetRecentTransmissions(int count)` | 最新的 `count` 条 |
| `GetRecentCallsigns()` | 这些记录的呼号，最近的在前 |
| `ClearRecentTransmissions()` | 清空历史 |
| `HistoryCapacity`（const） | `10` |
| `ApiVersion`（const） | `1` |

`TransmissionRecord` 提供 `Callsign`、`FrequencyName`、`Frequency`（Hz）、`FrequencyText`
（`"121.650"`）、`StartedUtc`，以及可读的 `ToString()`（`"CCA174 on EGLL_N_TWR"`）。

其它插件用反射读取（插件之间只能这样取）：

```csharp
var assembly = Array.Find(AppDomain.CurrentDomain.GetAssemblies(),
    a => a.GetName().Name == "Radio direction finder");
var api = assembly == null ? null : assembly.GetType("RDF.VatSys.Plugin.RdfApi");
var get = api == null ? null : api.GetMethod("GetRecentTransmissions", Type.EmptyTypes);
var records = get == null ? null : (Array)get.Invoke(null, null);
```

记录规则：

* 列表里是**机组**而不是每次发话：一个呼号只出现一次。以 `ZBAA_TWR` 为例，CCA1 先发话、CCA2 后发话、
  CCA1 又发话，结果就是 `CCA1, CCA2` —— 再次发话是把该机组**提到最前**，而不是多记一条；
* 每次发话都会刷新这条记录：带上该机组**最近一次**发话的频率；同一机组的一次长时间发话仍然只占一条；
* 已经有 9 个机组比它更晚发话时，该机组会被挤出列表；
* 列表最新在前、上限 10 条，满了就丢掉最旧的一条；
* 所有成员线程安全，在没有听到任何发话时、以及 VATSIM 断开时，都返回空数组（不会返回 null）。
## 工作原理

### 数据来源

* **发话数据**：vatSys 内置 AFV 客户端把“某发射台收到哪些呼号”写进 `VSCSFrequency.ReceivingCallsigns`（`AFV.cs:503-518`）。vatSys 在这些列表变化时**不发托管事件给插件**，只能轮询，间隔 100 ms。
* **vatSys 不保留历史**：`AFV.cs:508` 用 AFV 当前列表**覆盖** `ReceivingCallsigns`，发话结束时列表变空，同时 `AFV.cs:513-516` 把 `Receiving` 置 false。所以“发话完了还留着呼号”必须由插件在内存里锁存（`FrequencyBoard.Row`），只有**高亮**跟着 `VSCSFrequency.Receiving` 走。
* **选中航空器**：`MMI.SelectedTrack` 是 public static（`MMI.cs:850`），`Track.GetFDR(bool)` 与 `Track.GetLocation()` 也是 public —— 这一项**不需要反射**。
* **飞行员名字**：悬停显示的姓名取自 `Track.GetPilot().RealName`（`Track.cs:315`、`NetworkPilot.RealName`，均为 public）。vatSys 自己的 Supervisor Help 窗口也是这么显示的：`pilot.Callsign + " - " + pilot.RealName`（`RequestHelpWindow.cs:181`）。没有在线飞行员（例如只有飞行计划）时退回显示呼号。
* **连接状态**：`Network.IsConnected`（`Network.cs:327`）判断是否连着 VATSIM。断开后 vatSys 会保留航迹列表和 `SelectedTrack`，所以插件必须自己把 `SELECTED:` 清掉，否则会一直显示已经离线的机组。断开时 vatSys 还会清空 VSCS 频率列表（`Audio.cs:408-413`），频率行也随之消失。
* **窗口字体**：`MMI.eurofont_winsml`（`MMI.cs:311`）＝ `Terminus (TTF) 16px Bold`。`BaseForm` 的构造函数已经设好背景、边框、标题与按钮颜色，插件不再自配色。
* **窗口类型**：继承 `vatsys.BaseForm`，用 `Show(main)` + `MMI.EnsureWindowVisible` 显示，与 vatSys 自己的工具窗口一致（原生标题栏、最小化按钮）。

### 圆圈何时绘制

插件只在**同时满足**下面两条时，把某频率上的呼号当作“正在发话”并画圈：

```csharp
// TransmissionTracker.Read()
if (!frequency.Receive || !frequency.Receiving)  // ① 在收听 且 vatSys 说此刻听到了人
    continue;
var receiving = frequency.ReceivingCallsigns;    // ② 呼号列表非空
```

两个标志都必须查，因为它们各自挡住一类“陈数据”：

| 现象 | 原因 | 由谁挡住 |
|---|---|---|
| 有人在 121.65 发话时关掉 RX，圈一直不消失 | `ReceivingCallsigns` 只在 AFV 回调里写（`AFV.cs:508`）；关 RX 后收发机不再上报，回调停止，列表**冻结**在关闭那一刻 | `Receive == false` |
| 重新打开 RX 后，明明没人说话也在画圈 | 关 RX 只清 `Receiving` 标志（`VSCSFrequency.cs:82-85`），**列表不动**；重开 RX 后 `Receive` 又变 true，冻结的旧列表被当成新的发话 | `Receiving == false` |

`Receiving` 与列表由同一个回调成对维护（`AFV.cs:509-516`：列表非空置 true、为空置 false），所以它是“vatSys 认为此刻有人在讲”的权威信号。轮询间隔 100 ms，因此关频率/停话后最多 100 ms 圈就消失。

### 绘制实现

vatSys 插件 API 没有绘图接口，因此用 Harmony 给 `vatsys.ASDControlDX.PaintASDTracks` 与 `PaintTracksLabels` 挂后置补丁：这两个方法在 `Render()` 的 `BeginDraw/EndDraw` 之间、航迹与标牌绘制之后被调用。补丁里取出 Direct2D `DeviceContext1`，把变换设成雷达屏中心平移，用 `DrawEllipse` 画完后再恢复原变换与抗锯齿设置。坐标由控件自身的 `ConvertLLToScreen` 给出，所以缩放、平移、旋转、多雷达屏都自动正确。

红色取自实际画出的圆圈数，而不是发话数：第二个发话机组若没有监视位置，不会把唯一画出的圆圈变成红色。

所有内部成员按名字反射解析；解析失败只关闭对应功能，绝不影响 vatSys 自身运行。

### 让窗口保持在 vatSys 之上

vatSys 的窗口都是 WinForms 顶层窗口，纯看 z 序。三条经验（来自同类插件的实践）：

* **不设 `Owner`**：被拥有的窗口在 z 序里被绑在 owner 的窗口链上，vatSys 每次重排自己的窗口就会把它压到主窗口**及其子窗口**下面；
* 不设 owner 的情况下“抬升”才有意义——`SetWindowPos(HWND_TOP)` 只能在所属的那条链里往上抬；
* 也不用 `TopMost`：那会盖住桌面上所有其它程序，而不只是盖住 vatSys。

所以窗口保持普通顶层窗口，另有一个 200 ms 的轮询：沿 z 序往上找，一旦发现有**同进程**窗口压在它上面，就把它挪回普通 z 序段最前（`SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE`，不激活、不抢焦点）。`T` 按钮就是这个轮询的开关，默认关闭。

## 配置

插件没有配置文件、设置窗口和日志。下面两个开关都只是本次运行中的状态：`RDF` 初始勾选，保持置顶的轮询初始关闭，vatSys 重启后都回到默认值。

| 开关 | 位置 | 默认 | 作用 |
|---|---|---|---|
| `RDF` | `Tools` 菜单 | 勾选 | 绘制总开关，勾选即时生效 |
| `T` | `RX List` 表头 | 关 | 保持窗口在 vatSys 窗口之上；仅用颜色区分状态 |

## 已知限制

以下都是有意为之的行为，不是缺陷。

* 圆圈只在**带监视位置**的航迹上绘制；只有飞行计划推算位置的呼号不画；
* 窗口宽度固定 220 像素、高度随条目变化，所以**拖动边缘不会改变尺寸**；
* 加频率时不会闪滚动条：面板关闭了 `AutoScroll`，布局在 `SuspendLayout/ResumeLayout` 内完成，并在同一次布局中定好窗口尺寸；
* 插件在 vatSys 启动早期加载，此时 VSCS 频率可能还没取回（AFV 异步获取）。窗口每 100 ms 重读一次，频率到齐后自动出现，不需要重开窗口；
* **断开 VATSIM 后窗口会变成空状态**，这是 vatSys 自己的行为：AFV 断开且网络未连接时会调用 `Audio.UnloadFrequencies()`（`Audio.cs:408-413`）把 VSCS 频率列表清空，于是频率行连同行上锁存的呼号一起消失，`SELECTED:` 也同时清空，窗口显示 `VSCS NO FREQ`。重连后列表由 AFV 重新取回，自动恢复。
* **HF 频率且关闭静噪时不会有圈**，个别情况下可能留住一个圈——见下文。

### HF 频率 + 关闭静噪

这是「圆圈何时绘制」的判据覆盖不到的唯一组合，**只影响低于 30 MHz 的 HF 频率**，VHF（例如 121.65）不受影响。

vatSys 对 `IsHF && !UseHfSquelch` 有三个特殊行为：

| 位置 | 行为 |
|---|---|
| `AFV.cs:506` | **呼号回调被整体跳过**，`ReceivingCallsigns` 永不更新，停在默认的空列表（`VSCSFrequency.cs:132`） |
| `AFV.cs:346` | 客户端重启时也不会把 `Receiving` 复位 |
| `VSCSFrequency.cs:86-89` | 打开 RX 时**强制** `receiving = true`（无静噪=频道常开，永远“听得见”） |

第三条是关键：对这类频率，`Receiving` 从“有人正在发话”退化成了“频道是打开的”，不再是事件驱动的瞬时值。

| 场景 | 列表 | 判据 | 结果 |
|---|---|---|---|
| HF + 无静噪，正常使用 | 永远空 | 通过 | 列表空 → **不画圈** |
| HF + 静噪开启，有人发话 | 正常更新 | 通过 | 正常画圈 |
| HF 静噪开启时有人发话，中途**关掉静噪** | 冻结非空 | 通过 | ⚠️ 圈会留住，直到静噪开回去让对方再发一次，或关闭/移除该频率 |

第三行是真正的边界：列表冻结与 `Receiving` 恒真同时成立，三个可读状态看起来都“正常”，插件没有任何本地信息能分辨这是陈数据。`IsHF`（`VSCSFrequency.cs:69`）与静噪设置（`AFV.UseHfSquelch`，`AFV.cs:116-126`，持久化于 `Settings.Default.HfSquelch`，界面在 vatSys 音频设置里）都读得到，但插件**目前不做额外处理**：VHF 上两道门已经完备，HF 只在上述过渡情形才有影响。

若以后确实需要 HF 的测向，可在 `Read()` 里加一行，二选一：

* `if (frequency.IsHF) continue;` —— HF 一律不画圈，最确定；
* 只在 HF 关静噪时跳过 —— 保留 HF 开静噪时的功能，但 `AudioConfig` 不在 vatSys 的公开类型里，需要反射，属于对内部实现的依赖，vatSys 改版后可能静默退化成“HF 全不画”。

## 仓库结构

| 路径 | 内容 |
|---|---|
| `src\` | 源码，16 个文件（见下） |
| `lib\` | `0Harmony.dll`，构建时引用并随产物分发 |
| `selftest\` | `run.ps1` + `SelfTest.cs`（两个文件并排）；测试程序编译到系统临时目录，不写入仓库 |
| `dist\` | 构建产物，即分发包；由 `build.ps1` 生成 |
| `build.ps1` | 离线编译脚本 |
| `README.md` | 英文说明（本文件） |
| `README_ZH.md` | 中文说明 |
| `LICENSE` | GNU GPL v3 全文 |

`src\` 各文件职责：

| 文件 | 职责 |
|---|---|
| `RdfPlugin.cs` | MEF 入口，`IPlugin` / `ILabelPlugin` 实现，总开关与窗口打开 |
| `RdfRenderer.cs` | Harmony 后置补丁与 Direct2D 圆圈绘制 |
| TransmissionTracker.cs | 每 100 ms 轮询 VSCS，产出不可变快照并喂给发话历史 |
| `TransmissionHistory.cs` | 最近 10 个发过话的机组（按呼号去重），以及供其它插件读取的公开 `RdfApi` |
| `FrequencyBoard.cs` | RX List 的数据模型：显示哪些频率、锁存呼号、谁在高亮 |
| `RdfWindow.cs` | `BaseForm` 窗口：表头、布局换行、高度自适应、两个定时器 |
| `RowView.cs` | 单个频率行的自绘控件（文本用 `TextRenderer`，无额外内边距） |
| `LineLabel.cs` | 与 `RowView` 同一绘制基准的单行文本控件（`SELECTED:` 与空状态提示） |
| `FollowTooltip.cs` | 跟随鼠标的浮动提示（频率行与 `SELECTED:` 共用） |
| `VscsBridge.cs` | 反射读取 VSCS 频率列表，逐成员容错 |
| `VatSysBridge.cs` | 反射访问雷达屏控件、航迹列表与菜单栏 |
| `MainWindow.cs` | 找 vatSys 主窗口、按 vatSys 方式显示窗口、z 序抬升 |
| `MenuIntegration.cs` | 注册 Tools / Windows 两个菜单项 |
| `FrequencyFormat.cs` | Hz → `121.700` 格式化 |
| `AssemblyResolver.cs` | 从插件目录解析 `0Harmony.dll` |
| `AssemblyInfo.cs` | 程序集元数据 |

## 编译

```powershell
# 构建（产物进 dist\）
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"
```

产物为 `dist\Radio direction finder.dll`。`build.ps1` 参数：

| 参数 | 说明 |
|---|---|
| `-VatSysExe` | 必填，指向要针对编译的 `vatSys.exe` |
| `-Configuration` | `Release`（默认）/ `Debug` |
| `-CompilerPath` | 指定 `csc.exe`；默认自动查找（先 `vswhere`，再扫各磁盘 Visual Studio，最后退回 .NET Framework 自带编译器） |
| `-Clean` | 编译前清空 `dist\` |

只在有 Roslyn 时才使用 `/langversion:7.3` 与 `/pathmap`，退回 .NET Framework 编译器时自动跳过。不生成 API 文档 `.xml`。

### 自测

```powershell
# 自测：97 项（构建 + 校验 + 行为测试）
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"

# 加上真实构造一次窗口：102 项
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -SkipBuild -Form -VatSysExe "<vatSys>\bin\vatSys.exe"
```

`selftest\run.ps1` 参数：`-SkipBuild`（跳过构建，测现有 `dist\`）、`-Form`（额外真实构造窗口）、`-Diagnose`（打印本进程看到的 VSCS 状态）、`-KeepArtifacts`（保留临时目录里的测试程序）。

## 排障

| 现象 | 检查 |
|---|---|
| 有人发话却没有圈 | `Tools ▸ RDF` 是否勾选；该频率是否在 VSCS 里打开了 RX；该航空器是否有监视位置，而不只是飞行计划推算位置。 |
| 停话后圈还在 | 应在 100 ms 内消失。若该频率是 HF 且关闭了静噪，见「已知限制」中的「HF 频率 + 关闭静噪」。 |
| 窗口显示 `VSCS NO FREQ` | VSCS 里一个频率都没有。断开 VATSIM 后这是正常现象，重连后恢复。 |
| 窗口显示 `NO RX/TX SWITCHED` | VSCS 里有频率，但都没打开 RX 或 TX。 |
| 窗口显示 `VSCS NO DATA` | 读不到 VSCS 列表；插件逐成员容错的反射访问在这个 vatSys 版本上失败。 |
| RX List 被主窗口压住 | 点窗口表头的 `T`；保持置顶的轮询默认关闭。 |
| 复制 DLL 失败 | vatSys 运行中会占用：先关闭 vatSys，或把旧文件改名成 `.old`。 |
| vatSys 升级后什么都不画 | `VatSysBridge.cs` 记录的版本是 0.4.9305.35667；内部成员按名字解析，解析失败只关闭对应功能。 |

## 许可

本项目采用 **GNU 通用公共许可证第 3 版**，全文见 [LICENSE](LICENSE)。

Copyright (C) 2026 FXSY-0002

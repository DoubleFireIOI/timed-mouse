# 虚拟定时鼠标（TimedMouse）

一个可拖拽的 Windows 悬浮定时点按器：把准星对准屏幕上的目标位置，设定 `时:分:秒`，并在卡片右上角切换**单点 / 双击**。倒计时结束时程序会移动真实鼠标，在准星中心执行一次左键单击或一次左键双击。

原生 WPF（.NET 8）实现，便携版为自包含单文件 EXE，无需安装，也无需单独安装 .NET 运行时。

![虚拟定时鼠标单点与双击模式的界面总览](docs/previews/00-overview.png)

GitHub 仓库：<https://github.com/DoubleFireIOI/timed-mouse>

## 直接使用

- 便携版：[TimedMouse-v1.1.0-win-x64.exe](https://github.com/DoubleFireIOI/timed-mouse/releases/download/v1.1.0/TimedMouse-v1.1.0-win-x64.exe)（下载后即可直接运行）
- 压缩包：[TimedMouse-v1.1.0-win-x64.zip](https://github.com/DoubleFireIOI/timed-mouse/releases/download/v1.1.0/TimedMouse-v1.1.0-win-x64.zip)（内含 `虚拟定时鼠标.exe` 与中文使用说明；Release 附件采用 ASCII 文件名）
- 发布页：[GitHub Releases](https://github.com/DoubleFireIOI/timed-mouse/releases)
- 校验值：[SHA256SUMS.txt](https://github.com/DoubleFireIOI/timed-mouse/releases/download/v1.1.0/SHA256SUMS.txt)
- 系统要求：Windows 10（1809 及以上）/ Windows 11，64 位。
- 双击 EXE 即可运行，首次启动会停靠主屏工作区的右上方。启动第二个实例不会多出一个计时器，而是让已运行的悬浮组件回到前台。

## 使用方法

1. **设置时长**：在卡片的“时 / 分 / 秒”输入框里填写时长。可以直接打字、用 `↑/↓` 调整数字，按 `Enter` 开始。范围是 1 秒到 99:59:59。
2. **选择点击方式**：卡片右上角的「单点 | 双击」分段按钮，当前选中的一段会以琥珀色高亮；点击即可切换。默认是**单点**，选择会自动保存。倒计时进行中、暂停中或刚触发完成时该按钮会锁定，点击“重置”回到待命后才能切换，避免中途误改。
3. **对准目标**：按住卡片或准星拖动，把准星中心的小点对准要点击的位置。**准星中心就是实际点击坐标**；卡片位于准星上方，尽量减少对目标位置的遮挡。
4. **开始计时**：点击“开始”。倒计时期间：
   - 圆环显示剩余进度，数字显示剩余时间；
   - 点击“暂停”冻结倒计时，点击“继续”接着计时；
   - 点击圆形箭头“重置”立即取消本轮并回到编辑状态。
5. **到点触发**：倒计时归零后，组件会短暂让准星区域点击穿透，把真实鼠标移动到准星中心：
   - **单点**：按下、抬起左键各一次，目标窗口收到 1 次点击；
   - **双击**：在系统双击时间窗内，以相同落点按下、抬起左键两次，目标窗口会把它识别为一次双击（`ClickCount = 2`）。

   目标坐标保持不变，组件显示“已点按”。
6. **再次使用**：触发后不会自动重复。点击“再来一次”会按当前时长和当前点击方式重新开始；也可以点击“重置”修改时长、切换单点/双击或重新对准位置。

### 点击方式

| 切换按钮状态 | 倒计时中的提示 | 到点实际动作 | 完成后提示 |
| --- | --- | --- | --- |
| 单点（默认） | 倒计时结束将单击 1 次 | 在准星中心左键单击 1 次 | 已在目标位置单击 1 次 |
| 双击 | 倒计时结束将双击 1 次 | 在准星中心左键双击 1 次（两次按下/抬起） | 已在目标位置双击 1 次 |

两种方式都只包含鼠标左键。双击的两次按下使用同一物理像素落点，间隔由系统双击阈值换算（通常约 100–150 ms），目标应用会把它识别为一次双击。

### 状态说明

| 状态 | 圆环与提示 | 主按钮 | 其他行为 |
| --- | --- | --- | --- |
| 待命 | 琥珀色完整圆环，提示“拖到目标位置，再开始” | 开始 | 可以编辑时长、切换单点/双击、拖拽组件 |
| 计时中 | 圆环按剩余时间收缩，数字读秒，提示将单击或双击 1 次 | 暂停 | 显示重置按钮；点击方式按钮锁定；仍可拖拽调整位置 |
| 已暂停 | 剩余时间和圆环冻结 | 继续 | 重置可取消本轮；点击方式按钮保持锁定 |
| 点按中 | 圆环变绿，提示正在单击或双击目标位置… | 暂时禁用 | 自动点击进行中 |
| 已点按 | 绿色圆环与对勾，提示已在目标位置单击或双击 1 次 | 再来一次 | 不自动重复；可重置 |
| 未送达 | 红色圆环与叉号，提示以管理员身份重试 | 再来一次 | 目标未收到点击 |

### 输入与关闭细节

- 输入框只接受数字（也支持粘贴数字），失去焦点或开始时会把分钟/秒自动归一到 `00–59`，小时归一到 `00–99`。
- 时长为 `00:00:00` 时不会开始，并会提示“请先设置大于 0 的时长”。
- 计时中或暂停时点击右上角关闭：
  1. 第一次点击会被拦截，并显示“再点一次 × 即可关闭”（约 2.6 秒内有效）；
  2. 在这段时间内再次点击关闭即退出并取消倒计时；
  3. 点击“重置”会取消关闭确认。
- 时长、点击方式和窗口位置会自动保存。窗口位置使用**物理屏幕像素**保存，在 125% / 150% 等 DPI 缩放下也能正确恢复；如果保存的位置已不在当前显示器范围内，会重新放回主屏工作区。
- 配置文件位于 `%LOCALAPPDATA%\TimedMouse\settings.json`。程序不联网，只会在该目录写入设置，以及发生未处理错误时写入 `crash.log`。

## 注意事项

- **会移动真实鼠标**：点击发生在准星所对准的位置，鼠标指针也会移动到那里。请先在安全、可撤销的目标上试用，避免把倒计时安排在需要精细鼠标操作的关键时刻。
- **权限**：Windows 的 UIPI 机制阻止普通权限程序向管理员窗口发送输入。如果目标窗口以管理员身份运行，请先退出本程序，再右键 EXE 选择“以管理员身份运行”。点击失败时组件会显示“未送达”。
- **锁屏 / UAC / 独占全屏**：锁屏、UAC 安全桌面或其他受保护桌面下无法投递点击；独占全屏程序可能盖住置顶悬浮窗。请确保目标窗口可见、未最小化，并且没有其他置顶窗口挡住准星位置。
- **退出即取消**：倒计时不跨进程保存；关闭组件、注销或结束进程后，不会在之后补发点击。组件也不会开机自启。
- **每轮只触发一次**：单点发送一次左键按下/抬起，双击发送两次；不会右击、按住或循环点击。每一轮最多触发一次动作，必须显式点击“再来一次”或重新开始才会进入下一轮。部分应用会按自己的规则解释双击，请先在目标应用里试用。
- **单实例**：重复启动只会唤回已有组件，避免多个悬浮窗各点一次。
- **代码签名**：本地构建的 EXE 未做商业代码签名，通过聊天工具或网络传输后，Windows 可能显示“未知发布者”的提示。请确认文件来源后再运行。
- 请仅在你有权操作的软件和界面中使用自动点击。

## 界面预览

以下图片来自真实 WPF 窗口的渲染结果，浅色窗口是为测试而绘制的目标页面：

- [待命](docs/previews/01-idle.png)
- [计时中](docs/previews/02-running.png)
- [已暂停](docs/previews/03-paused.png)
- [已点按](docs/previews/04-fired.png)
- [点击未送达](docs/previews/05-click-error.png)
- [时长输入错误](docs/previews/06-input-error.png)
- [计时中关闭确认](docs/previews/07-close-confirm.png)
- [双击模式 · 待命（切换按钮高亮“双击”）](docs/previews/09-double-idle.png)
- [双击模式 · 已点按（目标收到 2 次点击）](docs/previews/08-double-fired.png)

## 测试与验证

当前版本包含两组无第三方测试框架的自检：

| 套件 | 覆盖内容 | 结果 |
| --- | --- | --- |
| `TimedMouse.Tests` | 时长校验、读秒取整、暂停/继续、到期只触发一次、重置、点击方式归一化、旧配置兼容、设置 JSON 读写与损坏回退 | **11 / 11 通过** |
| `TimedMouse.UiTests` | 真实 WPF 窗口、首启位置、150% DPI、真实系统鼠标点击、点击落点与准星中心的物理像素比对、单次触发、真实按住拖动、关闭双击确认、位置恢复，以及「单点 / 双击」切换与真实双击识别 | **77 / 77 通过** |

界面测试会短暂显示一个浅色“测试目标窗口”和悬浮组件，并移动系统鼠标完成点击与拖拽；测试结束后会把指针恢复到原位。运行测试时请不要同时使用鼠标。测试输出保存在 [核心测试输出](docs/core-test-output.txt) 和 [界面测试输出](docs/ui-test-output.txt)。

实测环境：Windows 11，主屏 2560×1440 @ 150% 缩放，.NET SDK 8.0.401。自动点击实际落点与准星中心的物理像素坐标一致（样本：目标 `1280,732`，实际 `1280,732`）；单点模式下目标窗口记录到 1 次左键单击，双击模式下记录到 2 次左键点击，第二次被目标识别为 `ClickCount = 2`，两次间隔实测约 130 ms 且落点相同。额外等待后均没有多余点击。

便携版 EXE 还单独做了启动与退出冒烟测试：独立进程正常创建置顶窗口，收到关闭消息后以退出码 0 结束，并在临时配置目录中写入设置；重复启动时第二个实例自动退出，已有实例保持唯一。ZIP 解压后的 EXE 哈希与发布文件一致，校验值见 Release 附件 [SHA256SUMS.txt](https://github.com/DoubleFireIOI/timed-mouse/releases/download/v1.1.0/SHA256SUMS.txt)。

### 运行自检

```powershell
dotnet run --project .\src\TimedMouse.Tests\TimedMouse.Tests.csproj -c Release
dotnet run --project .\src\TimedMouse.UiTests\TimedMouse.UiTests.csproj -c Release -- --previews .\docs\previews
```

`TimedMouse.UiTests` 在 150% DPI 环境下会把测试目标完整放在主屏工作区内，再检查首启位置和点击精度；如果系统缩放不同，指针位移断言仍以真实物理像素为准。

## 从源码构建

环境：Windows 10/11 x64、.NET SDK 8、Python 3（仅重新生成图标和预览拼图时需要，依赖 Pillow）。

```powershell
# 还原并构建所有项目
dotnet build .\TimedMouse.sln -c Release

# 生成图标（可选）
python .\tools\make_icon.py

# 运行自检
dotnet run --project .\src\TimedMouse.Tests\TimedMouse.Tests.csproj -c Release
dotnet run --project .\src\TimedMouse.UiTests\TimedMouse.UiTests.csproj -c Release -- --previews .\docs\previews

# 发布自包含单文件便携版（约 63 MB）
dotnet publish .\src\TimedMouse\TimedMouse.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None -p:DebugSymbols=false `
  -o .\dist\publish
```

发布产物 `dist\publish\TimedMouse.exe` 可直接重命名为 `虚拟定时鼠标.exe` 使用。

## 项目结构

```text
TimedMouse/
├─ src/
│  ├─ TimedMouse.Core/       倒计时状态机、读秒格式化、设置存储、SendInput 点击注入
│  ├─ TimedMouse/            WPF 悬浮界面、准星绘制、鼠标拖拽、点击穿透与定位
│  ├─ TimedMouse.Tests/      核心逻辑控制台测试
│  └─ TimedMouse.UiTests/    真实 WPF 窗口 + 系统鼠标输入集成测试
├─ tools/
│  ├─ make_icon.py           生成多分辨率应用图标
│  └─ make_preview_sheet.py  合成单点/双击模式预览总览
├─ docs/previews/            真实窗口渲染的状态预览
├─ dist/                     本地发布输出（不纳入 Git，二进制通过 Release 发布）
├─ TimedMouse.sln
└─ README.md
```

核心实现的几个关键点：

- **单次触发保证**：`CountdownEngine` 用状态机区分 `Idle / Running / Paused / Fired`，到点后先置为 `Fired` 再发布一次完成事件，之后的计时 Tick 不会再触发点击。
- **点击穿透**：组件本身是透明置顶 WPF 窗口；真正派发点击前会临时为窗口加上 `WS_EX_TRANSPARENT`，让点击落到组件下面的目标窗口，随后立刻移除。
- **坐标精度**：倒计时到点时通过 `PointToScreen` 读取准星中心的物理像素坐标，再用 `SetCursorPos` + `SendInput` 发送单点或双击手势；双击的两次按下使用完全相同的物理像素落点，间隔根据 `GetDoubleClickTime` 换算。
- **高 DPI 定位**：保存与恢复窗口都使用 Win32 物理像素坐标，避免把 WPF 的 DIP 与系统工作区像素混用。

## 版本

- `1.1.0`（2026-12-28）：新增「单点 / 双击」分段切换按钮、持久化的点击方式、双击模式下保持点击穿透的真实左键双击，以及相应的核心、设置与真实输入自检；倒计时进行中锁定点击方式，避免误切。
- `1.0.0`（2026-12-28）：首个可用版本，包含可拖拽悬浮窗、时/分/秒倒计时、暂停/继续/重置、单次左键点击、倒计时中关闭保护、时长与物理像素位置持久化、单实例、高 DPI 定位、自检套件和便携版打包。

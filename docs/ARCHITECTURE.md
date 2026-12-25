# UI 与启动器怎样连接

两个角色共用一套窗口和启动流程。图中的实线对应仓库默认运行路径。虚线是维护者在独立构建中提供的适配层。

```mermaid
flowchart TD
    UI["WinForms 视图与按钮"] --> A["Launcher / Actions"]
    A --> B["ILauncherBackend"]
    B --> D["DemoBackend · 内存模拟"]
    B -.-> L["LocalBackend · 单独提供"]
    D --> C["机台状态、设置和事件"]
    L -.-> C
    C --> UI
```

## 一次启动操作

主机窗口里的「启动 P2」按钮由 [Desktop.cs](../src/UI/Desktop.cs) 创建。服务就绪、本轮访问可用且 LM 就绪时，才允许启动 P2。按钮委托调用 [HostStep](../src/Launcher/Actions.cs)，由后台任务调用 `Execute(HostAction.StartClient)`。操作完成后，窗口刷新本轮状态。已有客户端时，同一个按钮显示为「关闭 P2」。

[Backend.cs](../src/Launcher/Backend.cs) 定义可用动作。主机端处理服务、访问许可、LM、P2 和结束本轮。P1 端负责源目录选择、准备、验证和启动。每个窗口持有独立的后端实例。

## 窗口尺寸和渲染设置

- 两个角色共用八档窗口选项。原始大小、适应桌面，以及从 1280 × 720 到 3840 × 2160 的六个预设都只控制 Windows 客户区。主页面显示实测大小，无法测量时明确标为窗口偏好。渲染设置从已验证的配置中读取，不作为窗口尺寸的默认值。
- [Actions.cs](../src/Launcher/Actions.cs) 只在用户确实切换输入设备时调用配置编辑器，并让编辑器从最新文件保留渲染值。单独改变窗口大小或自动应用偏好不会走游戏配置保存流程。联机版的偏好放在 %LOCALAPPDATA%\IB-Duo-Launcher 下的 P1.window 或 P2.window。两端分别保存预设和自动应用开关，文件缺失或无效时保持原样。模拟预览只保存在内存中。
- [Session.cs](../src/Launcher/Session.cs) 仅测量本次进程中已稳定至少 5 秒、通过 ExactMath 检查的普通客户端窗口。窗口不可见、最小化、最大化、移动、拖动边框或弹出系统菜单时暂停。调整前再次核对进程、窗口和工作区。按显示器 DPI 测量边框和桌面工作区，必要时将窗口移回可见区域。调整不激活游戏、不改变层级和样式。
- [WindowSizer](../src/Launcher/Backend.cs) 在用户主动启动客户端且已明确开启自动应用时才排队。几何信息连续稳定至少 1.3 秒后发出一次请求，45 秒内未就绪就放弃。重新接管已经打开的窗口不会自动调整。发出请求后再读取客户端尺寸，4 秒内未确认时提示用户，不循环强制改回。用户可手动恢复当前窗口首次调整前的大小。
- 代码不会更改游戏的渲染配置或 Hook 选项。游戏对 Windows 尺寸变更事件的处理仍需在实机核对，窗口读数不能证明内部渲染尺寸。

## 构建边界

- `IB-Duo.csproj` 的所有常规配置都定义 `PREVIEW`。Player 同时定义 `PEER`。Debug 和 Release 默认展示主机。不会搜索本机游戏安装，也不会从运行目录动态加载额外实现。
- 预览只生成内存里的示例配置，使用真实解析器检查分辨率和输入状态。示例地址只是解析测试用字符串。操作不会发送数据、写游戏配置或更改剪贴板。
- 真实运行需要独立提供 `LocalBackend : ILauncherBackend`、受信任的目标验证和运行环境。接入构建采用相同的 UI 和 Launcher 源码，排除 `src/Preview` 与 `tests`。公开版没有真实机台适配器，移除预览宏无法直接联机。
- [Session.cs](../src/Launcher/Session.cs) 含 Windows 窗口跟踪代码。常规预览不包含此文件。可用下方的附加构建命令检查 API 兼容性，程序入口仍绑定模拟后端。

## 开发检查

```powershell
.\Check.cmd quiet
dotnet build .\IB-Duo.csproj -c Host -p:CheckSession=true
dotnet build .\IB-Duo.csproj -c Player -p:CheckSession=true
```

[Checks.cs](../tests/Checks.cs) 使用不可见的 WinForms 窗口和正常消息循环检查开关流程。假数据来自 [Scenes.cs](../src/Preview/Scenes.cs) 和 [DemoFeed.cs](../src/Preview/DemoFeed.cs)，全部在进程内生成。偏好读写测试使用独立临时目录，完成后删除测试文件。窗口测试覆盖多显示器负坐标、工作区限制、窗口替换、恢复、超时以及手动操作优先。

## 维护约束

1. 绑定后的进程需要核对句柄、启动时间、路径和窗口归属。最小化或其他可见对话框不能当作已退出。按进程名全局结束会影响其他会话。
2. 保存前核对目标，保留未知键位和编码。修改期间若原文件被其他程序更改，应终止保存。
3. 只有经过筛选的摘要才能进入事件列表。昵称独立显示，复制摘要不拼入昵称、机台身份或原始日志。事件列表上限 300 条，一次最多复制 60 条。
4. 新增操作需要同时考虑确认、取消、报错、重复点击、回到待机和退出。预览覆盖用户界面与状态流转，不能代替真实环境中的联机验证。

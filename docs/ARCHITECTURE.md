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

[Checks.cs](../tests/Checks.cs) 使用不可见的 WinForms 窗口和正常消息循环检查开关流程。假数据来自 [Scenes.cs](../src/Preview/Scenes.cs) 和 [DemoFeed.cs](../src/Preview/DemoFeed.cs)，全部在进程内生成。

## 维护约束

1. 绑定后的进程需要核对句柄、启动时间、路径和窗口归属。最小化或其他可见对话框不能当作已退出。按进程名全局结束会影响其他会话。
2. 保存前核对目标，保留未知键位和编码。修改期间若原文件被其他程序更改，应终止保存。
3. 只有经过筛选的摘要才能进入事件列表。昵称独立显示，复制摘要不拼入昵称、机台身份或原始日志。事件列表上限 300 条，一次最多复制 60 条。
4. 新增操作需要同时考虑确认、取消、报错、重复点击、回到待机和退出。预览覆盖用户界面与状态流转，不能代替真实环境中的联机验证。

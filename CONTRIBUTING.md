# 参与开发

首次贡献可以先挑一处颜色、按钮状态或日志排版。公开构建只依赖 Windows 和 [.NET 10 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)，不需要访问其他仓库。

## 提交第一个 PR

1. 点击 GitHub 右上角 **Fork**，把仓库复制到自己的账号。需要隐藏个人邮箱时，先设置 [GitHub 提交邮箱](https://docs.github.com/en/account-and-profile/how-tos/email-preferences/setting-your-commit-email-address)，再创建提交。
2. 把你的 Fork 克隆到本机，进入仓库目录。以下示例修改通用配色。

```powershell
git switch -c ui/button-contrast
.\Preview-P1.cmd
.\Preview-Host.cmd
```

3. 用编辑器打开 [Style.cs](src/UI/Style.cs)，修改 `Ink` 下的颜色。关闭并重开预览，检查主按钮、悬停、禁用状态和键盘焦点。主色也会影响主机日志里的角色标记。
4. 运行下面的命令。脚本失败时先看编译器或测试报错，确认没有把运行产物加入 Git。

```powershell
.\Check.cmd
git status --short
git add -- src/UI/Style.cs
git diff --cached --check
git diff --cached
git commit -m "Improve button contrast in both launcher views"
git push -u origin ui/button-contrast
```

5. 在 GitHub 上点 **Compare & pull request**，目标选 `waynewhbaaa/ib-duo-launcher` 的 `main`。说明预期变化，附上同一场景、同一缩放的修改前后截图。详见 [GitHub Fork 与 PR 流程](https://docs.github.com/en/get-started/exploring-projects-on-github/contributing-to-a-project)。

## 界面修改约定

- 基准尺寸为 948 × 648。卡片底图与 WinForms 按钮分开绘制，移动时核对点击范围。使用 `board.Px`、`board.R` 和 `board.TextAt` 保持比例。
- `PEER` 代表 P1，主机额外显示事件日志。核对 F5 初始、F6 对战、F7 提醒、F8 结束、F9 待机。测试长昵称、中文和日文截断、焦点及禁用态。
- UI 修改通常只涉及 `src/UI`。涉及执行流程时，通过后端接口调用，不在绘制或点击回调中直接启动程序、写配置或更改网络。
- 公共源码采用 C# 9。预览构建面向 .NET 10，实际适配也使用 .NET Framework 4.8。共享代码应使用两边都有的 API。
- 检查脚本会覆盖 75%、100%、125%、150%、200% 五档缩放下的边界、控件重叠及主要状态流转，文字可读性仍需人工复核。

## 维护仓库边界

只提交自己有权分享的源码、测试和文档。文件是按路径逐个允许的。新增文件时同步更新 `.gitignore`，如有需要再更新项目文件。不要使用 `git add -f` 绕过列表。请使用示例数据重现问题，报告中省略真实配置、IP、卡号、序列号、本机绝对路径、登录信息和原始日志。

请勿附带游戏原始资料、二进制文件、运行时补丁、用户数据库、服务端部署脚本或打包好的客户端。维护者应在独立环境评审来自 Fork 的变更，再决定是否接入本地构建。提交贡献时，请确认可以按本仓库的 [MIT 许可](LICENSE) 共享这些变更。

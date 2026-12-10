# 1.0.7 验证记录

2026-12-10 在 Windows 上构建并检查了正式修订 `codex-proxy-7`。发布程序包中的五个 EXE 文件版本均为 `1.0.7.0`。脚本与 Visual Studio 项目的默认构建均生成免 hosts 主程序、诊断工具和三个代理辅助程序。

| 检查入口 | 通过 | 验证内容 |
| --- | ---: | --- |
| `tests/run.ps1 -InstalledPackage` | 77 | 包身份、程序包激活桥接测试进程、代理环境、进程退出、日志与旧版恢复回归 |
| `tests/run-proxy4.ps1` | 33 | 防火墙规则范围、所有权与故障处理，Node 和 CLI 代理入口 |
| `tests/run-transports.ps1` | 26 | 通过本机测试代理验证 HTTP、HTTPS、WebSocket、CONNECT 及回环通信 |
| `tests/run-proxy5.ps1` | 20 | 实际 Node REPL 的冷启动、MCP 标准流与退出 |
| `tests/run-no-hosts.ps1` | 28 | 首次安装、重复启动、规则修复、路径变更、取消授权、拒绝启动及独占 hosts |
| 正式构建相关检查合计 | **184** | 全部通过 |

另对显式启用 `-LegacyHosts` 的兼容构建运行 `tests/run-relay-diagnostics.ps1`，24 项旧版转发器单元与回环检查全部通过。正式包使用 `build.ps1` 的默认模式构建。

## 实机与隔离测试

- 使用普通权限运行正式包 `--diagnose`，读到 `HostsLifecycle=Unused`、`ProxyReachable=True` 和 `PersistentGuardStatus=Ready`。本次安装所需的 58 条规则全部通过核验，实际数量随程序与插件路径变化。
- 使用这些真实规则，通过正式启动检查启动了独立测试进程。该路径的提权调用和防火墙写入次数均为零。
- 在隔离策略中，首次使用请求一次修复。第二次启动复用规则，免提权且无写入。取消授权、规则名称冲突、写入中断或修复后复核失败时，启动器阻止本次应用启动。独占锁定的 hosts 测试文件保留了原始字节。
- 本次运行保留了已有 Codex 会话。正式桌面客户端的整次退出、UAC 交互和云端重连需要在切换到 1.0.7 后实测。

脚本构建成功。系统自带 MSBuild 亦构建成功，使用 GAC 引用时出现 `MSB3644` 和 `MSB3270` 环境警告。发布的 EXE 来自脚本构建。机器可读结果见 [summary.json](validation/summary.json)。上一版的诊断样例与验收结果见 [v1.0.6 验证记录](https://github.com/RukaPrPr/chatgpt-verge-launcher/blob/v1.0.6/VALIDATION.md)。

## 复现

以下命令在已安装微软商店版 Codex 的 Windows 电脑上运行。为每个套件使用独立的新测试目录。若要复现真实规则复用检查，请在已有完整规则的普通用户环境中运行。

```powershell
.\build.ps1
$package = Get-AppxPackage -Name OpenAI.Codex
$app = Join-Path $package.InstallLocation 'app\ChatGPT.exe'
$resources = Join-Path $package.InstallLocation 'app\resources'
.\tests\run.ps1 -BuildDirectory .\build -TestDirectory .\test-output\core -InstalledPackage
.\tests\run-proxy4.ps1 -BuildDirectory .\build -TestDirectory .\test-output\guard -PackageExecutable $app
.\tests\run-transports.ps1 -BuildDirectory .\build -TestDirectory .\test-output\transport -NodePath (Join-Path $resources 'cua_node\bin\node.exe') -CodexPath (Join-Path $resources 'codex.exe')
.\tests\run-proxy5.ps1 -BuildDirectory .\build -TestDirectory .\test-output\stdio -PackageExecutable $app
.\tests\run-no-hosts.ps1 -TestDirectory .\test-output\persistent -PackageExecutable $app
.\build\ChatGPT-Verge-Launcher-Diagnostics.exe --diagnose
```

旧版转发器的独立回归另行运行。

```powershell
.\build.ps1 -LegacyHosts
.\tests\run-relay-diagnostics.ps1 -BuildDirectory .\build-legacy-hosts -TestDirectory .\test-output\relay
```

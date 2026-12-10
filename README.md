# ChatGPT Verge Launcher 1.0.7

在 Windows 上通过 Clash Verge Rev 启动微软商店版 Codex（`OpenAI.Codex`）。启动器自动发现本地 mixed 端口，为桌面端、云端会话、CLI 和专用 Node 组件配置代理。1.0.7 让云端 WebSocket 使用桌面端的环境代理支持，启动时无需读写系统 hosts 或占用本机 443 端口。

## 安装与升级

1. 下载 `ChatGPT-Verge-Launcher-1.0.7.zip`，完整解压到新的可写目录。程序包和 SHA-256 校验文件见 [v1.0.7 发布页](https://github.com/RukaPrPr/chatgpt-verge-launcher/releases/tag/v1.0.7)。
2. 保持 Clash Verge Rev 运行。若正在使用旧版，等当前任务结束后从系统托盘完全退出 Codex，待旧启动器完成清理。
3. 双击新目录里的 `ChatGPT-Verge-Launcher.exe`。首次安装防火墙规则时，按 Windows 提示授权给修复助手。Codex 和日常运行的启动器均使用普通权限。
4. 以后的启动继续使用同一入口。已有快捷方式如果指向旧目录，请将目标改为新目录中的主程序。

程序包包含主启动器、诊断工具、ControlProxy、NodeProxy、CodexProxy 共五个 EXE，以及 `proxy-preload.cjs`。首次启动会在本目录生成 `proxy-runtime.json` 和 `control-proxy.port`。让启动器根据本机安装的 Codex 生成这两个文件。

## 防火墙与 UAC

启动器每次启动都以普通权限核验每个 Codex 专用程序的入站、出站规则。规则完整时直接启动，退出后保留规则。首次安装、规则缺失或失效、商店或插件更新引起程序路径变化时，修复助手才请求 UAC。修复结束后，普通权限的启动器会重新发现程序包、检查代理并核验规则，再打开 Codex。

新路径的保护经过核验后才清理已停止使用的旧路径。仍在运行的旧组件会保留规则，等它退出后再清理。1.0.7 识别 1.0.6 和免 hosts 测试版创建的自有规则。从会在退出时清理规则的版本升级，第一次使用新版时可能需要授权一次。

规则对具体程序路径持续生效。从官方快捷方式打开同一路径的 Codex 也会受到直连限制，需要可用的代理。取消授权、代理端口不可用，或无法核验生效的防火墙规则时，本次启动会停止。

## 网络范围

| 组件 | 联网方式 |
| --- | --- |
| 桌面界面与内置浏览器 | 使用指向本机 mixed 端口的 Chromium 代理参数，禁用 QUIC，限制 WebRTC 非代理 UDP |
| 云端模型列表与会话 | 桌面端通过环境代理连接云端 WebSocket，使用原始域名进行 TLS 校验 |
| Codex CLI、Node、控制组件 | 专用入口恢复代理环境和 `NODE_USE_ENV_PROXY=1`，为支持的 HTTP、HTTPS、WebSocket 访问使用本机代理，保留本机 IPC |
| 已枚举的 Codex 专用 EXE | Windows 防火墙按程序路径阻止非回环 IPv4 和 IPv6 入站、出站连接，允许访问本机代理 |

规则范围包括当前 Codex 程序包的 `app` 目录、`%LOCALAPPDATA%\OpenAI\Codex\bin`、`runtimes` 及 `%USERPROFILE%\.codex\plugins\cache` 下枚举到的专用 EXE。缓存及程序包内的外部 Chrome 扩展宿主已排除。插件或运行时更新后，请从托盘退出再使用启动器，以便扫描新路径。

Codex 的浏览器控制运行时保留 `iab` 和 `mcpapps` 两个后端。外部浏览器、游戏、加速器、系统 Node、Git、Python、PowerShell、WSL、Docker 和远程主机均不属于这些专用规则的覆盖范围。启动器的代理配置作用于所启动的进程。

## 诊断、恢复与卸载

在发布目录的普通终端运行只读诊断。

```powershell
.\ChatGPT-Verge-Launcher-Diagnostics.exe --diagnose
```

`BuildRevision=codex-proxy-7` 标识本次正式构建。`ProxyReachable` 表示本机代理端口是否可达。`PersistentGuardStatus` 报告当前规则的检查结果。

| 状态 | 含义 |
| --- | --- |
| `Ready` | 当前所需规则完整，启动时可直接复用 |
| `NeedsRepair` | 需要添加、修复或清理自有规则，正常启动时会申请 UAC |
| `Blocked` | 无法确认保护状态，诊断输出会给出原因 |

日志位于 `%USERPROFILE%\.chatgpt-verge-launcher\logs\<会话 GUID>`。`launcher-<PID>.log` 记录普通启动流程，`guard-<PID>.log` 记录提权修复。若提示旧版仍有转发或恢复记录，先等待旧版正常退出。若是旧版异常退出，请用对应旧版本的诊断程序执行 `--restore-hosts`。旧版程序可在 [v1.0.6 发布页](https://github.com/RukaPrPr/chatgpt-verge-launcher/releases/tag/v1.0.6) 下载。

要彻底停用启动器，请完全退出 Codex，在当前账户的管理员终端从发布目录运行以下命令，然后移除启动器目录。清理仅涉及能确认归属的规则。命令会报告仍为运行中的沙箱服务保留的规则数，待服务退出后可再执行一次。

```powershell
.\ChatGPT-Verge-Launcher-Diagnostics.exe --remove-firewall-rules
```

## 从源码构建

`build.ps1` 使用 Windows 自带的 .NET Framework 编译器，默认输出到 `build`。Visual Studio 项目使用 .NET Framework 4.8。正式二进制未作代码签名。

```powershell
.\build.ps1
```

复现本次检查的命令见 [验证记录](https://github.com/RukaPrPr/chatgpt-verge-launcher/blob/v1.0.7/VALIDATION.md)，各版本变化见 [更新日志](https://github.com/RukaPrPr/chatgpt-verge-launcher/blob/v1.0.7/CHANGELOG.md)。

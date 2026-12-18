# 工具工作台 · Desktop Workbench

<img src="assets/workbench.png" width="96" alt="Workbench icon">

可扩展的 Windows 原生桌面工作台，包含浙江大学校园网自动认证、网络代理、SSH 反向代理隧道、系统优化、网址收藏和待办 / 日程。v1.5.0 新增独立 Mihomo 内核、订阅与分流管理。

## 使用

从 [Releases](https://github.com/aaAarJimedes/desktop-workbench/releases/latest) 下载便携 ZIP，完整解压后运行 `Workbench.exe`。请保留同目录的 DLL、内核和许可文件。需要 Windows 10/11 x64 和 .NET Framework 4.7 或更新版本。隧道另需 Windows OpenSSH 客户端和已配置的 ssh-agent。

关闭窗口会隐藏到托盘。再次启动或双击托盘可打开原窗口。托盘“停止常驻并退出”停止工作台、隧道和守护进程，保留独立运行的代理内核。界面可启用登录 Windows 后启动，移动程序后取消再启用以更新路径。命令行 `Workbench.exe --tray` 隐藏启动，`Workbench.exe --quit` 主动停止工作台。

运行时有两个 Workbench.exe：守护进程和工作进程。工作进程异常退出后按 2 秒至 5 分钟退避恢复，连续稳定运行 5 分钟后重置退避。主动退出不会重启。关机、休眠期间不工作；守护进程本身被结束时无法恢复。不安装系统服务，也不保证解决进程卡死。

托盘菜单可打开 `%LOCALAPPDATA%\DesktopWorkbench\logs`。诊断仅记录时间、故障区域、异常类型和方法栈，不记录异常消息、响应或凭据。约 256 KiB 后轮转，保留一份旧日志。

## 自动联网

输入校园网账户、密码后保存。密码留空保留原密码，更换账户需同时输入密码。使用 Windows DPAPI CurrentUser 加密，只有当前 Windows 用户可解密。设置和密文位于 `%LOCALAPPDATA%\DesktopWorkbench`，不随程序分发。

启用自动恢复后每 30 秒检查 net3.zju.edu.cn，连续两次明确未认证才登录。14 天失效和设备挤掉均通过实时状态识别。手动检查也遵守限频。不能绕过校园网四设备限制，恢复本机可能使另一设备下线。

门户通过直连 HTTPS、系统证书验证及官方 challenge/HMAC-MD5/SRBX1/SHA1 流程认证。仅在明确返回 `not_online_error` 或 `ip_not_online_error` 时提交凭据。DNS、Wi-Fi、外网故障和未知响应不会触发盲目登录。成功后复核身份及外网连通性。

失败按 2、4、8、15 分钟退避，15 分钟最多 3 次，状态跨重启保存。明确拒绝认证会暂停自动恢复，请检查账户或官网要求后重新启用。门户协议改变可能需要更新适配器。

## 网络代理

1. 在“网络代理”中点击“从 Clash Verge 导入”。导入仅在工作台还没有代理配置时可用。先保持原代理运行，便于读取正在使用的系统代理开关与绕过项。工作台只读原目录，逐份校验订阅，导入节点、选中项、更新间隔、优先分流规则与 cn-direct 规则集，复制所需的地理数据库和规则缓存。
2. 页面显示等待接管后，从原代理的托盘菜单正常退出。已有 TCP 连接可能需要重连。工作台等待端口释放，再启动同目录的 `mihomo.exe`。当前用户专用的 Windows 命名管道负责控制内核。只在本机 `127.0.0.1:7897` 提供 HTTP 和 SOCKS5，不抢占现有端口，不自动改端口，不启用 TUN 或局域网共享。
3. 核对当前配置、策略组、节点、模式、直连规则集和系统代理开关。点击“测试出口”检查经代理访问 example.com 的 HTTPS 响应。再到“服务器隧道”分别测试远端。系统代理开关只影响使用 Windows 代理的程序，显式连接 7897 的应用可继续使用内核。已启用的其他代理或 PAC 会阻止自动启用。
4. 以后只需打开工作台。常驻期间检查端口握手与内核状态，异常退出后自动恢复。退出工作台后内核仍可运行，此时暂停故障恢复和订阅更新。重新打开工作台会复用已有内核。若希望登录 Windows 后自动恢复，请在“自动联网”页启用登录启动。需要退回原客户端时，先在工作台点击“停止内核”，再启动原客户端并检查系统代理。

也可添加可信 HTTPS 订阅或从 YAML / JSON 文件导入。选择配置后可以切换、更新或删除非当前配置。支持带内联节点和规则的 Clash 配置，可选择规则、全局或直连模式。切换节点时选好策略组和节点，然后点击“应用节点”。全局优先规则每行一条，更新订阅后保留。新订阅可以每天自动更新，导入的更新间隔下限为 15 分钟。更新时先校验再热加载，解析失败保留原配置。仅使用可信来源，订阅会影响 DNS 和流量去向。此版本不执行来源脚本，不支持任意 YAML 别名、外部节点提供器或通用规则提供器。较复杂的 Verge 增强配置可能无法导入。

所有代理数据都在原生 `%LOCALAPPDATA%\DesktopWorkbench\proxy` 下。订阅地址、节点凭据和偏好使用 Windows DPAPI CurrentUser 加密保存在 `proxy.dat` 与备份中。内核运行配置通过标准输入和本机管道传递。地理库和域名规则缓存是普通数据文件。换电脑或 Windows 用户需重新导入。不要分发这一目录。

### 随包组件

- [Mihomo v1.19.35](https://github.com/MetaCubeX/mihomo/releases/tag/v1.19.35) 采用官方 Windows amd64 compatible 独立可执行文件，未修改。对应源代码和构建脚本在 `mihomo-source.zip`，许可原文在 `Mihomo.LICENSE.txt`。上游提交为 `af0c8cd6fe314e01cad8bb6bfbe3df717262a1a0`。工作台没有捆绑 Verge 客户端或服务。
- [YamlDotNet 16.3.0](https://www.nuget.org/packages/YamlDotNet/16.3.0) 读取 YAML，许可原文在 `YamlDotNet.LICENSE.txt`。

## 服务器隧道

添加 SSH 主机、端口、用户、密钥路径与转发端口。典型方向是服务器 `127.0.0.1:18080` → 加密 SSH → 本机 `127.0.0.1:7897` 代理。工具等待本机代理就绪后建立连接，网络中断按 10 秒至 5 分钟退避重连。

使用 Windows ssh-agent，不保存 SSH 密码或口令，不读取或复制私钥内容。带口令密钥先在可信终端用 `ssh-add` 解锁。严格验证主机密钥，未知或变更的密钥需自行核验。`ssh.exe -F none` 避免继承额外转发或命令；默认 known_hosts 仍生效。暂不配置跳板机。

端口占用或服务器拒绝转发时提示并停止重试，不结束其他连接。SSH 子进程由 Windows Job Object 管理，工作进程结束时释放。“隧道已建立”表示 SSH 确认转发；“测试外网”另行核验回环监听和 HTTPS。网站返回 401/403 不能直接等同于隧道故障。

“复制代理命令”供远端 shell 设置变量，工具不修改远端配置、系统路由或其他代理软件。隧道不是全局 VPN。配置仅存于 `%LOCALAPPDATA%\DesktopWorkbench\tunnels.json`，不分发个人服务器信息。点击停止只停止本次运行，取消自动启动才能阻止下次连接。

## 开发与扩展

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
powershell -ExecutionPolicy Bypass -File .\package.ps1
```

构建使用 Windows 自带 C# 编译器。首次构建需联网，`dependencies.ps1` 使用本机 Git、已认证的 GitHub CLI 和 NuGet 获取固定版本依赖，核验 SHA-256 和源码提交。产物在 build/，发行包在 dist/，部署和打包共用 `package-files.ps1` 白名单。自动检查覆盖校园网、隧道、常驻、内存、收藏与日程，以及随机回环端口上的独立代理、HTTP / SOCKS5 转发、配置回滚和内核恢复。普通测试不读取个人订阅或连接真实服务器。

新工具实现 `IWorkbenchTool`，提供唯一 Id、标题、描述、WinForms 界面、Start 和 Dispose，引用 Workbench.Contracts.dll，把 DLL 放入程序旁 plugins/ 后重启。示例见 examples/HelloTool.cs：

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /target:library /out:build\HelloTool.dll /r:build\Workbench.Contracts.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll examples\HelloTool.cs
```

插件是可信进程内代码，没有沙箱。后台任务不要阻塞 UI，退出时释放资源。宿主隔离初始化、启动、停止和主要定时回调的异常。

Program.cs 为宿主，Runtime.cs 管理常驻与诊断，Contracts.cs 为扩展契约，Monitor.cs/Network.cs 处理认证，Tunnels.cs 管理隧道，Organizer.cs/OrganizerTools.cs 管理收藏与日程。图标由 assets/workbench.svg 与 IconBuilder.cs 生成，覆盖 16–256 px，用于可执行文件、窗口和托盘。

reference-vector.js 可读取自行获取的官方 Portal.js 生成无真实凭据的协议验证向量。Diagnostics.cs 是开发入口，不加入发行包。`build\TunnelTests.exe --live <配置路径>` 会建立真实测试隧道，仅在有授权且远端端口空闲时使用。

## 验证与维护

v1.2.0 已通过 78 项自动检查，并在 Windows 实测工作进程被终止后的恢复、两条 SSH 子进程重新建立、重复启动、关闭窗口常驻和主动退出保持停止。此前偶发退出未找到对应 Windows 崩溃记录，不能断言原始原因已定位。未进行真实 14 天到期等待、Windows 重启或 Explorer 重启验收。

维护采用唯一 main 分支、不可移动的版本标签和一个正式 Release 页面。新版置顶，保留历史说明及实际附件。update.json 提供版本、下载地址与摘要；当前应用不自动下载更新。发布前检查暂存区无私人信息，上传后下载校验 SHA-256。

卸载前先在“网络代理”中停止内核，取消登录启动并停止常驻，再删除便携目录。清除账户可用“删除已存凭据”。彻底清除配置需自行移除上述本地应用数据目录。

## 日用版与开发版同步

密码输入框下方会显示“已保存密码（Windows 加密）”。输入新密码时显示“尚未保存”；修改账号、删除密码或无法解密时分别提示下一步操作。输入框清空不会清除已保存的密码。

首次在本机配置日用安装（路径仅为示例）：

```powershell
.\build.ps1 -Test -SkipDeploy
.\deploy.ps1 -TargetPath 'D:\softwares\DesktopWorkbench' -DeliveryPath 'D:\Agent Workspaces\Delivery\desktop-workbench' -Register
```

这会创建桌面“工具工作台”快捷方式。原来已启用的登录启动入口会改为日用版。仅更新白名单文件，不清空 plugins，不复制或覆盖用户数据。相同摘要的运行中内核会被复用，更换内核版本前需先停止它。所有版本共享当前用户的 %LOCALAPPDATA%\DesktopWorkbench。

本机部署路径记录在不进入 Git 的 deploy.local.json。以后 `build.ps1 -Test` 全部通过后自动同步日用版和指定交付目录；原来在运行则恢复运行，原来主动退出则保持停止。`-SkipDeploy` 可仅验证构建，未通过测试的二进制不能部署。CI 没有本机路径配置，不执行本机安装。更新时仅短暂停止本工作台及其隧道。

隧道有活跃连接时，可用 `build.ps1 -Test -KeepRunning` 同步文件并保留当前日用会话。仅在构建目录与安装目录同盘时使用。旧进程继续运行，退出工作台后再次启动才会载入新版。运行中被 Windows 锁定的旧映像暂留在 build/ 的部署备份内，进程结束后可清理。

## v1.2.2 常用隧道与退出诊断

隧道保存后立即写入用户目录，界面显示已保存条数。启动时会复核空列表，提供重新加载按钮；每次保存维护 tunnels.json.bak，主文件缺失或损坏时读取有效备份。恢复后保存会保留损坏的原文件供排查。自动启动选项随常用隧道保存。

守护进程只在明确停止请求、系统关闭或检测到另一个工作实例时退出。工作进程即使返回 0，只要没有停止请求，也会恢复。日志新增启动、每分钟存活记录、窗口关闭原因和停止来源。旧日志不足以追溯之前未记录的退出，不能把代码中的恢复缺口当作已证实的历史原因。守护进程或整个进程树被外部强制终止时仍需重新启动应用。

部署后通过当前用户的按需任务 DesktopWorkbench.Launch 启动日用版，使常驻生命周期独立于开发终端。该任务没有定时或登录触发器，不提升权限、不保存密码、没有运行时长或电池供电限制。已有登录启动设置仍由应用管理；卸载时可移除此任务。

数据目录固定为 Windows 当前用户的原生 %LOCALAPPDATA%\DesktopWorkbench，与程序目录无关。整个便携程序目录可以移动，开发版、日用版和其他位置的副本共享同一份账户、隧道和日志。普通启动通过当前用户的临时按需任务进入原生环境，避免打包终端的 AppData 重定向；启动确认后立即删除临时任务，不需要安装服务或管理员权限。任务计划程序不可用时明确停止启动，不回退到其他数据目录。已有登录启动快捷方式在移动程序后需重新设置。换 Windows 用户或电脑时使用该用户自己的 AppData，DPAPI 密码需重新输入。首次升级可从旧的用户目录 .desktop-workbench 复制缺失配置和日志；验证迁移后可删除旧目录。

## 网址收藏

在左侧选择收藏夹，点击“添加网址”保存名称和网址。可新建、改名、删除空收藏夹；编辑网址时可移动到其他收藏夹。单击列表中的网址名称或点击“打开网址”，会交给系统默认浏览器打开。仅支持 HTTP / HTTPS，可省略 https://，不支持执行本地文件或脚本地址。删除记录需确认。

## 待办 / 日程

点击“添加记录”，填写标题、备注和可选日期时间。不勾选日期即可作为普通待办；记录按日期时间排序，无日期项排在最后。支持编辑、标为完成、恢复未完成、删除，以及未完成 / 全部 / 已完成筛选。过期且未完成的安排以文字和颜色标示。

日期时间按本机当地时间保存。本版用于记录，不发送到期提醒，也不做云端或日历同步。

两项工具共用唯一原生 `%LOCALAPPDATA%\DesktopWorkbench\organizer.json`，开发、交付与日用版读取同一份数据；仅在保存时创建文件。保存采用原子替换并保留 `.bak`；主文件损坏或丢失时恢复有效备份，两份都无法读取时禁止编辑并保留原文件。修复后点击“重新加载”。这些记录按普通本地文本保存，保护数据需备份该数据目录；发布包不包含个人收藏或待办。

## 系统优化与托盘清理

“系统优化”显示系统总内存和可用内存。点击“清理内存”，或右键工作台托盘图标直接选择“清理内存”。完成后显示前后可用内存、处理/跳过数量和耗时，并给出托盘通知。清理在后台运行，可以取消。页面与托盘共用单一任务，完成后间隔 60 秒才能再次运行，不做定时自动清理。Mihomo 进程始终排除在清理范围外。

通过 Windows 的 `EmptyWorkingSet` 回收空闲后台进程的驻留页，不结束、暂停、重启程序，也不删除文件。只处理当前用户、当前桌面会话的非系统进程，跳过关键/无权限进程、小于 64 MiB 的工作集，以及观测期间忙于 CPU 或 I/O 的进程。持续记录最近前台应用并保护其进程组；工作台自身和 SSH 子进程也受保护。操作前复核进程创建时间，避免 PID 重用；打开进程仅申请查询和工作集调整权限，不申请终止、挂起或写内存权限。

可以在页面保存额外排除的进程文件名，例如 `javaw.exe`、`blender.exe`。排除列表保存在唯一原生 AppData 数据目录的 `optimization.json`，开发、交付与日用版本共享；配置损坏时禁用清理，避免忽略原排除列表。

这不是释放应用仍持有的虚拟内存，也不是永久降低内存需求。应用再次访问这些页时可能发生软/硬缺页，短暂重新加载；繁忙负载可能很快回升，不保证速度提升或固定回收量。展示的是系统可用物理内存的实测净变化，可正可负；不把各进程工作集减少之和冒充系统释放量。Standby 缓存本来已包含在可用内存中，因此不强制清空系统待机/修改页列表，不修改虚拟内存或系统服务设置。

参考核验：PCL 官方公开源码的 [MemoryOptimize / MemoryOptimizeInternal](https://github.com/Meloong-Git/PCL/blob/0e0d12fdce6a2804916fb2be60e41144da637c18/Plain%20Craft%20Launcher%202/Pages/PageOther/PageOtherTest.xaml.vb) 仅有占位提示，不包含百宝箱的实际算法；本工具独立实现，未复制其代码或声称等同其内部实现。Windows 行为依据 [EmptyWorkingSet](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-emptyworkingset)、[工作集与缺页](https://learn.microsoft.com/en-us/windows/win32/memory/working-set) 和 [MEMORYSTATUSEX](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/ns-sysinfoapi-memorystatusex)。

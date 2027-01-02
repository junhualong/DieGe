# 开发与验证

## 源码入口

| 文件 | 职责 |
| --- | --- |
| [Program.cs](../src/Program.cs) 和 [Recovery/Wait.cs](../src/Recovery/Wait.cs) | 单实例、登录启动、退出信号和意外结束后的恢复 |
| [Library.cs](../src/Library.cs) 和 [DesktopSession.cs](../src/DesktopSession.cs) | 分组、快捷方式移动、文件身份核对、隐藏与还原 |
| [DesktopView.cs](../src/DesktopView.cs) 和 [DesktopPositions.cs](../src/DesktopPositions.cs) | 读取资源管理器桌面、记录和恢复图标位置 |
| [Windows.cs](../src/Windows.cs)、[Organizer.cs](../src/Organizer.cs) 和 [DesktopDrop.cs](../src/DesktopDrop.cs) | 跟踪桌面图标所在的窗口，调整集合和临时拖放区域的前后顺序 |
| [DesktopGrid.cs](../src/DesktopGrid.cs) 和 [NativeShift.cs](../src/NativeShift.cs) | 计算网格并驱动普通图标和集合让位 |
| [Views.cs](../src/Views.cs)、[Motion.cs](../src/Motion.cs) 和 [Frames.cs](../src/Frames.cs) | 复用面板、开合动画和滚动 |
| [QuickFind.cs](../src/QuickFind.cs) | 过滤当前清单、启动项目和定位到集合 |
| [ShortcutCheck.cs](../src/ShortcutCheck.cs) 和 [InstallEvidence.cs](../src/InstallEvidence.cs) | 只读解析快捷方式，核实目标、Windows 卸载记录和 Steam 游戏库 |
| [LinkMonitor.cs](../src/LinkMonitor.cs) 和 [LinkSync.cs](../src/LinkSync.cs) | 监听文件事件、合并重复通知、定时复查与移出前核验 |
| [SyncRestore.cs](../src/SyncRestore.cs) 和 [SyncSettings.cs](../src/SyncSettings.cs) | 管理同步选项和最近移除记录，恢复原分组或桌面副本 |
| [LinkReview.cs](../src/LinkReview.cs) | 显示异常原因、手动核验和备份入口 |
| [TileMove.cs](../src/TileMove.cs)、[Views.cs](../src/Views.cs) 和 [Drag.cs](../src/Drag.cs) | 校验鼠标按压状态，处理捕获丢失和松开事件，提交或撤销移位预览 |

## 同步规则

桌面变化会触发后台检查。定时器每 5 分钟补查一次，待确认的变化会更频繁地复查。只对原路径收纳的快捷方式启用自动移出。文件身份、内容摘要和应用目标用于识别重命名和更新后重新创建的快捷方式。

桌面链接消失至少等待 2 分钟。链接和本机目标都消失，或有软件、游戏卸载证据时，至少等待 15 分钟。两类情况均需要多次观察并在提交前复查。重启、长时间休眠、无法核对磁盘状态等情况会中断本轮计时。没有可靠安装记录时，仅目标缺失不会触发自动移出。

自动移出的副本和记录保留 30 天。恢复时优先放回原组，若原组已经解散，只有在确认剩余项目身份后才尝试重建。避免覆盖现有的同名文件。手动移出的备份使用单独目录。

### 输入恢复与保存失败

叠格沿用桌面拖放计时器，仅检查自己捕获的鼠标。按键已经松开时，先为排队中的 MouseUp 留出约 100 毫秒。仍未收到事件才取消本次操作，避免把预览位置写入布局。

同步提交前会保留上一份恢复副本。保存失败时撤回路径、文件身份和副本变更。恢复顺序由移除时的序号及仍待恢复的项目共同决定。读取缺少 `Rank` 的旧记录时，按集合和移除批次推算原有顺序。

## 可移植的测试

`scripts\test.ps1` 会重新编译带测试入口的程序。从仓库根目录运行 `.\scripts\test.ps1 -IncludeUI` 可依次执行下列十二组检查。需要 Windows 交互式桌面、本地可写目录和启用的系统窗口动画。测试鼠标捕获和原生托盘菜单时，请让测试窗口暂时保持焦点，期间不要按住鼠标。

| 测试参数 | 主要检查 |
| --- | --- |
| `--check-grid` | 边界、负坐标、图标大小、重复插入和相邻让位 |
| `--storage` | 文件移动、失败回滚、同名冲突、布局损坏与权限不足 |
| `--session` | 退出还原、再次收纳、替换保护、原位文件与工作目录 |
| `--upgrade` | 集合层级、工具窗口样式、输入状态、搜索、弹窗复用、坐标冲突和过期悬停回调 |
| `--check-motion` | 首帧、转向、屏幕边缘和动画结束条件 |
| `--check-switch` | 组间切换后的菜单、拖入和插入位置 |
| `--check-links` | 快捷方式解析、Steam 游戏库检查、后台扫描、手动移出和失败回滚 |
| `--check-sync` | 旧版布局迁移、文件监听、更新替换、卸载确认、过期清理与恢复 |
| `--check-input` | 轻微晃动、网格读取期间的释放、重复中断和移位回滚 |
| `--daily` | 软件更新期间移出另一项、文件锁定、分批恢复、旧记录兼容和多屏网格模拟 |
| `--daily-ui` | 刚启动时的点击、集合和内部图标漏收松开消息、连续开合和取消 |
| `--tray` | 在测试窗口中验证托盘菜单点击外部、Esc、切换焦点与选择命令 |

这套测试在临时目录创建模拟的个人桌面、公共桌面和布局。文件监听使用实际文件事件，长时间等待用测试时钟验证，卸载场景使用模拟的安装状态。权限测试仅修改临时目录的访问规则。测试不会卸载个人软件。公开测试集不包含读取个人布局和操纵真实桌面图标的本机诊断脚本。

### 在 Windows 桌面复核快捷键

1. 将普通应用窗口移到一个集合上方。按 Win + D，检查集合能否与普通桌面图标一起显示和点击。
2. 再做一轮测试，直接连续按两次 Win + D。确认原应用恢复后仍能遮住集合。
3. 分别在集合收起和展开时按 Alt + Tab。应用切换列表中应没有集合和面板。
4. 从托盘暂停收纳，按 Win + D，确认集合保持隐藏。恢复收纳后用两个临时快捷方式测试拖动建组、拖出与自动解散。

### 生成示例图

运行以下命令生成集合与搜索预览 `tests\sample.png`、快捷方式检查与恢复预览 `tests\sync.png`。示例图标、分组和移出记录来自 [SampleUi.cs](../tests/SampleUi.cs)。

```powershell
.\build.ps1 -Test
.\tests\DieGe.Tests.exe --sample
```

## 打包

版本分别取自主程序和恢复程序的 `AssemblyFileVersion`。更新版本时同步修改这两个字段及使用说明的首行。打包脚本检查版本号，将两个程序、使用说明、许可全文（`LICENSE.txt`）和授权声明（`NOTICE.txt`）装入 ZIP，逐项核验 SHA-256，再生成单独的校验文件。编译时间和程序集标识可能变化，请使用每次打包生成的校验文件。

## 参考项目

交互设计调研中参考了 [Pickets 的按需渲染](https://github.com/Creeptones/Pickets/blob/38052a30dd2cf9df6776ca03669803df340e1492/RenderFrameLoop.cs) 和 [DeskFolder 的展开与滚动逻辑](https://github.com/wohih/DeskFolder/blob/0cefbccdf8c64b5d471010cdb80f16002ebe21ac/Views/FolderWindow.xaml.cs#L1190-L1290)。叠格在自身 WPF 工程中实现相关功能，使用本地网格定位与文件属性恢复机制。

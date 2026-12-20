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

## 可移植的测试

`scripts\test.ps1` 会重新编译带测试入口的程序。从仓库根目录运行 `.\scripts\test.ps1 -IncludeUI` 可依次执行下列六组检查。需要 Windows 交互式桌面、本地可写目录和启用的系统窗口动画。若刚好在进行其他拖动，请先完成该操作。

| 测试参数 | 主要检查 |
| --- | --- |
| `--check-grid` | 边界、负坐标、图标大小、重复插入和相邻让位 |
| `--storage` | 文件移动、失败回滚、同名冲突、布局损坏与权限不足 |
| `--session` | 退出还原、再次收纳、替换保护、原位文件与工作目录 |
| `--upgrade` | 集合层级、工具窗口样式、输入状态、搜索、弹窗复用、坐标冲突和过期悬停回调 |
| `--check-motion` | 首帧、转向、屏幕边缘和动画结束条件 |
| `--check-switch` | 组间切换后的菜单、拖入和插入位置 |

这套测试自建模拟的个人桌面、公共桌面和布局目录。界面检查使用测试控件和测试程序。权限测试仅修改临时目录的访问规则。没有收录需要移动鼠标、读取个人配置或操作真实桌面文件的本机调试脚本。

### 在 Windows 桌面复核快捷键

1. 将普通应用窗口移到一个集合上方。按 Win + D，检查集合能否与普通桌面图标一起显示和点击。
2. 再做一轮测试，直接连续按两次 Win + D。确认原应用恢复后仍能遮住集合。
3. 分别在集合收起和展开时按 Alt + Tab。应用切换列表中应没有集合和面板。
4. 从托盘暂停收纳，按 Win + D，确认集合保持隐藏。恢复收纳后用两个临时快捷方式测试拖动建组、拖出与自动解散。

### 生成示例图

如要复现 README 的示例图，运行以下命令。图片输出为 `tests\sample.png`。示例图标和分组来自 [SampleUi.cs](../tests/SampleUi.cs)。

```powershell
.\build.ps1 -Test
.\tests\DieGe.Tests.exe --sample
```

## 打包

版本分别取自主程序和恢复程序的 `AssemblyFileVersion`。更新版本时同步修改这两个字段及使用说明的首行。打包脚本检查版本号，将两个程序、使用说明、许可全文（`LICENSE.txt`）和授权声明（`NOTICE.txt`）装入 ZIP，逐项核验 SHA-256，再生成单独的校验文件。编译时间和程序集标识可能变化，请使用每次打包生成的校验文件。

## 参考项目

交互设计调研中参考了 [Pickets 的按需渲染](https://github.com/Creeptones/Pickets/blob/38052a30dd2cf9df6776ca03669803df340e1492/RenderFrameLoop.cs) 和 [DeskFolder 的展开与滚动逻辑](https://github.com/wohih/DeskFolder/blob/0cefbccdf8c64b5d471010cdb80f16002ebe21ac/Views/FolderWindow.xaml.cs#L1190-L1290)。叠格在自身 WPF 工程中实现相关功能，使用本地网格定位与文件属性恢复机制。

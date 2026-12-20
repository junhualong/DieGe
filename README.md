<h1 align="center"><img src="docs/icon.png" width="34" height="34" alt="" align="absmiddle"> 叠格 · DieGe</h1>

<p align="center">把桌面图标收进一格，单击就在旁边展开。</p>

<p align="center">
  <a href="https://github.com/junhualong/DieGe/releases/download/v2.4.1/DieGe-v2.4.1-windows-x64.zip"><strong>下载 v2.4.1 · Windows x64</strong></a>
  · <a href="使用说明.txt">使用说明</a>
  · <a href="CHANGELOG.md">更新记录</a>
</p>

![把「音乐」拖到「视频」上组成「影音娱乐」，单击展开再收起，接着把集合拖到「相机」所在的格子，沿途四个图标向左让位。](docs/demo/walkthrough.gif)

<p align="center">
  分段回放　<a href="docs/demo/merge.gif">拖动建组</a>
  · <a href="docs/demo/expand.gif">展开收起</a>
  · <a href="docs/demo/reorder.gif">图标让位</a>
</p>

<p align="center"><sub>用脚本在模拟桌面上操作叠格 v2.4.0，录制实际控件和动画。为便于观察，过渡动画已放慢。</sub></p>

**v2.4.1 修复了两个桌面快捷键问题。** 按 <kbd>Win</kbd> + <kbd>D</kbd>，集合会和桌面图标一起显示。再按一次，应用窗口会回到集合上方。用 <kbd>Alt</kbd> + <kbd>Tab</kbd> 切换应用时，列表里不再出现集合和展开面板。

## 第一次使用

1. 从 [v2.4.1 发布页](https://github.com/junhualong/DieGe/releases/tag/v2.4.1) 下载 `DieGe-v2.4.1-windows-x64.zip`，将 `叠格.exe` 和 `叠格恢复.exe` 解压到同一固定目录。
2. 用普通用户权限运行 `叠格.exe`。初次启动时没有预设集合，看到托盘图标就可以开始拖动。
3. 把一个快捷方式拖到另一个快捷方式的**图案中心**，看到两个小图标后松手。
4. 单击集合，再点面板里的图标打开项目。再点一次集合、点击面板外或按 <kbd>Esc</kbd> 即可收起。

要一次整理多个项目，右键托盘图标，选择「从桌面批量创建集合…」。

<details>
<summary>系统要求、下载校验与更新</summary>

当前版本在 Windows 11 x64 上验证，依赖 .NET Framework 4.8 和 Windows 资源管理器。下载包未做数字签名。可在下载目录运行以下命令，将结果与 [SHA256SUMS.txt](https://github.com/junhualong/DieGe/releases/download/v2.4.1/SHA256SUMS.txt) 核对。

```powershell
Get-FileHash -Algorithm SHA256 .\DieGe-v2.4.1-windows-x64.zip
```

解压后不会自动注册启动项。如需开机登录时运行，请参照[使用说明](使用说明.txt)的「登录启动」。更新前先从托盘正常退出，确认项目已恢复，再一起替换两个程序。

</details>

## 收纳、移位和搜索

- **继续收纳**　把快捷方式、桌面上的 EXE 或文件夹拖到已有集合上松手。悬停约 0.4 秒会展开面板，可以选定插入位置。
- **让图标挪位**　把集合拖到已有图标的格子上稍停，相邻的集合、文件夹和普通图标会滑开。拖动快捷方式时，对准目标图标下方的**名称**，或在开始拖动后按住 <kbd>Shift</kbd>，就能挪位。按 <kbd>Esc</kbd> 取消。
- **调整分组**　在面板内拖动排序，拖到其他集合换组，拖到桌面空白处移出。只剩一个项目时，集合自动解散。
- **跨集合搜索**　打开任意集合，按 <kbd>Ctrl</kbd> + <kbd>F</kbd> 或点放大镜，输入项目名或集合名。用方向键选择，按 <kbd>Enter</kbd> 打开，按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd> 定位到所在集合。也可从托盘菜单搜索。

要让普通图标和集合互相让位，请在桌面右键菜单的「查看」中关闭「自动排列图标」，保留「将图标与网格对齐」。回收站等系统图标仍由 Windows 管理。

<details>
<summary>查看集合面板和搜索窗口</summary>

![左侧展开「创作工具」，右侧按集合名搜索并选中「画册」](docs/preview.png)

两个窗口分别用实际控件和示例数据渲染后并排展示。

</details>

## 文件去向与桌面恢复

- **临时恢复桌面**　右键托盘图标，选择「退出叠格并显示桌面项目」。下次启动时会按原分组重新收纳。原位置被占用或显示器、网格发生变化时，Windows 可能另选空格。
- **永久取消分组**　选择「解散全部集合并还原…」。请确认项目已恢复，再移除程序。
- **意外退出**　恢复程序会尝试还原桌面。若两个进程都已结束，项目仍未显示或部分图标空白，可双击 `叠格恢复.exe`。恢复完成前请保留两个程序、布局和收纳目录。

### 收纳后，原文件在哪里？

**桌面快捷方式会移入收纳目录。** 个人桌面的 `.lnk` 和 `.url` 存放在桌面上一级目录的 `叠格收纳\快捷方式`，公共桌面的快捷方式存放在 `%LOCALAPPDATA%\DieGe\公共快捷方式`。

**桌面 EXE 和文件夹保留原路径。** 叠格只给顶层项目添加隐藏属性，必要时临时添加系统属性。桌面和资源管理器都会隐藏它。拖出或退出时会核对身份，撤销叠格添加的属性。改名或移动前请先拖出。

移动公共桌面的快捷方式会影响本机其他账户。若公共桌面无法写入，退出时会放回个人桌面。使用 OneDrive 等同步服务时，移动和属性变化可能同步到其他设备。布局保存在 `%LOCALAPPDATA%\DieGe\layout.xml`，请勿将个人布局、快捷方式或图标缓存提交到仓库。

## 从源码构建

叠格使用 C# 和 WPF 开发。在 Windows x64 的 PowerShell 中切换到仓库根目录。构建脚本调用系统的 .NET Framework 64 位编译器及 WPF 程序集，无需还原 NuGet 包。

```powershell
.\build.ps1
.\scripts\test.ps1
.\scripts\package.ps1
```

主程序与恢复程序生成在仓库根目录。打包命令把 ZIP 和校验文件写入 `out\`。测试脚本默认只检查网格算法。需要测试拖动、恢复、搜索和动画时，在启用窗口动画的交互式 Windows 桌面运行以下命令。测试使用临时目录，会短暂显示测试窗口并启动随测试编译的辅助程序。

```powershell
.\scripts\test.ps1 -IncludeUI
```

[测试说明与架构](docs/development.md) 记录了测试范围、示例界面生成方式和核心源文件。

## 开源许可

Copyright © 2026 junhualong

叠格的源码、构建脚本和程序（包括 v2.4.0 和 v2.4.1）按 [GNU 通用公共许可证第 3 版](LICENSE)（`GPL-3.0-only`）授权，可依照条款使用、修改和再分发。在法律允许的范围内，本软件不提供任何担保。详见[授权声明](NOTICE)。

[v2.4.1 对应源码及构建脚本](https://github.com/junhualong/DieGe/releases/download/v2.4.1/DieGe-v2.4.1-source.zip) 与 [GPL 第 3 版全文](https://github.com/junhualong/DieGe/releases/download/v2.4.1/LICENSE.txt) 在同一版本页提供。

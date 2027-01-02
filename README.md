<h1 align="center"><img src="docs/icon.png" width="34" height="34" alt="" align="absmiddle"> 叠格 · DieGe</h1>

<p align="center">把两个 Windows 桌面快捷方式拖到一起，收进一格。单击就近展开，拖动时相邻图标自动让位。</p>

<p align="center">
  <a href="https://github.com/junhualong/DieGe/releases/download/v2.6.2/DieGe-v2.6.2-windows-x64.zip"><strong>下载 v2.6.2 · Windows x64</strong></a>
  · <a href="https://github.com/junhualong/DieGe/releases/tag/v2.6.2">版本说明</a>
  · <a href="https://github.com/junhualong/DieGe/releases/download/v2.6.2/DieGe-v2.6.2-source.zip">下载源码</a>
  · <a href="使用说明.txt">使用说明</a>
  · <a href="LICENSE">MIT 许可证</a>
</p>

![将「音乐」拖到「视频」上建组，展开并收起集合，再把集合移到「相机」所在的格子，沿途图标依次让位。](docs/demo/walkthrough.gif)

<p align="center">
  <a href="docs/demo/merge.gif">拖动建组</a>
  · <a href="docs/demo/expand.gif">展开收起</a>
  · <a href="docs/demo/reorder.gif">图标让位</a>
</p>

<p align="center"><sub>在模拟桌面上操作叠格 v2.4.0 录制的实际控件和动画，过渡已放慢。</sub></p>

## v2.6.2 · 点击卡住时自动恢复，软件更新时保留分组

- **点击和拖动**　刚登录时，轻微晃动鼠标仍算单击。即使系统漏发松开消息，叠格也会解除鼠标占用。中断拖动时，预览中的图标回到原位。
- **更新期间的两项集合**　例如「浏览器」和「邮件」在同一个集合里。浏览器更新时快捷方式暂时消失，这时拖出「邮件」，叠格会取消这次移出，保留原组和恢复副本。等更新结束就能重试。
- **按原顺序恢复**　从「最近移除」分批找回快捷方式，叠格会为尚未恢复的项目预留顺序。旧版的移除记录也可以继续使用。
- **保存失败时保护数据**　布局文件被占用时，撤销未保存的路径变更，保留上一份有效副本，并清理本次收纳失败产生的副本。

[查看全部改动](CHANGELOG.md) · [从旧版升级](#开始使用) · [下载校验文件](https://github.com/junhualong/DieGe/releases/download/v2.6.2/SHA256SUMS.txt)

## 开始使用

**首次使用**　下载 [Windows x64 压缩包](https://github.com/junhualong/DieGe/releases/download/v2.6.2/DieGe-v2.6.2-windows-x64.zip)，将 `叠格.exe` 和 `叠格恢复.exe` 解压到同一固定目录，用普通用户权限运行 `叠格.exe`。初次启动时没有预设集合，看到托盘图标就可以开始拖动。

**从旧版升级**　先在托盘选择「退出叠格并显示桌面项目」，确认图标已经恢复，再一起替换两个程序。保留原布局和收纳目录，重新启动即可沿用原有分组、顺序和别名。无需解散集合。建议升级前备份桌面文件和 `%LOCALAPPDATA%\DieGe`。

<details>
<summary>系统要求、校验下载与登录启动</summary>

已在 Windows 11 x64 上验证，依赖 .NET Framework 4.8 和 Windows 资源管理器。程序未做数字签名。在下载目录用 PowerShell 运行以下命令，将结果与 [SHA256SUMS.txt](https://github.com/junhualong/DieGe/releases/download/v2.6.2/SHA256SUMS.txt) 中的同名文件核对。

```powershell
Get-FileHash -Algorithm SHA256 .\DieGe-v2.6.2-windows-x64.zip
```

解压后不会自动注册启动项。需要登录时运行，请参照[使用说明](使用说明.txt)的「登录启动」。

</details>

## 桌面操作

| 想做什么 | 操作 |
| --- | --- |
| 新建集合 | 把一个快捷方式拖到另一个快捷方式的**图案中心**，看到合并预览后松手。也可以从托盘批量创建。 |
| 打开与收起 | 单击集合，再点其中的图标打开项目。再次单击集合、点击外部或按 <kbd>Esc</kbd> 收起。 |
| 收纳或排序 | 将快捷方式、桌面 EXE 或文件夹拖入集合。悬停约 0.4 秒可展开并选择插入位置。 |
| 挪动图标 | 拖到目标图标下方的**名称**，或开始拖动后按住 <kbd>Shift</kbd>。相邻的图标、文件夹和集合会让位，按 <kbd>Esc</kbd> 取消。 |
| 移出或换组 | 拖到桌面空白处即可移出，拖到另一个集合即可换组。只剩一项时自动解散。若剩余项目正在更新、暂时无法核验，本次移出会取消。 |
| 跨集合搜索 | 打开集合后按 <kbd>Ctrl</kbd> + <kbd>F</kbd>，输入项目名或集合名。按 <kbd>Enter</kbd> 打开，按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd> 定位。 |
| 显示桌面 | <kbd>Win</kbd> + <kbd>D</kbd> 时集合随桌面显示。用 <kbd>Alt</kbd> + <kbd>Tab</kbd> 切换应用时，集合和展开面板不占用切换位置。 |

要让普通图标与集合互相让位，请在桌面右键菜单的「查看」中关闭「自动排列图标」，保留「将图标与网格对齐」。回收站等系统图标仍由 Windows 管理。

<details>
<summary>查看集合面板和跨集合搜索</summary>

![左侧展开「创作工具」，右侧按集合名搜索并选中「画册」。](docs/preview.png)

</details>

## 快捷方式更新或删除后会怎样

收纳后，叠格优先把桌面快捷方式留在原路径，只隐藏图标。这样更新器仍能找到原来的快捷方式。软件更新时，叠格会等待并复查。软件卸载后，确认失效的快捷方式会移到**最近移除**。30 天内可以恢复，分批找回也会保留原有排列。

| 桌面上发生了什么 | 叠格会怎么做 |
| --- | --- |
| 手动删除快捷方式 | 至少复查 2 分钟。若本机目标也消失，延长到至少 15 分钟。 |
| 更新器替换了快捷方式 | 核对文件内容和目标，匹配后尽量接回原来的集合和顺序。 |
| 程序文件暂时找不到 | 保留项目并标记。只有此前核实过安装、程序和对应安装记录都消失，才会在至少 15 分钟的复查后自动移出。 |
| 卸载 Steam 游戏 | Steam 明确标记未安装，各库都可访问且均缺少安装清单时，再持续复查至少 15 分钟。 |
| 磁盘离线、权限不足或状态不明 | 暂停判断。没有可靠安装记录的程序，单凭目标缺失不会被自动移出。 |

右键托盘图标，选择 **「检查失效快捷方式…」** 查看原因，按 <kbd>F5</kbd> 立即复查。打开 **「同步设置与最近移除…」** 可以分别开关三类同步，或点击「恢复」找回快捷方式。恢复快捷方式不会重新安装软件。

![v2.6.0 快捷方式检查和同步设置。左侧区分目标不存在、快捷方式丢失及未核实项目，右侧可以设置同步并恢复最近移除的快捷方式。](docs/sync.png)

<sub>两个窗口使用 v2.6.0 的实际控件和示例数据渲染。自动移出只针对原路径收纳的桌面快捷方式，目标程序和文件夹保持原样。</sub>

## 文件去向与桌面恢复

- **原路径收纳**　桌面上的 `.lnk`、`.url` 优先沿用原路径。桌面 EXE 和真实文件夹也留在原处。叠格只修改顶层显示属性，必要时临时添加系统属性。拖出或退出时会核对身份并撤销自己添加的属性。
- **兼容模式**　无法设置显示属性或关闭原路径选项时，快捷方式会尝试使用旧收纳目录。个人桌面使用上一级目录下的 `叠格收纳\快捷方式`，公共桌面使用 `%LOCALAPPDATA%\DieGe\公共快捷方式`。公共桌面无法写入时，旧版还原的快捷方式可能位于个人桌面。
- **检查与恢复**　启动后后台检查，监听桌面变化，平时每 5 分钟复查。自动移出的快捷方式保留 30 天。手动在检查窗口确认移出的快捷方式另存于 `%LOCALAPPDATA%\DieGe\已移出的快捷方式`。检查不会启动目标或访问网页。
- **暂时退出**　从托盘选择「退出叠格并显示桌面项目」。下次启动会按原分组重新收纳。网格变化或原位置被占用时，Windows 可能另选位置。
- **卸载叠格**　先选择「解散全部集合并还原…」，确认项目已恢复，再退出并移除程序。异常退出后仍有图标未显示，可双击 `叠格恢复.exe`。

公共桌面的更改会影响其他账户。OneDrive 等服务可能同步文件移动和属性变化。布局保存在 `%LOCALAPPDATA%\DieGe\layout.xml`。反馈问题时请勿公开个人布局、快捷方式或图标缓存。

## 从源码构建

叠格使用 C# 和 WPF 开发。Windows x64 上可直接调用系统的 .NET Framework 64 位编译器和 WPF 程序集，无需还原 NuGet 包。在仓库根目录打开 PowerShell 运行以下命令。

```powershell
.\build.ps1
.\scripts\test.ps1
.\scripts\package.ps1
```

主程序和恢复程序生成在仓库根目录，打包结果写入 `out\`。测试脚本默认只检查网格算法。运行 `.\scripts\test.ps1 -IncludeUI` 可在启用窗口动画的交互式桌面执行全部测试，期间会短暂显示窗口。详见[开发与验证](docs/development.md)。

[完整更新记录](CHANGELOG.md) · [v2.6.2 源码和构建脚本](https://github.com/junhualong/DieGe/releases/download/v2.6.2/DieGe-v2.6.2-source.zip) · [报告问题](https://github.com/junhualong/DieGe/issues)

## 开源许可

Copyright © 2026 junhualong · [MIT License](LICENSE) · [授权声明](NOTICE)

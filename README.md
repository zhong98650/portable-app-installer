<div align="center">
  <img src="docs/images/logo.png" width="180" alt="便携应用安装器图标">
  <h1>便携应用安装器</h1>
  <p>把可解包的 Windows 安装程序转换为便携应用目录，并补齐快捷方式、MSIX、PATH、自启动和卸载入口。</p>
  <p>
    <a href="https://github.com/zhong98650/portable-app-installer/releases/latest/download/AppInstaller.exe"><strong>下载免安装版 AppInstaller.exe</strong></a>
    ·
    <a href="#使用方法">使用方法</a>
    ·
    <a href="#工作原理">工作原理</a>
  </p>
  <p>
    <img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows">
    <img alt=".NET" src="https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet">
    <img alt="License" src="https://img.shields.io/badge/license-MIT-green">
  </p>
</div>

## 为什么做这个 Demo

有些安装包会因为损坏、安装逻辑不兼容，或电脑上的软件安装策略而无法正常执行。对于本身包含完整应用文件的安装器，可以先提取文件，再由本程序补齐 Windows 集成步骤。

> 本项目仅用于你有权安装和使用的软件、个人电脑及测试环境。组织管理的设备应遵守管理员制定的软件安装策略，不应使用本项目绕过安全控制。

## 效果展示

<table>
  <tr>
    <td align="center"><strong>1. 原安装程序无法执行</strong></td>
    <td align="center"><strong>2. 识别格式并提取应用</strong></td>
  </tr>
  <tr>
    <td><img src="docs/images/01-policy-blocked.png" alt="原安装程序无法执行"></td>
    <td><img src="docs/images/02-installer-working.png" alt="便携应用安装器正在处理"></td>
  </tr>
  <tr>
    <td align="center"><strong>3. 写入 Windows 卸载入口</strong></td>
    <td align="center"><strong>4. 应用可以正常运行</strong></td>
  </tr>
  <tr>
    <td><img src="docs/images/03-installed-apps.png" alt="应用出现在应用和功能中"></td>
    <td><img src="docs/images/04-app-running.png" alt="应用正常运行"></td>
  </tr>
</table>

## 主要功能

- 自动检测 NSIS、Inno Setup、Squirrel/Electron、MSI、MSIX/AppX、ZIP、7Z、RAR 和普通 EXE。
- 递归展开 `.7z`、`.nupkg` 等嵌套载荷。
- 结合包名、产品版本信息、文件大小、目录层级和辅助程序特征匹配主 EXE。
- 默认复制到 `C:\Program Files\应用名称`，并保留主程序相对目录结构。
- 可选创建开始菜单/桌面快捷方式、开机自启动、当前用户 PATH 和文件关联。
- 自动安装随包 MSIX/AppX 组件和注册 `AppxManifest.xml`。
- 在 Windows“已安装的应用”中创建卸载入口，并清理快捷方式、PATH、自启动和 MSIX。
- 自包含单文件发布：目标电脑无需预装 .NET 或 7-Zip。

## 使用方法

1. 从 [Releases](https://github.com/zhong98650/portable-app-installer/releases/latest) 下载 `AppInstaller.exe`。
2. 双击运行并通过 Windows UAC 确认。写入 Program Files、安装 MSIX 和创建系统集成需要管理员权限。
3. 选择或拖入安装包，检查自动生成的目标目录。
4. 按需要选择快捷方式、自启动、PATH、MSIX 和卸载入口。
5. 点击“开始安装”，在下方日志中查看匹配和处理过程。

支持 Windows 10/11 x64。程序自身是免安装版，但它安装的目标应用是否能便携运行，取决于目标软件的内部结构和依赖。

## 工作原理

```mermaid
flowchart LR
    A["选择安装包"] --> B["读取文件头与安装器标记"]
    B --> C{"安装包类型"}
    C -->|"NSIS / Inno / Squirrel / 7Z / RAR"| D["内嵌 7-Zip 解包"]
    C -->|"ZIP"| E[".NET 内置解包"]
    C -->|"MSI"| F["MSI 管理映像提取"]
    C -->|"MSIX / AppX"| G["Windows 部署服务"]
    D --> H["递归展开嵌套载荷"]
    E --> H
    F --> H
    H --> I["候选 EXE 评分与主程序匹配"]
    I --> J["复制完整应用根目录"]
    J --> K["MSIX / Manifest / PATH / 自启动"]
    K --> L["快捷方式、文件关联与卸载入口"]
```

### 1. 格式识别

程序先读取文件扩展名、魔数和 PE 引导区中的安装器标记。即使安装包扩展名被修改，也能识别常见的 MSI、ZIP、7Z、RAR 和 PE 自解压格式。

### 2. 解包与嵌套载荷

7-Zip 命令行组件被嵌入最终 EXE，运行时释放到临时目录。外层解包后，程序继续查找 Squirrel 的 `.nupkg`、NSIS 常见的 `app-*.7z` 等载荷，最多递归三层并限制处理数量。

### 3. 主程序匹配

不能只选择“最大的 EXE”，因为安装包里往往还有卸载器、更新器和运行库。匹配器会综合以下信号打分：

- EXE 名称和安装包名称是否接近；
- 文件版本中的 `ProductName` 和原始文件名；
- 文件大小、目录深度和 `app-*`/`current` 等目录特征；
- 是否位于 `$PLUGINSDIR`、redist、installer 等辅助目录；
- 是否以 setup、update、uninstall、crashpad 等辅助程序名称开头。

### 4. Windows 集成

文件复制完成后，程序会把随包 MSIX/AppX 复制到最终目录再安装，避免临时目录删除后组件失效；随后按用户选项写入当前用户注册表、PATH、快捷方式和卸载信息。

## 支持策略与兼容性

| 类型 | 优先策略 | 无法提取时 |
| --- | --- | --- |
| NSIS / Inno Setup | 直接解包 | 使用对应静默参数运行原安装器 |
| Squirrel / Electron | 解包并展开 `.nupkg` | 回退原安装器 |
| MSI | 管理安装模式提取 | Windows Installer 标准安装 |
| MSIX / AppX / Bundle | Windows 部署服务安装 | 显示签名或依赖错误 |
| ZIP / 7Z / RAR | 解压后匹配主程序 | 显示无法提取或匹配错误 |
| 普通 EXE | 尝试解包；独立程序直接复制 | 疑似安装器时保留交互回退 |

Windows EXE 安装器没有统一内部格式。驱动、系统服务、带授权组件、依赖专用运行库或需要自定义安装动作的软件，通常必须使用原厂安装程序，本项目不能保证所有 EXE 都能“解压即用”。

## 从源码构建

需要 Windows 和 .NET 8 SDK：

```powershell
dotnet publish .\AppInstaller\AppInstaller.csproj -c Release
```

输出位置：

```text
AppInstaller\bin\Release\net8.0-windows\win-x64\publish\AppInstaller.exe
```

发布配置启用了 `SelfContained`、`PublishSingleFile` 和单文件压缩。约 72 MB 的体积主要来自完整的 .NET Windows Desktop 运行时；这是目标电脑无需预装 .NET 的代价。

## 目录结构

```text
AppInstaller/
├─ Core/           # 格式识别、解包、主程序分析和安装编排
├─ Integration/    # MSIX、注册表、快捷方式和卸载器
├─ Ui/             # 自绘玻璃风格 WinForms 控件
├─ Assets/         # 壁纸与应用图标
├─ Tools/          # 内嵌 7-Zip 组件与许可证
├─ MainForm.cs
└─ AppInstaller.csproj
```

## 许可证

项目源码使用 [MIT License](LICENSE)。内嵌的 7-Zip 由 Igor Pavlov 发布，采用 GNU LGPL 并包含 unRAR 限制，许可证原文见 `AppInstaller/Tools/7zip-License.txt`。

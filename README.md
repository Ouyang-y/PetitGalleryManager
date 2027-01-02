<div align="center">

<img src="assets/icon/output/PetitGalleryManager_icon_1024.png" alt="PetitGalleryManager" width="180" height="180" />

# PetitGalleryManager

**星布谷地外置图库管理**

![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-237483)
![.NET](https://img.shields.io/badge/.NET-4.8-512BD4)
![Version](https://img.shields.io/badge/version-1.0.0-2f7d57)

面向《星布谷地》的非官方 Windows 本地图库管理工具。

</div>

## 快速开始

公用版 v1.0.0 适用于 Windows 10 / 11，需要 .NET Framework 4.8。用户版压缩包 `PetitGalleryManager-v1.0.0-Windows.zip` 解压后可直接运行。可在 [GitHub Releases](https://github.com/Ouyang-y/PetitGalleryManager/releases) 查看发布情况。下载源码的用户请按文末说明构建。

1. 双击 `release\星布谷地外置图库管理.exe`。
2. 首次启动按引导选择 **外置图库根目录**、**PetitPlanet Game** 根目录和 **UID**。
   - 选择游戏根目录后，软件会自动定位到 `PetitPlanet_Data\Persistent\PhData`。
   - 外置图库请选择游戏目录以外的独立文件夹。目录、UID 和显示偏好保存在本机的 `%APPDATA%\PetitGalleryAssistant\settings.json`。
   - 首次操作前请核对目录和 UID。
3. 两个目录和 UID 就绪后会自动进入图库；外置条目缺少 `已还原` 图片时会自动解码补齐。

**操作前请备份。** 建议退出游戏再导入或清理。首次导出可保留内置数据，确认备份可用后再清理。标有「外置已有」仅表示编号相同，不保证文件内容一致或备份完整。

## 相册分类（开发版 v1.1.0）

用左侧下拉框筛选本地、分享或待确认。右键卡片可校正分类，标签保存在本机设置目录的 `album-<UID>.tsv` 中，按 UID 和编号匹配。无记录的编号显示待确认。推断标签仅供参考，导入前请对照游戏核实。修改标签不会改变游戏中的拍摄者或相册归属。

## 浏览和清理内置图库

外置图库和「清理内置」共用卡片布局。左侧导航下方的编号搜索、排序和缩略图大小对两页同时生效，切换页面时保留搜索内容。两页的筛选和勾选互相独立。双击卡片或点击放大镜，优先打开预览图。

按住滚动条拖动时，两页都会显示当前位置的缩略图和编号。松开后恢复完整卡片。外置图库可在设置中切换卡片图片来源。

清理页标有「外置已有」的编号直接显示外置副本。点击右上角「加载内置预览」后，程序只读复制当前 UID 全部未外置编号的 `.tn` 和 `.up` 到系统临时目录中的独立缓存，再从缓存解码。筛选和勾选不影响复制范围。原图 `.cache` 不参与临时预览。

按钮上的数字是当前 UID 仍需加载的编号数。加载后显示「已加载预览」，有未成功的编号时可重试。只有原图、没有缩略图和预览图的未外置编号无法临时预览。

清理页卡片优先用缩略图，放大优先用预览图，缺一时使用另一种。重新加载图库、更换 UID 或正常退出时清理缓存。预览不会修改游戏文件或写入外置图库。删除内置数据需要单独选中并确认。

## 三个主操作

### 导出到外置图库

将当前 UID 的内置图库导出到外置图库。

- 可选导出范围、跳过或覆盖已有编号，以及导出后是否删除内置数据。
- 复制 `.cache / .tn / .up`，并把原图、缩略图、预览写入外置的 `已还原`。
- 覆盖会替换同编号文件；内置图通常比外置图分辨率低，覆盖前请确认。导出时不限制两类的合计数量。

### 导入到内置图库

将选中的外置条目导入内置图库。

- 只把 `.cache / .tn / .up` 复制到 `PhData\<UID>\`，不修改外置文件；内置已有编号跳过且不覆盖。
- 本地、分享各 100 张，按本机标签分别估算导入容量。待确认编号在两类各预留一个位置。容量不足时可取消勾选超出的照片。
- 检测到游戏正在运行时，会提示退出并确认是否继续。

### 导出到 .zip

- 默认保存至 `外置图库根目录\图库导出_yyyyMMdd_HHmmss.zip`，文件名不含 UID。
- 默认包含原图、缩略图、预览；可选附带 `.cache / .tn / .up` 和清单 CSV。
- 可选择导出选中或全部图片，并选择压缩方式和保存位置。
- ZIP 内保留真实角色名与扩展名；缺失的文件会跳过并记录。

## 目录结构

外置图库按 UID 分文件夹，每个编号正常都有附属文件和三张图片：

```text
外置图库根目录\
└─<UID>\
   ├─1796408034866.cache
   ├─1796408034866.tn
   ├─1796408034866.up
   └─已还原\
       ├─1796408034866_原图.png
       ├─1796408034866_缩略图.jpg
       └─1796408034866_预览.jpg
```

内置图库位于：

```text
PetitPlanet Game\
└─PetitPlanet_Data\Persistent\PhData\
   └─<UID>\
      ├─1796408034866.cache
      ├─1796408034866.tn
      └─1796408034866.up
```

## 项目结构

- `src/GalleryAssistant/`：WPF 程序源码（.NET Framework 4.8）。
- `tests/CoreTests/`：核心规则测试。
- `assets/icon/`：图标设计、生成脚本、成品与预览。
- `tools/`：开发辅助脚本。
- `LICENSE`：项目代码采用 [MIT 许可证](LICENSE)。游戏截图及相关美术素材的权利归原权利人所有。

## 从源码构建

在 Windows 安装 .NET SDK 和 .NET Framework 4.8 开发人员包，在项目根目录执行以下命令。

```powershell
dotnet build src/GalleryAssistant -c Release
dotnet run --project tests/CoreTests -c Release
```

生成的程序在 `src\GalleryAssistant\bin\Release\net48\`。测试创建独立的模拟图库，不需要选择实际游戏目录。图标已随源码提供，只有重新生成图标时才需要 Python、NumPy 和 Pillow。

[查看公用版更新记录](CHANGELOG.md)

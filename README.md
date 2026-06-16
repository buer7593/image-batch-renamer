# 图片批量命名工具

这是一个 Windows 本地图片批量重命名工具，使用 C# WinForms 开发。工具支持批量导入图片、配置命名规则、预览新旧文件名、检测命名冲突、执行批量重命名和撤销上一次操作。

## 项目信息

- 本地项目位置：`G:\Wrok\提效工具目录\图片批量命名工具`
- GitHub 私有仓库：`https://github.com/buer7593/image-batch-renamer`
- 主要源码：`src\Program.cs`
- 构建产物：`bin\图片批量命名工具.exe`

## 功能

- 中文 WinForms 界面
- 选择指定图片文件
- 选择图片文件夹导入
- 多次添加不同文件夹里的图片
- 拖拽图片到窗口中追加
- 可选包含子文件夹
- 支持 JPG、JPEG、PNG、WEBP、BMP、GIF、TIF、TIFF、HEIC、AVIF 等常见图片格式
- 可配置名称前缀、起始编号、编号位数、分隔符
- 可选择是否保留原文件名
- 可按文件名、修改时间、文件大小排序
- 可统一扩展名大小写
- 可加入当天日期
- 自动清理非法文件名字符
- 执行前预览新旧文件名
- 自动检测名称重复和目标文件已存在
- 支持撤销上一次批量重命名
- 支持安装 Windows 右键菜单
- 右键多选图片时会合并到同一个窗口，避免一张图弹一个窗口

## 使用方式

双击运行：

```text
bin\图片批量命名工具.exe
```

也可以双击：

```text
run.bat
```

`run.bat` 会优先启动已构建好的 exe。

## 建议流程

1. 双击 `run.bat` 或 `bin\图片批量命名工具.exe`
2. 点击“选择图片”选择指定图片，或点击“添加图片”继续追加其他文件夹里的图片
3. 设置命名规则
4. 确认右侧预览没有冲突
5. 点击“开始重命名”

## 构建

在 PowerShell 中执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "G:\Wrok\提效工具目录\图片批量命名工具\build-exe.ps1"
```

也可以双击：

```text
build-exe.bat
```

构建成功后会生成：

```text
bin\图片批量命名工具.exe
```

## 右键菜单

双击安装：

```text
安装右键菜单.bat
```

或在 PowerShell 中执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "G:\Wrok\提效工具目录\图片批量命名工具\InstallContextMenu.ps1"
```

安装后支持：

- 右键文件夹，选择“图片批量命名”
- 在文件夹空白处右键，选择“图片批量命名”
- 选中图片后右键，选择“图片批量命名”
- 多选图片后右键启动，并合并到同一个主窗口

卸载右键菜单：

```text
卸载右键菜单.bat
```

## 仓库内容

当前仓库只提交维护项目需要的源码和脚本：

- `src\Program.cs`
- `README.md`
- `build-exe.ps1`
- `build-exe.bat`
- `run.bat`
- `InstallContextMenu.ps1`
- `UninstallContextMenu.ps1`
- `安装右键菜单.bat`
- `卸载右键菜单.bat`

以下内容不提交到 Git：

- `bin\` 构建产物
- `obj\` 临时编译目录
- `exe-test.*.txt` 测试输出
- `周报-*.png` 汇报图片
- `交接文档.md` 内部交接资料
- `ImageBatchRenamer.ps1` 旧版实现

## 注意

- 重命名前请确认图片没有被其他软件占用。
- 如果目标文件名已存在，工具会阻止执行，避免覆盖已有文件。
- 撤销功能只针对当前窗口里刚执行的上一次重命名有效。
- 如果修改了右键菜单脚本，需要重新安装右键菜单后才会生效。
- 如果 exe 正在运行，重新构建可能失败，需要先关闭工具窗口。

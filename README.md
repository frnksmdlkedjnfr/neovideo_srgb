# yesvideo_srgb

基于 [guzenco/msovideo_srgb](https://github.com/guzenco/msovideo_srgb) 的 Windows 显示器校色工具派生版本。上游基线为 `9e0c9650bba1f7a5f5265c54afaa0b5115058652`，保留完整 Git 历史及 GPLv3 许可证。

## 运行

将 `yesvideo_srgb-1.0.0-win64.zip` 解压到当前用户可写的目录，运行 `yesvideo_srgb.exe`。需要 Windows 10 2004 或以上、x64、.NET Framework 4.8；GPU/MHC2 要求见[上游说明](docs/UPSTREAM_README.md)。程序关闭按钮与最小化按钮均收起到系统托盘；双击托盘图标或选择“显示”恢复，选择“退出”结束程序。

主窗口右下角可选择 English、简体中文、繁體中文或跟随系统语言，选择会保存。现有 `config.xml` 可以沿用。显示器硬件值与 Windows HDR 文件选择保存在独立的 `hardware.xml` 中，按显示器设备路径区分，不跟随共用预设。

## HDR / SDR 切换

HDR 开启时自动停止 SDR 色域限制，不生成 HDR 色域转换；回到 SDR 后恢复先前的限制设置。模式切换期间取消旧显示器对象的待执行操作，过时的驱动错误不再弹窗。真实的驱动清理失败显示在主窗口状态中。

在“高级 → Windows HDR 校色”选择**为这台显示器准备的 Windows HDR 校色文件**。进入 HDR 后，程序读取 Windows 的有效 HDR 默认关联；必要时安装并设置所选文件，再回读文件名并比较所选文件与已安装文件的 SHA-256。未指定预期文件时，仅报告正在使用的文件，不声称已经核验正确；缺少文件、内容不同或 API 失败均显示状态。此核验确认 Windows 的文件关联与文件内容，不等同于仪器测量显示器输出。请保留所选文件的原始路径供后续核验。

旧版 HDR 测量 ICC、PQ 校准和静态元数据转换选项不再执行，旧配置键仍保留以兼容现有配置。HDR 由 Windows 管理校色。

## 自定义白点

“高级 → SDR → 目标白点 → 自定义”下方提供蓝/黄和绿/洋红滑块。滑块与 xy 坐标双向联动，并显示估算相关色温。SDR clamp 已启用时，拖动后约 200 ms 更新预览；取消窗口会恢复原设置，确定后保存。未启用 clamp 时只修改编辑值。

滑块是以 D65 为中心、在 CIE xy 空间中正交的精调方向；正值分别偏黄、偏洋红。色温使用 McCamy 近似，并检查与黑体轨迹的距离；远离适用范围时不显示误导性的 Kelvin 数值。显示器实际白点仍需测色仪确认。

## 显示器硬件控制

在显示器菜单启用 DDC/CI，然后打开“高级 → 显示器控制”。点击“自动匹配 / 读取”读取 MCCS 能力表并探测标准 VCP：亮度 `10`、对比度 `12`、红 `16`、绿 `18`、蓝 `1A`（均为十六进制）。能力表不可用时仍尝试读取这些标准代码。

可以编辑名称、VCP 代码及数值，或新增自定义 VCP 行。点击该行“设置”写入并回读确认。仅支持可读取、范围有效的 Set Parameter 代码；具体厂商的私有码不能从能力表推断其语义，需按显示器文档手动改码。显示器在 HDR 或预设模式锁定 RGB/对比度时，会显示不可用。

勾选每行“选择”，再点击“守护所选数值”，会读取当前硬件值作为目标。已守护行的“设置”操作会更新其目标值。停止守护或删除所选行会移除相应守护。硬件操作立即生效，不受高级窗口的取消按钮撤销。

守护仅在启动、显示设置变化、唤醒、系统恢复、重新连接和解锁后进行三次有限检查（约 2、6、14 秒），空闲时不轮询。每次重新按设备路径定位显示器并打开新的物理句柄；读到漂移才写回，再回读验证。无法唯一对应物理屏幕（如复制桌面或某些 MST 配置）时停止写入。完全无 Windows 事件的断电/硬件菜单改动不会立即被发现；点击“重新应用”可主动触发检查。

## 构建与测试

安装 .NET 8 SDK 后执行：

```sh
dotnet test tests/yesvideo_srgb.Tests.csproj -c Release --logger "trx;LogFileName=unit-tests.trx"
dotnet build msovideo_srgb/msovideo_srgb.csproj -c Release
python scripts/package.py
```

构建结果为 .NET Framework 4.8 x64 程序，无需在目标电脑安装 .NET 8。Windows 可额外运行：

```powershell
dotnet build tests/WindowsSmoke/WindowsSmoke.csproj -c Release
tests/WindowsSmoke/bin/Release/net48/WindowsSmoke.exe
```

CI 在 Windows 上执行单元测试、WPF 窗口冒烟检查、编译与打包。手动运行 `Publish release` 工作流会在所有检查通过后发布 v1.0.0。详见[测试记录](docs/VALIDATION.md)、[已知问题处理](docs/KNOWN_ISSUES.md)和[发布说明](docs/RELEASE_NOTES.md)。

原有 `-force`、`-minimize`、`-autoclose`、`-preset=<id>` 参数继续支持。

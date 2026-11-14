# yesvideo_srgb v1.0.0

基于 guzenco/msovideo_srgb 的 `9e0c9650bba1f7a5f5265c54afaa0b5115058652`。

- HDR 下暂停 SDR clamp，返回 SDR 后恢复；Windows HDR 配置回读及文件内容核验。
- 自定义白点蓝/黄、绿/洋红滑块、xy 联动、色温估算及 SDR 预览。
- DDC/CI 亮度、对比度、RGB 与自定义 VCP 控制，范围检查及写入回读。
- 按显示事件触发的 VCP 守护，显示器重连时重新定位，空闲时不轮询。
- 关闭按钮收起到托盘，托盘显示/退出；简体中文、繁體中文与英语。
- NVAPI `-104` 的受控 MHC2 回退、多屏共享源保护及输入/通知修复。

Windows x64 / .NET Framework 4.8。请解压到可写目录。硬件更改立即生效；HDR 文件需由用户为相应显示器指定。目标 GPU、HDR 和 DDC/CI 仍需实际硬件验收，详见附带的 KNOWN_ISSUES.md 与 VALIDATION.md。

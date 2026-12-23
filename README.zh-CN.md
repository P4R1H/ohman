<p align="center"><img src="docs/hero.png" alt="Ohman 界面：性能模式、实时温度与风扇转速、风扇曲线、键盘灯效编辑器以及游戏基准测试结果"></p>

<p align="center">
<a href="https://github.com/P4R1H/Ohman/releases/latest/download/Ohman.exe"><img alt="下载 Ohman.exe" src="https://img.shields.io/badge/%E4%B8%8B%E8%BD%BD%20Ohman.exe-3F8CFF?style=for-the-badge&logo=windows&logoColor=white"></a>
&nbsp;
<a href="https://ohmanapp.github.io/"><img alt="官网" src="https://img.shields.io/badge/%E5%AE%98%E7%BD%91-21262D?style=for-the-badge"></a>
<a href="docs/laptops.md"><img alt="支持的机型" src="https://img.shields.io/badge/%E6%94%AF%E6%8C%81%E7%9A%84%E6%9C%BA%E5%9E%8B-21262D?style=for-the-badge"></a>
</p>

<p align="center"><a href="README.md">English</a> · 简体中文</p>

**Ohman** 是惠普**暗影精灵（OMEN）**与**光影精灵（Victus）**系列笔记本的开源 OMEN Gaming Hub 替代方案，支持 Windows 和 Linux。

花上万块买台笔记本，却还要被强制预装、塞满广告的软件绑架？Ohman 就是更好的选择。性能模式、风扇曲线、功耗调节、显卡切换、键盘灯效、游戏基准测试以及游戏内悬浮窗，全部集成在这个仅 1.7 MB 的可执行文件中。它通过与官方相同的固件接口，直接取代 OMEN Gaming Hub 和 OMEN Light Studio——没有广告、没有后台驻留服务，也无需登录账号。

## 功能

| | |
|---|---|
| **性能模式** | 节能 · 平衡 · 性能，支持一键切换，或通过 OMEN 键与快捷键切换。各模式会独立记忆对应的风扇模式、功耗增益及显卡设置。 |
| **风扇** | 支持自动（本机型预设曲线）、全速、分扇手动调节，以及自定义曲线：提供 7 个可拖拽控制点、最低转速下限与升速延迟设置，还支持为显卡单独设定独立曲线。 |
| **全速模式** | 风扇全速运行，并支持自动恢复：当核心温度低于 60°C 持续两分钟，或达到设定的 15 / 30 / 60 分钟后自动切回自动模式。 |
| **功耗增益** | 对应 OGH 的“智能性能增益”：在供 NVIDIA Dynamic Boost 调度的 CPU+GPU 总功耗上限基础上增加 0～15 W。 |
| **显卡功耗** | 基础 · 加速 · 最大，或跟随当前性能模式。 |
| **显卡切换** | 混合、Optimus、独显直连（MUX）或仅核显，具体选项视固件支持而定。 |
| **键盘灯光** | 按键盘实际发光效果实时绘制键位图。可选中单个按键、整行、分区或整个键盘进行调色；内置呼吸、循环、波浪等灯效，也可交由 Windows 动态光效接管。支持单区、四区及单键独立 RGB。 |
| **显示** | 支持调节屏幕刷新率，并可在仅使用电池时自动切换至最低刷新率。 |
| **基准测试** | 游戏中按 `Ctrl+Alt+R`：先预热，再测量平均帧率、1% 和 0.1% 低帧以及卡顿情况，同时记录温度、功耗与风扇转速。每次测试结果都会自动保存，并生成一张便于分享的成绩卡片。 |
| **悬浮窗** | 按 `Ctrl+Alt+O` 开关。在游戏画面上显示帧率、1% 低帧、帧时间、温度、功耗与风扇转速，有单行与卡片两种样式。不注入游戏。适用于 Windows 上的无边框或窗口化游戏。 |
| **实时数据** | 监测 CPU 与 GPU 温度、CPU 封装功耗、风扇转速、负载、频率及电池状态，并在系统托盘图标上实时显示 CPU 温度。 |
| **托盘** | 无需打开主窗口，即可快捷切换性能模式、风扇模式、键盘背光、屏幕刷新率及显卡模式。 |
| **OMEN 键** | 可自定义为打开控制面板、循环切换性能模式、开关全速风扇，或运行你指定的命令。 |
| **安全** | 温度保护：当风扇处于低速静音状态而 CPU 持续一分钟达到温度上限，或检测到风扇停转时，自动强制全速运行。此保护可手动关闭（关闭前会有提示）。 |
| **更新** | 新版本会在后台静默下载就绪，待你方便时前往设置重启即可完成更新。 |
| **驱动** | 可选组件。可在设置中一键安装 [PawnIO](https://pawnio.eu)（FanControl 与 LibreHardwareMonitor 均使用该驱动）。安装后可进一步读取 CPU 核心温度、功耗墙及降频原因。 |
| **Linux** | 同样的程序也能在 Linux 上运行，[详见下文](#linux)。 |

如需卸载：在设置中点击 **卸载** 即可。程序会撤销 Ohman 对系统所做的全部修改，将风扇和键盘控制权交还给固件，重新启用 OMEN Gaming Hub 的计划任务，并在删除自身配置与日志后退出；之后手动删除程序文件夹即可彻底清理。

## 安装

从 [Releases](../../releases/latest) 下载 `Ohman.exe` 并运行。由于调用固件接口需要底层权限，启动时会请求管理员权限；此后程序默认随 Windows 开机自启，可在设置中随时关闭。

### Linux

惠普并未为 Linux 提供 OMEN Gaming Hub，而 Ohman 同样支持 Linux 平台：

```
curl -fsSL https://github.com/P4R1H/Ohman/releases/latest/download/ohman-install.sh | sudo bash
```

详见 [docs/linux.md](docs/linux.md)（英文）。

## 支持的机型

**所有暗影精灵（OMEN）和光影精灵（Victus）笔记本均受支持。** Ohman 会自动读取固件信息并据此控制，当前固件不支持的功能选项将直接隐藏。

OMEN 15、16、17 · OMEN MAX 16 · OMEN Transcend 14 和 16 · Victus 15 和 16（包括 S 和 R 系列）。

各型号及对应的主板 ID 请见 [docs/laptops.md](docs/laptops.md)。如果你的机型遇到兼容性问题，欢迎提交 Issue（支持中文）。

## 风险

本软件虽经过大量测试，但仍会直接向笔记本固件发送控制指令，请自行承担使用风险。

## 许可证

代码采用 GPL-3.0-or-later 协议开源。OMEN 是 HP Inc. 的商标，本项目与惠普无关。

---

欢迎协助完善中文翻译：直接提交 PR 修改本文件即可。

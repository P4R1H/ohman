<p align="center"><img src="docs/hero.png" alt="Ohman 界面：模式、实时温度与风扇转速、风扇曲线、键盘灯光编辑和游戏基准测试结果"></p>

<p align="center">
<a href="https://github.com/P4R1H/Ohman/releases/latest/download/Ohman.exe"><img alt="下载 Ohman.exe" src="https://img.shields.io/badge/%E4%B8%8B%E8%BD%BD%20Ohman.exe-3F8CFF?style=for-the-badge&logo=windows&logoColor=white"></a>
&nbsp;
<a href="https://ohmanapp.github.io/"><img alt="官网" src="https://img.shields.io/badge/%E5%AE%98%E7%BD%91-21262D?style=for-the-badge"></a>
<a href="docs/laptops.md"><img alt="支持的机型" src="https://img.shields.io/badge/%E6%94%AF%E6%8C%81%E7%9A%84%E6%9C%BA%E5%9E%8B-21262D?style=for-the-badge"></a>
</p>

<p align="center"><a href="README.md">English</a> · 简体中文</p>

**Ohman** 是惠普 **暗影精灵（OMEN）** 和 **光影精灵（Victus）** 笔记本的开源 OMEN Gaming Hub 替代品，支持 Windows 和 Linux。

花了上万块买笔记本，却还要被强制安装、塞满广告的软件绑架？Ohman 就是替代方案。性能模式、风扇曲线、功耗、显卡切换、键盘灯光和游戏基准测试，全部在一个 1.6 MB 的 exe 里，取代 OMEN Gaming Hub 和 OMEN Light Studio，使用和它们相同的固件接口，没有广告、没有后台服务、不需要账号。

## 功能

| | |
|---|---|
| **性能模式** | 节能 · 平衡 · 性能，一键切换，也可以用 OMEN 键或快捷键。每个模式会记住自己的风扇、功耗增益和显卡设置。 |
| **风扇** | 自动（本机型自带曲线）、全速、手动单独调每个风扇，或者自定义曲线：七个可拖动的点、最低转速、启动延迟，还可以给显卡单独设一条曲线。 |
| **全速模式** | 风扇全速运行，并且能自动恢复：芯片低于 60° 两分钟后，或 15 / 30 / 60 分钟后回到自动。 |
| **功耗增益** | 对应 OGH 的“智能性能增益”：在 NVIDIA Dynamic Boost 使用的 CPU+GPU 总功耗上增加 0 到 15 W。 |
| **显卡功耗** | 基础 · 加速 · 最大，或跟随模式。 |
| **显卡切换** | 混合、Optimus、独显直连（MUX）或仅核显，以固件提供的为准。 |
| **键盘灯光** | 按键盘实际灯光画出的键盘。可以选一个键、一行、一个分区或整块键盘来调色；也有呼吸、循环、波浪效果，或交给 Windows 动态光效。支持单区、四区和单键 RGB。 |
| **显示** | 刷新率，可在用电池时自动切到最低刷新率。 |
| **基准测试** | 游戏中按 Ctrl+Alt+R：先预热，再测量平均帧率、1% 和 0.1% 低帧以及卡顿，同时记录温度、功耗和风扇。每次结果都会保存，并生成可分享的卡片。 |
| **实时数据** | CPU 和 GPU 温度、CPU 封装功耗、风扇转速、负载、频率、电池。托盘图标上显示 CPU 温度。 |
| **托盘** | 不用打开窗口就能切换模式、风扇、背光、刷新率和显卡。 |
| **OMEN 键** | 打开面板、切换模式、切换全速风扇，或运行你指定的命令。 |
| **安全** | 温度保护：CPU 在风扇安静时持续一分钟达到上限，或风扇停转时，自动全速。可以关闭（会有提示）。 |
| **更新** | 新版本在后台下载好，等你方便时在设置里重启即可更新。 |
| **驱动** | 可选。在设置里一键安装 [PawnIO](https://pawnio.eu)（FanControl 和 LibreHardwareMonitor 也用它）。装了之后可以读取 CPU 核心温度、功耗墙和降频原因。 |
| **Linux** | 同样的程序也能在 Linux 上运行。见下文。 |

卸载：在设置里点 **卸载**。它会撤销 Ohman 对电脑做的所有修改，把风扇和键盘交还给固件，重新启用 OMEN Gaming Hub 的计划任务，删除自己的设置和日志后退出。之后删除文件夹即可。

## 安装

从 [Releases](../../releases/latest) 下载 `Ohman.exe` 并运行。它需要管理员权限，因为固件接口需要。之后会随 Windows 启动，可以在设置里关闭。

### Linux

惠普没有为 Linux 提供 OMEN Gaming Hub，Ohman 可以：

```
curl -fsSL https://github.com/P4R1H/Ohman/releases/latest/download/ohman-install.sh | sudo bash
```

详见 [docs/linux.md](docs/linux.md)（英文）。

## 支持的机型

**所有暗影精灵（OMEN）和光影精灵（Victus）笔记本都支持。** Ohman 会读取固件信息并据此控制，固件不支持的功能会直接隐藏。

OMEN 15、16、17 · OMEN MAX 16 · OMEN Transcend 14 和 16 · Victus 15 和 16（包括 S 和 R 系列）。

每个型号和主板 ID 见 [docs/laptops.md](docs/laptops.md)。如果你的机型有问题，欢迎提交 issue（中文也可以）。

## 风险

本软件经过大量测试，但它仍然会向笔记本固件发送命令。使用风险自负。

## 许可证

代码采用 GPL-3.0-or-later。OMEN 是 HP Inc. 的商标，本项目与惠普无关。

---

中文翻译欢迎改进：直接提交 PR 修改本文件即可。

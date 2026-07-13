# BA TimeLiner II

## “BATL摸轴工具，来助你成为总力战高手！”

### [下载最新版本](https://github.com/giga-35b/BA_TimeLiner_II/releases/latest)

> 已知问题：当前版本在部分 Windows 10 电脑上可能发生启动后闪退或运行卡死。若遇到问题，请附上版本号、复现步骤及日志（./log下文件）提交 Issue。

#### 注意：本工具完全通过vibe coding实现，作者本人完全没有核验过代码。

若不当使用本工具，请自行承担后果，作者不负任何责任。

![banner](./rm_img/developing_site.png)

**README施工中......**

**本工具还未正式发布，欢迎你成为内测用户！若需要反馈bug/提出建议，请直接私信[联系作者](https://space.bilibili.com/15097920)**

如果你问为什么本工具叫BATL“2”的话……2年前古法编程的旧版考古指路：[BA_TimeLiner](https://github.com/giga-35b/BA_TimeLiner)（不要看，是屎山😭）



**------ 以下说明暂由人工智能生成，后续会逐步替换为能工智人生成的说明 ------**



BA TimeLiner II（简称 **BATL2**）是一款面向《蔚蓝档案》作战规划的 Windows 桌面工具。它以时间轴为核心，帮助用户编排和检查学生 EX 的释放顺序与时间点，并结合费用曲线、NS、Buff、受击、关卡事件及特殊机制等辅助信息完善作战记录。

当前项目仍在持续开发。文字轴导入会调用 DeepSeek API，并需要用户复核简称映射和解析候选项；解析结果不应被视为无需检查的最终答案。

## 主要功能

- 创建、编辑学生与关卡资料；
- 在可缩放时间轴上添加、拖动和编辑技能与事件；
- 计算和显示费用曲线，并处理部分学生及关卡特殊机制；
- 导入非规范中文文字轴，通过 LLM 辅助转换为作战计划；
- 保存、读取和替换作战计划中的学生与关卡快照；
- 读取部分旧版 BATL CSV 文件（旧数据可能无法完整适配当前结构）。

## 环境要求

- Windows 10/11；
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)；
- Git（仅克隆仓库时需要）。

## 构建与运行

在仓库根目录执行：

```powershell
dotnet restore
dotnet build BATL2.slnx -c Release
dotnet run --project src/BATL2.Desktop
```

若需要直接使用仓库提供的示例资源，可先在根目录执行：

```powershell
Copy-Item files_for_artifacts\* . -Recurse
```

程序使用以下可由用户直接编辑的外置资源目录：

- `student_files/`：学生文件；
- `mission_files/`：关卡文件；
- `plan_files/`：作战计划文件；
- `texture_files/student_icons/`：学生头像；
- `texture_files/enemy_icons/`：敌人头像；
- `texture_files/others/`：界面背景等资源。

公开仓库中的自制示例与分发资源以 `files_for_artifacts/` 为来源。开发或自行发布时，请将需要的资源目录置于程序可访问的位置。头像路径建议保存为相对路径，以便在不同电脑间迁移。

## DeepSeek API

文字轴导入目前支持项目界面中列出的 DeepSeek 模型。API Key 由用户自行申请和承担调用费用，请勿将 Key 写入源码、提交记录、Issue 或截图。模型输出可能存在遗漏或误判，导入前务必检查候选项。

## 开源许可

BATL2 的原创程序源码采用 [MIT License](LICENSE)。

仓库中的《蔚蓝档案》名称、角色、图像及其他游戏相关素材不属于 MIT 授权范围，其权利归各自权利人所有。详情见 [THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md)。若复用本项目源码进行发布，尤其是商业发布，应自行替换或取得这些素材的适当授权。

本项目是非官方、非商业的社区工具，与 NEXON、NEXON Games、Yostar 及其他相关权利方无隶属或背书关系。

## 项目状态与反馈

项目主页：<https://github.com/giga-35b/BA_TimeLiner_II>

如遇问题，请在提交 Issue 时附上版本号、复现步骤，以及脱敏后的日志；不要上传 API Key 或其他隐私信息。

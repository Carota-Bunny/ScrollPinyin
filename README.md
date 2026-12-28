<p align="center">
  <img src="ScrollIME/logo.png" width="78" alt="卷轴拼音标志">
</p>

<h1 align="center">卷轴拼音 · ScrollPinyin</h1>
<p align="center">在 Windows 上连续滚动浏览 Rime 的拼音候选词。</p>

输入拼音时，候选框只占一行。向下滚动一次，首行保留，下方展开更多候选。继续滚动，程序会按需向 Rime 获取后续词条。拼音留在正文光标处。

<p align="center">
  <img src="docs/candidates.png" width="577" alt="卷轴拼音的五行候选示例，第一行的“是”处于高亮状态">
</p>

上图由项目的 WPF 控件用固定示例渲染。实际词序、字体和颜色取决于本机方案与主题。

> **源码预览版 · Windows x64**  
> 基于输入组件 1.4.0 和管理器 1.4.1 整理。公开版调整了路径查找、示例词和构建流程。仓库不提供安装包。建议先运行下方的独立测试，或在测试环境中试写。

## 先看滚动效果

在 64 位 Windows 上使用 PowerShell 7 和 .NET Framework 4.8，进入仓库根目录后运行以下命令。

```powershell
.\tests\candidates.ps1
```

这个测试直接编译候选控件，模拟滚动、点击、折叠和缩放，最后写出 `out\demo\candidates.png`。不要求安装 Rime，不注册输入法，也不读取个人词库。

## 怎么选词

| 操作 | 效果 |
| --- | --- |
| 在单行候选框上滚动一次 | 展开候选，保留首行 |
| 继续滚动或用方向键 | 浏览后续候选，支持细分滚动和整行停靠 |
| 数字键 1–7 | 选取高亮行中对应编号的词 |
| 空格或鼠标单击 | 提交高亮词或点中的词 |
| Esc | 展开时先收起，再按一次取消本次输入 |
| 单按左 Shift 或右 Shift | 切换中英文。按住 Shift 打大写或组合键时保持原模式 |
| 右键单击可编辑的词 | 置顶、取消置顶或确认忘记学习词 |

设置面板可调节展开行数、滚动手感、悬停提示和各应用的中英文记忆方式。混输示例包括 `pH8.3` → `pH 8.3`、`CO2` → `CO₂` 和 `H2O` → `H₂O`。

## 从源码构建

准备 PowerShell 7 x64、.NET Framework 4.8 和 [Zig 0.14.1](https://ziglang.org/download/)。脚本使用 Windows 自带的两个 .NET Framework 编译器，Zig 可放入 PATH 或通过参数指定。构建本身不需要安装词库。

```powershell
.\build.ps1 -Zig 'C:\Tools\zig\zig.exe' -Test
```

输出为 `out\ScrollPinyin.exe` 和 `out\components\`。构建不自动安装。使用 `-Test` 会额外运行 32 位和 64 位语言模式与指示器测试、安装维护模拟、候选控件测试。可选参数 `-RimeTest` 要求下方的本机运行环境。

### 接入 Rime

1. 使用可信来源的 [小狼毫 0.18.0](https://github.com/rime/weasel/releases/tag/0.18.0)，准备匹配的 x64 `rime.dll`。程序保留了版本指纹校验，具体值见 [Profile.cs](ScrollIME/Profile.cs) 中的 `EngineHash`。
2. 在小狼毫中部署 [雾凇拼音](https://github.com/iDvel/rime-ice)。检查 `%APPDATA%\Rime\build` 是否包含 [运行环境说明](docs/runtime.md) 所列文件。项目不含上游数据、个人词频和私人短语。
3. 用普通用户权限启动试写窗口。非默认目录可在本次 PowerShell 会话中指定，路径应指向可信的本机小狼毫安装目录。

```powershell
# 使用默认目录时省略下一行
$env:SCROLLPINYIN_WEASEL_DIR = 'C:\Tools\Rime\weasel-0.18.0'
.\out\ScrollPinyin.exe --preview
```

试写窗口只处理自身编辑框里的输入。注册系统输入法会写入 Program Files 和 Windows 文本服务配置，需要管理员确认。**公开版沿用原版 TSF 标识符，已有卷轴拼音的电脑上请勿并行安装。** 非默认引擎路径需要让登录会话也能读取，详见[运行环境说明](docs/runtime.md)。

## 源码导读

| 模块 | 主要职责 |
| --- | --- |
| [Rime.cs](ScrollIME/Rime.cs) · [Terms.cs](ScrollIME/Terms.cs) | 接入 librime，保留原始候选索引，处理混输 |
| [Roll.cs](ScrollIME/Roll.cs) · [Strip.cs](ScrollIME/Strip.cs) | 按文字宽度分行、预取、滚动、点击与位置恢复 |
| [Host.cs](ScrollIME/Host.cs) · [Server.cs](ScrollIME/Server.cs) | 管理候选窗口和输入会话 |
| [Tip.cpp](ScrollIME/Tip.cpp) · [Inline.h](ScrollIME/Inline.h) | 接收 TSF 按键，在正文中维护预编辑和上屏 |
| [Modes.h](ScrollIME/Modes.h) · [Indicator.h](ScrollIME/Indicator.h) | 按应用记忆输入模式，更新语言栏指示器 |
| [Dashboard.cs](ScrollIME/Dashboard.cs) · [Package.cs](ScrollIME/Package.cs) | 设置和安装维护 |

## 验证范围

已单独编译检查 C# 候选服务、管理器、辅助组件和测试代码。使用固定候选数据的控件测试、使用模拟注册表和占位文件的安装维护测试均已通过。公开版的原生 DLL 构建、整包安装和不同电脑上的实际输入仍待验证。

## 许可与致谢

卷轴拼音自有源码按 [MIT](LICENSE) 许可发布。感谢 [librime](https://github.com/rime/librime)、[小狼毫](https://github.com/rime/weasel) 和 [雾凇拼音](https://github.com/iDvel/rime-ice)。这些项目独立维护，分别遵循各自的许可证。

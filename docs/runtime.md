# 运行环境与本地数据

## 需要准备的文件

默认检查 64 位和 32 位 Program Files 下的 `Rime\weasel-0.18.0`。若用户设置了 `SCROLLPINYIN_WEASEL_DIR`，程序仅检查该目录。它应包含可信来源的 64 位 `rime.dll`、配套依赖和 `data\opencc`。内核 SHA-256 与 [Profile.cs](../ScrollIME/Profile.cs) 的固定值不符时会停止启动。

在 PowerShell 中设置的环境变量只影响该进程及其子进程。若要使用自定义路径注册输入法，请将其配置为 Windows 用户环境变量，重新登录使文本服务获取新值。不要把引擎目录指向下载目录、网络共享或来源不明的程序目录。

运行前需要在 `%APPDATA%\Rime\build` 中完成部署。

- `default.yaml` 和 `weasel.yaml`
- `rime_ice.schema.yaml`、`rime_ice.table.bin` 和 `rime_ice.prism.bin`
- `melt_eng.schema.yaml` 和 `radical_pinyin.schema.yaml`

这些是启动前检查的最低要求。实际所需文件由方案决定。程序还会按类型复制对应的棱镜、反查表和词典表，以及本机已有的 `lua`、`opencc`、`custom_phrase.txt`、`en_dicts\cn_en.txt`。请只使用自己信任的输入方案和脚本。自定义翻译器或额外词典可能需要自行适配 [Profile.cs](../ScrollIME/Profile.cs)。

## 数据在哪里

| 位置 | 内容 |
| --- | --- |
| `%APPDATA%\Rime` | 读取已经部署的配置和数据 |
| `%LOCALAPPDATA%\ScrollPinyin\UserData` | 系统模式使用的方案副本和独立词频 |
| `%LOCALAPPDATA%\ScrollPinyin-1.4.0` | 当前用户的设置程序 |
| `HKCU\Software\ScrollPinyin` | 设置、按可执行文件名记录的中英文状态和手动置顶词 |
| 两个 Program Files 下的 `ScrollPinyin-1.4.0` | 系统模式的输入组件 |

试写模式使用临时目录，退出时尝试清理。系统模式下，词频和置顶记录会保留在本机。卸载程序会保留个人数据。反馈问题时请勿提交用户数据库、个人配置、注册表导出或含真实输入内容的日志。

## 已知限制

- 本项目面向 Windows x64，包含 x86 和 x64 的 TSF 组件。候选服务按普通权限运行，管理员窗口和安全输入区域会跳过接入。
- 沿用小狼毫主题中的部分字体、颜色和间距字段。主题结构不同可能回退到默认样式。
- 试写成功不代表系统注册成功。已有同标识符的其他构建时，请保留原安装环境，使用独立测试机验证。
- `-RimeTest` 使用已部署的方案和临时词频目录，具体的候选排序、行数和词条可能影响结果。独立控件测试使用固定样本，适合先验证逻辑。

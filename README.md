# LocalLLM

LocalLLM 是一个 Windows 桌面管理器，用来选择本地 GGUF 模型、管理多套推理参数，并启动或停止 llama.cpp 的本机 API 服务。

## 文件

- `LocalLLM.exe` 是已编译的 Windows 图形程序。
- `data/Manager.cs` 是对应的 C# WinForms 源码。

此目录不含 llama.cpp、CUDA 运行库、模型权重、个人配置或日志。

## 运行

当前版本采用固定路径。启动前请准备好下列文件和目录。

| 用途 | 默认位置 |
| --- | --- |
| 推理引擎 | `D:\PortableApp\llama.cpp\llama-server.exe`，所需 DLL 放在同一目录 |
| 模型库 | `D:\ProgramData\AI\Models\LLM\` |
| 日志目录 | `D:\ProgramData\AI\Logs\llama.cpp\` |

1. 确保模型库和日志目录存在。将 GGUF 文件放入模型库或其子目录，分片模型需要同目录下的完整分片。
2. 在可写目录中运行 `LocalLLM.exe`。双击模型可查看配置，右键菜单可管理预设。管理器会把配置和备份保存在程序旁的 `data` 目录。
3. 设置上下文长度、GPU 层数和 CPU 专家层数，点击「启动 / 应用」。服务就绪后点击「打开聊天」。
4. 本机 API 地址为 `http://127.0.0.1:8080/v1`，可通过 `GET /v1/models` 查看模型 ID。请保持端口可用。
5. 关闭管理器窗口会保留后台模型服务。要释放内存和显存，使用「停止」或右键「卸载模型」。右键「删除模型文件」会删除磁盘上的模型和相关分片，操作前请检查确认提示。

如需更改路径，请修改源码中的 `Library`、`Engine` 和 `Logs` 常量并重新编译。

## 从源码编译

在已安装 .NET Framework 4.x 并带有 C# 编译器的 64 位 Windows 上，关闭管理器后从本目录打开 PowerShell，运行以下命令。

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:LocalLLM.exe /r:System.Management.dll /r:System.Web.Extensions.dll data\Manager.cs
```

发布时只分发程序、源码和说明。请勿把运行后生成的本地设置、备份或模型文件提交到公开仓库。


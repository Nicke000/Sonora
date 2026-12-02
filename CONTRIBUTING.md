# 参与贡献

感谢你愿意改进声境 Sonora。

## 开发环境

- Windows 10 / 11 x64
- .NET 10 SDK
- Visual Studio 2022/2026 或 Rider（可选）
- 一个虚拟音频设备（网易虚拟音频设备、VB-CABLE 等），用于实际测试音频链

## 构建

```powershell
dotnet build src\Sonora\Sonora.csproj -c Release
dotnet run --project src\Sonora\Sonora.csproj
```

## 提交前

1. 从 `main` 开一个聚焦的分支；
2. 确认 `dotnet build src\Sonora\Sonora.csproj -c Release` 通过；
3. 手动验证与改动相关的页面和音频路径；
4. 不要提交 `bin/`、`obj/`、`dist/`、日志、本地设置或测试音频；
5. 在 PR 中说明复现步骤、Windows 版本和音频设备。

## 代码约定

- 使用 C# / WPF 现有 MVVM 结构（CommunityToolkit.Mvvm）；
- UI 颜色使用 `DynamicResource`，确保深色 / 浅色主题都能工作；
- 音频线程不要做 UI 操作；UI 线程不要做长耗时设备枚举；
- 新增用户可见文字时优先中文，保持现有字号和间距风格。

## Issue

请尽量附上：

- Windows 版本、声境版本；
- 输入 / 输出设备名称；
- 是否使用虚拟声卡、是否接管系统输出；
- 复现步骤和日志（`%LOCALAPPDATA%\Sonora\logs\sonora.log`）。

## License

提交代码即表示同意以 [MIT](LICENSE) 协议贡献。

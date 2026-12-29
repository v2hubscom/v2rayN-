# v2rayN+

基于 [v2rayN](https://github.com/2dust/v2rayN) 的非官方客户端修改版，与上游项目无隶属关系。



## 构建

安装 .NET 10 SDK，并在 Windows 上运行：

```powershell
dotnet build .\v2rayN\v2rayN.slnx
```

仓库不包含代理核心程序，运行时需要按照所选核心的说明自行获取。建议使用独立目录和配置，不要覆盖原有客户端的数据。节点搜索和公共节点链接会访问第三方网站，请自行评估风险。


## 许可

本项目基于 GPL-3.0 许可的上游项目，主许可证见 [LICENSE](LICENSE)。第三方组件和资源可能使用各自的许可证，例如 [GlobalHotKeys](v2rayN/GlobalHotKeys/LICENSE) 和 [Noto Sans SC 字体](v2rayN/v2rayN.Desktop/Assets/Fonts/NotoSansSC-OFL.txt)。发布者仍需自行核查所有依赖、资源、商标及分发义务。

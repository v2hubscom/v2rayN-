# v2rayN+

基于 [v2rayN](https://github.com/2dust/v2rayN) 的非官方客户端修改版，与上游项目无隶属关系。

本源码副本移除了账号登录、账号套餐、购买和续费模块，不包含后台服务；仍支持手动添加订阅和管理节点。代理协议、WebDAV 等功能可能仍需要用户自行配置认证信息。

## 构建

安装 .NET 10 SDK，并在 Windows 上运行：

```powershell
dotnet build .\v2rayN\v2rayN.slnx
```

仓库不包含代理核心程序，运行时需要按照所选核心的说明自行获取。建议使用独立目录和配置，不要覆盖原有客户端的数据。节点搜索和公共节点链接会访问第三方网站，请自行评估风险。

## Microsoft Store

节点搜索保留了独立的商店订阅机制；其商品 ID 未配置，使用前需自行配置。现有 MSIX 脚本包含原项目的商店身份假设，且所需商店资源不完整，不能直接用于上架。发布前应配置自己的应用身份、资源、签名和商品信息，并检查相关商标及商店政策。

## 许可

本项目基于 GPL-3.0 许可的上游项目，主许可证见 [LICENSE](LICENSE)。第三方组件和资源可能使用各自的许可证，例如 [GlobalHotKeys](v2rayN/GlobalHotKeys/LICENSE) 和 [Noto Sans SC 字体](v2rayN/v2rayN.Desktop/Assets/Fonts/NotoSansSC-OFL.txt)。发布者仍需自行核查所有依赖、资源、商标及分发义务。
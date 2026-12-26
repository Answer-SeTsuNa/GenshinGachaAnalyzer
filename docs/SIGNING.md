# Windows 发行签名

## 当前公开发布与 Code signing policy

正式标签的 GitHub Actions 会为安装 EXE、便携 ZIP 和源码 ZIP 生成签名构建来源证明，附加 `build-provenance.sigstore.json`。该证明将文件摘要关联到仓库、提交和工作流；不改变 EXE 的 Windows Authenticode 状态。

下载对应版本产物后，可使用 GitHub CLI 验证：

```powershell
gh attestation verify GenshinGachaAnalyzer-Setup-v0.1.20-winui-x64.exe --repo Answer-SeTsuNa/GenshinGachaAnalyzer --signer-workflow Answer-SeTsuNa/GenshinGachaAnalyzer/.github/workflows/build.yml
```

2026-10-15：SignPath Foundation 免费证书申请被拒，给出的原因是当前项目公开信誉和社区认可证据不足，可在获得更多真实使用与持续维护记录后重新申请。尚未取得授权证书。维护者、提交审核人和发布批准人为 GitHub 用户 `Answer-SeTsuNa`。申请联系信息不提交到公开仓库。

正在准备 Microsoft Store 的 MSIX 分发方式，尚未上架；微软商店签名只适用于经审核的商店包，不会为 GitHub 的现有 EXE 补签。见 STORE.md。

若申请获批，应启用维护者双因素认证，按基金会要求补充服务署名与签名策略，配置审核批准步骤；主程序先签名，安装器打包后再签名，随后重新生成 SHA256 和 GitHub 构建证明。第三方组件保留原作者签名。当前未启用没有证书的虚假签名步骤。

隐私政策见 PRIVACY.md。工具会自动检查公开卡池资料，相关请求不携带 UID 或登录凭据；不上传档案、游戏凭据或本地设置，不埋点。GitHub 检查仅请求版本信息；游戏接口只用于用户请求的记录拉取。

申请入口：[SignPath Foundation](https://signpath.org/apply)，条件：[Code of Conduct](https://signpath.org/terms)。是否批准由基金会决定。

## 历史状态与正式 Windows 签名流程

0.1.12 的本地发布版尚未签名，Get-AuthenticodeSignature 状态为 NotSigned。
“Windows 已保护你的电脑 / 更多信息”属于 SmartScreen 应用信誉提示，不能据此认定病毒；新签名应用也可能尚无足够信誉。

SmartScreen 会参考发行者和文件哈希信誉。未签名 EXE 重新编译后哈希改变，新版本需要重新积累信誉，因此可能反复提示。没有最初版本的现场记录，不能确定它当时未提示的原因。2026-10-12 检查的普通 Release、RID Release 和 latest 入口均未签名，未发现 Zone.Identifier；没有把当前提示归因于该下载标记。

应用 EXE 的 Medium 完整性标签只修复本地工作区继承 Low 导致的数据目录无法写入，不是签名，也不会赋予 SmartScreen 信誉。

正式发行需要作者持有的可信代码签名证书或授权签名服务。目前项目没有此类证书，不能通过改代码保证消除 Windows 提示。
不创建自签证书冒充正式签名，不导入根证书、不关闭安全设置，也不通过修改文件名承诺消除警告。
SHA256 校验用于确认文件完整性，不代替发行签名或安全检测。

取得合法证书后，使用 Windows SDK SignTool，先签名，再验证、检查启动、打包并重新生成校验摘要：

```powershell
signtool sign /sha1 <作者的证书指纹> /fd SHA256 /tr <证书服务商的RFC3161时间戳地址> /td SHA256 artifacts/publish/v0.1.12-winui-x64/GenshinGachaAnalyzer.WinUI.exe
signtool verify /pa /v artifacts/publish/v0.1.12-winui-x64/GenshinGachaAnalyzer.WinUI.exe
Get-AuthenticodeSignature artifacts/publish/v0.1.12-winui-x64/GenshinGachaAnalyzer.WinUI.exe
./scripts/Verify-Startup.ps1 -WithData -ComplexAppearance
./scripts/Package.ps1
```

签名后的文件需同步到固定发布入口；第三方 DLL 保留原有签名，不使用本项目证书冒充第三方作者。
现有 GitHub 工作流仍生成未签名包，不宣称已建立 Windows 信任。

来源：[微软 SmartScreen 发行信誉](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)、[SignTool 文档](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool)。

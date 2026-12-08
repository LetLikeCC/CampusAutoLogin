# CampusAutoLogin（桂航校园网自动登录工具）

专为 **桂林航天工业学院（Guilin University Of Aerospace Technology，简写 GUAT）** 校园网环境打造的 **Windows + macOS** 轻量级原生自动登录工具。

- **面向小白设计**：Windows 单文件原生 `.exe`（约 75 KB）、macOS Universal 双架构 `.app`（约 627 KB，同时支持 M 系列芯片与 Intel Mac，兼容 macOS 12 ～ macOS 27+），零依赖、开箱即用。
- **专校专用**：内置桂航校园网 Dr.COM 认证门户（`10.1.2.3`）与本校五大运营商参数，打开只需填一次学号密码、选好运营商即可长期使用。

> **适用范围说明**：本项目仅针对 **桂林航天工业学院（GUAT）** 校园网认证环境开发与适配，其他高校因认证网关地址与协议字段不同，无法保证直接通用。

## 下载与快速上手（只需 3 步）

1. 前往本仓库右侧的 **[Releases](https://github.com/LetLikeCC/CampusAutoLogin/releases)** 页面下载对应版本：
   - **Windows 10 / 11**：下载 `CampusAutoLogin.exe` 双击运行（无需安装，无需管理员权限）。
   - **macOS（M 系列 / Intel 通用，macOS 12 ～ 27+）**：下载 `CampusAutoLogin-macOS-universal.zip` 解压后把 `CampusAutoLogin.app` 拖入「应用程序」打开（首次若提示未验证，见 [macos/README.md](macos/README.md) 的一行放行说明）。
2. 点击界面上的 **「填写登录信息」** 展开输入框，输入校园网学号和密码后点击 **「保存登录信息并收起」**（平时界面会自动保持简洁，仅显示 `已保存登录信息`）。
3. 在 **「运营商」** 下拉框选择你办理的线路，点击 **「立即登录」** 即可完成联网。

## 功能一览

| 区域 | 功能说明 |
| :--- | :--- |
| **顶部状态栏** | 实时显示 `已在线` / `未登录` / `未连接门户`，在线时会显示账号与本机 IP |
| **折叠式登录信息** | 默认收起仅显示 `已保存登录信息` 或 `未有登录信息`，点击按钮展开填写或修改 |
| **五大运营商选择** | 完整支持本校五条线路：`校园网`、`中国电信`、`中国移动`、`中国联通`、`中国广电` |
| **三个主按钮** | `立即登录`（已在线时不重复提交）、`一键注销`（下线并暂停自动重连）、`检测状态` |
| **四个功能开关** | `启动 / 连网自动登录`、`断线自动重连`、`每日定时登录`（可自定义时间，默认 `06:30`）、`开机自动启动`（开机静默隐藏到托盘，无需管理员权限） |
| **系统托盘常驻** | 点右上角关闭自动缩进桌面右下角托盘；右键托盘图标可快速登录、注销或彻底退出 |
| **关于与检查更新** | 窗口右下角提供「关于」（查看项目信息与仓库地址）与「检查更新」（自动查询 GitHub Releases 最新版本） |

## 桂航校园网运营商参数对照（`10.1.2.3`）

| 运营商 | `R3` | `R6` | `terminal_type` |
| :--- | :---: | :---: | :---: |
| 校园网 | `0` | `1` | `2` |
| 中国电信 | `1` | `0` | `1` |
| 中国移动 | `2` | `0` | `1` |
| 中国联通 | `3` | `0` | `1` |
| 中国广电 | `4` | `0` | `1` |

> 如实际使用中发现电信 / 移动 / 联通三条线路的编号与当前环境存在差异，欢迎提交 Issue 反馈。

## 隐私与安全

- **纯本地运行、不含任何预设账号**：项目源码与发布程序均不包含任何真实学号或密码，也不向第三方服务器上传任何信息。
- **本机加密存储**：保存的密码使用 Windows 系统自带 DPAPI（`CurrentUser` 作用域）加密存储于 `%APPDATA%\CampusAutoLogin\config.xml`，日志绝不打印密码。
- **自动绕过系统代理**：认证请求显式关闭系统代理，开启代理软件时也能正常访问校园网认证页 `10.1.2.3`。

## 从源码自行编译

### Windows 10 / 11
无需安装 Visual Studio，系统自带 `.NET Framework 4.x` 编译器，在项目根目录运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

如程序正在运行，请先右键桌面右下角托盘图标 → **退出程序** 后再编译。编译结果输出到 `dist\CampusAutoLogin.exe`。

### macOS（Universal 通用版：Apple Silicon M 系列 + Intel，支持 macOS 12 ～ macOS 27+）
仓库内置原生 **Swift + SwiftUI** 版本（见 [macos/README.md](macos/README.md)），在 Mac 上只需安装 Xcode Command Line Tools 后运行：

```bash
cd macos && chmod +x build.sh && ./build.sh
```

编译产物会输出到 `macos/dist/CampusAutoLogin.app` 及 `macos/dist/CampusAutoLogin-macOS-universal.zip`。

## 许可证

本项目基于 [MIT License](LICENSE) 开源。

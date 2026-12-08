# CampusAutoLogin（macOS 通用原生版）

专为 **桂林航天工业学院（GUAT）** 校园网环境打造的 macOS 原生 **Swift + SwiftUI** 版本：
- **架构兼容**：Universal 2 双架构通用包（**Apple Silicon M1/M2/M3/M4 + Intel x86_64**）
- **系统兼容**：支持 **macOS 12 Monterey ～ macOS 15 Sequoia / macOS 26 / macOS 27 及后续版本**

## 在 Mac 上本地编译

无需安装十几 GB 的完整 Xcode，只需系统自带的 Xcode Command Line Tools：

```bash
# 1. 如尚未安装命令行编译工具，先安装（已装可跳过）
xcode-select --install

# 2. 进入 macos 目录并一键编译
cd macos
chmod +x build.sh tests/run_tests.sh
./build.sh
```

编译完成后会生成：
- `macos/dist/CampusAutoLogin.app`（Universal 2 通用应用，M 芯片与 Intel Mac 均可直接拖入「应用程序」文件夹双击运行）
- `macos/dist/CampusAutoLogin-macOS-universal.zip`（可直接发给同学的分发压缩包）

### 运行本地模拟测试（可选，无需连校园网即可验证）

```bash
./tests/run_tests.sh
```

## 特性与 macOS 专属适配

- **原生顶部菜单栏常驻**：点窗口左上角红色关闭按钮会自动隐藏到顶部菜单栏 Wi-Fi 图标（支持菜单快捷登录、注销、检测状态与彻底退出）。
- **macOS 钥匙串加密**：密码通过系统 `Security.framework` 保存在本机登录钥匙串，配置文件（`~/Library/Application Support/CampusAutoLogin/config.json`）绝不存明文密码。
- **自动绕过系统代理**：访问校园网认证页 `10.1.2.3` 时显式清空代理配置，开着 Clash / Surge 等代理软件也能稳定认证；点击「检查更新」访问 GitHub 时则正常走系统代理。
- **网络恢复自动重连**：使用系统 `NWPathMonitor` 监听 Wi-Fi / 有线网卡恢复事件，延迟 3 秒自动触发登录。
- **免管理员开机自启**：通过 `~/Library/LaunchAgents/com.letlikecc.CampusAutoLogin.plist` 实现开机静默启动到顶部菜单栏。

## 其他同学下载后若遇 macOS 15 / 26 / 27 安全拦截

- **本地网络权限提示**：首次运行连接内网 `10.1.2.3` 时，macOS 15 / 26 / 27 会弹出「允许查找本地网络上的设备」，请点击 **「允许」**。
- **未公证应用拦截**：由于未购买 Apple 开发者付费公证证书，通过浏览器下载的应用首次打开时可能提示「Apple 无法验证是否包含恶意软件」或「已损坏」。两种解决方式任选其一：

1. **图形界面**：打开「系统设置 → 隐私与安全性」，拉到最底部点击 **「仍要打开」**。
2. **终端一行命令**（将应用拖进「应用程序」后执行）：
   ```bash
   xattr -cr /Applications/CampusAutoLogin.app
   ```

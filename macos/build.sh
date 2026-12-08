#!/bin/bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")" && pwd)"
SRC_DIR="$ROOT_DIR/Sources"
RES_DIR="$ROOT_DIR/Resources"
DIST_DIR="$ROOT_DIR/dist"
APP_BUNDLE="$DIST_DIR/CampusAutoLogin.app"
CONTENTS_DIR="$APP_BUNDLE/Contents"
MACOS_DIR="$CONTENTS_DIR/MacOS"
APP_RES_DIR="$CONTENTS_DIR/Resources"
BIN_PATH="$MACOS_DIR/CampusAutoLogin"
ZIP_PATH="$DIST_DIR/CampusAutoLogin-macOS-universal.zip"

if ! command -v swiftc >/dev/null 2>&1; then
    echo "错误：未检测到 swiftc 编译器。"
    echo "请先在终端运行：xcode-select --install"
    exit 1
fi

SOURCES=(
    "$SRC_DIR/AppInfo.swift"
    "$SRC_DIR/AppConfig.swift"
    "$SRC_DIR/KeychainHelper.swift"
    "$SRC_DIR/LaunchAgentManager.swift"
    "$SRC_DIR/DrComClient.swift"
    "$SRC_DIR/UpdateChecker.swift"
    "$SRC_DIR/AppViewModel.swift"
    "$SRC_DIR/ContentView.swift"
    "$SRC_DIR/AppDelegate.swift"
    "$SRC_DIR/Launcher.swift"
)

COMMON_FLAGS=(
    -swift-version 5
    -O
    -framework AppKit
    -framework SwiftUI
    -framework Security
    -framework Network
    -framework Combine
)

echo "==> 准备构建目录..."
rm -rf "$APP_BUNDLE" "$ZIP_PATH" "$DIST_DIR/CampusAutoLogin-macOS-arm64.zip"
mkdir -p "$MACOS_DIR" "$APP_RES_DIR"

TMP_BUILD_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_BUILD_DIR"' EXIT

echo "==> 编译 Apple Silicon (arm64, macOS 12.0+)..."
swiftc "${COMMON_FLAGS[@]}" -target arm64-apple-macos12.0 "${SOURCES[@]}" -o "$TMP_BUILD_DIR/bin_arm64"

echo "==> 编译 Intel (x86_64, macOS 12.0+)..."
swiftc "${COMMON_FLAGS[@]}" -target x86_64-apple-macos12.0 "${SOURCES[@]}" -o "$TMP_BUILD_DIR/bin_x86_64"

echo "==> 使用 lipo 合并为 Universal 2 双架构通用可执行文件..."
lipo -create "$TMP_BUILD_DIR/bin_arm64" "$TMP_BUILD_DIR/bin_x86_64" -output "$BIN_PATH"
file "$BIN_PATH"

echo "==> 写入 Info.plist..."
cp "$RES_DIR/Info.plist" "$CONTENTS_DIR/Info.plist"

echo "==> 生成 macOS 应用图标 (AppIcon.icns)..."
BASE_PNG="$TMP_BUILD_DIR/icon_1024.png"
ICONSET_DIR="$TMP_BUILD_DIR/AppIcon.iconset"
mkdir -p "$ICONSET_DIR"

swift "$RES_DIR/generate_icon.swift" "$BASE_PNG"

sips -z 16 16     "$BASE_PNG" --out "$ICONSET_DIR/icon_16x16.png" >/dev/null
sips -z 32 32     "$BASE_PNG" --out "$ICONSET_DIR/icon_16x16@2x.png" >/dev/null
sips -z 32 32     "$BASE_PNG" --out "$ICONSET_DIR/icon_32x32.png" >/dev/null
sips -z 64 64     "$BASE_PNG" --out "$ICONSET_DIR/icon_32x32@2x.png" >/dev/null
sips -z 128 128   "$BASE_PNG" --out "$ICONSET_DIR/icon_128x128.png" >/dev/null
sips -z 256 256   "$BASE_PNG" --out "$ICONSET_DIR/icon_128x128@2x.png" >/dev/null
sips -z 256 256   "$BASE_PNG" --out "$ICONSET_DIR/icon_256x256.png" >/dev/null
sips -z 512 512   "$BASE_PNG" --out "$ICONSET_DIR/icon_256x256@2x.png" >/dev/null
sips -z 512 512   "$BASE_PNG" --out "$ICONSET_DIR/icon_512x512.png" >/dev/null
cp "$BASE_PNG"    "$ICONSET_DIR/icon_512x512@2x.png"

iconutil -c icns "$ICONSET_DIR" -o "$APP_RES_DIR/AppIcon.icns"

echo "==> 执行本地签名 (ad-hoc codesign)..."
codesign --force --deep --sign - "$APP_BUNDLE"

echo "==> 打包 Universal 分发压缩包..."
ditto -c -k --sequesterRsrc --keepParent "$APP_BUNDLE" "$ZIP_PATH"

APP_SIZE="$(du -sh "$APP_BUNDLE" | awk '{print $1}')"
ZIP_SIZE="$(du -sh "$ZIP_PATH" | awk '{print $1}')"
echo ""
echo "编译完成！（支持 macOS 12 ~ macOS 27+，Apple Silicon + Intel 通用）"
echo "  App 应用包: $APP_BUNDLE ($APP_SIZE)"
echo "  分发压缩包: $ZIP_PATH ($ZIP_SIZE)"
echo ""
echo "直接运行测试：open \"$APP_BUNDLE\""

#!/bin/bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
MACOS_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
REPO_ROOT="$(cd "$MACOS_DIR/.." && pwd)"
SRC_DIR="$MACOS_DIR/Sources"
BIN="$SCRIPT_DIR/TestHarness"

trap 'rm -f "$BIN"' EXIT

ARCH="$(uname -m)"
echo "==> 编译 macOS ($ARCH) 端到端测试程序..."
swiftc \
    -swift-version 5 \
    -target "${ARCH}-apple-macos12.0" \
    "$SRC_DIR/AppInfo.swift" \
    "$SRC_DIR/AppConfig.swift" \
    "$SRC_DIR/LaunchAgentManager.swift" \
    "$SRC_DIR/DrComClient.swift" \
    "$SRC_DIR/UpdateChecker.swift" \
    "$SCRIPT_DIR/TestHarness.swift" \
    -o "$BIN"

echo "==> 运行模拟 Dr.COM 门户端到端测试..."
python3 "$REPO_ROOT/tests/run_e2e.py" "$BIN"

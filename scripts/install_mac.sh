#!/usr/bin/env bash
# FHUOR2Zoom macOS 安装 / 卸载脚本（BepInEx 6.0.0-be.738 IL2CPP macos-x64）
# 来源：limit-x | https://github.com/limit-x/FHUOR2Zoom
# 注意：开发机为 Windows，本脚本与 macOS 路径均未实机验证；BepInEx IL2CPP 官方此版本只提供 macos-x64。
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
MAC_ZIP="$ROOT/third_party/BepInEx-Unity.IL2CPP-macos-x64-6.0.0-be.738+af0cba7.zip"
MAC_SHA="a685704d79b9fcd6cfc509af8d38a2274c48c547cfb5ee964fca3c3a9df1e7c6"
UNITY_ZIP="$ROOT/third_party/2022.3.62.zip"
UNITY_SHA="575e7d600f69de8200ccf4db700b3ae6252366c22e8c3434c860e428974518d1"
DLL="$ROOT/dist/FHUOR2Zoom.dll"
MOD_DIR="FHUOR2Zoom"

usage() {
    echo "用法: $0 [/path/to/Game.app] [--uninstall]"
    echo "  不传路径时尝试在 Steam 库中查找 Five Hearts Under One Roof season2 目录下的 .app"
    exit 1
}

APP=""
UNINSTALL=0
while [ $# -gt 0 ]; do
    case "$1" in
        --uninstall|-u) UNINSTALL=1 ;;
        -h|--help) usage ;;
        *) APP="$1" ;;
    esac
    shift
done

if [ -z "$APP" ]; then
    CAND="$HOME/Library/Application Support/Steam/steamapps/common/Five Hearts Under One Roof season2"
    if [ -d "$CAND" ]; then
        APP="$(find "$CAND" -maxdepth 1 -name '*.app' -type d | head -n 1 || true)"
    fi
fi
[ -n "$APP" ] || { echo "未找到游戏 .app，请把 .app 路径作为参数传入。"; usage; }

if [ -d "$APP" ] && [ "${APP##*.}" != "app" ]; then
    APP="$(find "$APP" -maxdepth 2 -name '*.app' -type d | head -n 1 || true)"
fi
[ -d "$APP" ] || { echo "错误：找不到 .app：$APP"; exit 1; }
APP="$(cd "$(dirname "$APP")" && pwd)/$(basename "$APP")"
APP_NAME="$(basename "$APP")"
GAME_ROOT="$(dirname "$APP")"

echo "游戏目录：$GAME_ROOT"
echo "App：$APP_NAME"

# 校验是 Unity IL2CPP 构建（排除初代 Mono 版）
if find "$APP" -path '*Managed/Assembly-CSharp.dll' | grep -q .; then
    echo "错误：该 .app 是 Mono 构建（初代），请使用 FHUORZoom 项目而不是 FHUOR2Zoom"
    exit 1
fi
if ! find "$APP" -path '*il2cpp_data/Metadata/global-metadata.dat' | grep -q .; then
    echo "错误：该 .app 内未找到 il2cpp_data/Metadata/global-metadata.dat，不是目标 IL2CPP 游戏"
    exit 1
fi

if [ "$UNINSTALL" = "1" ]; then
    PLUG_DIR="$GAME_ROOT/BepInEx/plugins/$MOD_DIR"
    INSTALLED_BY_MOD=0
    if [ -f "$PLUG_DIR/install_manifest.txt" ]; then
        if grep -q '^bepinex_installed_by_mod=True' "$PLUG_DIR/install_manifest.txt"; then
            INSTALLED_BY_MOD=1
        fi
    fi
    rm -rf "$PLUG_DIR"
    rm -f "$GAME_ROOT/BepInEx/config/com.limit-x.fhuor2zoom.cfg"
    if [ "$INSTALLED_BY_MOD" = "1" ]; then
        REMAIN="$(find "$GAME_ROOT/BepInEx/plugins" -mindepth 1 -maxdepth 1 2>/dev/null | wc -l | tr -d ' ')"
        PATCHERS="$(find "$GAME_ROOT/BepInEx/patchers" -mindepth 1 -maxdepth 1 2>/dev/null | wc -l | tr -d ' ')"
        if [ "$REMAIN" = "0" ] && [ "$PATCHERS" = "0" ]; then
            rm -rf "$GAME_ROOT/BepInEx" "$GAME_ROOT/dotnet"
            rm -f "$GAME_ROOT/libdoorstop.dylib" "$GAME_ROOT/run_bepinex.sh" "$GAME_ROOT/.doorstop_version" "$GAME_ROOT/changelog.txt"
            echo "已移除随本 Mod 安装的 BepInEx 6 (IL2CPP)（未改动任何游戏原文件）。"
        else
            echo "检测到 BepInEx 中还有其他插件/补丁，已保留加载器，仅移除 FHUOR2Zoom。"
        fi
    fi
    echo "卸载完成。"
    exit 0
fi

# ---------- 安装 ----------
[ -f "$MAC_ZIP" ] || { echo "错误：缺少 $MAC_ZIP"; exit 1; }
[ -f "$UNITY_ZIP" ] || { echo "错误：缺少 $UNITY_ZIP"; exit 1; }
[ -f "$DLL" ] || { echo "错误：缺少 $DLL"; exit 1; }

ACTUAL_SHA="$(shasum -a 256 "$MAC_ZIP" | awk '{print $1}')"
if [ "$ACTUAL_SHA" != "$MAC_SHA" ]; then
    echo "错误：BepInEx macOS 压缩包 SHA256 校验失败：$ACTUAL_SHA"
    exit 1
fi
ACTUAL_UL="$(shasum -a 256 "$UNITY_ZIP" | awk '{print $1}')"
if [ "$ACTUAL_UL" != "$UNITY_SHA" ]; then
    echo "错误：Unity 基础库 2022.3.62.zip SHA256 校验失败：$ACTUAL_UL"
    exit 1
fi

INSTALLED_BY_MOD="False"
if [ -f "$GAME_ROOT/BepInEx/plugins/$MOD_DIR/install_manifest.txt" ] && grep -q '^bepinex_installed_by_mod=True' "$GAME_ROOT/BepInEx/plugins/$MOD_DIR/install_manifest.txt"; then
    INSTALLED_BY_MOD="True"
fi
if [ -f "$GAME_ROOT/BepInEx/core/BepInEx.Unity.IL2CPP.dll" ]; then
    echo "检测到已有 BepInEx 6 IL2CPP：保留现有加载器，只安装 FHUOR2Zoom 插件。"
else
    unzip -q -o "$MAC_ZIP" -d "$GAME_ROOT"
    INSTALLED_BY_MOD="True"
    echo "已安装 BepInEx 6.0.0-be.738 (IL2CPP macos-x64)。"
fi

mkdir -p "$GAME_ROOT/BepInEx/plugins/$MOD_DIR" "$GAME_ROOT/BepInEx/config" "$GAME_ROOT/BepInEx/unity-libs"
cp -f "$DLL" "$GAME_ROOT/BepInEx/plugins/$MOD_DIR/FHUOR2Zoom.dll"
cp -f "$UNITY_ZIP" "$GAME_ROOT/BepInEx/unity-libs/2022.3.62.zip"

# 关闭 Unity 日志钩子与 BepInEx 控制台窗口（与 Windows 版同策略）
CFG="$GAME_ROOT/BepInEx/config/BepInEx.cfg"
if [ ! -f "$CFG" ]; then
    printf '[Logging]\nUnityLogListening = false\n\n[Logging.Console]\nEnabled = false\n' > "$CFG"
else
    set_ini() {
        SEC="$1" KEY="$2" VAL="$3" perl -0777 -pi -e '
            my ($sec,$key,$val)=($ENV{SEC},$ENV{KEY},$ENV{VAL});
            my @L=split /\n/, $_, -1;
            my ($cur,$sh,$kl)=("",-1,-1);
            for my $i (0..$#L) {
                if ($L[$i] =~ /^\[(.+)\]\s*$/) { $cur=$1; if ($cur eq $sec && $sh<0) { $sh=$i } }
                elsif ($cur eq $sec && $L[$i] =~ /^\Q$key\E\s*=/) { $kl=$i }
            }
            my $entry="$key = $val";
            if ($kl>=0) { $L[$kl]=$entry }
            elsif ($sh>=0) { splice(@L,$sh+1,0,$entry) }
            else { push @L, "[$sec]", $entry }
            $_=join("\n",@L)."\n";
        ' "$CFG"
    }
    set_ini "Logging" "UnityLogListening" "false"
    set_ini "Logging.Console" "Enabled" "false"
fi

# 让 run_bepinex.sh 默认启动本游戏的 .app
RUN="$GAME_ROOT/run_bepinex.sh"
if [ -f "$RUN" ]; then
    chmod +x "$RUN" 2>/dev/null || true
    APP_NAME="$APP_NAME" perl -0777 -pi -e 's/^executable_name=.*$/executable_name="$ENV{APP_NAME}"/m' "$RUN"
fi

MANIFEST="$GAME_ROOT/BepInEx/plugins/$MOD_DIR/install_manifest.txt"
{
    echo "mod=FHUOR2Zoom"
    echo "version=1.0.0"
    echo "bepinex_installed_by_mod=$INSTALLED_BY_MOD"
    echo "installed_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
    echo "game_root=$GAME_ROOT"
    echo "app=$APP_NAME"
} > "$MANIFEST"

echo ""
echo "安装完成。"
echo "插件：$GAME_ROOT/BepInEx/plugins/$MOD_DIR/FHUOR2Zoom.dll"
echo "日志：~/Library/Logs/FHUOR2Zoom/zoom.log 与 $GAME_ROOT/BepInEx/LogOutput.log"
echo ""
echo "启动方法（任选其一）："
echo "  1) 在终端执行：cd \"$GAME_ROOT\" && ./run_bepinex.sh"
echo "  2) Steam 启动选项：\"$GAME_ROOT/run_bepinex.sh\" %command%"
echo ""
echo "首次启动会由 BepInEx 生成 IL2CPP interop（已预置 2022.3.62 基础库），可能需要等待一段时间。"
echo "如果 macOS 因签名/隔离限制阻止加载："
echo "  xattr -dr com.apple.quarantine \"$APP\""
echo "  （可能需要重新签名：codesign --force --deep --sign - \"$APP\"）"
echo "注意：本版 BepInEx IL2CPP 只提供 macos-x64，Apple Silicon 需游戏与 BepInEx 走 Rosetta/x64；macOS 路径未实机验证。"

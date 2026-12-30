#!/bin/bash
# Builds the Rust half of the app (engine/) and puts it where Gradle packs it.
# build-engine.sh <arm64-v8a|x86_64> [dev|release]      needs ANDROID_NDK_HOME
set -e
ABI=${1:-arm64-v8a}; P=${2:-release}; case $ABI in arm64-v8a) T=aarch64-linux-android;; x86_64) T=x86_64-linux-android;; *) echo "unknown abi"; exit 2;; esac
D=$(cd "$(dirname "$0")/.." && pwd); B="$ANDROID_NDK_HOME/toolchains/llvm/prebuilt/linux-x86_64/bin"; U=$(echo $T | tr 'a-z-' 'A-Z_')
export CARGO_TARGET_${U}_LINKER="$B/${T}31-clang" CC_${T//-/_}="$B/${T}31-clang" AR_${T//-/_}="$B/llvm-ar"
# pages of 16 KB: newer phones load native code that way
export CARGO_TARGET_${U}_RUSTFLAGS="-C link-arg=-Wl,-z,max-page-size=16384"
cd "$D/engine" && cargo build --lib --target $T --profile $P
O=${CARGO_TARGET_DIR:-target}/$T/$([ $P = dev ] && echo debug || echo $P)/libsalt.so; N="$D/app/src/main/jniLibs/$ABI/libsalt.so"; mkdir -p "$(dirname "$N")"; cp "$O" "$N"
[ $P = dev ] && "$B/llvm-strip" --strip-debug "$N"; ls -la "$N"

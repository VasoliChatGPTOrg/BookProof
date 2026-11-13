#!/usr/bin/env sh
set -eu
cd "$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
runtime="${1:-linux-x64}"
dotnet publish src/BookProof.App -c Release -r "$runtime" --self-contained true -p:PublishSingleFile=false -o "artifacts/$runtime"

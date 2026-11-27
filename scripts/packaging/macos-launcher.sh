#!/bin/sh
set -eu
cd "$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"
app="$PWD/BookProof.app"
executable="$app/Contents/MacOS/BookProof"

if [ "$(uname -s)" = Darwin ]; then
    case "${LC_ALL:-${LC_MESSAGES:-${LANG:-en}}}" in
        sr*)
            prompt=@MacLaunchPermissionPrompt_sr@
            terminal=@MacLaunchNeedsTerminal_sr@
            canceled=@MacLaunchCanceled_sr@
            failed=@MacLaunchPreparationFailed_sr@
            damaged=@MacLaunchInvalidSignature_sr@
            ;;
        *)
            prompt=@MacLaunchPermissionPrompt_en@
            terminal=@MacLaunchNeedsTerminal_en@
            canceled=@MacLaunchCanceled_en@
            failed=@MacLaunchPreparationFailed_en@
            damaged=@MacLaunchInvalidSignature_en@
            ;;
    esac
    if ! codesign --verify --strict "$executable" 2>/dev/null; then
        printf '%s\n' "$damaged" >&2
        exit 1
    fi
    quarantine=$(xattr -pr com.apple.quarantine "$app" 2>/dev/null || true)
    if [ -n "$quarantine" ]; then
        if [ ! -t 0 ]; then
            printf '%s\n' "$terminal" >&2
            exit 1
        fi
        printf '%s ' "$prompt" >&2
        answer=
        IFS= read -r answer || true
        case "$answer" in
            y|Y|yes|Yes|YES|d|D|da|Da|DA) ;;
            *)
                printf '%s\n' "$canceled" >&2
                exit 1
                ;;
        esac
        # Consent applies only to this app bundle; the system Gatekeeper policy stays in place.
        if ! xattr -dr com.apple.quarantine "$app" 2>/dev/null; then
            printf '%s\n' "$failed" >&2
            exit 1
        fi
    fi
fi
exec "$executable" "$@"

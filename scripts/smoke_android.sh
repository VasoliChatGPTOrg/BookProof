#!/usr/bin/env bash
# Run the packaged Android app on one system image, by default the oldest supported Android without Google Play services.
# #518. Android 16 and 17 and memory pages of 16 KB are other images, for example 'system-images;android-36;google_apis_ps16k;x86_64'.
set -euo pipefail

if [[ $# != 2 && $# != 3 ]]; then
    printf 'Usage: %s APK OUTPUT_DIRECTORY [SYSTEM_IMAGE]\n' "$0" >&2
    exit 2
fi

apk=$1
output=$2
package=org.bookproof.app
image=${3:-system-images;android-31;default;x86_64}
if [[ ! $image =~ ^system-images\;android-([0-9]+)(\.[0-9]+)?\;([a-z0-9_]+)\;x86_64$ ]]; then
    printf 'Not an x86_64 system image: %s\n' "$image" >&2
    exit 2
fi
api=${BASH_REMATCH[1]}
variant=${BASH_REMATCH[3]}
page_size=4096
if [[ $variant == *_ps16k ]]; then
    page_size=16384
fi
avd=bookproof-smoke
hardware_profile=pixel
port=5554
boot_timeout=300
startup_checks=10
demo_checks=30
workflow_checks=180
export ANDROID_SERIAL="emulator-$port"
if [[ -n ${ANDROID_HOME:-} ]]; then
    build_tools=$(find "$ANDROID_HOME/build-tools" -mindepth 1 -maxdepth 1 | sort -V | tail -n 1)
    export PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$ANDROID_HOME/cmdline-tools/latest/bin:$build_tools:$PATH"
fi

mkdir -p "$output"
node "$(dirname "$0")/mobile-package.cjs" "$apk" "$output/package.json"
if ! sdkmanager 'platform-tools' 'emulator' "$image" >"$output/sdk.log" 2>&1; then
    sdkmanager --list 2>/dev/null | grep -E 'system-images;android-[0-9.]+;[a-z0-9_]+;x86_64' >"$output/images.txt" || true
    printf 'Could not install %s. See sdk.log, and images.txt for the images that exist.\n' "$image" >&2
    exit 1
fi
if adb devices | grep -E "^$ANDROID_SERIAL[[:space:]]" >/dev/null; then
    printf 'A device is already using %s.\n' "$ANDROID_SERIAL" >&2
    exit 1
fi

ANDROID_AVD_HOME=$(mktemp -d)
export ANDROID_AVD_HOME
trap 'rm -rf -- "$ANDROID_AVD_HOME"' EXIT

# Select a hardware profile explicitly so provisioning needs no interactive input.
avdmanager create avd --name "$avd" --package "$image" --device "$hardware_profile" \
    --path "$ANDROID_AVD_HOME/$avd.avd" </dev/null >"$output/avd.log" 2>&1
emulator -list-avds >"$output/avd-list.log" 2>&1
if ! grep -Fxq "$avd" "$output/avd-list.log"; then
    printf 'The emulator cannot find %s. See avd.log and avd-list.log.\n' "$avd" >&2
    exit 1
fi
emulator -avd "$avd" -port "$port" -no-window -no-audio -no-boot-anim -no-snapshot -gpu software >"$output/emulator.log" 2>&1 &
emulator_pid=$!

cleanup() {
    timeout 20 adb logcat -d -t 600 >"$output/logcat.txt" 2>&1 || true
    timeout 20 adb emu kill >>"$output/emulator.log" 2>&1 || true
    kill -TERM "$emulator_pid" 2>/dev/null || true
    wait "$emulator_pid" 2>/dev/null || true
    rm -rf -- "$ANDROID_AVD_HOME"
}
trap cleanup EXIT

deadline=$((SECONDS + boot_timeout))
until [[ $(timeout 5 adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r') == 1 ]]; do
    if (( SECONDS >= deadline )) || ! kill -0 "$emulator_pid" 2>/dev/null; then
        printf 'The Android emulator did not boot. See emulator.log.\n' >&2
        exit 1
    fi
    sleep 1
done

# #518. The device must be the one that was asked for: a wrong page size would prove nothing about 16 KB pages.
device_api=$(adb shell getprop ro.build.version.sdk | tr -d '\r')
device_page_size=$(adb shell getconf PAGE_SIZE | tr -d '\r')
if [[ $device_api != "$api" || $device_page_size != "$page_size" ]]; then
    printf 'Expected API %s with pages of %s bytes. The emulator has API %s and %s bytes.\n' "$api" "$page_size" "$device_api" "$device_page_size" >&2
    exit 1
fi

# Only the images named default have no Play services (#575). Listing succeeds with an empty result when they are absent.
if ! timeout 10 adb shell cmd package list packages --user 0 com.google.android.gms >"$output/play-services.txt" 2>&1; then
    printf 'Could not verify whether Google Play services are installed. See play-services.txt.\n' >&2
    exit 1
fi
if [[ $variant == default ]] && grep -Eq '^package:com\.google\.android\.gms[[:space:]]*$' "$output/play-services.txt"; then
    printf 'The emulator has Google Play services. Use the AOSP system image.\n' >&2
    exit 1
fi

{
    adb shell getprop ro.build.fingerprint
    printf 'API %s, pages of %s bytes\n' "$device_api" "$device_page_size"
} >"$output/device.txt"
if ! timeout 120 adb install "$apk" >"$output/install.log" 2>&1; then
    printf 'The Android APK failed to install. See install.log.\n' >&2
    exit 1
fi
adb shell wm dismiss-keyguard
# #575, run 2390. BOOT_COMPLETED and package broadcasts can still open the SIM dialog
# after sys.boot_completed. Settle those broadcasts before starting the demo once.
if ! timeout 90 adb shell am wait-for-broadcast-idle >"$output/broadcasts.log" 2>&1; then
    printf 'Android startup broadcasts did not settle. See broadcasts.log.\n' >&2
    exit 1
fi
timeout 10 adb shell input keyevent KEYCODE_HOME
activity=$(adb shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -p "$package" | tail -n 1 | tr -d '\r')
if [[ $activity != "$package/"* ]]; then
    printf 'No launcher activity was found for %s.\n' "$package" >&2
    exit 1
fi

launch="$output/launch.log"
if ! timeout 40 adb shell am start -W -n "$activity" --ez "$package.smoke" true >"$launch" 2>&1; then
    printf 'The Android activity failed to start. See launch.log.\n' >&2
    exit 1
fi
# #675, #575. Android 12 can stop waiting after 10s while the cold process is
# still loading. Keep the original launch and require its window to finish drawing.
cold_launch=false
if ! grep -Eq '^Status: ok[[:space:]]*$' "$launch"; then
    if ! grep -Eq '^Status: timeout[[:space:]]*$' "$launch" ||
        ! tr -d '\r' <"$launch" | grep -Fx "Activity: $activity" >/dev/null; then
        printf 'The Android activity failed to start. See launch.log.\n' >&2
        exit 1
    fi
    cold_launch=true
    printf 'Android stopped waiting for %s. Checking the original process and its window.\n' "$activity"
fi

app_pid=$(adb shell pidof -s "$package" | tr -d '\r' || true)
for ((check = 0; check < startup_checks; check++)); do
    if [[ ! $app_pid =~ ^[1-9][0-9]*$ || $(adb shell pidof -s "$package" | tr -d '\r') != "$app_pid" ]]; then
        printf 'BookProof exited or restarted during startup. See logcat.txt.\n' >&2
        exit 1
    fi
    sleep 1
done

for ((check = 0; check < demo_checks; check++)); do
    if timeout 5 adb logcat -d --pid="$app_pid" >"$output/demo.log" 2>&1 &&
        grep -Fq 'BookProof demo loaded.' "$output/demo.log"; then
        break
    fi
    sleep 1
done
if (( check == demo_checks )); then
    printf 'The demo did not finish opening. See demo.log and logcat.txt.\n' >&2
    exit 1
fi

# #575, acceptance 1. The application edits, exports and reopens the demo and opens a scan by itself. It reports each
# step, and a failure with its reason (PackagedWorkflow.cs). The log is read for this process only, so it is of this run.
for ((check = 0; check < workflow_checks; check++)); do
    if timeout 5 adb logcat -d --pid="$app_pid" >"$output/workflow.log" 2>&1 &&
        grep -Eq 'BookProof smoke (completed\.|failed: )' "$output/workflow.log"; then
        break
    fi
    if [[ $(adb shell pidof -s "$package" | tr -d '\r') != "$app_pid" ]]; then
        printf 'BookProof exited during the edit, export and scan workflow. See workflow.log and logcat.txt.\n' >&2
        exit 1
    fi
    sleep 1
done
grep -Eo 'BookProof smoke .*' "$output/workflow.log" | tr -d '\r' >"$output/workflow.txt" || true
if grep -q '^BookProof smoke failed: ' "$output/workflow.txt"; then
    grep '^BookProof smoke failed: ' "$output/workflow.txt" >&2
    exit 1
fi
for step in demo edit reason export reopen scan; do
    if ! grep -q "^BookProof smoke passed: $step: " "$output/workflow.txt"; then
        printf 'The workflow did not report the step %s. See workflow.log.\n' "$step" >&2
        exit 1
    fi
done
if ! grep -Fxq 'BookProof smoke completed.' "$output/workflow.txt"; then
    printf 'The workflow did not finish. See workflow.log.\n' >&2
    exit 1
fi
cat "$output/workflow.txt"

adb shell dumpsys activity activities >"$output/activities.txt"
if ! awk -v activity="$activity" '
    /mResumedActivity|topResumedActivity/ && (index($0, " " activity " ") || index($0, " " activity "}")) { found = 1 }
    END { exit !found }
' "$output/activities.txt"; then
    printf 'BookProof did not remain in the foreground. See activities.txt.\n' >&2
    exit 1
fi
if [[ $cold_launch == true ]]; then
    timeout 10 adb shell dumpsys window windows >"$output/windows.txt"
    if ! awk -v activity="$activity" '
        /Window #[0-9]+ Window\{/ { target = index($0, " " activity "}") > 0 }
        target && /mDrawState=HAS_DRAWN/ { drawn = 1 }
        END { exit !drawn }
    ' "$output/windows.txt"; then
        printf 'The Android activity did not draw its window. See windows.txt.\n' >&2
        exit 1
    fi
fi
screenshot="$output/workspace.png.partial"
if ! timeout 20 adb exec-out screencap -p >"$screenshot" 2>"$output/screenshot.log" ||
    ! cmp -s -n 8 "$screenshot" <(printf '\211PNG\r\n\032\n'); then
    printf 'The emulator did not produce a PNG screenshot. See screenshot.log.\n' >&2
    exit 1
fi
mv -- "$screenshot" "$output/workspace.png"
printf 'PASS %s startup and document workflow (PID %s)\n' "$image" "$app_pid"

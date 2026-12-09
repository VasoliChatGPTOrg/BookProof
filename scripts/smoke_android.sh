#!/usr/bin/env bash
# Run the packaged Android app on the minimum supported AOSP image.
set -euo pipefail

if [[ $# != 2 ]]; then
    printf 'Usage: %s APK OUTPUT_DIRECTORY\n' "$0" >&2
    exit 2
fi

apk=$1
output=$2
package=org.bookproof.app
image='system-images;android-31;default;x86_64'
avd=bookproof-smoke
port=5554
boot_timeout=180
startup_checks=10
export ANDROID_SERIAL="emulator-$port"
if [[ -n ${ANDROID_HOME:-} ]]; then
    export PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$ANDROID_HOME/cmdline-tools/latest/bin:$PATH"
fi

mkdir -p "$output"
sdkmanager 'platform-tools' 'emulator' "$image" >"$output/sdk.log" 2>&1
if adb devices | grep -E "^$ANDROID_SERIAL[[:space:]]" >/dev/null; then
    printf 'A device is already using %s.\n' "$ANDROID_SERIAL" >&2
    exit 1
fi

# Answer the custom hardware profile prompt from a here-string: a pipe from printf fails with SIGPIPE under
# pipefail whenever avdmanager exits without reading its input, which made the smoke test fail intermittently.
avdmanager create avd --name "$avd" --package "$image" <<<'no' >"$output/avd.log" 2>&1
emulator -avd "$avd" -port "$port" -no-window -no-audio -no-boot-anim -no-snapshot -gpu software >"$output/emulator.log" 2>&1 &
emulator_pid=$!

cleanup() {
    timeout 20 adb logcat -d -t 600 >"$output/logcat.txt" 2>&1 || true
    timeout 20 adb emu kill >>"$output/emulator.log" 2>&1 || true
    kill -TERM "$emulator_pid" 2>/dev/null || true
    wait "$emulator_pid" 2>/dev/null || true
}
trap cleanup EXIT

timeout "$boot_timeout" adb wait-for-device
deadline=$((SECONDS + boot_timeout))
until [[ $(timeout 5 adb shell getprop sys.boot_completed | tr -d '\r') == 1 ]]; do
    if (( SECONDS >= deadline )) || ! kill -0 "$emulator_pid" 2>/dev/null; then
        printf 'The Android emulator did not boot. See emulator.log.\n' >&2
        exit 1
    fi
    sleep 1
done

if [[ -n $(adb shell pm path com.google.android.gms 2>/dev/null || true) ]]; then
    printf 'The emulator has Google Play services. Use the AOSP system image.\n' >&2
    exit 1
fi

adb shell getprop ro.build.fingerprint >"$output/device.txt"
adb install "$apk" >"$output/install.log"
adb shell wm dismiss-keyguard
activity=$(adb shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -p "$package" | tail -n 1 | tr -d '\r')
if [[ $activity != "$package/"* ]]; then
    printf 'No launcher activity was found for %s.\n' "$package" >&2
    exit 1
fi

adb shell am start -W -n "$activity" >"$output/launch.log"
if ! grep -Eq '^Status: ok[[:space:]]*$' "$output/launch.log"; then
    printf 'The Android activity failed to start. See launch.log.\n' >&2
    exit 1
fi

app_pid=$(adb shell pidof -s "$package" | tr -d '\r' || true)
for ((check = 0; check < startup_checks; check++)); do
    if [[ ! $app_pid =~ ^[1-9][0-9]*$ || $(adb shell pidof -s "$package" | tr -d '\r') != "$app_pid" ]]; then
        printf 'BookProof exited or restarted during startup. See logcat.txt.\n' >&2
        exit 1
    fi
    sleep 1
done

adb shell dumpsys activity activities >"$output/activities.txt"
if ! grep -E 'mResumedActivity|topResumedActivity' "$output/activities.txt" | grep -F "$package/" >/dev/null; then
    printf 'BookProof did not remain in the foreground. See activities.txt.\n' >&2
    exit 1
fi
adb exec-out screencap -p >"$output/workspace.png"
printf 'PASS Android 12 AOSP startup (PID %s)\n' "$app_pid"

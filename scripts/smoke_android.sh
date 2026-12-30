#!/usr/bin/env bash
# Run the packaged Android app on the minimum supported AOSP image, or on the image that BOOKPROOF_ANDROID_IMAGE names.
# #707. BOOKPROOF_ANDROID_DEVICE runs it on a connected phone or tablet instead, whose owner answers the file pickers.
set -euo pipefail

if [[ $# != 2 ]]; then
    printf 'Usage: %s APK OUTPUT_DIRECTORY\n' "$0" >&2
    exit 2
fi

apk=$1
output=$2
package=org.bookproof.app
image=${BOOKPROOF_ANDROID_IMAGE:-system-images;android-31;default;x86_64}
device=${BOOKPROOF_ANDROID_DEVICE:-}
avd=bookproof-smoke
hardware_profile=pixel
port=5554
boot_timeout=180
startup_checks=10
stop_checks=30
demo_checks=30
# The simulated device can exhaust a short retry budget without waiting for emulator timeouts.
workflow_checks=${BOOKPROOF_ANDROID_WORKFLOW_CHECKS:-180}
if [[ ! $workflow_checks =~ ^[1-9][0-9]{0,2}$ ]] || (( workflow_checks > 180 )); then
    echo 'BOOKPROOF_ANDROID_WORKFLOW_CHECKS must be a number from 1 to 180.' >&2
    exit 2
fi
export ANDROID_SERIAL=${device:-emulator-$port}
if [[ -n ${ANDROID_HOME:-} ]]; then
    build_tools=$(find "$ANDROID_HOME/build-tools" -mindepth 1 -maxdepth 1 | sort -V | tail -n 1)
    export PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$ANDROID_HOME/cmdline-tools/latest/bin:$build_tools:$PATH"
fi

mkdir -p "$output"

start_emulator() {
    sdkmanager 'platform-tools' 'emulator' "$image" >"$output/sdk.log" 2>&1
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
    # #518. The Google images killed BookProof behind DocumentsUI with 2560 and 4096 MB (52107945868).
    # #708. BOOKPROOF_ANDROID_MEMORY names a smaller size, to see whether the application stays behind the file picker.
    memory=()
    if [[ -n ${BOOKPROOF_ANDROID_MEMORY:-} ]]; then
        memory=(-memory "$BOOKPROOF_ANDROID_MEMORY")
    elif [[ $image == *ps16k* ]]; then
        memory=(-memory 6144)
    fi
    emulator -avd "$avd" "${memory[@]}" -port "$port" -no-window -no-audio -no-boot-anim -no-snapshot -gpu software >"$output/emulator.log" 2>&1 &
    emulator_pid=$!

    cleanup() {
        timeout 5 adb shell cat /proc/meminfo >"$output/meminfo.txt" 2>/dev/null || true
        timeout 20 adb logcat -d -t 600 >"$output/logcat.txt" 2>&1 || true
        timeout 20 adb emu kill >>"$output/emulator.log" 2>&1 || true
        kill -TERM "$emulator_pid" 2>/dev/null || true
        # #675. An emulator can ignore both requests. Waiting for it cancelled a job whose check had passed (2890).
        for (( check = 0; check < stop_checks; check++ )); do
            kill -0 "$emulator_pid" 2>/dev/null || break
            sleep 1
        done
        kill -KILL "$emulator_pid" 2>/dev/null || true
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
}

# A phone holds the books and the work of a person. The check adds the application, removes it again and never replaces one that is there.
use_device() {
    if [[ $(timeout 20 adb get-state 2>"$output/device.log" | tr -d '\r') != device ]]; then
        printf 'No phone or tablet %s is ready. Turn on USB debugging, connect it and allow this computer on its screen.\n' "$device" >&2
        exit 1
    fi
    if ! timeout 20 adb shell cmd package list packages --user 0 "$package" >"$output/installed.txt" 2>&1; then
        printf 'Could not verify whether BookProof is installed on %s. See installed.txt.\n' "$device" >&2
        exit 1
    fi
    if grep -Eq "^package:$package[[:space:]]*$" "$output/installed.txt"; then
        printf 'BookProof is already installed on %s. The check would change its work, so it does not run.\n' "$device" >&2
        exit 1
    fi

    cleanup() {
        # The rest of the log is about the other applications of the owner.
        timeout 20 adb logcat -d -t 2000 2>&1 | grep -iF bookproof >"$output/logcat.txt" || true
        timeout 60 adb uninstall "$package" >"$output/uninstall.log" 2>&1 || true
    }
    trap cleanup EXIT
    adb shell input keyevent KEYCODE_WAKEUP
    printf 'Unlock %s and leave it unlocked. The check says when you have to choose something on it.\n' "$device"
}

if [[ -n $device ]]; then
    use_device
else
    start_emulator
fi

# Listing succeeds with an empty result when Play services are absent.
if ! timeout 10 adb shell cmd package list packages --user 0 com.google.android.gms >"$output/play-services.txt" 2>&1; then
    printf 'Could not verify whether Google Play services are installed. See play-services.txt.\n' >&2
    exit 1
fi
# Only an AOSP image stands for a device without Google services (#399). The images with 16 KB pages exist with Google APIs (#518).
if [[ -z $device && $image == *';default;'* ]] && grep -Eq '^package:com\.google\.android\.gms[[:space:]]*$' "$output/play-services.txt"; then
    printf 'The emulator has Google Play services. Use the AOSP system image.\n' >&2
    exit 1
fi

adb shell getprop ro.build.fingerprint >"$output/device.txt"
# #518. The report names the system that ran, and another one than the image names is no evidence for it.
IFS=';' read -r _ platform tag _ <<<"$image"
expected_api=${platform#android-}
api=$(adb shell getprop ro.build.version.sdk | tr -d '\r' || true)
if [[ -z $device && $api != "${expected_api%%.*}" ]]; then
    printf 'The emulator runs API %s instead of %s.\n' "$api" "${expected_api%%.*}" >&2
    exit 1
fi
[[ $tag == default ]] && tag=AOSP
if [[ -n $device ]]; then
    tag="on $(adb shell getprop ro.product.manufacturer | tr -d '\r') $(adb shell getprop ro.product.model | tr -d '\r')"
    printf 'Build: %s\n' "$(adb shell getprop ro.build.display.id | tr -d '\r')" >>"$output/device.txt"
fi
system="Android $(adb shell getprop ro.build.version.release | tr -d '\r') $tag"
printf 'System: %s, API %s\n' "$system" "$api" >>"$output/device.txt"
# #518, review 8002241713, point 3. An image for 16 KB pages that runs with 4 KB pages proves nothing.
page_size=$(adb shell getconf PAGE_SIZE | tr -d '\r' || true)
printf 'Page size: %s\n' "$page_size" >>"$output/device.txt"
if [[ -z $device && $image == *ps16k* && $page_size != 16384 ]]; then
    printf 'The emulator has pages of %s bytes instead of 16384.\n' "$page_size" >&2
    exit 1
fi
if ! timeout 120 adb install "$apk" >"$output/install.log" 2>&1; then
    printf 'The Android APK failed to install. See install.log.\n' >&2
    exit 1
fi
adb shell wm dismiss-keyguard
# #575, run 2390. BOOT_COMPLETED and package broadcasts can still open the SIM dialog
# after sys.boot_completed. Settle those broadcasts before starting the demo once.
# A phone in use finished its start long ago and always has broadcasts.
if [[ -z $device ]] && ! timeout 90 adb shell am wait-for-broadcast-idle >"$output/broadcasts.log" 2>&1; then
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

# #575, acceptance 3. The commands ask the pickers of the system, and this script answers them as a person does: it reads the
# window and taps. The report of each run is read for its own process.
window="$output/window.xml"

tap_text() { # <attribute pattern> <value pattern>
    # The first shown control whose text or description is one of the given ones, for example "[100,200][300,400]".
    local bounds
    timeout 20 adb exec-out uiautomator dump /dev/tty >"$window" 2>/dev/null || return 1
    bounds=$(tr '>' '\n' <"$window" | grep -E " ($1)=\"($2)\"" | grep -Eo 'bounds="\[[0-9]+,[0-9]+\]\[[0-9]+,[0-9]+\]"' | head -n 1 || true)
    [[ $bounds =~ \[([0-9]+),([0-9]+)\]\[([0-9]+),([0-9]+)\] ]] || return 1
    adb shell input tap $(((BASH_REMATCH[1] + BASH_REMATCH[3]) / 2)) $(((BASH_REMATCH[2] + BASH_REMATCH[4]) / 2))
}

run_check() { # <intent extra> <evidence name> <step>…
    local extra=$1 name=$2 step pid answered=0 asked ask
    shift 2
    adb shell am force-stop "$package"
    if ! timeout 90 adb shell am start -W -n "$activity" --ez "$package.$extra" true >"$output/$name-launch.log" 2>&1; then
        printf 'The %s check did not start. See %s-launch.log.\n' "$name" "$name" >&2
        return 1
    fi
    pid=$(adb shell pidof -s "$package" | tr -d '\r' || true)
    for ((check = 0; check < workflow_checks; check++)); do
        timeout 5 adb logcat -d --pid="$pid" >"$output/$name.log" 2>&1 || true
        grep -Eo 'BookProof smoke .*' "$output/$name.log" | tr -d '\r' >"$output/$name.txt" || true
        if grep -Eq '^BookProof smoke (completed\.|failed: )' "$output/$name.txt"; then
            break
        fi
        if [[ -z $pid || $(adb shell pidof -s "$package" | tr -d '\r') != "$pid" ]]; then
            printf 'BookProof exited during the %s check. See %s.log.\n' "$name" "$name" >&2
            return 1
        fi
        # Each question is answered once. A save picker has a button, an open picker lists the files.
        asked=$(grep -c '^BookProof smoke asks: ' "$output/$name.txt" || true)
        if (( asked > answered )); then
            ask=$(grep '^BookProof smoke asks: ' "$output/$name.txt" | tail -n 1)
            if [[ -n $device ]]; then
                # The picker of a phone lists the files of its owner. Nothing taps on them and no picture of them is kept.
                if [[ $ask == *'asks: save' ]]; then
                    printf '>>> On the device: keep the suggested name and tap Save.\n'
                else
                    printf '>>> On the device: choose the EPUB that was saved a moment ago.\n'
                fi
                answered=$asked
                continue
            fi
            if [[ $ask == *'asks: save' ]]; then
                tap_text 'text|content-desc' 'SAVE|Save' && answered=$asked
            else
                tap_text 'text' '[^"]*\.epub' && answered=$asked
            fi
            timeout 20 adb exec-out screencap -p >"$output/$name-picker-$asked.png" 2>/dev/null || true
        fi
        sleep 1
    done
    cat "$output/$name.txt"
    if grep '^BookProof smoke failed: ' "$output/$name.txt" >&2; then
        return 1
    fi
    for step in "$@"; do
        if ! grep -q "^BookProof smoke passed: $step: " "$output/$name.txt"; then
            printf 'The %s check did not report the step %s. See %s.log and window.xml.\n' "$name" "$step" "$name" >&2
            return 1
        fi
    done
    if ! grep -Fxq 'BookProof smoke completed.' "$output/$name.txt"; then
        printf 'The %s check did not finish. See %s.log and window.xml.\n' "$name" "$name" >&2
        return 1
    fi
}

verify_foreground() {
    adb shell dumpsys activity activities >"$output/$1"
    if ! awk -v activity="$activity" '
        /mResumedActivity|topResumedActivity/ && (index($0, " " activity " ") || index($0, " " activity "}")) { found = 1 }
        END { exit !found }
    ' "$output/$1"; then
        printf 'BookProof did not remain in the foreground. See %s.\n' "$1" >&2
        exit 1
    fi
}

# #691. A later restart can draw a window even if the original cold launch never did.
verify_foreground activities.txt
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
if [[ $(adb shell pidof -s "$package" | tr -d '\r') != "$app_pid" ]]; then
    printf 'The original Android process exited before startup verification finished.\n' >&2
    exit 1
fi

# #708. Android ends the largest application in the background first. The figures are evidence and decide nothing.
record_memory() { # <where the application is>
    local table="$output/memory-${1// /-}.txt"
    timeout 20 adb shell dumpsys meminfo "$package" 2>&1 | tr -d '\r' >"$table" || true
    # The summary names what fills the memory, in kB: "Native Heap: 1000 1200".
    printf 'Memory %s: %s\n' "$1" "$(grep -E '(Java Heap|Native Heap|Code|Graphics|Private Other|System|TOTAL PSS):' "$table" | xargs || true)" | tee -a "$output/memory.txt"
}
record_memory 'on screen'
timeout 10 adb shell input keyevent KEYCODE_HOME
# The application saves its work before it returns the memory that it no longer uses.
sleep 10
record_memory 'in the background'

run_check smokefiles files save 'save again' export open leave
# Ending the process as the system does it leaves the unsaved edit to the recovery of the next start.
run_check smokerestart restart preference recovery save reopen
app_pid=$(adb shell pidof -s "$package" | tr -d '\r' || true)

verify_foreground restart-activities.txt
screenshot="$output/workspace.png.partial"
if ! timeout 20 adb exec-out screencap -p >"$screenshot" 2>"$output/screenshot.log" ||
    ! cmp -s -n 8 "$screenshot" <(printf '\211PNG\r\n\032\n'); then
    printf 'The device did not produce a PNG screenshot. See screenshot.log.\n' >&2
    exit 1
fi
mv -- "$screenshot" "$output/workspace.png"
# #518. Google Play refuses a package for its content too. The check comes last, so its findings hide no evidence of the workflow.
# It says nothing about a device, and needs the build tools of the SDK.
if [[ -z $device ]]; then
    node "$(dirname "$0")/mobile-package.cjs" "$apk" "$output/package.json"
fi
printf 'PASS %s startup and document workflow (PID %s)\n' "$system" "$app_pid"
if [[ -n $device ]]; then
    printf 'BookProof is removed from the device. The project and the EPUB that you saved stay in the folder that you chose.\n'
fi

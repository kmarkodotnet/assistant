#!/usr/bin/env bash
# Az android-emulator-runner minden `script:` sort kulon `sh -c`-vel futtat, ezert a
# valtozok/fuggvenyek nem elnek tul egy sort (a CA_CERT ures lett -> "Could not open file").
# Ezert a teljes smoke-logika ebben a fajlban van, a workflow egyetlen sorral hivja.
set -euxo pipefail

echo "--- Installing CA as a user-trusted cert (adb root, no UI automation) ---"
CA_CERT="$GITHUB_WORKSPACE/docker/nginx/certs/ca.crt"
HASH=$(openssl x509 -inform PEM -subject_hash_old -in "$CA_CERT" -noout)
ls -l "$CA_CERT"
wait_adb() { adb wait-for-device; for i in $(seq 1 40); do b=$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\015'); [ "$b" = "1" ] && return 0; sleep 2; done; echo "::error::adb device not ready"; return 1; }
adb push "$CA_CERT" "/data/local/tmp/${HASH}.0"
# adb root ujrainditja az adbd-t: a device rovid ideig offline -> megvarjuk, kulonben a kovetkezo
# adb shell "device offline"-nal bukik (ez okozta az elso futas hibajat).
adb root || true
wait_adb
adb shell mkdir -p /data/misc/user/0/cacerts-added
adb shell cp "/data/local/tmp/${HASH}.0" "/data/misc/user/0/cacerts-added/${HASH}.0"
adb shell chmod 644 "/data/misc/user/0/cacerts-added/${HASH}.0"
adb unroot || true
wait_adb

# CI-emulator zaj: a "Pixel Launcher isn't responding" ANR-dialogus a flow kozben az app fole
# kerult es eltakarta az assert-elt szoveget (2027-01-01 futas). A rendszerszintu hiba-dialogusok
# elrejtese (hide_error_dialogs) szabvanyos CI-beallitas; a nem valaszolo launcher nem erinti az appot.
adb shell settings put global hide_error_dialogs 1 || true
# Logcat: nagyobb puffer + torles, hogy a kimentett logban benne legyen az app teljes futasa
# (korabban a ring-puffer mar felulirta az app inditasat, es a WebView konzol kimaradt).
adb logcat -c || true
# Folyamatos logcat-rogzites hatterben (a -d dump ring-puffere csak ~15 s-t fedett le)
adb logcat -v threadtime > "$RUNNER_TEMP/full-logcat.log" 2>/dev/null &
LOGCAT_PID=$!

echo "--- Installing the debug APK ---"
adb install -r "$GITHUB_WORKSPACE/frontend/android/app/build/outputs/apk/debug/app-debug.apk"

echo "--- Running Maestro flows 01 + 02 (A+B scope only — see workflow header) ---"
# Diagnosztika: a Maestro saját logcat-mentése nem tartalmazza a WebView konzolt, ezért a
# flow-k után (sikertelenség esetén is) kimentjük a chromium/Capacitor sorokat és a teljes
# logcatot — az upload-artifact lépés felveszi őket.
set +e
maestro test \
  "$GITHUB_WORKSPACE/frontend/android/maestro/01-setup-server.yaml" \
  "$GITHUB_WORKSPACE/frontend/android/maestro/02-test-login.yaml"
MAESTRO_RC=$?
set -e
sleep 2; kill $LOGCAT_PID 2>/dev/null || true
grep -E "chromium|Capacitor|CONSOLE|familyos|AndroidRuntime" "$RUNNER_TEMP/full-logcat.log" > "$RUNNER_TEMP/webview-console.log" || true
echo "--- WebView console (utolso 80 sor) ---"
tail -80 "$RUNNER_TEMP/webview-console.log" || true
exit $MAESTRO_RC


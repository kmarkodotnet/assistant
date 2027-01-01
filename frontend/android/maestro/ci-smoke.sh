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

echo "--- Installing the debug APK ---"
adb install -r "$GITHUB_WORKSPACE/frontend/android/app/build/outputs/apk/debug/app-debug.apk"

echo "--- Running Maestro flows 01 + 02 (A+B scope only — see workflow header) ---"
maestro test \
  "$GITHUB_WORKSPACE/frontend/android/maestro/01-setup-server.yaml" \
  "$GITHUB_WORKSPACE/frontend/android/maestro/02-test-login.yaml"


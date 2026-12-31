#!/bin/bash
# Inside a running emulator. The app comes from ../../out/<kind>/; $1 = fake, try or release
cd "$(dirname "$0")"
if [ $1 = release ]; then
  # Made for real phones; this emulator translates it. It has to start, show the first page and not allow looking inside.
  app=io.github.peterlinuxoss.mojatv; mkdir -p ../../out/pictures
  adb install -r ../../out/release/*-Signed.apk || exit 1
  adb shell am start -W -n $(adb shell cmd package resolve-activity --brief $app | tail -1 | tr -d '\r')
  for i in $(seq 40); do sleep 2; adb shell uiautomator dump /sdcard/u.xml > /dev/null; adb shell cat /sdcard/u.xml | grep -q 'text="Zaèa"' && ok=1 && break; done
  adb exec-out screencap -p > ../../out/pictures/release.png
  adb shell cat /proc/net/unix | grep webview_devtools && exit 1
  [ "$ok" ] && [ -n "$(adb shell pidof $app)" ] && echo "OK   release passed" && exit 0
  adb logcat -d -b crash | tail -40; echo "FAIL release"; exit 1
fi
[ -f key.pem ] || openssl req -x509 -newkey rsa:2048 -nodes -keyout key.pem -out cert.pem -days 2 -subj /CN=SmartViewSDK 2>/dev/null
node tv.cjs & tv=$!
adb install -r ../../out/$1/*-Signed.apk && timeout 600 node drive.cjs $1 ../../out/pictures; bad=$?
kill $tv; exit $bad

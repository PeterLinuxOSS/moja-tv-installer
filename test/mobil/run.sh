#!/bin/bash
# Inside a running emulator. The app comes from ../../out/<kind>/; $1 = fake, try or release
cd "$(dirname "$0")"
starts() { # package, text on the first page
  adb logcat -b crash -c; adb shell am start -W -n $(adb shell cmd package resolve-activity --brief $1 | tail -1 | tr -d '\r')
  for i in $(seq 25); do sleep 2; [ -n "$(adb shell pidof $1)" ] || { adb logcat -d -b crash | grep -E "signal|ABI|Fatal|Exception" | head -5; return 1; }
    adb shell uiautomator dump /sdcard/u.xml > /dev/null; adb shell cat /sdcard/u.xml | grep -q "$2" && return 0; done; return 1
}
if [ $1 = release ] || [ $1 = plain ]; then
  # Exactly what people get, once for the emulator's processor and once for real phones, which this emulator only translates.
  app=io.github.peterlinuxoss.mojatv; mkdir -p ../../out/pictures
  adb install -r ../../out/$1/*-Signed.apk || exit 1
  starts $app 'text="Zaèa"'; bad=$?
  adb exec-out screencap -p > ../../out/pictures/$1.png
  [ $bad = 0 ] && echo "OK   $1 passed" && exit 0
  [ $1 = plain ] && echo "FAIL plain" && exit 1
  # Is it the app, or does the translation fail for every app made this way?
  curl -sLo other.apk https://github.com/Apps2Samsung/Apps2Samsung/releases/download/v3.3.1/Apps2Samsung-v3.3.1-android.apk && adb install --abi arm64-v8a -r other.apk && unzip -l other.apk | grep -o "lib/[^/]*/libmonosgen.*"; adb shell dumpsys package nl.madebypatrick.apps2samsung | grep primaryCpuAbi
  starts nl.madebypatrick.apps2samsung 'text=' && echo "FAIL release: the other app starts" && exit 1
  echo "note: this emulator cannot translate .NET apps, release not tried"; exit 0
fi
[ -f key.pem ] || openssl req -x509 -newkey rsa:2048 -nodes -keyout key.pem -out cert.pem -days 2 -subj /CN=SmartViewSDK 2>/dev/null
node tv.cjs & tv=$!
adb install -r ../../out/$1/*-Signed.apk && timeout 600 node drive.cjs $1 ../../out/pictures; bad=$?
kill $tv; exit $bad

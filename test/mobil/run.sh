#!/bin/bash
# Inside a running emulator. The app comes from ../../out/<kind>/
cd "$(dirname "$0")"; bad=0
[ -f key.pem ] || openssl req -x509 -newkey rsa:2048 -nodes -keyout key.pem -out cert.pem -days 2 -subj /CN=SmartViewSDK 2>/dev/null
node tv.cjs & tv=$!
for kind in fake try; do
  adb install -r ../../out/$kind/*-Signed.apk || bad=1
  timeout 420 node drive.cjs $kind ../../out/pictures || bad=1
done
kill $tv; exit $bad

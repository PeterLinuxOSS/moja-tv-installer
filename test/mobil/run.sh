#!/bin/bash
# Inside a running emulator. The app comes from ../../out/<kind>/; $1 = fake or try
cd "$(dirname "$0")"
[ -f key.pem ] || openssl req -x509 -newkey rsa:2048 -nodes -keyout key.pem -out cert.pem -days 2 -subj /CN=SmartViewSDK 2>/dev/null
node tv.cjs & tv=$!
adb install -r ../../out/$1/*-Signed.apk && timeout 600 node drive.cjs $1 ../../out/pictures; bad=$?
kill $tv; exit $bad

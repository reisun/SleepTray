set -eu
mkdir -p dist
mcs -warnaserror -optimize+ -target:winexe -r:System.Windows.Forms -r:System.Drawing -out:dist/SleepTray.exe App.cs Clock.cs Settings.cs
mcs -warnaserror -r:System.Drawing -r:System.Windows.Forms -main:Tests -out:/tmp/Tests.exe Tests.cs Clock.cs App.cs Settings.cs
xvfb-run -a mono /tmp/Tests.exe

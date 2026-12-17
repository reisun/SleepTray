set -eu
mkdir -p dist
mcs -sdk:4.8 -warnaserror -optimize+ -target:winexe -r:System.Windows.Forms -r:System.Drawing -r:System.Net.Http -r:System.Runtime.Serialization -r:System.Security -r:System.Web -out:dist/SleepTray.exe App.cs Clock.cs Settings.cs TickTick.cs OAuth.cs LoginDialog.cs
mcs -sdk:4.8 -warnaserror -r:System.Drawing -r:System.Net.Http -r:System.Runtime.Serialization -r:System.Security -r:System.Web -r:System.Windows.Forms -main:Tests -out:/tmp/Tests.exe Tests.cs TickTests.cs OAuthTests.cs Clock.cs App.cs Settings.cs TickTick.cs OAuth.cs LoginDialog.cs
xvfb-run -a mono /tmp/Tests.exe

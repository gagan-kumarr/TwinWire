# Build a release

Use Windows 11, .NET SDK 8, Inno Setup 6, Android SDK 34, Build Tools 35, JDK 21 and Gradle 8.13. Run these commands from the repository root in PowerShell. Set ANDROID_HOME and JAVA_HOME first. Use your own private release key outside the repository. Keep it for future upgrades.

    New-Item -ItemType Directory -Force dist/release
    dotnet publish windows -c Release -r win-x64 --self-contained true -o dist/payload -p:DebugType=None
    Copy-Item packaging/NAudio-LICENSE.txt dist/payload
    Copy-Item packaging/Start-Here.txt dist/release
    gradle -p android assembleRelease
    & "$env:ANDROID_HOME/build-tools/35.0.0/apksigner.bat" sign --ks C:/private/TwinWire.p12 --out dist/release/TwinWire-Android-0.5.1.apk (Get-ChildItem android/build/outputs/apk/release/*unsigned.apk).FullName
    & "$env:ANDROID_HOME/build-tools/35.0.0/apksigner.bat" verify --verbose dist/release/TwinWire-Android-0.5.1.apk

Copy LICENSE.TXT and THIRD-PARTY-NOTICES.TXT from the corresponding microsoft.netcore.app.runtime.win-x64 package in your NuGet cache and LICENSE from microsoft.windowsdesktop.app.runtime.win-x64 into dist/payload. Run the compiler from PATH.

    iscc packaging/TwinWire.iss

Test setup and uninstall in a separate Windows account or VM. Check the log for VB-CABLE detection. Distribute the EXE, signed APK, quick start and SHA-256 checksums. Do not distribute keys, debugger credentials, personal settings or ADB authorization files.

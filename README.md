# TwinWire

Play the same Windows audio through two Bluetooth devices. One connects to the laptop, the other to an Android phone. TwinWire sends stereo PCM over a USB data cable. It needs no Wi-Fi or cloud service.

[Download the complete kit](https://github.com/gagan-kumarr/TwinWire/releases/download/v0.5.1/TwinWire-0.5.1.zip) · [Windows setup](https://github.com/gagan-kumarr/TwinWire/releases/download/v0.5.1/TwinWire-Setup-0.5.1-x64.exe) · [Android APK](https://github.com/gagan-kumarr/TwinWire/releases/download/v0.5.1/TwinWire-Android-0.5.1.apk)

## Install

1. On Windows 11 x64, run the installer. It includes the .NET runtime and a copy of the Android APK. Windows may warn that the installer is unsigned.
2. Check the requirements page. Install [VB-CABLE](https://vb-audio.com/Cable/) separately if needed. Enable **CABLE Input (VB-Audio Virtual Cable)**. The 16-channel endpoint alone will not work. Install [Android SDK Platform Tools](https://developer.android.com/tools/releases/platform-tools) and place adb.exe and its supporting files on PATH or in C:\platform-tools.
3. On Android 8 or later, install the release APK. Remove any older debug build first because it uses a different signing key. Enable USB debugging and authorize only a trusted PC.

See [the quick start](packaging/Start-Here.txt) for setup and removal. The release ZIP contains the installer, APK, guide and checksums. The GitHub source archive contains code only.

## Share Windows audio

1. Connect a Bluetooth audio output to Windows and select a Bluetooth media output on Android.
2. Connect the authorized phone using USB and open TwinWire from Start. The Android receiver starts automatically.
3. Wait for the green Streaming indicator. Play audio in any app using the Windows default playback device. Shared sound includes system notifications and call playback. TwinWire does not capture your microphone.
4. Click Stop sharing or close the Windows app to restore the previous playback devices. If you select another Windows output during sharing, TwinWire leaves that selection in place.

Windows switches console, media and communications playback to the stereo CABLE Input only after the receiver connects. TwinWire plays one copy on the laptop output and sends another over USB. Automatic synchronization starts after connection. Windows prefers the default Bluetooth playback device, then a detected Bluetooth endpoint, preferring stereo over hands-free. To override it, click Stop sharing, keep the stereo CABLE Input selected, select the laptop output, then click Start sharing. The selection lasts for this run. A USB adapter that appears as a generic sound card can also be selected this way.

Android reports the actual media route over USB and follows changes in Android’s media output menu. Automatic mode waits for a Bluetooth route. Some phones report generic device names. Keep volume low while switching as Bluetooth latency and volume may vary. Use the delay slider if needed.

## Synchronization mode

While sharing Windows audio, select Auto sync for continuous correction or Manual sync for fixed delay. You can switch during playback. The last selected mode is remembered. Manual sync saves its own value for each device pair. Move the slider toward the faster side to delay it by up to 500 ms in 10 ms steps. Reset returns the selected mode to zero. Manual sync still uses automatic USB pairing.

## Automatic synchronization

In automatic mode, wait for Measuring to change to Applied delay. The Android receiver reports its audio timestamp or playback head and the laptop compares this to the WASAPI playback position and queue. TwinWire filters outliers and changes the delay gradually. The displayed value is applied compensation, not a measurement of the remaining audible error. If timing reports stop, the last correction stays in effect while Measuring is shown.

A new pair starts from the software estimate. Bluetooth devices and drivers can hide latency or report different parts of the playback chain. If clicks echo, use Test clicks and move the slider toward the device that sounds first. This sets a preferred starting delay in 10 ms increments, and automatic drift compensation continues. Reset saves zero as the starting point. Saved values are local to this PC under %LOCALAPPDATA%\TwinWire, keyed by laptop endpoint and Android output name. Devices with identical Android names share that setting. Close the app and remove the corresponding .trim file to return to the uncalibrated estimate. Manual code pairing uses manual delay only.

## Troubleshooting

- If an app is missing, set its internal output and its output under Settings > System > Sound > Volume mixer to Default. Restart apps that hold onto the old device. Exclusive-mode streams and protected audio may be unavailable.
- Normal shutdown restores the original playback settings. TwinWire saves them under %LOCALAPPDATA%\TwinWire\playback.json for recovery on relaunch after an unexpected exit. If a previous device is unavailable, reconnect it or manually choose a different output in Windows Sound settings.
- Keep USB debugging enabled only on trusted computers. Use one authorized USB phone. Use the matching Android receiver version 0.5 or later. Disable USB debugging when no longer needed.
- After stopping, choosing different devices enables manual mode. In manual mode Android may switch to its speaker if Bluetooth drops. The Windows routing interface is undocumented and may change in later Windows versions.
- The downloadable APK is signed with the project release key. Windows uses an unsigned executable. USB carries unencrypted 48 kHz stereo PCM over ADB reverse with a fresh session code.
- To verify default routing during sharing, run dotnet run --project routecheck. This plays a quiet half-second test tone through the default endpoint and checks for it on the cable and the detected Bluetooth output. Close TwinWire before running the separate --test protocol check.

## Source build

From the source folder with .NET 8 SDK, JDK 21, Gradle 8.13 and Android SDK platform 34 installed, set JAVA_HOME and ANDROID_HOME, then run:

    dotnet publish windows -c Release -o dist/Windows
    gradle -p android assembleDebug
    Copy-Item android/build/outputs/apk/debug/*.apk dist/TwinWire.apk

Run dotnet dist/Windows/TwinWire.dll --test to test the local receiver protocol with synthetic PCM. Add --virtual to send test clicks into VB-Audio CABLE Input and capture its output. Results go to test.txt. Neither test requires Android.

Windows uses NAudio.Core and NAudio.Wasapi 2.2.1 under the MIT license.

For release builds, see [packaging instructions](packaging/BUILD.md).

# TwinWire audio path

```mermaid
flowchart TD
    A[Connect Bluetooth outputs to Windows and Android] --> B[Connect USB and launch TwinWire]
    B --> C[Start Android receiver through ADB reverse]
    C --> D{Bluetooth media route ready?}
    D -->|No| C1[Wait for Android output selection] --> D
    D -->|Yes| E[Save Windows defaults and select VB-CABLE]
    E --> F[WASAPI loopback capture]
    F --> G[48 kHz stereo PCM and adjustable delay]
    G --> H[Laptop Bluetooth output]
    G --> I[USB data cable] --> J[Android AudioTrack] --> K[Phone Bluetooth output]
    J -. Timing feedback .-> L[Auto sync]
    H -. Windows playback position .-> L
    L -. Smooth delay correction .-> G
    M[Manual sync slider] -. Fixed delay .-> G
    E --> N[Stop sharing] --> O[Restore previous Windows playback devices]
```

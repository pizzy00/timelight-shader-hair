# TimeLight Shader Hair 1.0.0 beta

MeitouClient 0.54.0 / Windows x64 / NVIDIA GeForce RTX 5090 / LEAF 0.6.25

## What passed offline

- Stable MeitouClient 0.54.0 Windows x64. The official client ZIP matched the upstream SHA-256. Built with .NET SDK 11.0.101 and Meitou.References 0.54.0.
- The source ZIP builds without warnings or errors and reproduces the player DLL byte for byte.
- TimeLight.ShaderHair.dll is the only assembly in the installation folder. SHA-256 is dd5bc2382f5979df3e92c4bf2afc4e8f07b0c563bffd34e9a8215a415e3aac70.
- Eight Harmony hooks installed against the client in an isolated process. Nine portrait and scalp material checks passed.
- Vulkan shader compilation passed for both character variants, strand, splat, Mix and eight compute stages. The embedded NeDO payload passed its integrity check.
- Both head rigs passed 91 XPBD steps per beard style with jaw movement, outdoor wind and shelter. This checks guide stability and mouth attachment, not all outfits or facial morphs.
- LEAF 0.6.25 was detected offline. Coexist and yield routing passed with simulated hair state.

## Live renderer test

The animation sandbox rendered two idle Picky models at 1920 x 1080 with seed 11. First LEAF alone, then LEAF plus the exact player DLL in Strand mode with XPBD. No campaign save, AI, full show stack or VR session was used. Talking portraits, movement through interiors and performance on other hardware still need in-game testing.

### LEAF alone

```text
LEAF 5s: wearers=1 drivers=1 steps=1539 (+300) paused=1 (+0) held=0 (+0) pushes=7687 tether=0 lift=0 non-finite=0 resets=0 refused=0 dt-clamps=0 faults=0 off=0 bad-body=0 non-finite-out=0 ms/step=0.047 max=0.262 reposes(+600) shape-pads=2 short-shape-hits=2 portrait-pads=0 game=running speed=1 recorded=1540 guard-trips=0 exceptions=0 anomalies=0 other-mod-meshes=0 LEAF on
LEAF hair 5s: live=2 steps=2770 writes=2770 holds=0 wind steps=2770 airflow steps=0 leans=0 airflow max=0 cone caps=0 collider pushes=1992 resets=2 dropped substeps=0 faults=0 non-finite=0 made=2 refused=0 frozen-kept=135 preset=Natural beards=True
LEAF wind 5s: in-game provider set; steps fed 300 (non-zero 300); last push 30.8 units/s^2
LEAF palette: c:0.0 count=95 cloth[30] world=-13.432,507.651,-0.594 finite=yes; F-b: body vertices max |d|=0.13941 mean=0.00438 over 11912 -> FAIL (<= 0.05); cloth vertices (info, posed) max 0.51804 mean 0.11491 over 5170 (first LEAF step, at rest)
```

### LEAF and Shader Hair

```text
LEAF 5s: wearers=1 drivers=1 steps=614 (+301) paused=1 (+0) held=0 (+0) pushes=3054 tether=0 lift=0 non-finite=0 resets=0 refused=0 dt-clamps=0 faults=0 off=0 bad-body=0 non-finite-out=0 ms/step=0.050 max=0.395 reposes(+602) shape-pads=2 short-shape-hits=2 portrait-pads=0 game=running speed=1 recorded=615 guard-trips=0 exceptions=0 anomalies=0 other-mod-meshes=0 LEAF on
LEAF hair 5s: live=2 steps=1526 writes=1526 holds=0 wind steps=1526 airflow steps=0 leans=0 airflow max=0 cone caps=0 collider pushes=1057 resets=2 dropped substeps=0 faults=0 non-finite=0 made=2 refused=0 frozen-kept=135 preset=Natural beards=True
LEAF wind 5s: in-game provider set; steps fed 301 (non-zero 301); last push 29 units/s^2
LEAF palette: c:0.0 count=95 cloth[30] world=-13.432,507.651,-0.594 finite=yes; F-b: body vertices max |d|=0.13941 mean=0.00438 over 11912 -> FAIL (<= 0.05); cloth vertices (info, posed) max 0.51804 mean 0.11491 over 5170 (first LEAF step, at rest)
```

Shader Hair reported 310 drawn frames at sampling, LEAF hair enabled, and an empty error field. No doubled palette refusal appeared.

## Limits and separate diagnostics

LEAF flags a body vertex tolerance check on the coat. Reva's maximum deviation was 0.12296 against its 0.05 threshold with and without Shader Hair. This is separate from the cloth simulation counters. In the five-model capture, LEAF skipped two short hair meshes (Female04 and Female11) and kept their original geometry for its own hair simulation. The capture involved serial screenshot readback and dropped some solver substeps. It is unsuitable as a performance benchmark.

The 14-second silent preview shows a matched comparison, swept-back Waves, and a topknot with a short beard. High collars and some cheek shapes can show fit issues. The camera passes are frame sequences edited for playback.
## Live renderer test

The animation sandbox rendered two idle Picky models at 1920 x 1080 with seed 11. First LEAF alone, then LEAF plus the exact player DLL in Strand mode with XPBD. No campaign save, AI, full show stack or VR session was used. Talking portraits, movement through interiors and performance on other hardware still need in-game testing.

### LEAF alone

```text
LEAF 5s: wearers=1 drivers=1 steps=1539 (+300) paused=1 (+0) held=0 (+0) pushes=7687 tether=0 lift=0 non-finite=0 resets=0 refused=0 dt-clamps=0 faults=0 off=0 bad-body=0 non-finite-out=0 ms/step=0.047 max=0.262 reposes(+600) shape-pads=2 short-shape-hits=2 portrait-pads=0 game=running speed=1 recorded=1540 guard-trips=0 exceptions=0 anomalies=0 other-mod-meshes=0 LEAF on
LEAF hair 5s: live=2 steps=2770 writes=2770 holds=0 wind steps=2770 airflow steps=0 leans=0 airflow max=0 cone caps=0 collider pushes=1992 resets=2 dropped substeps=0 faults=0 non-finite=0 made=2 refused=0 frozen-kept=135 preset=Natural beards=True
LEAF wind 5s: in-game provider set; steps fed 300 (non-zero 300); last push 30.8 units/s^2
LEAF palette: c:0.0 count=95 cloth[30] world=-13.432,507.651,-0.594 finite=yes; F-b: body vertices max |d|=0.13941 mean=0.00438 over 11912 -> FAIL (<= 0.05); cloth vertices (info, posed) max 0.51804 mean 0.11491 over 5170 (first LEAF step, at rest)
```

### LEAF and Shader Hair

```text
LEAF 5s: wearers=1 drivers=1 steps=2414 (+300) paused=1 (+0) held=0 (+0) pushes=12051 tether=0 lift=0 non-finite=0 resets=0 refused=0 dt-clamps=0 faults=0 off=0 bad-body=0 non-finite-out=0 ms/step=0.048 max=0.395 reposes(+600) shape-pads=2 short-shape-hits=2 portrait-pads=0 game=running speed=1 recorded=2415 guard-trips=0 exceptions=0 anomalies=0 other-mod-meshes=0 LEAF on
LEAF hair 5s: live=2 steps=4526 writes=4526 holds=0 wind steps=4526 airflow steps=0 leans=0 airflow max=0 cone caps=0 collider pushes=3352 resets=2 dropped substeps=0 faults=0 non-finite=0 made=2 refused=0 frozen-kept=135 preset=Natural beards=True
LEAF wind 5s: in-game provider set; steps fed 300 (non-zero 300); last push 32.3 units/s^2
LEAF palette: c:0.0 count=95 cloth[30] world=-13.432,507.651,-0.594 finite=yes; F-b: body vertices max |d|=0.13941 mean=0.00438 over 11912 -> FAIL (<= 0.05); cloth vertices (info, posed) max 0.51804 mean 0.11491 over 5170 (first LEAF step, at rest)
```

Shader Hair reported 310 drawn frames at sampling, LEAF hair enabled, and an empty error field. No doubled palette refusal appeared.

## Limits and separate diagnostics

LEAF flags a body vertex tolerance check on the coat. Reva's maximum deviation was 0.12296 against its 0.05 threshold with and without Shader Hair. This is separate from the cloth simulation counters. In the five-model capture, LEAF skipped two short hair meshes (Female04 and Female11) and kept their original geometry for its own hair simulation. The capture involved serial screenshot readback and dropped some solver substeps. It is unsuitable as a performance benchmark.

The 14-second silent preview shows a matched comparison, swept-back Waves, and a topknot with a short beard. High collars and some cheek shapes can show fit issues. The camera passes are frame sequences edited for playback.
Both paired processes exited normally. The same Streamline presentCommon diagnostic occurred once in each headless run. The Picky body vertex maximum was 0.13941 in both runs.

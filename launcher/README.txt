IVlime-1.0 (versão experimental)
======================

A compatibility layer that runs one Xbox Series title on Windows.
No game files are included, and none will be: bring your own copy.

What you need
-------------
- Your own copy of the title (its folder with the .exe).
- Windows 11, 64-bit (Windows 10's Direct3D 12 lacks Shader Model 6.6; the
  program says so and stops), a DirectX 12 graphics card with current drivers.
- 32 GB of RAM (the tested run has 27 GB committed: keep the page file on), an
  SSD for the title's files.
- 12 GB of video memory for the Series X profile at 1440p. Less: choose the
  Series S profile ("1080p class").
- Only for DLSS: NVIDIA's Streamline SDK, downloaded by you from NVIDIA
  (github.com/NVIDIA-RTX/Streamline, a release .zip; its licence does not let
  it be shipped here).

Tested on one PC only: RTX 4070 SUPER 12 GB, Ryzen 7 7800X3D, 32 GB RAM,
Windows 11, 1440p, Series X profile, DLSS Quality.

Start
-----
1. Unpack the .zip anywhere. Keep IVlime-1.0.exe and victory.exe together.
2. Start IVlime-1.0.exe. Windows may warn about an unknown publisher (the
   programs are not signed): "More info" > "Run anyway". You can build both
   programs yourself from the source instead (see the repository's README).
3. Use "Escolher" to select your game folder. The launcher remembers it.
   Use "Criar atalho" to add IVlime-1.0 to the desktop.
   "Pasta do cache" (on the Avançado tab): where the translated shaders and compiled
   pipelines are kept (several GB). The default is on drive C:; choose a
   folder on another drive if C: is short of room. They are made again
   there on the next start.
4. Use the Gráficos tab to select DirectX 12 or Vulkan and set resolution, FPS, textures and DLSS. Press Jogar.
   "FSR do jogo" (experimental): the title's own FidelityFX upscaling, no Streamline needed, for AMD, Intel
   or NVIDIA cards without DLSS; inactive while DLSS is on.
   "Predefinição" (above the tabs): Desempenho, Equilibrado or Qualidade sets the graphics lists for this card
   in one click; any list can still be changed after.
   "Ray tracing": off by default (an estimate of the indirect light takes its place for next to nothing). On
   runs the title's own ray tracing as translated shaders: about 40 ms more a frame, experimental.
   "Luz indireta" "Constante" and "Reflexos estimados" off are the lightest settings of that estimate.
   "Verificar sistema" and "Limpar cache" (Avançado): what this PC has that the game needs; delete the
   translated shaders and compiled pipelines (made again on the next start).
   "Espera por pipelines" (Avançado): how long a frame waits for pipelines still being compiled (default
   100 ms; the layer's own default is 500). Less waiting gives shorter hitches the first time a scene is
   seen, but objects can appear a moment later.
   "Ajustes recomendados" (top right) checks this PC: graphics card and
   its memory, monitor resolution and refresh rate, RAM, processor threads
   and Windows' GPU scheduling. It shows what it found and what it would
   set, and sets it only if you agree. Measured on one PC (RTX 4070 SUPER
   12 GB, 1440p); for other hardware its choices are rules, not tests.
   - First time, and after an update of Foxhound: the title's shaders are
     translated behind a loading screen (2 to 5 minutes).
   - Every time: the pipelines earlier runs asked for are compiled (seconds;
     minutes after an update of Foxhound or of the graphics driver).
   - The first time you reach a scene, its pipelines are compiled while you
     play (short hitches). They are remembered; the next start compiles them
     ahead.
5. While playing, F1 opens the settings. Each one says whether it takes
   effect "at once" or "after restart". "Controls", "Restart the game" and
   "Quit the game" are there too.

Controls
--------
A gamepad works. For keyboard and mouse, "Controls" in the launcher or the F1
menu gives every pad function two keys or mouse buttons and sets mouse look
(on/off, sensitivity, invert). Changes apply at once. Defaults: WASD move,
mouse or IJKL look, Enter or Space = A, Backspace = B, X = X, Y = Y,
Esc = Menu, Tab = View, Q/E = bumpers, right/left mouse button or Z/C =
left/right trigger, F or Shift = left stick press, H or middle button = right
stick press, arrow keys = d-pad.

Settings
--------
Resolution       1080p class = Series S profile (lightest, no DLSS);
                 1440p or 4K = Series X profile.
DLSS             Off / DLAA / Quality / Balanced / Performance. NVIDIA only,
                 needs the Streamline folder.
Frame Generation RTX 40 or later, with DLSS. Experimental.
Display          Fullscreen (borderless) / borderless window / window.
VRAM limit       The most video memory the layer plans with. Auto = what
                 Windows reports for your card.
Texture loading  All detail loaded (12 GB or more) / detail on demand.
Frame rate       The title's own 30 fps / a 60 fps target (experimental).
Process priority Normal / above normal / high.
Further switches One NAME=value a line; see the repository's README.

Where things are
----------------
Settings   %LOCALAPPDATA%\FoxHound-RTX4060\launcher.ini
Logs       %LOCALAPPDATA%\FoxHound-RTX4060\logs   (attach the newest to a bug report)
Caches     %LOCALAPPDATA%\FoxHound-RTX4060\cache   (shaders and pipelines; safe to delete)
Saves      %LOCALAPPDATA%\FoxHound-RTX4060\data
Controls   %LOCALAPPDATA%\FoxHound-RTX4060\controls.txt

Known problems are listed in the release notes and the repository's README.

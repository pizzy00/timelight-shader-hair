# TimeLight Shader Hair [MeitouClient Only]

MeitouClient Only (Requires MeitouClient 0.54.0). Incompatible with stock Kenshi and RE_Kenshi.

TimeLight Shader Hair gives hair and beards their own movement. A ponytail trails a turn, long hair settles when you stop, and outdoor wind eases inside buildings. Moustaches stay on the upper lip as the lower beard moves with the jaw.

Beta / Work in Progress. You may see clipping on unusual head shapes, hats or armour.

[Download 1.0.0 for MeitouClient 0.54.0](https://github.com/pizzy00/timelight-shader-hair/releases/download/v1.0.0/TimeLightShaderHair-1.0.0-Meitou-0.54.0.zip)  |  [Watch the preview](https://github.com/pizzy00/timelight-shader-hair/releases/download/v1.0.0/demo.mp4)

![Shader Hair on the left, original hair on the right](https://github.com/pizzy00/timelight-shader-hair/releases/download/v1.0.0/swipe.gif)

The preview shows Waves with swept-back bangs, then a topknot and a short beard. LEAF stays enabled throughout. Camera passes use individual frames from the 0.54.0 renderer, edited for playback. The clip does not measure frame rate.

## Install

1. Close MeitouClient and move any old KlsShaderHair or TimeLightShaderHair folder out of mods.
2. Extract the player ZIP into Kenshi/mods and enable KlsShaderHair.mod. If you subscribe on Workshop, use only the Workshop copy.
3. Open Settings > Graphics > Characters > TimeLight Shader Hair. Start with Strand, XPBD and Realistic. For lighter rendering, try density 8 and distance 80.

Shader Hair replaces eligible human hairstyles. Some female cuts keep the original mesh. The shader may change the cut or colour. High collars can show through long hair and some beard styles can show gaps along the cheeks.

Tested alongside LEAF 0.6.25 on an RTX 5090 in the MeitouClient 0.54.0 animation sandbox. The test covered active cloth and hair on idle characters. Campaigns, other mod stacks and VR remain untested. See [the full guide](README.txt) for console commands, optional modes and removal.

## Build from source

Use the .NET 11 SDK and restore the pinned Meitou.References 0.54.0 package from NuGet. In this folder run `dotnet build KlsShaderHair.csproj -c Release`. The installable folder is `out/KlsShaderHair`. The project's MeitouPublicized option uses the official reference pack to compile against the renderer. No client binaries are copied.

The .mod header is already in package/. If its metadata changes, regenerate it with `python package/make_mod_file.py`. See README.txt for install, performance, compatibility and removal instructions.

Built with AI-assisted coding and tooling. The GPL-3.0-or-later source is in this folder. The experimental NeDO solver includes components under Apache-2.0. See THIRD_PARTY_NOTICES.md.

Report issues on the MeitouClient Modding Discord at https://discord.gg/uz6HxCxSWx
Include your client version, GPU, other hair mods, the output of shaderhair status and a screenshot or short clip.

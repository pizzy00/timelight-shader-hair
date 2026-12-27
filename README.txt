TimeLight Shader Hair [MeitouClient Only]
1.0.0 beta

MeitouClient Only (Requires MeitouClient 0.54.0). Incompatible with stock Kenshi and RE_Kenshi.

TimeLight Shader Hair gives hair and beards their own movement. A ponytail trails a turn, long hair settles when you stop, and outdoor wind eases inside buildings. Moustaches stay on the upper lip as the lower beard moves with the jaw.

Beta / Work in Progress. You may see clipping on unusual head shapes, hats or armour.

Install or update
-----------------
1. Close MeitouClient. If upgrading, back up and move your old KlsShaderHair or TimeLightShaderHair folder outside mods. Do not merge folders or enable two copies.
2. Extract the KlsShaderHair folder into Kenshi/mods. Check that Kenshi/mods/KlsShaderHair/meitou.json and KlsShaderHair.mod are together.
3. Enable KlsShaderHair.mod in the mod list. The internal name stays the same for existing load orders.
4. Open Settings > Graphics > Characters > TimeLight Shader Hair. Use shaderhair status in the developer console to check the active renderer and last error.

What to try
-----------
Start with Strand, XPBD and Realistic motion. The default density is 14 and max distance is 240. XPBD runs guide physics on the CPU and Vulkan draws the strands. Anime motion adds more sweep and follow-through.

For lower frame times, try density 8 and distance 80. In crowds, try distance 40 and turn off portrait hair or physics beards. These are starting points. No VR performance or stereo compatibility has been verified. Use native hair for VR until both eyes have been tested.

Automatic styling can change the look of individual characters. To preserve existing hair and beard presence, set male bald chance to 0 and facial hair chance to 1. The default values are 0.22 and 0.30. Try swept-back bangs when a fringe hides the eyes.

Optional controls
-----------------
shaderhair motion anime
shaderhair motion realistic
shaderhair bangs sweptback
shaderhair bangs auto
shaderhair finish matte
shaderhair finish natural
shaderhair wind 0
shaderhair wind 0.8
shaderhair density 8
shaderhair dist 80
shaderhair inspect

Experimental options
--------------------
NeDO compute, 3D splats and Siggraph Mix are experimental. Return to the default renderer and solver with shaderhair mode strand and shaderhair solver xpbd. This package does not include a clothing mod. The optional robot eye effect has a separate nyxeyes off command.

LEAF is optional. If both mods animate a LEAF hairstyle, try shaderhair leaf yield to give those characters to LEAF. Use shaderhair leaf coexist to return to the default. Tested alongside LEAF 0.6.25 on an RTX 5090 in the MeitouClient 0.54.0 animation sandbox. The test covered active cloth and hair on idle characters. Campaigns, other mod stacks and VR remain untested.

Shader Hair replaces eligible human hairstyles. Some female cuts keep the original mesh. The shader may change the cut or colour. High collars can show through long hair and some beard styles can show gaps along the cheeks.

Disable or remove
-----------------
Use shaderhair off for a quick comparison. To skip every patch at startup, create an empty file named off in the mod folder before launch. To uninstall, disable KlsShaderHair.mod and remove only the KlsShaderHair folder with the game closed.

Built with AI-assisted coding and tooling. The GPL-3.0-or-later source is included in TimeLightShaderHair-source.zip. The experimental NeDO solver includes components under Apache-2.0. See THIRD_PARTY_NOTICES.md.

Report issues on the MeitouClient Modding Discord at https://discord.gg/uz6HxCxSWx
Include your client version, GPU, other hair mods, the output of shaderhair status and a screenshot or short clip.

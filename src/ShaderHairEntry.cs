using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Game.Rendering.Characters;
using Meitou.Game.Rendering.Frame;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Sky;
using Meitou.Modding;

namespace KlsShaderHair;

public sealed class ShaderHairEntry : IMod
{
	public void Initialize(ModContext context)
	{
		Log.Bind(context);
		try
		{
			if (!string.IsNullOrEmpty((context != null) ? context.Folder : null) && File.Exists(Path.Combine(context.Folder, "off")))
			{
				Log.Info($"TimeLight Shader Hair {ShaderHairRuntime.Version} is OFF ('off' file): 0 patches");
				return;
			}
		}
		catch
		{
		}
		try
		{
			ShaderHairOptions.Start(context);
		}
		catch (Exception ex)
		{
			Log.Error("ShaderHairOptions.Start failed: " + ex.Message);
		}
		Harmony h = ((context != null) ? context.Harmony : null);
		if (h == null)
		{
			Log.Error("ModContext.Harmony is null");
			return;
		}
		if (!string.IsNullOrEmpty(context.Id))
		{
			try
			{
				h.UnpatchAll(context.Id);
			}
			catch
			{
			}
		}
		if (!ShaderHairRuntime.BindInternalAccessors())
		{
			Log.Error("Internal renderer bind failed: " + ShaderHairRuntime.LastError);
			return;
		}
		int ok = 0;
		int failed = 0;
		try
		{
			Commands.Register(context);
		}
		catch (Exception ex)
		{
			Log.Error("AddConsoleCommand failed: " + ex.Message);
		}
		Try("CharacterRenderer.PoseLive (hide legacy hair cards when shader hair active)", delegate
		{
			MethodInfo methodInfo = FindMethod(typeof(CharacterRenderer), "PoseLive", new[] { typeof(System.Numerics.Vector3), typeof(int), typeof(int) }) ?? throw new MissingMethodException("CharacterRenderer.PoseLive");
			h.Patch((MethodBase)methodInfo, (HarmonyMethod)null, new HarmonyMethod(typeof(ShaderHairRuntime), "PoseLivePostfix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null);
		});
		Try("CharacterRenderer.RecordDraws (capture main scene eye-relative ViewConstants)", delegate
		{
			MethodInfo methodInfo = FindMethod(typeof(CharacterRenderer), "RecordDraws", null) ?? throw new MissingMethodException("CharacterRenderer.RecordDraws");
			h.Patch((MethodBase)methodInfo, new HarmonyMethod(typeof(ShaderHairRuntime), "RecordDrawsPrefix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		});
		Try("SceneHost.Open (track active 3-target SceneTargets for main-scene hair pass)", delegate
		{
			MethodInfo methodInfo = FindMethod(typeof(SceneHost), "Open", new Type[4] { typeof(int), typeof(PassTargets), typeof(ClearColour?), typeof(bool) }) ?? throw new MissingMethodException("SceneHost.Open");
			h.Patch((MethodBase)methodInfo, (HarmonyMethod)null, new HarmonyMethod(typeof(ShaderHairRuntime), "SceneHostOpenPostfix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null);
		});
		Try("WorldWeather.Update (sample world wind)", delegate
		{
			// Stable 0.32 adds a SkyClock overload that delegates to this one.
			// Patch the shared implementation once on both 0.27 and 0.32+.
			MethodInfo update = FindMethod(typeof(WorldWeather), "Update",
				new[] { typeof(System.Numerics.Vector3), typeof(double), typeof(float), typeof(bool) })
				?? FindMethod(typeof(WorldWeather), "Update",
				new[] { typeof(System.Numerics.Vector3), typeof(double), typeof(float) })
				?? throw new MissingMethodException("WorldWeather.Update(Vector3,double,float,bool)");
			h.Patch(update, postfix: new HarmonyMethod(typeof(ShaderHairRuntime), nameof(ShaderHairRuntime.WeatherPostfix)));
		});
		Try("WorldFrame.DrawSceneCharacters (draw Vulkan GPU strands into main 3-target SceneTargets before TraceSun & GI)", delegate
		{
			MethodInfo methodInfo = FindMethod(typeof(WorldFrame), "DrawSceneCharacters", null) ?? throw new MissingMethodException("WorldFrame.DrawSceneCharacters");
			h.Patch((MethodBase)methodInfo, (HarmonyMethod)null, new HarmonyMethod(typeof(ShaderHairRuntime), "DrawSceneCharactersPostfix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null);
		});
		Try("CharacterRenderer.PrepareSeeThroughPipeline (seethrough fallback when main pass skipped)", delegate
		{
			MethodInfo methodInfo = FindMethod(typeof(CharacterRenderer), "PrepareSeeThroughPipeline", new[] { typeof(PassTargets) }) ?? throw new MissingMethodException("CharacterRenderer.PrepareSeeThroughPipeline");
			h.Patch((MethodBase)methodInfo, (HarmonyMethod)null, new HarmonyMethod(typeof(ShaderHairRuntime), "PrepareSeeThroughPostfix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null);
		});
		Try("CharacterRenderer.DrawPortraitHdr", delegate
		{
			MethodInfo methodInfo = FindMethod(typeof(CharacterRenderer), "DrawPortraitHdr", null) ?? throw new MissingMethodException("CharacterRenderer.DrawPortraitHdr");
			h.Patch((MethodBase)methodInfo, new HarmonyMethod(typeof(ShaderHairRuntime), "DrawPortraitHdrPrefix", (Type[])null), new HarmonyMethod(typeof(ShaderHairRuntime), "DrawPortraitHdrPostfix", (Type[])null), (HarmonyMethod)null, new HarmonyMethod(typeof(ShaderHairRuntime), "DrawPortraitHdrFinalizer", (Type[])null));
		});
		Try("CharacterShaders.FragmentBody (Nyx mood-reactive HDR LED robot eyes shader hook)", delegate
		{
			MethodInfo methodInfo = FindMethod(typeof(CharacterShaders), "FragmentBody", new Type[1] { typeof(bool) }) ?? throw new MissingMethodException("CharacterShaders.FragmentBody(bool)");
			h.Patch((MethodBase)methodInfo, (HarmonyMethod)null, new HarmonyMethod(typeof(NyxEyesShaderHook), "FragmentBodyPostfix", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null);
		});
		Log.Info($"TimeLight Shader Hair {ShaderHairRuntime.Version} ready: {ok} patches, {failed} failed; command: shaderhair");
		void Try(string what, Action patch)
		{
			try
			{
				patch();
				ok++;
			}
			catch (Exception ex)
			{
				failed++;
				Log.Error("patch " + what + " failed: " + ex.GetType().Name + ": " + ex.Message);
			}
		}
	}

	private static MethodInfo FindMethod(Type type, string name, Type[] preferredArgs)
	{
		if (type == null || string.IsNullOrEmpty(name))
		{
			return null;
		}
		if (preferredArgs != null)
		{
			MethodInfo exact = AccessTools.Method(type, name, preferredArgs);
			if (exact != null)
			{
				return exact;
			}
		}
		MethodInfo[] candidates = type
			.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
			.Where(m => m.Name == name)
			.ToArray();
		if (candidates.Length == 0)
		{
			candidates = type
				.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
				.Where(m => m.Name == name)
				.ToArray();
		}
		if (preferredArgs != null && preferredArgs.Length > 0)
		{
			MethodInfo[] prefixMatches = candidates.Where(m =>
			{
				ParameterInfo[] ps = m.GetParameters();
				if (ps.Length < preferredArgs.Length)
				{
					return false;
				}
				for (int i = 0; i < preferredArgs.Length; i++)
				{
					if (ps[i].ParameterType != preferredArgs[i])
					{
						return false;
					}
				}
				return true;
			}).OrderBy(m => m.GetParameters().Length).ToArray();
			if (prefixMatches.Length == 1 || (prefixMatches.Length > 1 && prefixMatches[0].GetParameters().Length < prefixMatches[1].GetParameters().Length))
			{
				return prefixMatches[0];
			}
		}
		if (candidates.Length == 1)
		{
			return candidates[0];
		}
		return null;
	}
}

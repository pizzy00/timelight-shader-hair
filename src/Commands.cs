using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Meitou.Modding;

namespace KlsShaderHair;

internal static class Commands
{
	public static void Register(ModContext context)
	{
		if (context == null)
		{
			return;
		}
		context.AddConsoleCommand(
			"shaderhair",
			"shaderhair [status|previewwhite <on|off>|on|off|portrait <on|off>|beards <on|off>|male <on|off>|leaf <coexist|yield>|beardstyle <auto|sensei|full|short|goatee>|mode <strand|splat|mix>|solver <xpbd|nedo>|nedoiters <1..16>|nedodiag|style <auto|waves|queen|pony|halfup|hime|twin|wolf|bob|anime|lowpony|topknot|malebuzz|maleshort|malemedium|balding|receding>|baldrate <0..0.6>|beardrate <0..1.0>|bangs <auto|parted|sideswept|sweptback|wispy|off|on>|finish <natural|matte|wasteland|silky|glossy>|roughness <0.15..1>|beardshine <0..1.5>|beardstiff <0.3..2.5>|dist <40..450>|margin <1.0..4.0>|density <8..80>|length <0.5..1.6>|volume <0.3..2>|width <0.004..0.10>|motion <realistic|anime>|sway <0..2>|stiffness <0.3..3>|wind <0..3>|shine <0..2.5>|hidelegacy <on|off>|inspect]",
			$"TimeLight Shader Hair {ShaderHairRuntime.Version}: Zero-mesh Vulkan GLSL GPU strand, beard & animated 3DGS hair with native kenshiLight, Marschner shading, and NeDO GPU solver.",
			ctx => Run(ctx.Arguments).Text);
		context.AddConsoleCommand(
			"nyxeyes",
			"nyxeyes [status|on|off|auto|mood <calm|angry|excited|joking|grim|afraid|sad|tired> [secs] [talk]|color <r> <g> <b> [secs]]",
			"Nyx Dynamic Mood-Reactive HDR LED Robot Eyes: reacts automatically to combat/damage/pace and live dialogue mood.",
			ctx => RunNyxEyes(ctx.Arguments).Text);
	}

	private static bool IsOn(string v)
	{
		if (!(v == "1") && !v.Equals("on", StringComparison.OrdinalIgnoreCase))
		{
			return v.Equals("true", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static (bool Ok, string Text) Run(IReadOnlyList<string> args)
	{
		try
		{
			if (args == null || args.Count == 0 || args[0].Equals("status", StringComparison.OrdinalIgnoreCase))
			{
				return (Ok: true, Text: ShaderHairRuntime.StatusJson());
			}
			string text = args[0].ToLowerInvariant();
			switch (text)
			{
			case "on":
				ShaderHairRuntime.On = true;
				return (Ok: true, Text: "shaderhair ON");
			case "off":
				ShaderHairRuntime.On = false;
				return (Ok: true, Text: "shaderhair OFF");
			case "portrait":
				if (args.Count > 1)
				{
					ShaderHairRuntime.PortraitHairOn = IsOn(args[1]);
				}
				return (Ok: true, Text: "shaderhair portrait=" + ShaderHairRuntime.PortraitHairOn);
			case "beards":
				if (args.Count > 1)
				{
					ShaderHairRuntime.BeardsOn = IsOn(args[1]);
					ShaderHairRuntime.ForceRegroomAll();
				}
				return (Ok: true, Text: "shaderhair beards=" + ShaderHairRuntime.BeardsOn);
			case "male":
				if (args.Count > 1)
				{
					ShaderHairRuntime.MaleHairOn = IsOn(args[1]);
					ShaderHairRuntime.ForceRegroomAll();
				}
				return (Ok: true, Text: "shaderhair male=" + ShaderHairRuntime.MaleHairOn);
			case "leaf":
			{
				if (args.Count < 2)
				{
					return (Ok: false, Text: "usage: shaderhair leaf <coexist|yield>");
				}
				string lm = args[1].ToLowerInvariant();
				if (lm != "coexist" && lm != "yield")
				{
					return (Ok: false, Text: "usage: shaderhair leaf <coexist|yield>");
				}
				ShaderHairRuntime.LeafMode = lm;
				ShaderHairRuntime.ForceRegroomAll();
				return (Ok: true, Text: "shaderhair leaf_mode=" + ShaderHairRuntime.LeafMode);
			}
			case "beardstyle":
			{
				if (args.Count < 2)
				{
					return (Ok: false, Text: "usage: shaderhair beardstyle <auto|sensei|full|short|goatee>");
				}
				string bs = args[1].ToLowerInvariant();
				ShaderHairRuntime.BeardStyleOverride = bs switch
				{
					"sensei" or "eldersensei" => ShaderBeardStyle.ElderSensei,
					"full" or "fulllong" => ShaderBeardStyle.FullLong,
					"short" or "shortfull" => ShaderBeardStyle.ShortFull,
					"goatee" => ShaderBeardStyle.Goatee,
					_ => ShaderBeardStyle.Auto,
				};
				ShaderHairRuntime.ForceRegroomAll();
				return (Ok: true, Text: "shaderhair beardstyle=" + ShaderHairRuntime.BeardStyleOverride.ToString().ToLowerInvariant());
			}
			case "mode":
			{
				if (args.Count < 2)
				{
					return (Ok: false, Text: "usage: shaderhair mode <strand|splat|mix>");
				}
				string text2 = args[1].ToLowerInvariant();
				if (text2 != "strand" && text2 != "splat" && text2 != "mix" && text2 != "siggraph" && text2 != "siggraphmix")
				{
					return (Ok: false, Text: "usage: shaderhair mode <strand|splat|mix>");
				}
				if (ShaderHairRuntime.NormalizeMode(text2) == "mix" && ShaderHairRuntime.MixError.Length != 0)
					return (false, ShaderHairRuntime.MixError);
				ShaderHairRuntime.RenderMode = ShaderHairRuntime.NormalizeMode(text2);
				return (Ok: true, Text: $"shaderhair mode={ShaderHairRuntime.RenderMode} (splat_ready={ShaderHairRuntime.SplatProgramReady})");
			}
			case "solver":
			{
				if (args.Count < 2)
				{
					return (Ok: false, Text: "usage: shaderhair solver <xpbd|nedo>");
				}
				string sv = args[1].ToLowerInvariant();
				if (sv != "xpbd" && sv != "nedo")
				{
					return (Ok: false, Text: "usage: shaderhair solver <xpbd|nedo>");
				}
				ShaderHairRuntime.SolverMode = sv;
				ShaderHairRuntime.ForceRegroomAll();
				return (Ok: true, Text: $"shaderhair solver={ShaderHairRuntime.SolverMode} (nedo_ready={NedoHairSolver.Ready})");
			}
			case "nedoiters":
			{
				if (args.Count < 2 || !int.TryParse(args[1], out int ni))
				{
					return (Ok: false, Text: "usage: shaderhair nedoiters <1..16>");
				}
				ShaderHairRuntime.NedoIterations = Math.Clamp(ni, 1, 16);
				return (Ok: true, Text: $"shaderhair nedoiters={ShaderHairRuntime.NedoIterations}");
			}
			case "nedodiag":
				NedoHairSolver.RequestDiag = true;
				return (Ok: true, Text: string.IsNullOrEmpty(NedoHairSolver.LastDiag) ? "nedodiag armed (run again next frame)" : NedoHairSolver.LastDiag);
			case "style":
				if (args.Count < 2)
				{
					return (Ok: false, Text: "usage: shaderhair style <auto|waves|queen|pony|halfup|hime|twin|wolf|bob|anime|lowpony|topknot|malebuzz|maleshort|malemedium|balding|receding>");
				}
				ShaderHairRuntime.StyleOverride = args[1].ToLowerInvariant();
				ShaderHairRuntime.ForceRegroomAll();
				return (Ok: true, Text: "shaderhair style=" + ShaderHairRuntime.StyleOverride);
			case "previewwhite":
				if (args.Count != 2 || (args[1] != "on" && args[1] != "off"))
					return (Ok: false, Text: "usage: shaderhair previewwhite <on|off>");
				ShaderHairRuntime.PreviewWhite = args[1] == "on";
				ShaderHairRuntime.InvalidateAssetMeta();
				return (Ok: true, Text: "shaderhair previewwhite=" + ShaderHairRuntime.PreviewWhite);
			case "baldrate":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var vBald))
				{
					return (Ok: false, Text: "usage: shaderhair baldrate <0..0.6>");
				}
				ShaderHairRuntime.BaldChance = Math.Clamp(vBald, 0f, 0.60f);
				ShaderHairRuntime.InvalidateAssetMeta();
				return (Ok: true, Text: "shaderhair baldrate=" + ShaderHairRuntime.BaldChance.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "beardrate":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var vBeard))
				{
					return (Ok: false, Text: "usage: shaderhair beardrate <0..1.0>");
				}
				ShaderHairRuntime.BeardChance = Math.Clamp(vBeard, 0f, 1.0f);
				ShaderHairRuntime.InvalidateAssetMeta();
				return (Ok: true, Text: "shaderhair beardrate=" + ShaderHairRuntime.BeardChance.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "density":
			{
				if (args.Count < 2 || !int.TryParse(args[1], out var result2))
				{
					return (Ok: false, Text: "usage: shaderhair density <8..80>");
				}
				ShaderHairRuntime.ChildrenPerGuide = Math.Clamp(result2, 8, 80);
				return (Ok: true, Text: $"shaderhair density={ShaderHairRuntime.ChildrenPerGuide} ({320 * ShaderHairRuntime.ChildrenPerGuide} strands/char)");
			}
			case "length":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v2))
				{
					return (Ok: false, Text: "usage: shaderhair length <0.5..1.6>");
				}
				ShaderHairRuntime.LengthMul = Math.Clamp(v2, 0.5f, 1.6f);
				ShaderHairRuntime.ForceRegroomAll();
				return (Ok: true, Text: "shaderhair length=" + ShaderHairRuntime.LengthMul.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "volume":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var vVol))
				{
					return (Ok: false, Text: "usage: shaderhair volume <0.3..2.0>");
				}
				ShaderHairRuntime.VolumeMul = Math.Clamp(vVol, 0.3f, 2.0f);
				ShaderHairRuntime.ForceRegroomAll();
				return (Ok: true, Text: "shaderhair volume=" + ShaderHairRuntime.VolumeMul.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "width":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v3))
				{
					return (Ok: false, Text: "usage: shaderhair width <0.004..0.10>");
				}
				ShaderHairRuntime.StrandWidth = Math.Clamp(v3, 0.004f, 0.1f);
				return (Ok: true, Text: "shaderhair width=" + ShaderHairRuntime.StrandWidth.ToString("0.000", CultureInfo.InvariantCulture));
			}
			case "motion":
			{
				string preset = args.Count == 2 ? args[1].ToLowerInvariant() : "";
				if (preset != "realistic" && preset != "anime")
					return (false, "usage: shaderhair motion <realistic|anime>");
				ShaderHairRuntime.AnimeMotion = preset == "anime";
				return (true, "shaderhair motion=" + preset + " (XPBD)");
			}
			case "sway":
			{
				if (args.Count != 2 || !TryFloat(args[1], out var sway) || !float.IsFinite(sway))
					return (false, "usage: shaderhair sway <0..2>");
				ShaderHairRuntime.Sway = Math.Clamp(sway, 0f, 2f);
				return (true, "shaderhair sway=" + ShaderHairRuntime.Sway.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "wind":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v))
				{
					return (Ok: false, Text: "usage: shaderhair wind <0..3>");
				}
				ShaderHairRuntime.WindStrength = Math.Clamp(v, 0f, 3f);
				return (Ok: true, Text: "shaderhair wind=" + ShaderHairRuntime.WindStrength.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "shine":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v4))
				{
					return (Ok: false, Text: "usage: shaderhair shine <0..2.5>");
				}
				ShaderHairRuntime.SpecIntensity = Math.Clamp(v4, 0f, 2.5f);
				return (Ok: true, Text: "shaderhair shine=" + ShaderHairRuntime.SpecIntensity.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "finish":
			{
				if (args.Count < 2)
				{
					return (Ok: false, Text: "usage: shaderhair finish <natural|matte|wasteland|silky|glossy>");
				}
				string chosen = ShaderHairRuntime.ApplyFinishPreset(args[1]);
				return (Ok: true, Text: $"shaderhair finish={chosen} (shine={ShaderHairRuntime.SpecIntensity:0.00}, rough={ShaderHairRuntime.HairRoughness:0.00}, beardshine={ShaderHairRuntime.BeardShineMul:0.00})");
			}
			case "roughness":
			case "rough":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v5))
				{
					return (Ok: false, Text: "usage: shaderhair roughness <0.15..1.0>");
				}
				ShaderHairRuntime.HairRoughness = Math.Clamp(v5, 0.15f, 1.0f);
				return (Ok: true, Text: "shaderhair roughness=" + ShaderHairRuntime.HairRoughness.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "beardshine":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v6))
				{
					return (Ok: false, Text: "usage: shaderhair beardshine <0..1.5>");
				}
				ShaderHairRuntime.BeardShineMul = Math.Clamp(v6, 0f, 1.5f);
				return (Ok: true, Text: "shaderhair beardshine=" + ShaderHairRuntime.BeardShineMul.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "beardstiff":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v7))
				{
					return (Ok: false, Text: "usage: shaderhair beardstiff <0.3..2.5>");
				}
				ShaderHairRuntime.BeardStiffnessMul = Math.Clamp(v7, 0.3f, 2.5f);
				return (Ok: true, Text: "shaderhair beardstiff=" + ShaderHairRuntime.BeardStiffnessMul.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "stiff":
			case "stiffness":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var vStiff))
				{
					return (Ok: false, Text: "usage: shaderhair stiffness <0.3..3.0>");
				}
				ShaderHairRuntime.HairStiffnessMul = Math.Clamp(vStiff, 0.3f, 3.0f);
				return (Ok: true, Text: "shaderhair stiffness=" + ShaderHairRuntime.HairStiffnessMul.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "dist":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var v8))
				{
					return (Ok: false, Text: "usage: shaderhair dist <40..450>");
				}
				ShaderHairRuntime.MaxDistance = Math.Clamp(v8, 40f, 450f);
				return (Ok: true, Text: "shaderhair dist=" + ShaderHairRuntime.MaxDistance.ToString("0", CultureInfo.InvariantCulture));
			}
			case "margin":
			{
				if (args.Count < 2 || !TryFloat(args[1], out var vm))
				{
					return (Ok: false, Text: "usage: shaderhair margin <1.0..4.0>");
				}
				ShaderHairRuntime.FrustumMargin = Math.Clamp(vm, 1.0f, 4.0f);
				return (Ok: true, Text: "shaderhair margin=" + ShaderHairRuntime.FrustumMargin.ToString("0.00", CultureInfo.InvariantCulture));
			}
			case "bangs":
				if (args.Count > 1)
				{
					string text3 = args[1].ToLowerInvariant();
					switch (text3)
					{
					case "off":
					case "0":
					case "false":
						ShaderHairRuntime.ShowBangs = false;
						ShaderHairRuntime.BangOverride = ShaderBangStyle.Off;
						break;
					case "on":
					case "1":
					case "true":
						ShaderHairRuntime.ShowBangs = true;
						ShaderHairRuntime.BangOverride = ShaderBangStyle.Auto;
						break;
					default:
					{
						ShaderHairRuntime.ShowBangs = true;
						ShaderBangStyle bangOverride;
						switch (text3)
						{
						case "parted":
						case "curtain":
							bangOverride = ShaderBangStyle.Parted;
							break;
						case "sideswept":
						case "side":
							bangOverride = ShaderBangStyle.SideSwept;
							break;
						case "sweptback":
						case "back":
							bangOverride = ShaderBangStyle.SweptBack;
							break;
						case "wispy":
							bangOverride = ShaderBangStyle.Wispy;
							break;
						default:
							bangOverride = ShaderBangStyle.Auto;
							break;
						}
						ShaderHairRuntime.BangOverride = bangOverride;
						break;
					}
					}
					ShaderHairRuntime.ForceRegroomAll();
				}
				return (Ok: true, Text: $"shaderhair bangs={ShaderHairRuntime.ShowBangs} ({ShaderHairRuntime.BangOverride})");
			case "hidelegacy":
				if (args.Count > 1)
				{
					ShaderHairRuntime.HideLegacyHair = IsOn(args[1]);
				}
				return (Ok: true, Text: "shaderhair hidelegacy=" + ShaderHairRuntime.HideLegacyHair);
			case "debug":
			{
				if (args.Count > 1 && int.TryParse(args[1], out var result))
				{
					ShaderHairRuntime.DebugMode = Math.Clamp(result, 0, 11);
				}
				return (Ok: true, Text: "shaderhair debug=" + ShaderHairRuntime.DebugMode);
			}
			case "guides":
				return args.Count >= 2 ? (true, ShaderHairRuntime.GuideSnapshot(string.Join(" ", System.Linq.Enumerable.Skip(args, 1)))) : (false, "shaderhair guides <name>");
			case "inspect":
				return (Ok: true, Text: ShaderHairRuntime.InspectJson());
			default:
				return (Ok: false, Text: "unknown shaderhair verb: " + text);
			}
		}
		catch (Exception ex)
		{
			return (Ok: false, Text: "shaderhair failed: " + ex.Message);
		}
	}

	public static (bool Ok, string Text) RunNyxEyes(IReadOnlyList<string> args)
	{
		try
		{
			if (args == null || args.Count == 0 || args[0].Equals("status", StringComparison.OrdinalIgnoreCase))
			{
				return (Ok: true, Text: ShaderHairRuntime.NyxEyesStatusJson());
			}
			string text = args[0].ToLowerInvariant();
			switch (text)
			{
			case "on":
				ShaderHairRuntime.NyxEyesOn = true;
				return (Ok: true, Text: "nyxeyes ON");
			case "off":
				ShaderHairRuntime.NyxEyesOn = false;
				return (Ok: true, Text: "nyxeyes OFF");
			case "auto":
				ShaderHairRuntime.ClearNyxOverride();
				return (Ok: true, Text: "nyxeyes auto");
			case "mood":
			{
				if (args.Count < 2)
				{
					return (Ok: false, Text: "usage: nyxeyes mood <calm|angry|excited|joking|grim|afraid|sad|tired> [secs] [talk]");
				}
				double num2 = 8.0;
				if (args.Count >= 3 && TryFloat(args[2], out var v5))
				{
					num2 = v5;
				}
				bool flag = args.Count >= 4 && args[3].Equals("talk", StringComparison.OrdinalIgnoreCase);
				ShaderHairRuntime.SetNyxMood(args[1], num2, flag);
				return (Ok: true, Text: $"nyxeyes mood={args[1].ToLowerInvariant()} secs={num2:0.0} talk={flag}");
			}
			case "color":
			{
				if (args.Count < 4 || !TryFloat(args[1], out var v) || !TryFloat(args[2], out var v2) || !TryFloat(args[3], out var v3))
				{
					return (Ok: false, Text: "usage: nyxeyes color <r> <g> <b> [secs]");
				}
				double num = 15.0;
				if (args.Count >= 5 && TryFloat(args[4], out var v4))
				{
					num = v4;
				}
				ShaderHairRuntime.SetNyxCustomColor(new Vector3(v, v2, v3), num);
				return (Ok: true, Text: $"nyxeyes color=({v:0.00},{v2:0.00},{v3:0.00}) secs={num:0.0}");
			}
			default:
				return (Ok: false, Text: "unknown nyxeyes verb: " + text);
			}
		}
		catch (Exception ex)
		{
			return (Ok: false, Text: "nyxeyes failed: " + ex.Message);
		}
	}

	private static bool TryFloat(string s, out float v)
	{
		if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
		{
			return float.IsFinite(v);
		}
		return false;
	}
}

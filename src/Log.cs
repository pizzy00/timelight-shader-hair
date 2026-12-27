using System;
using Meitou.Modding;

namespace KlsShaderHair;

internal static class Log
{
	private static string _tag = "kls-shader-hair";
	private static Action<string> _log;
	private static Action<string> _logError;

	public static void Bind(string id)
	{
		if (!string.IsNullOrEmpty(id))
		{
			_tag = id;
		}
	}

	public static void Bind(ModContext context)
	{
		if (context == null)
		{
			return;
		}
		Bind(context.Id);
		_log = context.Log;
		_logError = context.LogError;
	}

	public static void Info(string msg)
	{
		Action<string> log = _log;
		if (log != null)
		{
			log(msg);
		}
		else
		{
			Console.WriteLine("[" + _tag + "] " + msg);
		}
	}

	public static void Error(string msg)
	{
		Action<string> logErr = _logError;
		if (logErr != null)
		{
			logErr(msg);
		}
		else
		{
			Console.Error.WriteLine("[" + _tag + "] ERROR: " + msg);
		}
	}
}

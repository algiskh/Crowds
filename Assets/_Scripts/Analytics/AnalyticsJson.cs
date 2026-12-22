using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Flat event parameters → JSON object / invariant text for the service adapters (AppMetrica takes event params as a
/// JSON string, AppsFlyer as string values). Values: string / bool / enum / any number; NaN and infinity become null.
/// </summary>
public static class AnalyticsJson
{
	[ThreadStatic] private static StringBuilder _sb;

	/// <summary>{"key":value,…}; null when there are no parameters.</summary>
	public static string Serialize(IReadOnlyDictionary<string, object> parameters)
	{
		if (parameters == null || parameters.Count == 0)
			return null;
		var sb = _sb ??= new StringBuilder(256);
		sb.Clear().Append('{');
		bool first = true;
		foreach (var p in parameters)
		{
			if (string.IsNullOrEmpty(p.Key))
				continue;
			if (!first)
				sb.Append(',');
			first = false;
			AppendString(sb, p.Key);
			sb.Append(':');
			AppendValue(sb, p.Value);
		}
		return sb.Append('}').ToString();
	}

	/// <summary>One value as invariant text ("" for null).</summary>
	public static string ToText(object value) => value switch
	{
		null => string.Empty,
		string s => s,
		bool b => b ? "true" : "false",
		Enum e => e.ToString(),
		IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
		_ => value.ToString(),
	};

	private static void AppendValue(StringBuilder sb, object value)
	{
		switch (value)
		{
			case null:
				sb.Append("null");
				break;
			case string s:
				AppendString(sb, s);
				break;
			case bool b:
				sb.Append(b ? "true" : "false");
				break;
			case Enum e:
				AppendString(sb, e.ToString());
				break;
			case float f:
				AppendDouble(sb, f);
				break;
			case double d:
				AppendDouble(sb, d);
				break;
			case IFormattable n when IsInteger(value) || value is decimal:
				sb.Append(n.ToString(null, CultureInfo.InvariantCulture));
				break;
			default:
				AppendString(sb, ToText(value));
				break;
		}
	}

	private static bool IsInteger(object value) =>
		value is int or long or short or byte or sbyte or uint or ulong or ushort;

	private static void AppendDouble(StringBuilder sb, double d)
	{
		if (double.IsNaN(d) || double.IsInfinity(d))
			sb.Append("null");
		else
			sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
	}

	private static void AppendString(StringBuilder sb, string s)
	{
		sb.Append('"');
		foreach (char c in s)
		{
			switch (c)
			{
				case '"': sb.Append("\\\""); break;
				case '\\': sb.Append("\\\\"); break;
				case '\n': sb.Append("\\n"); break;
				case '\r': sb.Append("\\r"); break;
				case '\t': sb.Append("\\t"); break;
				default:
					if (c < ' ')
						sb.Append("\\u").Append(((int)c).ToString("x4"));
					else
						sb.Append(c);
					break;
			}
		}
		sb.Append('"');
	}
}

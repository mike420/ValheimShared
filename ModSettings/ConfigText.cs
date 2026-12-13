using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace MagicMike.ModSettings;

// Translated text for the panel. The config files stay in English (their sections and keys are what the values are
// saved under); only what the panel shows is translated.
//
// A mod's settings are looked up in the game's translations, which each mod fills from its own language files:
//   cfg_<mod>_section_<section>             a section's name
//   cfg_<mod>_<section>_<key>               a setting's name
//   cfg_<mod>_<section>_<key>_desc          its description
//   cfg_<mod>_<section>_<key>_opt_<value>   one of its dropdown choices
// <mod> is the plugin GUID without "MagicMike.", and every part is lower case with anything not a letter or digit
// turned into "_" (Shared/Tools/Update-ConfigTranslations.ps1 writes them from a mod's .cfg). The panel's own text,
// and its own settings (mod "modsettings"), come from Shared/Translations/<Language>/ModSettings.json, compiled into every mod.
// Anything with no translation shows the English text from the code.
internal static class ConfigText
{
	private static readonly Regex s_notWord = new Regex("[^a-z0-9]+");

	private static readonly Dictionary<string, Dictionary<string, string>> s_own = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

	public static string Slug(string text)
	{
		return s_notWord.Replace((text ?? "").ToLowerInvariant(), "_").Trim('_');
	}

	public static string ModId(string guid)
	{
		return Slug(guid.StartsWith(ModSettings.GuidPrefix, StringComparison.OrdinalIgnoreCase) ? guid.Substring(ModSettings.GuidPrefix.Length) : guid);
	}

	public static string SectionKey(string mod, string section)
	{
		return "cfg_" + mod + "_section_" + Slug(section);
	}

	public static string SettingKey(string mod, string section, string key)
	{
		return "cfg_" + mod + "_" + Slug(section) + "_" + Slug(key);
	}

	public static string Get(string key, string english)
	{
		Localization localization = Localization.instance;
		if (localization == null)
		{
			return english;
		}
		if (Own(localization.GetSelectedLanguage()).TryGetValue(key, out string own) || Own("English").TryGetValue(key, out own))
		{
			return own;
		}
		string text = localization.Localize("$" + key);
		return string.IsNullOrEmpty(text) || text == "[" + key + "]" ? english : text;
	}

	// Panel text with blanks to fill, e.g. "Press {0} or Esc to close"
	public static string Format(string key, string english, params object[] args)
	{
		try
		{
			return string.Format(Get(key, english), args);
		}
		catch (FormatException)
		{
			return string.Format(english, args);
		}
	}

	// The panel's own words: Shared/Translations/<Language>/ModSettings.json, embedded in every mod as
	// modsettings/<Language>/ModSettings.json and read from whichever mod runs the panel
	private static Dictionary<string, string> Own(string language)
	{
		if (string.IsNullOrEmpty(language))
		{
			return new Dictionary<string, string>();
		}
		if (!s_own.TryGetValue(language, out Dictionary<string, string> words))
		{
			words = new Dictionary<string, string>();
			try
			{
				Assembly assembly = typeof(ConfigText).Assembly;
				// MSBuild may write the folder separator either way round
				string name = assembly.GetManifestResourceNames().FirstOrDefault(n =>
				{
					string[] parts = n.Split('/', '\\');
					return parts.Length == 3 && parts[0] == "modsettings" && string.Equals(parts[1], language, StringComparison.OrdinalIgnoreCase);
				});
				using Stream stream = name != null ? assembly.GetManifestResourceStream(name) : null;
				if (stream != null)
				{
					words = ParseJson(new StreamReader(stream).ReadToEnd());
				}
			}
			catch (Exception ex)
			{
				Jotunn.Logger.LogWarning("[ModSettings] Could not read the " + language + " panel translations: " + ex.Message);
			}
			s_own[language] = words;
		}
		return words;
	}

	// The flat { "key": "text" } files the mods' translations use
	private static Dictionary<string, string> ParseJson(string json)
	{
		Dictionary<string, string> result = new Dictionary<string, string>();
		foreach (Match match in Regex.Matches(json, "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
		{
			result[Unescape(match.Groups[1].Value)] = Unescape(match.Groups[2].Value);
		}
		return result;
	}

	private static string Unescape(string text)
	{
		return Regex.Replace(text, @"\\(u[0-9a-fA-F]{4}|.)", m =>
		{
			string escape = m.Groups[1].Value;
			switch (escape[0])
			{
				case 'n':
					return "\n";
				case 't':
					return "\t";
				case 'u':
					return ((char)Convert.ToInt32(escape.Substring(1), 16)).ToString();
				default:
					return escape;
			}
		});
	}
}

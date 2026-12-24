using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MoonSharp.PhoneTest
{
	/// <summary>
	/// A JSON value of a fixture suite or an envelope. Unity has no System.Text.Json, and MoonSharp's own JSON
	/// module is what the suites test. Raw is the text as it stood, which goes to the host unchanged.
	/// </summary>
	public sealed class PhoneJson
	{
		public enum Type { Null, Bool, Number, String, Array, Object }

		public Type Kind;
		public string Raw;
		public string Text;                          // of a String
		public List<PhoneJson> Items;                // of an Array
		public Dictionary<string, PhoneJson> Fields; // of an Object

		/// <summary>The field, or null when there is none or this is no object.</summary>
		public PhoneJson this[string name]
		{
			get { PhoneJson v; return Fields != null && Fields.TryGetValue(name, out v) ? v : null; }
		}

		public string Str(string name) { PhoneJson v = this[name]; return v == null ? null : v.Text; }
		public bool True(string name) { PhoneJson v = this[name]; return v != null && v.Raw == "true"; }
		public long Long(string name) { PhoneJson v = this[name]; return v == null || v.Kind != Type.Number ? 0 : long.Parse(v.Raw, CultureInfo.InvariantCulture); }

		public static PhoneJson Parse(string text)
		{
			int i = 0;
			PhoneJson v = Value(text, ref i);
			Space(text, ref i);
			if (i != text.Length)
				throw new FormatException("JSON goes on at " + i);
			return v;
		}

		static void Space(string s, ref int i)
		{
			while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t'))
				i++;
		}

		static void Expect(string s, ref int i, char c)
		{
			Space(s, ref i);
			if (i >= s.Length || s[i] != c)
				throw new FormatException("JSON needs '" + c + "' at " + i);
			i++;
		}

		static bool Take(string s, ref int i, char c)
		{
			Space(s, ref i);
			if (i >= s.Length || s[i] != c)
				return false;
			i++;
			return true;
		}

		static PhoneJson Value(string s, ref int i)
		{
			Space(s, ref i);
			if (i >= s.Length)
				throw new FormatException("JSON ends too early");

			int start = i;
			var v = new PhoneJson();

			if (s[i] == '{')
			{
				i++;
				v.Kind = Type.Object;
				v.Fields = new Dictionary<string, PhoneJson>(StringComparer.Ordinal);
				if (!Take(s, ref i, '}'))
				{
					do
					{
						Space(s, ref i);
						string name = String(s, ref i);
						Expect(s, ref i, ':');
						v.Fields[name] = Value(s, ref i);
					} while (Take(s, ref i, ','));
					Expect(s, ref i, '}');
				}
			}
			else if (s[i] == '[')
			{
				i++;
				v.Kind = Type.Array;
				v.Items = new List<PhoneJson>();
				if (!Take(s, ref i, ']'))
				{
					do v.Items.Add(Value(s, ref i)); while (Take(s, ref i, ','));
					Expect(s, ref i, ']');
				}
			}
			else if (s[i] == '"')
			{
				v.Kind = Type.String;
				v.Text = String(s, ref i);
			}
			else
			{
				while (i < s.Length && ",]} \n\r\t".IndexOf(s[i]) < 0)
					i++;
				string word = s.Substring(start, i - start);
				double number;
				if (word == "null") v.Kind = Type.Null;
				else if (word == "true" || word == "false") v.Kind = Type.Bool;
				else if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) v.Kind = Type.Number;
				else throw new FormatException("JSON has '" + word + "' at " + start);
			}

			v.Raw = s.Substring(start, i - start);
			return v;
		}

		static string String(string s, ref int i)
		{
			if (i >= s.Length || s[i] != '"')
				throw new FormatException("JSON needs a string at " + i);
			i++;
			var sb = new StringBuilder();
			while (s[i] != '"')
			{
				char c = s[i++];
				if (c != '\\')
				{
					sb.Append(c);
					continue;
				}
				c = s[i++];
				switch (c)
				{
					case 'n': sb.Append('\n'); break;
					case 'r': sb.Append('\r'); break;
					case 't': sb.Append('\t'); break;
					case 'b': sb.Append('\b'); break;
					case 'f': sb.Append('\f'); break;
					case 'u':
						sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
						i += 4;
						break;
					default: sb.Append(c); break;
				}
			}
			i++;
			return sb.ToString();
		}
	}
}

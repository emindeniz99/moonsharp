using System;
using System.Text;

namespace JsEngine
{
	static partial class Library
	{
		// normalize() of texts that are not ASCII. The tables of .NET for it are 30 KB of a download.
		public static class Normalization
		{
			public static void Install(Runtime runtime) { runtime.Normalizer = Normalize; }

			// .NET refuses a text that is not well formed, which the caller has taken apart, and some more.
			static string Normalize(string s, string form)
			{
				try { return s.Normalize(form == "NFC" ? NormalizationForm.FormC : form == "NFD" ? NormalizationForm.FormD : form == "NFKC" ? NormalizationForm.FormKC : NormalizationForm.FormKD); }
				catch (ArgumentException) { return s; }
			}
		}
	}
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.Platforms;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Fork tests for the io library. The TestMore io suites are skipped by the runner, so
	/// anything the io module must keep doing is pinned here.
	/// </summary>
	[TestFixture]
	public class IoTests
	{
		/// <summary>
		/// A German-style culture (comma decimal separator, dot group separator) built by hand,
		/// so the test means the same thing on a machine without ICU or with invariant globalization.
		/// </summary>
		private static CultureInfo GermanLikeCulture()
		{
			CultureInfo culture = (CultureInfo)new CultureInfo("de-DE").Clone();
			culture.NumberFormat.NumberDecimalSeparator = ",";
			culture.NumberFormat.NumberGroupSeparator = ".";
			return culture;
		}

		private static DynValue ReadFromFile(string content, string readCode)
		{
			string path = Path.GetTempFileName();

			try
			{
				File.WriteAllText(path, content);
				DynValue result = null;

				// A full platform, because the default one on Unity leaves the io module out.
				WithPlatform(new StandardPlatformAccessor(), () =>
				{
					Script script = new Script(CoreModules.Preset_Complete);
					script.Globals.Set("path", DynValue.NewString(path));

					result = script.DoString(
						"local f = assert(io.open(path, 'r'))\n" +
						"local a, b = " + readCode + "\n" +
						"f:close()\n" +
						"return a, b");
				});

				return result;
			}
			finally
			{
				File.Delete(path);
			}
		}

		[Test]
		public void Read_Number_IgnoresCurrentCulture()
		{
			// io.read('*n') parsed with the thread's culture, so under de-DE "1.5" was read as
			// 15 (the dot is a group separator there) and "1,5" was accepted as 1.5. A Lua
			// number in a file is written with a dot whatever the host's locale is.
			CultureInfo saved = Thread.CurrentThread.CurrentCulture;

			try
			{
				Thread.CurrentThread.CurrentCulture = GermanLikeCulture();

				Assert.AreEqual("1,5", (1.5).ToString(), "precondition: the test culture must use a decimal comma");

				DynValue r = ReadFromFile("1.5 -2.5e1", "f:read('*n'), f:read('*n')");

				Assert.AreEqual(1.5, r.Tuple[0].Number);
				Assert.AreEqual(-25.0, r.Tuple[1].Number);
			}
			finally
			{
				Thread.CurrentThread.CurrentCulture = saved;
			}
		}

		// What Lua 5.2.4 with glibc returns for the content before the bar: the number, or nil, and the rest of the file.
		// The words with i and n are different on purpose: scanf reads infinity, nan or a part of the word.
		static readonly string[] s_NumbersInFiles =
		{
			"5|5|", "+5 6|5| 6", "-5|-5|", " \t\n\v\f\r5\n6|5|\n6", ".5|0.5|", "5.x|5|x", "1.5.6|1.5|.6", "1-2|1|-2", "1,5|1|,5", "12abc|12|abc",
			"1e2|100|", "1E+2|100|", "1e-2,3|0.01|,3", "1e2.5|100|.5", "1e|1|", "1ex|1|x", "1e+|1|", "1e-x|1|x", "1e999|Infinity|",
			"0x10 5|16| 5", "-0XfFg|-255|g", "0x1.8p1 9|3| 9", "0x.8|0.5|", "0x1p|1|", "0x1p+x|1|x", "0x1e+5|30|+5", "0x1p4p|16|p", "1p4|1|p4",
			"inf|nil|inf", "-INF|nil|INF", " nan|nil|nan", "item 5|nil|item 5", "nil 5|nil|nil 5",
			"-|nil|", "- 5|nil| 5", "+-5|nil|-5", ".|nil|", ".e5|nil|e5", "0x|nil|", "0xg|nil|g", "e5|nil|e5", "x|nil|x",
			"\u0661\u0662|nil|\u0661\u0662", "1\u0662|1|\u0662", "\u00a05|nil|\u00a05",
		};

		[Lua52]
		[Test]
		public void Read_Number_ReadsWhatLua52Reads()
		{
			foreach (string line in s_NumbersInFiles)
			{
				string[] parts = line.Split('|');

				foreach (string read in new[] { "f:read('*n'), f:read('*a')", "(function() io.input(f) return io.read('*n') end)(), io.read('*a')" })
				{
					DynValue r = ReadFromFile(parts[0], read);
					string number = r.Tuple[0].IsNil() ? "nil" : r.Tuple[0].Number.ToString(CultureInfo.InvariantCulture);

					Assert.AreEqual(parts[1] + "|" + parts[2], number + "|" + r.Tuple[1].String, "'" + parts[0] + "' with " + read);
				}
			}
		}

		// What Lua 5.2.4 returns: the content, the formats, each result with a ";" after it, and the rest of the file.
		static readonly string[] s_ReadsWithSeveralFormats =
		{
			"line\n|'*l', 5|line;nil;|", "ab|1, 1, 1, 1|a;b;nil;|", "ab|5, 0, '*a'|ab;nil;|", "|0, '*a'|nil;|", "|'*a', '*l', '*a'|;nil;|",
			"x\ny|'*n', '*l'|nil;|x\ny", "1 x 2|'*n', '*n', '*n'|1;nil;|x 2", "1 2\n3|'*n', '*n', '*l', '*l'|1;2;;3;|",
			"a\n\nb\n|'*l', '*l', '*L', '*l'|a;;b\n;nil;|", "a\nb|0, 1, '*l', 0, '*l', 0|;a;;;b;nil;|", "a|'*a', '*a'|a;;|",
		};

		[Test]
		public void Read_SeveralFormats_EndAtTheFirstThatFails()
		{
			foreach (string line in s_ReadsWithSeveralFormats)
			{
				string[] parts = line.Split('|');

				foreach (string read in new[] { "f:read(@)", "(function() io.input(f) return io.read(@) end)()" })
				{
					DynValue r = ReadFromFile(parts[0], @"(function(...)
						local r = ''
						for i = 1, select('#', ...) do r = r .. tostring((select(i, ...))) .. ';' end
						return r
					end)(" + read.Replace("@", parts[1]) + "), f:read('*a')");

					Assert.AreEqual(parts[2] + "|" + parts[3], r.Tuple[0].String + "|" + r.Tuple[1].String, "'" + parts[0] + "' with " + parts[1]);
				}
			}
		}

		[Test]
		public void Lines_WithSeveralFormats_KeepsTheLastPart()
		{
			// Three characters and a count at the end of the file: the last round has only the first value.
			DynValue r = ReadFromFile("abcde", @"(function()
				local r = ''
				for a, b in f:lines(2, 1) do r = r .. a .. '-' .. tostring(b) .. ';' end
				return r
			end)(), 0");

			Assert.AreEqual("ab-c;de-nil;", r.Tuple[0].String);
		}

		/// <summary>
		/// A platform like browser WebAssembly: asking for stdin throws PlatformNotSupportedException.
		/// </summary>
		private class NoStdinPlatform : StandardPlatformAccessor
		{
			public readonly MemoryStream Stdout = new MemoryStream();
			public bool StdoutAndStderrAlsoUnsupported;

			public override Stream IO_GetStandardStream(StandardFileType type)
			{
				if (type == StandardFileType.StdIn || StdoutAndStderrAlsoUnsupported)
					throw new PlatformNotSupportedException();

				return type == StandardFileType.StdOut ? Stdout : new MemoryStream();
			}
		}

		private static void WithPlatform(IPlatformAccessor platform, Action action)
		{
			IPlatformAccessor saved = Script.GlobalOptions.Platform;

			try
			{
				Script.GlobalOptions.Platform = platform;
				action();
			}
			finally
			{
				Script.GlobalOptions.Platform = saved;
			}
		}

		[Test]
		public void Create_WhenStandardStreamsAreUnsupported_StillBuildsTheIoLibrary()
		{
			// On browser WebAssembly Console.OpenStandardInput throws PlatformNotSupportedException,
			// which made new Script(CoreModules.Preset_Complete) fail while loading the io module.
			NoStdinPlatform platform = new NoStdinPlatform { StdoutAndStderrAlsoUnsupported = true };

			WithPlatform(platform, () =>
			{
				Script script = new Script(CoreModules.Preset_Complete);

				Assert.AreEqual(DataType.Table, script.Globals.Get("io").Type);
				Assert.AreEqual("function", script.DoString("return type(io.read)").String);
				Assert.AreEqual(DataType.UserData, script.DoString("return io.stdin").Type);
				Assert.AreEqual(DataType.UserData, script.DoString("return io.stdout").Type);
				Assert.AreEqual(DataType.UserData, script.DoString("return io.stderr").Type);
			});
		}

		[Test]
		public void Read_FromUnsupportedStdin_FailsAtCallTimeWithClearMessage()
		{
			WithPlatform(new NoStdinPlatform(), () =>
			{
				Script script = new Script(CoreModules.Preset_Complete);

				ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString("return io.read()"));
				StringAssert.Contains("standard input is not available", ex.Message);

				// Lua code can handle it like any other error.
				DynValue r = script.DoString("local ok, err = pcall(io.read, '*l'); return ok, err");
				Assert.IsFalse(r.Tuple[0].Boolean);
				StringAssert.Contains("standard input is not available", r.Tuple[1].String);
			});
		}

		[Test]
		public void Write_WhenOnlyStdinIsUnsupported_StillReachesStdout()
		{
			NoStdinPlatform platform = new NoStdinPlatform();

			WithPlatform(platform, () =>
			{
				Script script = new Script(CoreModules.Preset_Complete);
				script.DoString("io.write('hello'); io.flush()");

				Assert.AreEqual("hello", Encoding.UTF8.GetString(platform.Stdout.ToArray()));
			});
		}

		/// <summary>Runs <paramref name="code"/> with a full platform and the global "dir", a new empty directory.</summary>
		private static DynValue InTempDirectory(string code)
		{
			return InTempDirectory(code, LuaVersion.Lua52);
		}

		private static DynValue InTempDirectory(string code, LuaVersion version)
		{
			string dir = Path.Combine(Path.GetTempPath(), "moonsharp-io-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);

			try
			{
				DynValue result = null;

				WithPlatform(new StandardPlatformAccessor(), () =>
				{
					Script script = new Script(CoreModules.Preset_Complete, version);
					script.Globals.Set("dir", DynValue.NewString(dir + Path.DirectorySeparatorChar));
					result = script.DoString(code);
				});

				return result;
			}
			finally
			{
				Directory.Delete(dir, true);
			}
		}

		// These ended the host with a CLR exception (conformance survey entry 31); Lua 5.2's results.
		[Test]
		public void FileErrors_AreLuaErrors()
		{
			DynValue r = InTempDirectory(@"
				local ok1, e1 = pcall(io.input, dir .. 'missing')
				local ok2, e2 = pcall(io.output, dir .. 'no/such/dir')
				local ok3, e3 = pcall(io.lines, dir .. 'missing')
				local f = io.open(dir .. 'f', 'w') f:write('12 ab\n3\n') f:close()
				f = io.open(dir .. 'f')
				local a, b, c = f:seek('set', -1)
				local rest = f:read(-1)
				f:close()
				return ok1, e1 == 'cannot open file \'' .. dir .. 'missing\' (No such file or directory)',
					ok2, e2:find('No such file or directory', 1, true) ~= nil, ok3, e3 == e1, a, b, c, rest");

			Assert.IsFalse(r.Tuple[0].Boolean);
			Assert.IsTrue(r.Tuple[1].Boolean);
			Assert.IsFalse(r.Tuple[2].Boolean);
			Assert.IsTrue(r.Tuple[3].Boolean);
			Assert.IsFalse(r.Tuple[4].Boolean);
			Assert.IsTrue(r.Tuple[5].Boolean);
			// Seeking before the start: nil, "Invalid argument", 22 (EINVAL).
			Assert.IsTrue(r.Tuple[6].IsNil());
			Assert.AreEqual("Invalid argument", r.Tuple[7].String);
			Assert.AreEqual(22, r.Tuple[8].Number);
			// A negative count reads the rest (Lua 5.2 asks for (size_t)-1 bytes and fails to allocate them).
			Assert.AreEqual("12 ab\n3\n", r.Tuple[9].String);
		}

		// The reader of a write-only file and the writer of a read-only one are null: reading or writing ended
		// the host with a NullReferenceException. Lua 5.2 returns nil, "Bad file descriptor", 9 (EBADF).
		[Test]
		public void ReadWriteOnTheWrongMode_IsBadFileDescriptor()
		{
			DynValue r = InTempDirectory(@"
				local f = io.open(dir .. 'f', 'w')
				local a, b, c = f:read('*l')
				f:close()
				f = io.open(dir .. 'f')
				local d, e, g = f:write('x')
				f:close()
				return a, b, c, d, e, g");

			Assert.IsTrue(r.Tuple[0].IsNil());
			Assert.AreEqual("Bad file descriptor", r.Tuple[1].String);
			Assert.AreEqual(9, r.Tuple[2].Number);
			Assert.IsTrue(r.Tuple[3].IsNil());
			Assert.AreEqual("Bad file descriptor", r.Tuple[4].String);
			Assert.AreEqual(9, r.Tuple[5].Number);
		}

		// Lua's file functions take the file first, so f.read(f) is f:read(), also for another file than f.
		[Test]
		public void FileFunctions_TakeTheFileAsTheFirstArgument()
		{
			DynValue r = InTempDirectory(@"
				local f, g = io.open(dir .. 'f', 'w+'), io.open(dir .. 'g', 'w+')
				local out = {}
				local function put(...) out[#out + 1] = table.concat({ ... }, ' ') end
				f.write(f, 'one\ntwo\n')
				f.write(g, 'x', 1)
				put(tostring(f.flush(f)), tostring(f.setvbuf(g, 'no')), f.seek(f, 'set'), f.seek(g, 'set', 1), f.seek(g))
				put(f.read(f), f.read(g, '*a'), f.lines(f)())
				put(f:seek('set'), f:read('*l', 2), f:seek('cur'), f:seek())
				put(tostring(pcall(f.write, f, g)), tostring(pcall(f.write, f, f)), tostring(pcall(f.read, f, g)))
				put(tostring(pcall(function() f:write(g) end)), tostring(pcall(function() f:read(g) end)), tostring(pcall(io.read, g)))
				f.close(g)
				put(io.type(f), io.type(g))
				f.close(f)
				put(io.type(f), type(f.read), select(2, pcall(f.read, f)):match('attempt.*'))
				return table.concat(out, '; ')");

			Assert.AreEqual("true true 0 1 1; one 1 two; 0 one 6 6; false false false; false false false; file closed file; "
				+ "closed file function attempt to use a closed file", r.String);
		}

		// The count of a read is the most it returns. A buffer of that size was an OutOfMemoryException.
		[Test]
		public void Read_ACountLargerThanTheFile()
		{
			DynValue r = InTempDirectory(@"
				local f = io.open(dir .. 'f', 'w') f:write(('0123456789'):rep(1000)) f:close()
				f = io.open(dir .. 'f')
				local a, b, c = #f:read(5000), f:read(2^31 - 1), f:read(1)
				f:close()
				return a .. ' ' .. #b .. ' ' .. b:sub(1, 3) .. ' ' .. tostring(c)");

			Assert.AreEqual("5000 5000 012 nil", r.String);
		}

		// io.lines and file:lines read as they go and return a function, as in Lua 5.2. They read the whole file
		// into a list first, and the exhausted iterator threw NotSupportedException; file:lines('*a'), whose
		// result never ends, filled the memory.
		[Test]
		public void Lines_AreLazyIterators()
		{
			DynValue r = InTempDirectory(@"
				local f = io.open(dir .. 'f', 'w') f:write('a\nb\n') f:close()
				local it = io.lines(dir .. 'f')
				local seen = {}
				for l in it do seen[#seen + 1] = l end
				local ok, e = pcall(it)
				f = io.open(dir .. 'f')
				local n = 0
				for all in f:lines('*a') do n = n + 1 if n == 3 then break end end
				f:close()
				return type(it), table.concat(seen, ','), ok, e, n");

			Assert.AreEqual("function", r.Tuple[0].String);
			Assert.AreEqual("a,b", r.Tuple[1].String);
			Assert.IsFalse(r.Tuple[2].Boolean);
			Assert.AreEqual("file is already closed", r.Tuple[3].String);
			Assert.AreEqual(3, r.Tuple[4].Number);
		}

		// fopen's modes: "w+" creates the file (it was FileMode.Truncate), "a" and "a+" open (Append with read
		// access threw), "r+" needs the file, and a mode outside r/w/a[+][b...] is an error.
		[Test]
		public void Open_FollowsFopenModes()
		{
			DynValue r = InTempDirectory(@"
				local f = io.open(dir .. 'g', 'w+') f:write('hello') f:seek('set') local wplus = f:read('*a') f:close()
				f = io.open(dir .. 'g', 'a') f:write('!') f:close()
				f = io.open(dir .. 'g', 'a+') f:write('?') f:seek('set') local aplus = f:read('*a') f:close()
				local rplus, msg = io.open(dir .. 'missing', 'r+')
				local ok, e = pcall(io.open, dir .. 'g', 'rw')
				return wplus, aplus, rplus, msg == dir .. 'missing: No such file or directory', ok, e");

			Assert.AreEqual("hello", r.Tuple[0].String);
			Assert.AreEqual("hello!?", r.Tuple[1].String);
			Assert.IsTrue(r.Tuple[2].IsNil());
			Assert.IsTrue(r.Tuple[3].Boolean);
			Assert.IsFalse(r.Tuple[4].Boolean);
			Assert.AreEqual("bad argument #2 to 'io.open' (invalid mode)", r.Tuple[5].String);
		}

		// "*L" added a line end to a last line without one, and every line ended at a "\r" too, which was lost: a
		// copy of a binary file by lines was not the file. Text mode still reads the line ends of Windows as "\n".
		[Test]
		public void Read_ALineEndsAtLineFeedAndKeepsWhatIsInIt()
		{
			DynValue r = InTempDirectory(@"
				local f = io.open(dir .. 'f', 'wb') f:write('a\rb\r\nc\n\nend') f:close()
				local function read(mode, format)
					local t = {}
					local f = io.open(dir .. 'f', mode)
					for l in f:lines(format) do t[#t + 1] = l end
					f:close()
					return (table.concat(t, '|'):gsub('\r', 'R'):gsub('\n', 'N'))
				end
				return read('rb', '*l') .. '; ' .. read('rb', '*L') .. '; ' .. read('r', '*l') .. '; ' .. read('r', '*L')");

			Assert.AreEqual("aRbR|c||end; aRbRN|cN|N|end; aRb|c||end; aRbN|cN|N|end", r.String);
		}

		// FF FE at the start of a file means UTF-16 in a text file only.
		[Test]
		public void Read_ABinaryFileThatBeginsLikeAByteOrderMark()
		{
			DynValue r = InTempDirectory(@"
				local out = {}
				for _, s in ipairs { '\255\254ab', '\254\255ab', '\239\187\191ab' } do
					local f = io.open(dir .. 'f', 'wb') f:write(s) f:close()
					f = io.open(dir .. 'f', 'rb') out[#out + 1] = tostring(f:read('*a') == s) f:close()
				end
				-- Text mode leaves the mark out, also when the file is read again.
				local f = io.open(dir .. 'f') out[#out + 1] = f:read('*a') f:seek('set') out[#out + 1] = f:read('*a') f:close()
				return table.concat(out, ' ')");

			Assert.AreEqual("true true true ab ab", r.String);
		}

		// The first write after a seek went to the new position, over the text that was there, and so did those of a
		// second handle on the same file.
		[Test]
		public void Write_InAppendModeGoesToTheEndOfTheFile()
		{
			DynValue r = InTempDirectory(@"
				local function put(s) local f = io.open(dir .. 'f', 'w') f:write(s) f:close() end
				local function get() local f = io.open(dir .. 'f') local s = f:read('*a') f:close() return s end
				local out = {}
				for _, mode in ipairs { 'a', 'a+', 'ab' } do
					put('0123')
					local f = io.open(dir .. 'f', mode)
					local at = f:seek('set', 1)
					f:write('x') f:seek('end', 5) f:write('y') f:close()
					out[#out + 1] = at .. get()
				end
				put('0123')
				local f = io.open(dir .. 'f', 'a+') -- C on Linux starts to read at the beginning
				local start, first = f:seek(), f:read(2)
				f:write('x') f:close()
				out[#out + 1] = start .. first .. get()
				put('')
				local f, g = io.open(dir .. 'f', 'a'), io.open(dir .. 'f', 'a')
				f:write('one ') f:flush() g:write('two ') g:flush() f:write('three') f:close() g:close()
				out[#out + 1] = get()
				return table.concat(out, ' ')");

			Assert.AreEqual("10123xy 10123xy 10123xy 0010123x one two three", r.String);
		}

		// A write after a read went to the end of what the reader had read ahead, mostly the end of the file, and a
		// read after a write gave the text that was there before.
		[Test]
		public void ReadAndWrite_ContinueWhereTheOtherEnded()
		{
			DynValue r = InTempDirectory(@"
				local f = io.open(dir .. 'f', 'w') f:write('0123456789') f:close()
				local out = {}
				f = io.open(dir .. 'f', 'r+')
				out[1] = f:read(2) f:write('AB') out[2] = f:read(1) out[3] = f:seek() f:write('C') out[4] = f:read('*a') f:close()
				f = io.open(dir .. 'f') out[5] = f:read('*a') f:close()
				f = io.open(dir .. 'f', 'a+') f:seek('set') out[6] = f:read(1) f:write('!') f:seek('set', 9) out[7] = f:read('*a') f:close()
				return table.concat(out, ' ')");

			Assert.AreEqual("01 4 5 6789 01AB4C6789 0 9!", r.String);
		}

		// As in Lua: io.tmpfile opens with "w+", and lines raises when the file cannot be read.
		[Test]
		public void TmpfileCanBeRead_LinesOfAFileThatCannotIsAnError()
		{
			DynValue r = InTempDirectory(@"
				local t = io.tmpfile() t:write('text') t:seek('set') local s = t:read('*a') t:close()
				local f = io.open(dir .. 'f', 'w')
				local ok, e = pcall(function() for l in f:lines() do end end)
				f:close()
				return s, ok, e");

			Assert.AreEqual("text", r.Tuple[0].String);
			Assert.IsFalse(r.Tuple[1].Boolean);
			StringAssert.EndsWith("Bad file descriptor", r.Tuple[2].String);
		}

		// Writing a new file and renaming it over the old one is how a script saves safely. The rename failed.
		[Test]
		public void OsRename_ReplacesAFile_AndFailuresHaveLuasResults()
		{
			DynValue r = InTempDirectory(@"
				local function put(name, s) local f = io.open(dir .. name, 'w') f:write(s) f:close() end
				put('save', 'old') put('save.new', 'new')
				local ok = os.rename(dir .. 'save.new', dir .. 'save')
				local f = io.open(dir .. 'save') local s = f:read('*a') f:close()
				local function failed(ok, message, number) return tostring(ok) .. ' ' .. message:gsub('^.*:', '') .. ' ' .. number end
				return tostring(ok) .. ' ' .. s .. ' ' .. tostring(io.open(dir .. 'save.new')) .. ' ' .. tostring(os.rename(dir .. 'save', dir .. 'save'))
					.. '; ' .. failed(os.rename(dir .. 'none', dir .. 'x')) .. '; ' .. failed(os.remove(dir .. 'none')) .. '; ' .. tostring(os.remove(dir .. 'save'))");

			Assert.AreEqual("true new nil true; nil No such file or directory 2; nil  No such file or directory 2; true", r.String);
		}

		// A disk that takes ten bytes.
		private class FullDisk : MemoryStream
		{
			public bool Closed;

			public override void Write(byte[] buffer, int offset, int count)
			{
				if (Length + count > 10)
					throw new IOException("disk full");

				base.Write(buffer, offset, count);
			}

			public override int Read(byte[] buffer, int offset, int count)
			{
				throw new IOException("bad sector");
			}

			protected override void Dispose(bool disposing)
			{
				Closed = true;
				base.Dispose(disposing);
			}
		}

		private class FullDiskPlatform : StandardPlatformAccessor
		{
			public readonly List<FullDisk> Files = new List<FullDisk>();

			public override Stream IO_OpenFile(Script script, string filename, Encoding encoding, string mode)
			{
				Files.Add(new FullDisk());
				return Files[Files.Count - 1];
			}

			public override string IO_OS_GetTempFilename()
			{
				throw new IOException("no more names");
			}
		}

		// The text of a write waits in a buffer, so flush, seek and close are what fails on a full disk. Their
		// exceptions, and those of a read, went through pcall and ended the host.
		[Test]
		public void AFullDisk_IsNilAndAMessage()
		{
			var platform = new FullDiskPlatform();

			WithPlatform(platform, () =>
			{
				DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
					local out = {}
					local function show(ok, message, number) out[#out + 1] = tostring(ok) .. ' ' .. tostring(message) .. ' ' .. tostring(number) end
					local function full() local f = io.open('x', 'w') f:write('more than ten') return f end
					show(full():flush())
					show(full():seek('set'))
					show(full():setvbuf('no'))
					local f = full() show(f:close()) out[#out + 1] = io.type(f)
					io.output(full()) show(io.flush())
					show(io.open('x', 'w'):write(('x'):rep(100000)))
					show(io.open('x'):read(1)) show(io.open('x'):read('*a')) show(io.open('x'):read())
					show(pcall(function() for l in io.lines('x') do end end))
					show(io.tmpfile())
					show(pcall(os.tmpname))
					return table.concat(out, '|')");

				Assert.AreEqual("nil disk full 5|nil disk full 5|nil disk full 5|nil disk full 5|closed file|nil disk full 5|nil disk full 5|"
					+ "nil bad sector 5|nil bad sector 5|nil bad sector 5|false chunk_1:(12,27-52): bad sector nil|nil no more names 5|"
					+ "false unable to generate a unique filename nil", r.String);
			});

			Assert.IsTrue(platform.Files[3].Closed, "a file whose last text does not fit is closed all the same");
		}

		private static Script WithOpenFile(string file)
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Globals["name"] = file;
			script.DoString("f = io.open(name, 'w') f:write('text')");
			return script;
		}

		// Lua closes the files of a state that ends. Here a file that a script did not close stayed empty: its text
		// waited in a StreamWriter, which nothing flushed.
		[Test]
		public void FilesThatAScriptLeavesOpen_AreClosedWithTheirText()
		{
			WithPlatform(new StandardPlatformAccessor(), () =>
			{
				string dir = Path.Combine(Path.GetTempPath(), "moonsharp-io-" + Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(dir);

				try
				{
					Script first = WithOpenFile(Path.Combine(dir, "first")), second = WithOpenFile(Path.Combine(dir, "second"));
					IoModule.CloseFiles(first);

					Assert.AreEqual("text", File.ReadAllText(Path.Combine(dir, "first")));
					Assert.AreEqual("closed file false attempt to use a closed file",
						first.DoString("local ok, e = pcall(f.write, f, 'more') return io.type(f) .. ' ' .. tostring(ok) .. ' ' .. e").String);
					Assert.AreEqual("file", second.DoString("return io.type(f)").String, "the file of another script");
					IoModule.CloseFiles(second);

					// Mono's collector may take a number on the stack for a reference, so not every script is found.
					var thread = new Thread(() =>
					{
						for (int i = 0; i < 50; i++)
							WithOpenFile(Path.Combine(dir, "forgotten" + i));
					});
					thread.Start();
					thread.Join();
					GC.Collect();
					GC.WaitForPendingFinalizers();

					int closed = Directory.GetFiles(dir, "forgotten*").Count(f => new FileInfo(f).Length == 4);
					Assert.IsTrue(closed > 25, closed + " of 50 forgotten files have their text");
				}
				finally
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();
					Directory.Delete(dir, true);
				}
			});
		}

		private class ShellPlatform : StandardPlatformAccessor
		{
			public readonly List<int> Exits = new List<int>();

			public override int OS_Execute(string cmdline)
			{
				return cmdline.Length;
			}

			public override void OS_ExitFast(int exitCode)
			{
				Exits.Add(exitCode);
				throw new ScriptRuntimeException("exit");
			}
		}

		// os.execute gave nil for a command that worked, and os.exit did not take a boolean.
		[Test]
		public void OsExecuteAndExit_FollowLua52()
		{
			var platform = new ShellPlatform();

			WithPlatform(platform, () =>
			{
				DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
					local function show(...) local t = { ... } for i = 1, 3 do t[i] = tostring(t[i]) end return table.concat(t, ' ') end
					for _, code in ipairs { true, false, 3 } do pcall(os.exit, code) end
					pcall(os.exit)
					return show(os.execute('')) .. '; ' .. show(os.execute('12'))");

				Assert.AreEqual("true exit 0; nil exit 2", r.String);
			});

			Assert.AreEqual("0 1 3 0", string.Join(" ", platform.Exits.Select(e => e.ToString()).ToArray()));
		}

#if ENABLE_IL2CPP
		[System.Runtime.InteropServices.DllImport("libc.so.6", EntryPoint = "mkfifo")]
		static extern int MkFifo(string path, uint mode);
#endif

		// io.open("/dev/stderr", "a") too: appending wants the end of the file, and a pipe has none.
		[Test]
		public void AppendMode_OpensAPipe()
		{
			if (!File.Exists("/usr/bin/mkfifo"))
				Assert.Ignore("no mkfifo here");

			string path = Path.GetTempFileName();
			File.Delete(path);

#if ENABLE_IL2CPP
			Assert.AreEqual(0, MkFifo(path, 384)); // it starts no processes; 384 is 0600
#else
			using (Process p = Process.Start("/usr/bin/mkfifo", path))
				p.WaitForExit();
#endif

			try
			{
				WithPlatform(new StandardPlatformAccessor(), () =>
				{
					Script script = new Script(CoreModules.Preset_Complete);
					script.Globals["path"] = path;
					Assert.AreEqual("one two", script.DoString(@"
						local f = assert(io.open(path, 'a+'))
						f:write('one ') f:write('two\n') f:flush()
						local s = f:read()
						f:close()
						return s").String);
				});
			}
			finally
			{
				File.Delete(path);
			}
		}

		// put(...) keeps its arguments, fail(f) the message of an error. 'path' is a file that holds "abcdef".
		private static void CheckLua(string expected, string code)
		{
			string path = Path.GetTempFileName();

			try
			{
				File.WriteAllText(path, "abcdef");

				WithPlatform(new StandardPlatformAccessor(), () =>
				{
					Script script = new Script(CoreModules.Preset_Complete);
					script.Options.UseLuaErrorLocations = true;
					script.Globals["path"] = path;

					Assert.AreEqual(expected, script.DoString(@"
						local out = {}
						local function put(...)
							local t = table.pack(...)
							for i = 1, t.n do t[i] = tostring(t[i]) end
							out[#out + 1] = table.concat(t, ' ')
						end
						local function fail(f) local _, e = pcall(f) put((e:gsub('^%S-:%d+: ', ''))) end
						" + code + "\nreturn table.concat(out, '|')").String.Replace(path, "PATH"));
				});
			}
			finally
			{
				File.Delete(path);
				File.Delete(path + "2");
			}
		}

		// The offset went through the conversions of CLR calls: "2" failed and 1.5 was 2.
		[Test]
		public void Seek_ReadsItsArgumentsAsLua()
		{
			CheckLua("2 3 6 1|cd|bad argument #2 to 'seek' (not an integer in proper range)|bad argument #2 to 'seek' (not an integer in proper range)|" +
				"bad argument #2 to 'seek' (number expected, got string)|bad argument #2 to 'seek' (number expected, got boolean)|" +
				"bad argument #1 to 'seek' (string expected, got table)|bad argument #1 to 'seek' (invalid option 'x')|nil Invalid argument 22", @"
				local f = io.open(path, 'rb')
				put(f:seek('set', '2'), f:seek('cur', ' 0x1 '), f:seek('end', nil), f:seek('set', '1e0'))
				f:seek('set', '2') put(f:read(2))
				for i, offset in ipairs { 1.5, 1e300, 'x', true } do fail(function() f:seek('set', offset) end) end
				fail(function() f:seek({}) end)
				fail(function() f:seek('x', {}) end)
				put(f:seek('set', -1))
				f:close()");
		}

		[Test]
		public void SetVBuf_ReadsItsArgumentsAsLua()
		{
			CheckLua("true true true|bad argument #1 to 'setvbuf' (invalid option 'bad')|bad argument #1 to 'setvbuf' (string expected, got no value)|" +
				"bad argument #1 to 'setvbuf' (string expected, got table)|bad argument #2 to 'setvbuf' (number expected, got string)", @"
				local f = io.open(path, 'w')
				put(f:setvbuf('no'), f:setvbuf('full', 1024), f:setvbuf('line', '16'))
				fail(function() f:setvbuf('bad') end)
				fail(function() f:setvbuf() end)
				fail(function() f:setvbuf({}) end)
				fail(function() f:setvbuf('full', 'x') end)
				f:close()");
		}

		// At the end of the file a wrong format gave nil, as if the file had ended there.
		[Lua52]
		[Test]
		public void Read_RefusesAWrongFormatAtTheEndToo()
		{
			const string option = "bad argument #1 to 'read' (invalid option)";

			CheckLua("abcdef|nil nil |" + option + "|" + option + "|" + option + "|" + option + "|bad argument #1 to 'read' (invalid format)|bad argument #2 to 'read' (invalid option)", @"
				local f = io.open(path)
				put(f:read('*line'))
				put(f:read('*l'), f:read('*number'), f:read('*all'))
				for i, format in ipairs { 'l', 'a', '', {}, '*x' } do fail(function() f:read(format) end) end
				f:seek('set') fail(function() f:read(1, 'n') end)
				f:close()");
		}

		[Test]
		public void Close_OfNilLeavesTheDefaultOutputOpen()
		{
			CheckLua("bad argument #1 to 'io.close' (FILE* expected, got nil) file|true closed file", @"
				io.output(path)
				local ok, message = pcall(io.close, nil)
				put(message, io.type(io.output()))
				put(io.close(), io.type(io.output()))");
		}

		// A closed file was taken as the default file, and f:lines() of one failed only in the loop.
		[Test]
		public void ClosedFiles_AreRefusedAtOnce()
		{
			const string closed = "attempt to use a closed file";
			string all = string.Join("|", Enumerable.Repeat(closed, 10).ToArray());

			CheckLua(all + "|standard output file is closed|standard output file is closed|standard input file is closed|" + closed, @"
				local f = io.open(path, 'r+') f:close()
				for i, call in ipairs { function() io.output(f) end, function() io.input(f) end, function() f:lines() end, function() f:read('bad') end, function() f:write() end,
					function() f:write({}) end, function() f:seek('bad') end, function() f:setvbuf() end, function() f:flush() end, function() f:close() end } do fail(call) end
				io.output(path) io.close()
				fail(function() io.write('x') end) fail(io.flush)
				io.input(path) io.input():close()
				fail(function() io.read() end) fail(function() io.lines() end)");
		}

		[Test]
		public void Write_OfNothingSucceedsOnAFileOpenForReading()
		{
			CheckLua("true|nil Bad file descriptor 9", @"
				local f = io.open(path)
				put(f:write() == f)
				put(f:write('x'))
				f:close()");
		}

		// File.Replace refuses two names of one file; C's rename does nothing then.
		[Test]
		public void Rename_ToAnotherNameOfTheSameFileDoesNothing()
		{
			CheckLua("true|true|abcdef", @"
				local folder, name = path:match('^(.*[/\\])(.-)$')
				put(os.rename(path, folder .. './' .. name))
				put(os.rename(path, path))
				local f = io.open(path) put(f:read('*a')) f:close()");
		}

		[Test]
		public void Rename_NamesNoFileInItsMessage()
		{
			CheckLua("nil No such file or directory 2|nil PATH2: No such file or directory 2", @"
				put(os.rename(path .. '2', path))
				put(os.remove(path .. '2'))");
		}

		[Test]
		public void Open_TakesOneBInItsMode()
		{
			CheckLua("file|file|bad argument #2 to 'open' (invalid mode)|bad argument #2 to 'open' (invalid mode)", @"
				for i, mode in ipairs { 'rb', 'r+b' } do local f = io.open(path, mode) put(io.type(f)) f:close() end
				fail(function() io.open(path, 'rbb') end)
				fail(function() io.open(path, 'rb+') end)");
		}

		[Test]
		public void AFullDisk_HasTheMessageAndNumberOfC()
		{
			if (!File.Exists("/dev/full"))
				Assert.Ignore("no /dev/full here");

			CheckLua("nil No space left on device 28|nil No space left on device 28|nil No space left on device 28|nil No space left on device 28|" +
				"No space left on device|nil No space left on device 28", @"
				local function on(mode) local f = io.open('/dev/full', mode) f:write('x') return f end
				put(on('w'):flush())
				put(on('w'):setvbuf('no'))
				put(on('r+'):read(1))
				put(io.open('/dev/full', 'w'):write(('x'):rep(100000)))
				fail(function() for c in on('r+'):lines(1) do end end)
				put(on('w'):close())");
		}

		private class NoSeekPlatform : StandardPlatformAccessor
		{
			private class NoSeekStream : MemoryStream
			{
				public override long Seek(long offset, SeekOrigin loc)
				{
					throw new NotSupportedException("no seek after all");
				}
			}

			public override Stream IO_OpenFile(Script script, string filename, Encoding encoding, string mode)
			{
				return new NoSeekStream();
			}
		}

		// A host's stream can fail with any exception; only an IOException was caught here.
		[Test]
		public void Seek_OfAStreamThatFailsIsNilAndAMessage()
		{
			WithPlatform(new NoSeekPlatform(), () =>
				Assert.AreEqual("nil no seek after all 5", new Script(CoreModules.Preset_Complete).DoString(@"
					local ok, message, number = io.open('x', 'r'):seek('set', 1)
					return tostring(ok) .. ' ' .. tostring(message) .. ' ' .. tostring(number)").String));
		}

		// On Mono the read after the flush left out a part of the file.
		[Test]
		public void Flush_BetweenTwoReadsLosesNothing()
		{
			CheckLua("true true true", @"
				local t = {}
				for i = 1, 5000 do t[i] = string.char(65 + i % 26) end
				local rest = table.concat(t)
				local f = io.open(path, 'wb') f:write('ab\n', rest) f:close()
				local function read(between) local f = io.open(path, 'r+b') f:read('*l') between(f) local s = f:read('*a') f:close() return s == rest end
				put(read(function(f) f:flush() end), read(function(f) f:setvbuf('no') end), read(function(f) f:seek('cur') f:flush() end))");
		}

		// Lua 5.3 dropped the '*' of a read format: a Lua 5.5 script reads with both spellings.
		[Test]
		public void Read_FormatsWithoutTheStar()
		{
			const string code = @"
				local f = io.open(dir .. 'n', 'w') f:write('12 0x10 3.5\nline2\nline3\n', 7, ' ', 7.0, '\n') f:close()
				f = io.open(dir .. 'n')
				local a, b, c = f:read('n', '*n', 'n')
				local l1, l2, l3, rest = f:read('l', 'l', 'L', 'a')
				local position = f:seek('set', 2)
				f:close()
				local count, fourth = select('#', io.lines(dir .. 'n')), select(4, io.lines(dir .. 'n'))
				return table.concat({ tostring(a), tostring(b), tostring(c), l1, l2, l3, rest, tostring(position), tostring(count), io.type(fourth) or 'nil' }, '|')";

			// A Lua 5.2 script writes the star, and the same reads give the same text.
			string starred = code.Replace("'n'", "'*n'").Replace("'l'", "'*l'").Replace("'L'", "'*L'").Replace("'a'", "'*a'");
			Assert.AreEqual("12|16|3.5||line2|line3\n|7 7\n|2|1|nil", InTempDirectory(starred).String);
			Assert.AreEqual("bad argument #1 to 'read' (invalid option)",
				InTempDirectory("local f = io.open(dir .. 'n', 'w') f:close() f = io.open(dir .. 'n') local ok, e = pcall(f.read, f, 'n') f:close() return e").String);

			// Lua 5.5: integers stay integers, a float is written as one, io.lines gives the file as a fourth value.
			Assert.AreEqual("12|16|3.5||line2|line3\n|7 7.0\n|2|4|file", InTempDirectory(code, LuaVersion.Lua55).String);

			// The error number is an integer, and io.type wants an argument.
			Assert.AreEqual("2 integer integer integer false bad argument #1 to 'io.type' (value expected)", InTempDirectory(@"
				local a, b, c = select(3, os.remove('none')), select(3, os.rename('none', 'other')), select(3, io.open('none'))
				local ok, message = pcall(io.type)
				return table.concat({ a, math.type(a), math.type(b), math.type(c), tostring(ok), message }, ' ')", LuaVersion.Lua55).String);
			Assert.AreEqual("integer", InTempDirectory(@"
				local f = io.open(dir .. 'n', 'w') f:write('12') f:close()
				f = io.open(dir .. 'n') local n = f:read('n') f:close()
				return math.type(n)", LuaVersion.Lua55).String);
		}

		// Lua 5.5: a file is a to-be-closed value, and io.lines closes its file when the loop ends early.
		[Test]
		public void File_IsClosedAtTheEndOfItsScope()
		{
			Assert.AreEqual("file|closed file|a|closed file|a,b|closed file|closed file", InTempDirectory(@"
				local f = io.open(dir .. 'c', 'w') f:write('a\nb\n') f:close()
				local kept, inside
				do local g <close> = io.open(dir .. 'c') kept = g inside = io.type(g) end
				local first, file
				for l in io.lines(dir .. 'c') do first, file = l, select(4, io.lines(dir .. 'c')) break end
				local it, _, _, handle = io.lines(dir .. 'c')
				for l in it, nil, nil, handle do first = l break end
				local all = {}
				local it2, _, _, handle2 = io.lines(dir .. 'c')
				for l in it2, nil, nil, handle2 do all[#all + 1] = l end
				local closedTwice
				do local h <close> = io.open(dir .. 'c') closedTwice = h h:close() end
				file:close()
				return table.concat({ inside, io.type(kept), first, io.type(handle), table.concat(all, ','), io.type(handle2), io.type(closedTwice) }, '|')", LuaVersion.Lua55).String);
		}

		// Of Lua 5.5.1, which stops after 200 characters, and 5.2.4, which has no such end: the number and what is left.
		[Test]
		public void Read_ALongNumeral()
		{
			const string code = @"
				local out = {}
				for _, text in ipairs { ('1'):rep(200) .. ' x', ('1'):rep(201) .. ' x', '0.' .. ('3'):rep(300) .. ' x', ('0'):rep(250) .. '7 y', (' '):rep(500) .. '12 x' } do
					local f = io.open(dir .. 'n', 'w') f:write(text) f:close()
					f = io.open(dir .. 'n') local n = f:read('*n') out[#out + 1] = (n and 'number ' or 'nil ') .. #f:read('*a') f:close()
				end
				return table.concat(out, '|')";
			Assert.AreEqual("number 2|nil 3|nil 104|nil 53|number 2", InTempDirectory(code, LuaVersion.Lua55).String);
			Assert.AreEqual("number 2|number 2|number 2|number 2|number 2", InTempDirectory(code, LuaVersion.Lua52).String);
		}

		/// <summary>
		/// Lua writes a file as "file (0x...)", and os.setlocale answers the name of the locale or nil; luassert and
		/// dkjson read both. Under a full platform, because the default one on Unity leaves io and these functions out.
		/// </summary>
		[EveryLuaVersion]
		[Test]
		public void FileAsTextAndSetLocale_AreAsInLua()
		{
			WithPlatform(new StandardPlatformAccessor(), () =>
			{
				DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
					local ok, message = pcall(os.setlocale, 'C', 'nonsense')
					return tostring(io.stdout):match('^file %(0x%x+%)$') ~= nil, os.setlocale(), os.setlocale(nil, 'numeric'),
						os.setlocale('C'), os.setlocale(''), os.setlocale('xx_YY.UTF8'), os.setlocale('xx_YY.UTF8', 'numeric'), ok, message");

				Assert.AreEqual("true|C|C|C|C|nil|nil|false|bad argument #2 to 'os.setlocale' (invalid option 'nonsense')",
					string.Join("|", r.Tuple.Select(v => v.ToPrintString())));
			});
		}

		[Test]
		public void Lua55_AFileIsAFileInTheMessageOfAWrongArgument()
		{
			// The answers of Lua 5.5.1. "FILE*" is the __name of the metatable of a file there.
			string[] expected =
			{
				"bad argument #1 to 'io.close' (FILE* expected, got My Type)",
				"bad argument #1 to 'io.input' (FILE* expected, got My Type)",
				"bad argument #1 to 'math.sin' (number expected, got FILE*)",
				"bad argument #2 to 'string.rep' (number expected, got FILE*)",
				"bad argument #1 to 'string.len' (string expected, got FILE*)",
				"bad argument #1 to 'table.concat' (table expected, got FILE*)",
				"bad argument #2 to 'setmetatable' (nil or table expected, got FILE*)",
				"bad argument #1 to 'rawlen' (table or string expected, got FILE*)",
				"bad argument #1 to 'next' (table expected, got FILE*)",
				"attempt to compare number with FILE*",
				"bad argument #2 to 'tonumber' (number expected, got FILE*)",
				"bad argument #1 to 'io.close' (FILE* expected, got table)",
				"bad argument #1 to 'io.output' (FILE* expected, got function)",
				"bad argument #1 to 'io.close' (FILE* expected, got number)",
				"attempt to perform arithmetic on a FILE* value (field 'stdout')",
				"attempt to compare two FILE* values",
				"bad 'for' initial value (number expected, got FILE*)",
			};

			WithPlatform(new StandardPlatformAccessor(), () =>
			{
				Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				script.Options.UseLuaErrorLocations = true;

				Assert.AreEqual(string.Join("\n", expected), script.DoString(@"
					local out = {}
					local function fail(...) local _, e = pcall(...) out[#out + 1] = e end
					XX = setmetatable({}, {__name = 'My Type'})
					fail(io.close, XX) fail(io.input, XX) fail(math.sin, io.stdout) fail(string.rep, 'x', io.stdout) fail(string.len, io.stdout)
					fail(table.concat, io.stdout) fail(setmetatable, {}, io.stdout) fail(rawlen, io.stdout) fail(next, io.stdout) fail(math.max, 1, io.stdout)
					fail(tonumber, '1', io.stdout) fail(io.close, {}) fail(io.output, print) fail(io.close, 1, 2)
					fail(function() return io.stdout + 1 end) fail(function() return io.stdout < io.stdout end) fail(function() for i = io.stdout, 2 do end end)
					return (table.concat(out, '|'):gsub('[^|]-:%d+: ', ''))").String.Replace("|", "\n"));
			});
		}
	}
}
